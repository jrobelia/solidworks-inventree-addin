using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading.Tasks;
using SwInventreeAddin.Bom;
using SwInventreeAddin.Config;
using SwInventreeAddin.Logging;

namespace SwInventreeAddin.InvenTree
{
    public class InventreeHttpClient : IInventreeClient
    {
        /// <summary>
        /// Upper bound on a single response body, applied to every endpoint the
        /// client serves — JSON payloads and image downloads alike. A hostile or
        /// broken server cannot exhaust memory with an unbounded body.
        /// </summary>
        internal const long MaxResponseContentBytes = 16L * 1024 * 1024;

        /// <summary>
        /// API v537 removed the Part <c>notes</c> field; notes live on generic
        /// Note objects served at <c>/api/note/</c> from this version on.
        /// </summary>
        internal const int NoteApiMinVersion = 537;

        /// <summary>
        /// Metadata key that marks the one Note per part the add-in reads and
        /// writes. Flat rather than nested: a metadata PATCH merges only top-level
        /// keys, so a nested object would clobber sibling keys on write.
        /// </summary>
        internal const string AddinNoteMetadataKey = "sw_inventree_addin_notes";

        /// <summary>InvenTree's cap on Note content, applied to the HTML the add-in sends.</summary>
        internal const int MaxNoteContentLength = 50000;

        private readonly HttpClient _httpClient;
        private readonly IAddinLogger _logger;
        private readonly Func<string> _noteTitle;
        private readonly object _apiVersionLock = new object();
        private Task<int>? _apiVersion;

        /// <param name="noteTitle">
        /// The title that identifies the add-in's Note on a part until the note is
        /// tagged (API v537+). Read once per notes operation, so a changed
        /// Property Mapping takes effect without rebuilding the client. Defaults to
        /// <see cref="PropertyMappingConfig.DefaultNoteTitle"/>.
        /// </param>
        public InventreeHttpClient(HttpClient httpClient, string apiKey, IAddinLogger? logger = null,
            Func<string>? noteTitle = null)
        {
            _httpClient = httpClient;
            _logger = logger ?? new NullAddinLogger();
            var source = noteTitle ?? (() => PropertyMappingConfig.DefaultNoteTitle);
            // InvenTree requires a note title, so a blank one falls back to the default.
            _noteTitle = () =>
            {
                var title = source();
                return string.IsNullOrWhiteSpace(title) ? PropertyMappingConfig.DefaultNoteTitle : title.Trim();
            };
            // Set the auth header once — the API key never changes during the session.
            _httpClient.DefaultRequestHeaders.Authorization =
                new AuthenticationHeaderValue("Token", apiKey);
            // SendAsync buffers the whole response body before returning, so this
            // bound applies to every endpoint — JSON payloads and image bytes alike.
            _httpClient.MaxResponseContentBufferSize = MaxResponseContentBytes;
        }

        public async Task<InventreePart?> GetPartByIpnAsync(string ipn)
        {
            var parts = await GetPartsByIpnAsync(ipn).ConfigureAwait(false);
            if (parts.Count == 0) return null;
            if (parts.Count > 1)
                throw new InvalidOperationException(
                    $"Duplicate IPN '{ipn}': {parts.Count} parts found. Resolve duplicates in InvenTree.");
            return parts[0];
        }

        public async Task<IReadOnlyList<InventreePart>> GetPartsByIpnAsync(string ipn)
        {
            // IPN comes from SolidWorks custom properties (user-controlled) — must be encoded
            // to prevent query-string injection (e.g. "ABC&limit=0").
            using var listRequest = new HttpRequestMessage(
                HttpMethod.Get, $"/api/part/?IPN={Uri.EscapeDataString(ipn)}&limit=0");

            var listResponse = await _httpClient.SendAsync(listRequest).ConfigureAwait(false);

            if (!listResponse.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)listResponse.StatusCode} {listResponse.StatusCode}");

            var listJson = await listResponse.Content.ReadAsStringAsync().ConfigureAwait(false);

            using var listDocument = JsonDocument.Parse(listJson);
            var root = listDocument.RootElement;

            var array = root.ValueKind == JsonValueKind.Object &&
                        root.TryGetProperty("results", out var resultsElement)
                ? resultsElement
                : root;

