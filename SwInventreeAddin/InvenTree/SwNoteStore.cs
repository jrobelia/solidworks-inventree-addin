using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using SwInventreeAddin.Config;
using static SwInventreeAddin.InvenTree.InventreeJson;

namespace SwInventreeAddin.InvenTree
{
    /// <summary>
    /// Reads and writes a part's SW Note — the one InvenTree Note per part that
    /// carries the add-in's Notes on servers that keep notes as Note objects
    /// (API v537+). The SW Note is the oldest note carrying the metadata tag,
    /// else the oldest note titled with the Note Title (trimmed,
    /// case-insensitive). The tag outranks the title, so a tagged note survives
    /// renames, primary-flag changes and later notes with the same title. Other
    /// notes on the part are never written. Content is converted between the
    /// add-in's plain text and the Note's HTML.
    /// </summary>
    internal sealed class SwNoteStore
    {
        /// <summary>
        /// API v537 removed the Part <c>notes</c> field; notes live on generic
        /// Note objects served at <c>/api/note/</c> from this version on.
        /// </summary>
        internal const int MinApiVersion = 537;

        /// <summary>
        /// Metadata key that tags the SW Note. Flat rather than nested: a
        /// metadata PATCH merges only top-level keys, so a nested object would
        /// clobber sibling keys on write.
        /// </summary>
        internal const string MetadataKey = "sw_inventree_addin_notes";

        /// <summary>InvenTree's cap on Note content, applied to the HTML the add-in sends.</summary>
        internal const int MaxContentLength = 50000;

        private static readonly HttpMethod Patch = new HttpMethod("PATCH");

        private readonly HttpClient _httpClient;
        private readonly Func<string?> _noteTitle;
        private readonly object _apiVersionLock = new object();
        private Task<int>? _apiVersion;

        /// <param name="httpClient">The authenticated client the owning <see cref="InventreeHttpClient"/> uses.</param>
        /// <param name="noteTitle">
        /// The Note Title source, read once per operation so a changed Property
        /// Mapping applies without rebuilding the client; it may run off the STA
        /// thread. Blank means <see cref="PropertyMappingConfig.DefaultNoteTitle"/>;
        /// null means the title is unknown (the mapping could not be read), and
        /// the operation throws rather than guess — a guessed title could create
        /// a duplicate note that then wins over the engineer's own. A null source
        /// always means the default.
        /// </param>
        public SwNoteStore(HttpClient httpClient, Func<string?>? noteTitle)
        {
            _httpClient = httpClient;
            _noteTitle = noteTitle ?? (() => PropertyMappingConfig.DefaultNoteTitle);
        }

        // ── Behaviour ─────────────────────────────────────────────────────────

        /// <summary>
        /// True when the server keeps notes as Note objects. The API version is
        /// read once per store; a failed read throws and is not cached, because
        /// guessing "legacy" would silently drop notes on a new server.
        /// </summary>
        public async Task<bool> IsSupportedAsync()
        {
            Task<int> pending;
            lock (_apiVersionLock)
            {
                _apiVersion ??= ReadApiVersionAsync();
                pending = _apiVersion;
            }

            try
            {
                return await pending.ConfigureAwait(false) >= MinApiVersion;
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

        /// <summary>The part's SW Note as plain text; empty when it has none. Never writes.</summary>
        public async Task<string> ReadAsync(int partPk)
        {
            var note = await FindAsync(partPk, ResolveTitle()).ConfigureAwait(false);
            return note == null ? string.Empty : InventreeNoteContent.ToPlainText(note.Content);
        }

        /// <summary>
        /// Writes <paramref name="notes"/> to the part's SW Note, tagging it if it
        /// was untagged; with no SW Note, creates and tags one titled with the
        /// Note Title. Empty notes and no SW Note create nothing.
        /// </summary>
        public async Task WriteAsync(int partPk, string notes)
        {
            var content = InventreeNoteContent.ToHtml(notes);
            if (content.Length > MaxContentLength)
                throw new InvalidOperationException(
                    $"The notes are too long for InvenTree ({content.Length} of {MaxContentLength} characters once formatted).");

            var title = ResolveTitle();
            var note = await FindAsync(partPk, title).ConfigureAwait(false);

            if (note != null)
            {
                // Tag before writing: if the content write then fails, the note is
                // already ours, so a rename before the retry cannot orphan it.
                if (!note.Tagged)
                    await TagAsync(note.Pk).ConfigureAwait(false);
                await SendAsync(Patch, $"/api/note/{note.Pk}/", new { content }).ConfigureAwait(false);
                return;
            }

            if (content.Length == 0) return;
            var notePk = await SendAsync(HttpMethod.Post, "/api/note/", new
            {
                model_type = "part",
                model_id = partPk,
                title,
                content,
            }).ConfigureAwait(false);
            if (notePk <= 0)
                throw new InvalidOperationException("InvenTree did not return a pk for the new note.");
            await TagAsync(notePk).ConfigureAwait(false);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private string ResolveTitle()
        {
            var title = _noteTitle();
            if (title == null)
                throw new InvalidOperationException(
                    "The Property Mapping is not loaded or could not be read, so the SW Note title is unknown. Check the Property Mapping in Settings.");
            return string.IsNullOrWhiteSpace(title) ? PropertyMappingConfig.DefaultNoteTitle : title.Trim();
        }

        private async Task<int> ReadApiVersionAsync()
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/api/");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);

            // Not GetServerInfoAsync: that throws on a non-object body, and an
            // unrecognisable root must read as "no version" here.
            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.ValueKind == JsonValueKind.Object ? GetInt(doc.RootElement, "apiVersion") : 0;
        }

        /// <summary>
        /// The model_type filter also admits global note templates, so templates
        /// and notes of other parts are skipped here rather than trusted to the filter.
        /// </summary>
        private async Task<SwNote?> FindAsync(int partPk, string title)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get,
                $"/api/note/?model_type=part&model_id={partPk}&template=false");
            var response = await _httpClient.SendAsync(request).ConfigureAwait(false);
            ThrowOnFailure(response);

            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var notes = new List<SwNote>();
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
                    notes.Add(new SwNote(GetInt(el, "pk"), GetString(el, "title"), GetString(el, "content")));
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

            return notes.FirstOrDefault(n =>
                string.Equals(n.Title.Trim(), title, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>
        /// The generic metadata endpoint, not <c>/api/note/{pk}/metadata/</c>:
        /// that path answers with a redirect, which a PATCH does not survive.
        /// </summary>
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
                   GetBool(metadata, MetadataKey);
        }

        private Task<int> TagAsync(int notePk) =>
            SendAsync(Patch, $"/api/metadata/note/{notePk}/",
                new { metadata = new Dictionary<string, object> { [MetadataKey] = true } });

        /// <summary>Sends a note write and returns the <c>pk</c> the response names, or 0.</summary>
        private async Task<int> SendAsync(HttpMethod method, string path, object payload)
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

        private sealed class SwNote
        {
            public SwNote(int pk, string title, string content, bool tagged = false)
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

            public SwNote AsTagged() => new SwNote(Pk, Title, Content, tagged: true);
        }
    }
}
