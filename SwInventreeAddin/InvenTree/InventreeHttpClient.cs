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
using static SwInventreeAddin.InvenTree.InventreeJson;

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

        /// <summary>InvenTree API version that added <c>piece_count</c> to BOM lines (InvenTree 1.6.0).</summary>
        internal const int PieceCountApiVersion = 532;

        private readonly HttpClient _httpClient;
        private readonly IAddinLogger _logger;
        private readonly SwNoteStore _notes;

        // Read on the first cut-length BOM write. Left null when the read fails, so
        // a transient error does not block cut-length Push for the whole session.
        private int? _apiVersion;

        /// <param name="noteTitle">
        /// The SW Note title source — see <see cref="SwNoteStore"/>. Defaults to
        /// <see cref="PropertyMappingConfig.DefaultNoteTitle"/>.
        /// </param>
        public InventreeHttpClient(HttpClient httpClient, string apiKey, IAddinLogger? logger = null,
            Func<string?>? noteTitle = null)
        {
            _httpClient = httpClient;
            _logger = logger ?? new NullAddinLogger();
            _notes = new SwNoteStore(httpClient, noteTitle);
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
                    var detail = await FetchDetailAsync(pk).ConfigureAwait(false);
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
        /// </summary>
        private async Task<InventreePart?> FetchDetailAsync(int pk)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/part/{pk}/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);

            if (!response.IsSuccessStatusCode)
                return null;

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            var detail = doc.RootElement;

            return new InventreePart
            {
                Pk = pk,
                Name = GetString(detail, "name"),
                Description = GetString(detail, "description"),
                Notes = GetString(detail, "notes"),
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
            FetchDetailAsync(pk);

        public async Task<IReadOnlyList<InventreeBomLine>> GetBomAsync(int assemblyPk)
        {
            // API v433+ omits substitutes unless requested; older servers accept the flag.
            using var req = new HttpRequestMessage(HttpMethod.Get,
                $"/api/bom/?part={assemblyPk}&limit=0&substitutes=true");
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            ThrowIfBomForbidden(response, "view BOM lines");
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
                bool subsSent = el.TryGetProperty("substitutes", out var subs);
                bool hasSubs = subsSent &&
                               subs.ValueKind == JsonValueKind.Array &&
                               subs.GetArrayLength() > 0;

                lines.Add(new InventreeBomLine
                {
                    Pk = GetInt(el, "pk"),
                    SubPartPk = GetInt(el, "sub_part"),
                    Quantity = GetDecimal(el, "quantity"),
                    PieceCount = GetInt(el, "piece_count"),
                    RawAmount = GetString(el, "raw_amount"),
                    Reference = GetString(el, "reference"),
                    Note = GetString(el, "note"),
                    Consumable = GetBool(el, "consumable"),
                    Optional = GetBool(el, "optional"),
                    Validated = GetBool(el, "validated"),
                    HasSubstitutes = hasSubs,
                    SubstitutesOmitted = !subsSent,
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

        public async Task<int> CreateBomLineAsync(int assemblyPk, int subPartPk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
        {
            if (quantity == null) throw new ArgumentNullException(nameof(quantity));
            var payload = new Dictionary<string, object>
            {
                ["part"] = assemblyPk,
                ["sub_part"] = subPartPk,
                ["reference"] = reference,
                ["note"] = note,
                ["consumable"] = consumable,
                ["optional"] = optional,
            };
            // A plain create sends no piece_count, as older add-ins did; the server
            // defaults it to 1.
            await AddQuantityAsync(payload, quantity, resetPieceCount: false).ConfigureAwait(false);

            using var req = new HttpRequestMessage(HttpMethod.Post, "/api/bom/")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json")
            };
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            ThrowIfBomForbidden(response, "add BOM lines");
            await ThrowOnBomWriteFailureAsync(response).ConfigureAwait(false);

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var respDoc = JsonDocument.Parse(json);
            return GetInt(respDoc.RootElement, "pk");
        }

        public async Task UpdateBomLineAsync(int bomLinePk, BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
        {
            if (quantity == null) throw new ArgumentNullException(nameof(quantity));
            // substitutes intentionally omitted — PATCH is partial; omitting preserves server value
            var payload = new Dictionary<string, object>
            {
                ["reference"] = reference,
                ["note"] = note,
                ["consumable"] = consumable,
                ["optional"] = optional,
            };
            // A plain row pushed over a cut-length line must also drop its piece count,
            // or the server keeps multiplying. Servers older than 1.6.0 ignore the field.
            await AddQuantityAsync(payload, quantity, resetPieceCount: true).ConfigureAwait(false);

            using var req = new HttpRequestMessage(new HttpMethod("PATCH"), $"/api/bom/{bomLinePk}/")
            {
                Content = new StringContent(JsonSerializer.Serialize(payload), System.Text.Encoding.UTF8, "application/json")
            };
            var response = await _httpClient.SendAsync(req).ConfigureAwait(false);
            ThrowIfBomForbidden(response, "change BOM lines");
            await ThrowOnBomWriteFailureAsync(response).ConfigureAwait(false);
        }

        private async Task AddQuantityAsync(Dictionary<string, object> payload, BomQuantity quantity, bool resetPieceCount)
        {
            if (!quantity.IsCutLength)
            {
                payload["quantity"] = quantity.AmountValue;
                if (resetPieceCount) payload["piece_count"] = 1;
                return;
            }

            // An older server accepts raw_amount but silently drops piece_count, which
            // would store one piece where the row asks for several — refuse instead.
            if (_apiVersion == null)
                _apiVersion = (await GetServerInfoAsync().ConfigureAwait(false)).ApiVersion;
            if (_apiVersion < PieceCountApiVersion)
                throw new HttpRequestException(
                    $"This InvenTree server (API version {_apiVersion}) cannot store a piece count. "
                    + "Cut-length BOM lines need InvenTree 1.6.0 or newer.");

            payload["raw_amount"] = quantity.RawAmount;
            payload["piece_count"] = quantity.PieceCount;
        }

        private static async Task ThrowOnBomWriteFailureAsync(HttpResponseMessage response)
        {
            if (response.IsSuccessStatusCode) return;
            // The body names the field the server rejected (for example a unit'd amount
            // on a part with no units), which the BOM Compare row shows to the engineer.
            var detail = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            throw new HttpRequestException(
                $"InvenTree API returned {(int)response.StatusCode}: {detail}");
        }

        public Task UpdatePartRevisionAsync(int pk, string revision) => PatchPartAsync(pk, new { revision });
        public Task UpdatePartNameAsync(int pk, string name) => PatchPartAsync(pk, new { name });

        /// <summary>
        /// Reads the part's notes: its SW Note from API v537 (see
        /// <see cref="SwNoteStore.ReadAsync"/>), else the legacy <c>notes</c> field.
        /// </summary>
        public async Task<string> GetPartNotesAsync(int pk)
        {
            if (await _notes.IsSupportedAsync().ConfigureAwait(false))
                return await _notes.ReadAsync(pk).ConfigureAwait(false);

            var part = await FetchDetailAsync(pk).ConfigureAwait(false)
                ?? throw new HttpRequestException($"InvenTree did not return part {pk}.");
            return part.Notes;
        }

        /// <summary>
        /// Pushes notes to the part: to its SW Note from API v537 (see
        /// <see cref="SwNoteStore.WriteAsync"/>), else to the legacy <c>notes</c> field.
        /// </summary>
        public async Task UpdatePartNotesAsync(int pk, string notes)
        {
            if (await _notes.IsSupportedAsync().ConfigureAwait(false))
                await _notes.WriteAsync(pk, notes).ConfigureAwait(false);
            else
                await PatchPartAsync(pk, new { notes }).ConfigureAwait(false);
        }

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

        /// <summary>
        /// InvenTree 1.4.0 (API v481) gave BOMs their own ruleset, "Bills of Material",
        /// and no migration grants it. Viewing, adding and changing are separate grants,
        /// so the message names the one that was refused.
        /// </summary>
        private static void ThrowIfBomForbidden(HttpResponseMessage response, string action)
        {
            if (response.StatusCode != System.Net.HttpStatusCode.Forbidden) return;
            throw new HttpRequestException(
                $"InvenTree refused (403 Forbidden): the API token's user needs 'Bills of Material' permission to {action}. " +
                "An InvenTree admin can grant it to the user's group.");
        }

        private void LogImageDownloadFailure(string url, string reason, Exception? exception = null) =>
            _logger.LogError($"Image download from '{url}' failed: {reason}.", exception);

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