            var parts = new List<InventreePart>();
            foreach (var el in array.EnumerateArray())
            {
                int pk = el.TryGetProperty("pk", out var pkProp) ? pkProp.GetInt32() : 0;
                if (pk > 0)
                {
                    var detail = await FetchDetailAsync(pk, resolveNotes: true).ConfigureAwait(false);
                    if (detail != null) { parts.Add(detail); continue; }
                }
                parts.Add(new InventreePart
                {
                    Pk = pk,
                    Ipn = GetString(el, "IPN"),
                    Name = GetString(el, "name"),
                    Revision = GetString(el, "revision"),
                    Notes = GetString(el, "notes"),
                });
            }
            return parts;
        }

        /// <summary>
        /// Fetches a single part record from /api/part/{pk}/.
        /// Returns null when the server returns a non-success status.
        /// With <paramref name="resolveNotes"/>, a part whose record carries no
        /// <c>notes</c> field (API v537+) takes its notes from the add-in's Note.
        /// GetBomAsync's sub-part fan-out reads only IPN and revision, so it
        /// leaves this off and each sub-part costs one request.
        /// </summary>
        private async Task<InventreePart?> FetchDetailAsync(int pk, bool resolveNotes = false)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/part/{pk}/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var detail = doc.RootElement;

            var notes = GetString(detail, "notes");
            if (resolveNotes && !HasProperty(detail, "notes") &&
                await SupportsNoteApiAsync().ConfigureAwait(false))
            {
                var note = await FindAddinNoteAsync(pk, _noteTitle()).ConfigureAwait(false);
                notes = note == null ? string.Empty : InventreeNoteContent.ToPlainText(note.Content);
            }

            return new InventreePart
            {
                Pk = pk,
                Name = GetString(detail, "name"),
                Description = GetString(detail, "description"),
                Notes = notes,
                Revision = GetString(detail, "revision"),
                Ipn = GetString(detail, "IPN"),
                ThumbnailUrl = ChooseThumbnailUrl(GetString(detail, "thumbnail"), GetString(detail, "image")),
                InStock = GetDecimal(detail, "in_stock"),
                Ordering = GetDecimal(detail, "ordering"),
                Active = GetBool(detail, "active"),
                Assembly = GetBool(detail, "assembly"),
                Component = GetBool(detail, "component"),
                Purchaseable = GetBool(detail, "purchaseable"),
                Salable = GetBool(detail, "salable"),
                Trackable = GetBool(detail, "trackable"),
                Testable = GetBool(detail, "testable"),
            };
        }

        public async Task<IReadOnlyList<InventreeCategory>> GetCategoriesAsync(int? parentId)
        {
            // When fetching children of a known parent, filter server-side.
            // When fetching root categories, fetch all and filter client-side for
            // items with no parent — avoids relying on ?parent=null which some
            // InvenTree versions reject with 400.
            var query = parentId.HasValue
                ? $"/api/part/category/?parent={parentId.Value}&limit=0"
                : "/api/part/category/?limit=0";

            using var request = new HttpRequestMessage(HttpMethod.Get, query);
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}");

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            var array = root.ValueKind == JsonValueKind.Object &&
                        root.TryGetProperty("results", out var results)
                ? results
                : root;

            var list = new List<InventreeCategory>(array.GetArrayLength());
            foreach (var item in array.EnumerateArray())
            {
                var parentPk = item.TryGetProperty("parent", out var parP) && parP.ValueKind == JsonValueKind.Number
                                ? parP.GetInt32() : (int?)null;

                // When loading root categories (no parentId given), skip any item
                // that actually has a parent — they belong lower in the tree.
                if (!parentId.HasValue && parentPk.HasValue)
                    continue;

                list.Add(new InventreeCategory
                {
                    Pk = item.TryGetProperty("pk", out var pkP) ? pkP.GetInt32() : 0,
                    Name = item.TryGetProperty("name", out var nameP) ? nameP.GetString() ?? string.Empty : string.Empty,
                    ParentPk = parentPk,
                    HasChildren = item.TryGetProperty("subcategories", out var subP) && subP.ValueKind == JsonValueKind.Number
                                    ? subP.GetInt32() > 0 : false,
                });
            }
            return list;
        }

        public async Task<int> CreatePartAsync(int categoryPk, string name, string? ipn = null, PartCreationFlags? flags = null)
        {
            var payloadDict = new System.Collections.Generic.Dictionary<string, object>
            {
                ["category"] = categoryPk,
                ["name"] = name
            };
            if (!string.IsNullOrWhiteSpace(ipn))
                // InvenTree's PartSerializer field is "IPN" — a lowercase "ipn"
                // key is silently ignored and the entered IPN never applies.
                payloadDict["IPN"] = ipn!.Trim();

            if (flags != null)
            {
                payloadDict["assembly"] = flags.Assembly;
                payloadDict["component"] = flags.Component;
                payloadDict["purchaseable"] = flags.Purchaseable;
                payloadDict["salable"] = flags.Salable;
                payloadDict["trackable"] = flags.Trackable;
                payloadDict["testable"] = flags.Testable;
                payloadDict["copy_category_parameters"] = flags.CopyCategoryParameters;
            }

            var payload = JsonSerializer.Serialize(payloadDict);
            var body = new StringContent(payload, System.Text.Encoding.UTF8, "application/json");

            using var request = new HttpRequestMessage(HttpMethod.Post, "/api/part/")
            {
                Content = body
            };

            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
            {
                var errorBody = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}: {errorBody}");
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);

            if (doc.RootElement.TryGetProperty("pk", out var pkProp))
                return pkProp.GetInt32();

            throw new InvalidOperationException("InvenTree did not return a pk for the new part.");
        }

        public Task<InventreePart?> GetPartByPkAsync(int pk) =>
            FetchDetailAsync(pk, resolveNotes: true);

        public async Task<IReadOnlyList<InventreeBomLine>> GetBomAsync(int assemblyPk)
        {
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"/api/bom/?part={assemblyPk}&limit=0");
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}");

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var array = root.ValueKind == JsonValueKind.Object &&
                        root.TryGetProperty("results", out var r) ? r : root;

            var lines = new List<InventreeBomLine>();
            foreach (var el in array.EnumerateArray())
            {
                bool hasSubs = el.TryGetProperty("substitutes", out var subs) &&
                               subs.ValueKind == JsonValueKind.Array &&
                               subs.GetArrayLength() > 0;

                lines.Add(new InventreeBomLine
                {
                    Pk = GetInt(el, "pk"),
                    SubPartPk = GetInt(el, "sub_part"),
                    Quantity = GetDecimal(el, "quantity"),
                    Reference = GetString(el, "reference"),
                    Note = GetString(el, "note"),
                    Consumable = GetBool(el, "consumable"),
                    Optional = GetBool(el, "optional"),
                    Validated = GetBool(el, "validated"),
                    HasSubstitutes = hasSubs,
                });
            }

            // Fan-out: fetch all sub-part details in parallel (one request per unique PK).
            var detailTasks = lines
                .Where(l => l.SubPartPk > 0)
                .Select(l => l.SubPartPk)
                .Distinct()
                .ToDictionary(pk => pk, pk => FetchDetailAsync(pk));

            await Task.WhenAll(detailTasks.Values).ConfigureAwait(false);

            foreach (var line in lines.Where(l => l.SubPartPk > 0))
            {
                var part = detailTasks[line.SubPartPk].Result;
                if (part != null)
                {
                    line.SubPartIpn = part.Ipn;
                    line.SubPartRevision = part.Revision;
                }
            }

            return lines;
        }

        public async Task<int> CreateBomLineAsync(int assemblyPk, int subPartPk, decimal quantity,
            string reference, string note, bool consumable, bool optional)
        {
            var body = JsonSerializer.Serialize(new
            {
                part = assemblyPk,
                sub_part = subPartPk,
                quantity,
                reference,
                note,
                consumable,
                optional,
            });
            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/bom/")
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                var detail = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode}: {detail}");
            }

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var respDoc = JsonDocument.Parse(json);
            return GetInt(respDoc.RootElement, "pk");
        }

        public async Task UpdateBomLineAsync(int bomLinePk, decimal quantity,
            string reference, string note, bool consumable, bool optional)
        {
            var body = JsonSerializer.Serialize(new
            {
                quantity,
                reference,
                note,
                consumable,
                optional,
                // substitutes intentionally omitted — PATCH is partial; omitting preserves server value
            });
            using var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"/api/bom/{bomLinePk}/")
            {
                Content = new StringContent(body, System.Text.Encoding.UTF8, "application/json")
            };
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}");
        }

        public Task UpdatePartRevisionAsync(int pk, string revision) => PatchPartAsync(pk, new { revision });
        public Task UpdatePartNameAsync(int pk, string name) => PatchPartAsync(pk, new { name });

        /// <summary>
        /// Pushes notes to the part. From API v537 the add-in's Note is patched —
        /// found by its metadata tag, else the oldest note with the configured
        /// note title — and tagged if it was not yet; a part
        /// with neither gets a new tagged note. Other notes on the part are never
        /// written. Older servers take the legacy <c>notes</c> field.
        /// </summary>
        public async Task UpdatePartNotesAsync(int pk, string notes)
        {
            if (!await SupportsNoteApiAsync().ConfigureAwait(false))
            {
                await PatchPartAsync(pk, new { notes }).ConfigureAwait(false);
                return;
            }

            var content = InventreeNoteContent.ToHtml(notes);
            if (content.Length > MaxNoteContentLength)
                throw new InvalidOperationException(
                    $"The notes are too long for InvenTree ({content.Length} of {MaxNoteContentLength} characters once formatted).");

            var noteTitle = _noteTitle();
            var note = await FindAddinNoteAsync(pk, noteTitle).ConfigureAwait(false);

            if (note != null)
            {
                // Tag before writing: if the content write then fails, the note is
                // already ours, so a rename before the retry cannot orphan it.
                if (!note.Tagged)
                    await TagNoteAsync(note.Pk).ConfigureAwait(false);
                await SendNoteAsync(new HttpMethod("PATCH"), $"/api/note/{note.Pk}/", new { content })
                    .ConfigureAwait(false);
                return;
            }

            if (content.Length == 0) return;
            var notePk = await SendNoteAsync(HttpMethod.Post, "/api/note/", new
            {
                model_type = "part",
                model_id = pk,
                title = noteTitle,
                content,
            }).ConfigureAwait(false);
            if (notePk <= 0)
                throw new InvalidOperationException("InvenTree did not return a pk for the new note.");
            await TagNoteAsync(notePk).ConfigureAwait(false);
        }

        private Task<int> TagNoteAsync(int notePk) =>
            SendNoteAsync(new HttpMethod("PATCH"), $"/api/metadata/note/{notePk}/",
                new { metadata = new Dictionary<string, object> { [AddinNoteMetadataKey] = true } });

        public Task UpdatePartDescriptionAsync(int pk, string description) => PatchPartAsync(pk, new { description });

        private async Task PatchPartAsync(int pk, object payload)
        {
            var json = JsonSerializer.Serialize(payload);
            var body = new StringContent(json, System.Text.Encoding.UTF8, "application/json");

            using var request = new HttpRequestMessage(new HttpMethod("PATCH"), $"/api/part/{pk}/")
            {
                Content = body
            };

            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);
        }

        /// <summary>
        /// The thumbnail is preferred; when it is empty or InvenTree's blank
        /// placeholder (served for parts with no image), the full-size image is
        /// used instead. Null when neither names a real image, so the Task Pane
        /// shows its own no-image placeholder rather than a blank square.
        /// </summary>
        private static string? ChooseThumbnailUrl(string thumbnail, string image)
        {
            if (!IsBlankImage(thumbnail)) return thumbnail;
            if (!IsBlankImage(image)) return image;
            return null;
        }

        private static bool IsBlankImage(string url)
        {
            if (string.IsNullOrWhiteSpace(url)) return true;
            var path = Uri.TryCreate(url, UriKind.Absolute, out var absolute) ? absolute.AbsolutePath : url;
            var slash = path.LastIndexOf('/');
            var directory = slash >= 0 ? path.Substring(0, slash + 1) : string.Empty;
            var fileName = path.Substring(slash + 1);
            return directory.EndsWith("/static/img/", StringComparison.OrdinalIgnoreCase) &&
                   fileName.StartsWith("blank_image", StringComparison.OrdinalIgnoreCase);
        }

        private void LogImageDownloadFailure(string url, string reason, Exception? exception = null) =>
            _logger.LogError($"Image download from '{url}' failed: {reason}.", exception);

        // ── Notes (API v537+) ─────────────────────────────────────────────────

        /// <summary>
        /// The server's API version, read once per client. A failed read is not
        /// cached, so the next call retries rather than pinning the wrong path.
        /// </summary>
        private async Task<bool> SupportsNoteApiAsync()
        {
            Task<int> pending;
            lock (_apiVersionLock)
            {
                _apiVersion ??= ReadApiVersionAsync();
                pending = _apiVersion;
            }

            try
            {
                return await pending.ConfigureAwait(false) >= NoteApiMinVersion;
            }
            catch
            {
                lock (_apiVersionLock)
                {
                    if (ReferenceEquals(_apiVersion, pending)) _apiVersion = null;
                }
                throw;
            }
        }

        private async Task<int> ReadApiVersionAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            // Guessing "legacy" on a failed read would silently drop notes on a
            // new server — the very bug the note path exists to fix.
            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}");

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? GetInt(doc.RootElement, "apiVersion") : 0;
        }

        /// <summary>
        /// The add-in's Note on the part: the oldest note carrying the metadata
        /// tag, else the oldest note titled <paramref name="noteTitle"/>
        /// (trimmed, case-insensitive), else null. The tag outranks the title so
        /// a tagged note survives renames, primary-flag changes, and duplicate
        /// titles. The model_type filter also admits global note templates, so
        /// templates and notes of other parts are skipped here rather than
        /// trusted to the filter.
        /// </summary>
        private async Task<AddinNote?> FindAddinNoteAsync(int partPk, string noteTitle)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"/api/note/?model_type=part&model_id={partPk}&template=false");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var notes = new List<AddinNote>();
            using (var doc = JsonDocument.Parse(json))
            {
                var root = doc.RootElement;
                var array = root.ValueKind == JsonValueKind.Object &&
                            root.TryGetProperty("results", out var r) ? r : root;
                if (array.ValueKind != JsonValueKind.Array) return null;

                foreach (var el in array.EnumerateArray())
                {
                    if (el.ValueKind != JsonValueKind.Object || GetBool(el, "template") ||
                        GetInt(el, "model_id") != partPk)
                        continue;
                    notes.Add(new AddinNote(GetInt(el, "pk"), GetString(el, "title"), GetString(el, "content")));
                }
            }
            notes.Sort((a, b) => a.Pk.CompareTo(b.Pk));

            // The list serializer carries no metadata, so each candidate's tag is
            // read from the metadata endpoint — parts hold a handful of notes.
            foreach (var note in notes)
            {
                if (await IsTaggedAsync(note.Pk).ConfigureAwait(false))
                    return note.AsTagged();
            }

            var wanted = noteTitle.Trim();
            return notes.FirstOrDefault(n =>
                string.Equals(n.Title.Trim(), wanted, StringComparison.OrdinalIgnoreCase));
        }

        private async Task<bool> IsTaggedAsync(int notePk)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/metadata/note/{notePk}/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            return root.ValueKind == JsonValueKind.Object &&
                   root.TryGetProperty("metadata", out var metadata) &&
                   metadata.ValueKind == JsonValueKind.Object &&
                   GetBool(metadata, AddinNoteMetadataKey);
        }

        /// <summary>Sends a note write and returns the <c>pk</c> the response names, or 0.</summary>
        private async Task<int> SendNoteAsync(HttpMethod method, string path, object payload)
        {
            using var request = new HttpRequestMessage(method, path)
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json")
            };
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);
            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(json)) return 0;
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? GetInt(doc.RootElement, "pk") : 0;
        }

        private sealed class AddinNote
        {
            public AddinNote(int pk, string title, string content, bool tagged = false)
            {
                Pk = pk;
                Title = title;
                Content = content;
                Tagged = tagged;
            }

            public int Pk { get; }
            public string Title { get; }
            public string Content { get; }
            public bool Tagged { get; }

            public AddinNote AsTagged() => new AddinNote(Pk, Title, Content, tagged: true);
        }

        private static void ThrowOnFailure(HttpResponseMessage response)
        {
            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new HttpRequestException(
                    "InvenTree rejected the API key (401 Unauthorized).");

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree returned {(int)response.StatusCode} {response.StatusCode}");
        }

        private static bool HasProperty(JsonElement element, string propertyName) =>
            element.ValueKind == JsonValueKind.Object && element.TryGetProperty(propertyName, out _);

        private static string GetString(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var prop)
                ? prop.GetString() ?? string.Empty
                : string.Empty;

        private static int GetInt(JsonElement element, string propertyName) =>
            element.TryGetProperty(propertyName, out var v) && v.ValueKind == JsonValueKind.Number
                ? v.GetInt32() : 0;

        private static decimal GetDecimal(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var prop)) return 0m;
            if (prop.ValueKind == JsonValueKind.Number && prop.TryGetDecimal(out var d)) return d;
            if (prop.ValueKind == JsonValueKind.String &&
                decimal.TryParse(prop.GetString(), System.Globalization.NumberStyles.Any,
                                 System.Globalization.CultureInfo.InvariantCulture, out var ds)) return ds;
            return 0m;
        }

        private static bool GetBool(JsonElement element, string propertyName)
        {
            if (!element.TryGetProperty(propertyName, out var prop)) return false;
            if (prop.ValueKind == JsonValueKind.True) return true;
            if (prop.ValueKind == JsonValueKind.False) return false;
            return false;
        }

        public async Task<byte[]?> DownloadImageAsync(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return null;

            // Every request on this client carries the API token, and the
            // thumbnail URL is server-supplied — confine media fetches to the
            // configured origin so the token can never reach a foreign host.
            var baseAddress = _httpClient.BaseAddress;
            if (baseAddress == null ||
                !Uri.TryCreate(baseAddress, url, out var resolved) ||
                !string.Equals(resolved.Scheme, baseAddress.Scheme, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(resolved.Host, baseAddress.Host, StringComparison.OrdinalIgnoreCase) ||
                resolved.Port != baseAddress.Port)
            {
                LogImageDownloadFailure(url, "it is not on the configured InvenTree server");
                return null;
            }

            using var request = new HttpRequestMessage(HttpMethod.Get, resolved);

            // Every failure is "no image" to the caller, which shows the
            // placeholder; the log records why.
            HttpResponseMessage response;
            try
            {
                response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            }
            catch (HttpRequestException ex)
            {
                // Body over MaxResponseContentBytes or transport failure.
                LogImageDownloadFailure(url, "the image was too large or the connection failed", ex);
                return null;
            }
            catch (TaskCanceledException ex)
            {
                // HttpClient.Timeout elapsed — no caller cancellation token exists here.
                LogImageDownloadFailure(url, "the request timed out", ex);
                return null;
            }

            using var disposeResponse = response;

            if (!response.IsSuccessStatusCode)
            {
                LogImageDownloadFailure(url, $"the server returned {(int)response.StatusCode} {response.StatusCode}");
                return null;
            }

            return await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false);
        }

        public async Task UploadPartImageAsync(int pk, byte[] pngData)
        {
            using var content = new MultipartFormDataContent();
            using var imageContent = new ByteArrayContent(pngData);
            imageContent.Headers.ContentType =
                new System.Net.Http.Headers.MediaTypeHeaderValue("image/png");
            content.Add(imageContent, "image", "part_image.png");

            using var request = new HttpRequestMessage(
                new HttpMethod("PATCH"), $"/api/part/{pk}/")
            {
                Content = content
            };

            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
                throw new HttpRequestException(
                    "InvenTree rejected the API key (401 Unauthorized).");

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree returned {(int)response.StatusCode} {response.StatusCode}");
        }

        public async Task<InventreeServerInfo> GetServerInfoAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                throw new HttpRequestException(
                    $"InvenTree API returned {(int)response.StatusCode} {response.StatusCode}");

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            return new InventreeServerInfo
            {
                ServerVersion = GetString(root, "version"),
                ApiVersion = root.TryGetProperty("apiVersion", out var v) ? v.GetInt32() : 0,
            };
        }

        /// <summary>
        /// Builds the public InvenTree part detail URL relative to the configured base address.
        /// Returns null when no base address has been set.
        /// </summary>
        public Uri? GetPartWebUrl(int pk)
        {
            var baseAddress = _httpClient.BaseAddress;
            if (baseAddress == null)
                return null;

            var baseUrl = baseAddress.AbsoluteUri.TrimEnd('/');
            return new Uri($"{baseUrl}/part/{pk}/");
        }
    }
}
