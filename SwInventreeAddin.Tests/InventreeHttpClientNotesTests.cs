using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SwInventreeAddin.InvenTree;

namespace SwInventreeAddin.Tests
{
    // ---------------------------------------------------------------------------
    // Issue #394: API v537 removed the Part notes field; notes live on the
    // part's primary Note at /api/note/. Older servers keep the notes field.
    // ---------------------------------------------------------------------------
    [TestFixture]
    public class InventreeHttpClientNotesTests
    {
        private const string BaseUrl = "http://inventree.example.com";
        private const string ApiKey = "test-api-key";
        private const int PartPk = 42;
        private const int OtherPartPk = 77;

        private FakeNoteServer _server = null!;

        [SetUp]
        public void SetUp() => _server = new FakeNoteServer(InventreeHttpClient.NoteApiMinVersion);

        private InventreeHttpClient CreateClient() =>
            new InventreeHttpClient(new HttpClient(_server) { BaseAddress = new Uri(BaseUrl) }, ApiKey);

        private void UseLegacyServer(string partNotes)
        {
            _server = new FakeNoteServer(InventreeHttpClient.NoteApiMinVersion - 1) { LegacyPartNotes = partNotes };
        }

        // ── Fetch ─────────────────────────────────────────────────────────────

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_ReturnsPrimaryNoteContent()
        {
            _server.AddNote(PartPk, primary: true, content: "<p>SMD 0402</p>");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.EqualTo("SMD 0402"));
        }

        [Test]
        public async Task GetPartByIpnAsync_NoteApiServer_ReturnsPrimaryNoteContent()
        {
            _server.AddNote(PartPk, primary: true, content: "<p>SMD 0402</p>");

            var part = await CreateClient().GetPartByIpnAsync(FakeNoteServer.Ipn);

            Assert.That(part!.Notes, Is.EqualTo("SMD 0402"));
        }

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_IgnoresNonPrimaryNotes()
        {
            _server.AddNote(PartPk, primary: true, content: "<p>primary</p>");
            _server.AddNote(PartPk, primary: false, content: "<p>secondary</p>");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.EqualTo("primary"));
        }

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_NoPrimaryNote_ReturnsEmpty()
        {
            _server.AddNote(PartPk, primary: false, content: "<p>secondary</p>");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.Empty);
        }

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_IgnoresTemplateNotes()
        {
            _server.AddTemplate("<p>template</p>");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.Empty);
        }

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_ConvertsMigratedHtmlToPlainText()
        {
            _server.AddNote(PartPk, primary: true,
                content: "<h2>Finish</h2><p>Anodise &amp; seal<br>Ra &lt; 1.6</p><ul><li>Black</li></ul>");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.EqualTo("Finish\nAnodise & seal\nRa < 1.6\nBlack"));
        }

        [Test]
        public void GetPartByPkAsync_NoteApiServer_NoteListFails_Throws()
        {
            _server.NoteListStatus = HttpStatusCode.InternalServerError;
            Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().GetPartByPkAsync(PartPk));
        }

        [Test]
        public async Task GetPartByPkAsync_LegacyServer_ReadsNotesField()
        {
            UseLegacyServer("legacy notes");

            var part = await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.EqualTo(_server.LegacyPartNotes));
        }

        [Test]
        public async Task GetPartByPkAsync_LegacyServer_SendsNoNoteRequest()
        {
            UseLegacyServer("legacy notes");

            await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(_server.Requests.Any(r => r.Path.StartsWith("/api/note/", StringComparison.Ordinal)), Is.False);
        }

        [Test]
        public async Task GetBomAsync_NoteApiServer_SendsNoNoteRequest()
        {
            _server.AddNote(PartPk, primary: true, content: "<p>SMD 0402</p>");

            await CreateClient().GetBomAsync(OtherPartPk);

            Assert.That(_server.Requests.Any(r => r.Path.StartsWith("/api/note/", StringComparison.Ordinal)), Is.False);
        }

        // ── Push ──────────────────────────────────────────────────────────────

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_PatchesExistingPrimaryNote()
        {
            var note = _server.AddNote(PartPk, primary: true, content: "<p>old</p>");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(note.Content, Is.EqualTo("<p>new</p>"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_LeavesOtherNotesUntouched()
        {
            _server.AddNote(PartPk, primary: true, content: "<p>old</p>");
            var other = _server.AddNote(PartPk, primary: false, content: "<p>keep me</p>");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(other.Content, Is.EqualTo("<p>keep me</p>"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_NoPrimaryNote_CreatesPrimaryNote()
        {
            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            var created = _server.Notes.Single();
            Assert.That(
                (created.ModelType, created.ModelId, created.Primary, created.Title, created.Content),
                Is.EqualTo(("part", (int?)PartPk, true, InventreeHttpClient.PrimaryNoteTitle, "<p>new</p>")));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_NoPrimaryNoteAndEmptyNotes_CreatesNothing()
        {
            await CreateClient().UpdatePartNotesAsync(PartPk, "  ");

            Assert.That(_server.Notes, Is.Empty);
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_EmptyNotes_ClearsPrimaryNote()
        {
            var note = _server.AddNote(PartPk, primary: true, content: "<p>old</p>");

            await CreateClient().UpdatePartNotesAsync(PartPk, string.Empty);

            Assert.That(note.Content, Is.Empty);
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_DoesNotPatchPartNotesField()
        {
            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Requests.Any(r => r.Method == "PATCH" && r.Path == $"/api/part/{PartPk}/"), Is.False);
        }

        [Test]
        public void UpdatePartNotesAsync_NoteApiServer_WriteFails_Throws()
        {
            _server.NoteWriteStatus = HttpStatusCode.Forbidden;
            Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().UpdatePartNotesAsync(PartPk, "new"));
        }

        [TestCase("SMD 0402")]
        [TestCase("Line 1\nLine 2")]
        [TestCase("Ra < 1.6 & \"sealed\"")]
        public async Task UpdatePartNotesAsync_NoteApiServer_RoundTripsThroughFetch(string notes)
        {
            var client = CreateClient();

            await client.UpdatePartNotesAsync(PartPk, notes);
            var part = await client.GetPartByPkAsync(PartPk);

            Assert.That(part!.Notes, Is.EqualTo(notes));
        }

        [Test]
        public async Task UpdatePartNotesAsync_LegacyServer_PatchesPartNotesField()
        {
            UseLegacyServer("old");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.LegacyPartNotes, Is.EqualTo("new"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_LegacyServer_SendsNoNoteRequest()
        {
            UseLegacyServer("old");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Requests.Any(r => r.Path.StartsWith("/api/note/", StringComparison.Ordinal)), Is.False);
        }

        // ── Version gate ──────────────────────────────────────────────────────

        [Test]
        public async Task UpdatePartNotesAsync_RepeatedCalls_ReadApiVersionOnce()
        {
            var client = CreateClient();

            await client.UpdatePartNotesAsync(PartPk, "one");
            await client.UpdatePartNotesAsync(PartPk, "two");

            Assert.That(_server.Requests.Count(r => r.Path == "/api/"), Is.EqualTo(1));
        }

        [Test]
        public void UpdatePartNotesAsync_ApiVersionReadFails_Throws()
        {
            _server.ApiRootStatus = HttpStatusCode.ServiceUnavailable;
            Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().UpdatePartNotesAsync(PartPk, "new"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_ApiVersionReadFailed_RetriesOnNextCall()
        {
            var client = CreateClient();
            _server.ApiRootStatus = HttpStatusCode.ServiceUnavailable;
            try { await client.UpdatePartNotesAsync(PartPk, "first"); }
            catch (HttpRequestException) { }
            _server.ApiRootStatus = HttpStatusCode.OK;

            await client.UpdatePartNotesAsync(PartPk, "second");

            Assert.That(_server.Notes.Single().Content, Is.EqualTo("<p>second</p>"));
        }

        // ── Fake server ───────────────────────────────────────────────────────

        /// <summary>
        /// Mirrors the InvenTree endpoints the notes path touches: writes apply
        /// and later reads reflect them. Like the real server, the
        /// model_type filter on /api/note/ also returns global templates.
        /// </summary>
        private sealed class FakeNoteServer : HttpMessageHandler
        {
            public const string Ipn = "R-10K-0402";

            private readonly int _apiVersion;
            private int _nextNotePk = 1;

            public FakeNoteServer(int apiVersion) { _apiVersion = apiVersion; }

            public string? LegacyPartNotes { get; set; }
            public HttpStatusCode ApiRootStatus { get; set; } = HttpStatusCode.OK;
            public HttpStatusCode NoteListStatus { get; set; } = HttpStatusCode.OK;
            public HttpStatusCode NoteWriteStatus { get; set; } = HttpStatusCode.OK;
            public List<FakeNote> Notes { get; } = new List<FakeNote>();
            public List<(string Method, string Path)> Requests { get; } = new List<(string, string)>();

            private bool IsLegacy => _apiVersion < InventreeHttpClient.NoteApiMinVersion;

            public FakeNote AddNote(int modelId, bool primary, string content)
            {
                var note = new FakeNote
                {
                    Pk = _nextNotePk++,
                    ModelType = "part",
                    ModelId = modelId,
                    Primary = primary,
                    Title = "Note",
                    Content = content,
                };
                Notes.Add(note);
                return note;
            }

            public void AddTemplate(string content) =>
                Notes.Add(new FakeNote { Pk = _nextNotePk++, Template = true, Title = "T", Content = content });

            protected override async Task<HttpResponseMessage> SendAsync(
                HttpRequestMessage request, CancellationToken cancellationToken)
            {
                var path = request.RequestUri!.AbsolutePath;
                var method = request.Method.Method;
                Requests.Add((method, path));
                var body = request.Content == null
                    ? null
                    : await request.Content.ReadAsStringAsync().ConfigureAwait(false);

                if (path == "/api/")
                    return Respond(ApiRootStatus, new { server = "InvenTree", version = "1.7.3", apiVersion = _apiVersion });

                if (path == "/api/part/" && method == "GET")
                    return Respond(HttpStatusCode.OK, new[] { new { pk = PartPk, IPN = Ipn } });

                if (path == $"/api/part/{PartPk}/" && method == "GET")
                    return Respond(HttpStatusCode.OK, PartDetail());

                if (path == $"/api/part/{PartPk}/" && method == "PATCH")
                {
                    using var doc = JsonDocument.Parse(body!);
                    if (IsLegacy && doc.RootElement.TryGetProperty("notes", out var n))
                        LegacyPartNotes = n.GetString();
                    return Respond(HttpStatusCode.OK, PartDetail());
                }

                if (path == "/api/bom/")
                    return Respond(HttpStatusCode.OK, new[]
                    {
                        new { pk = 1, part = OtherPartPk, sub_part = PartPk, quantity = 1.0, reference = "", note = "" },
                    });

                if (!IsLegacy && path == "/api/note/" && method == "GET")
                    return ListNotes(request.RequestUri);

                if (!IsLegacy && path == "/api/note/" && method == "POST")
                    return CreateNote(body!);

                var patch = Regex.Match(path, @"^/api/note/(\d+)/$");
                if (!IsLegacy && patch.Success && method == "PATCH")
                    return PatchNote(int.Parse(patch.Groups[1].Value), body!);

                return new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };
            }

            private object PartDetail()
            {
                var detail = new Dictionary<string, object?>
                {
                    ["pk"] = PartPk,
                    ["IPN"] = Ipn,
                    ["name"] = "R",
                    ["description"] = "",
                    ["revision"] = "A",
                };
                if (IsLegacy) detail["notes"] = LegacyPartNotes;
                return detail;
            }

            private HttpResponseMessage ListNotes(Uri uri)
            {
                if (NoteListStatus != HttpStatusCode.OK) return Respond(NoteListStatus, new { });

                var query = ParseQuery(uri.Query);
                var modelId = int.Parse(query["model_id"]);
                var templatesAllowed = !query.TryGetValue("template", out var t) || t != "false";

                var matches = Notes
                    .Where(n => (n.ModelType == query["model_type"] && n.ModelId == modelId) ||
                                (n.Template && n.ModelType == null))
                    .Where(n => templatesAllowed || !n.Template || n.ModelType == null)
                    .OrderByDescending(n => n.Primary)
                    .Select(n => n.ToJson());
                return Respond(HttpStatusCode.OK, matches.ToArray());
            }

            private HttpResponseMessage CreateNote(string body)
            {
                if (NoteWriteStatus != HttpStatusCode.OK) return Respond(NoteWriteStatus, new { });

                using var doc = JsonDocument.Parse(body);
                var root = doc.RootElement;
                var modelId = root.GetProperty("model_id").GetInt32();
                var primary = root.TryGetProperty("primary", out var p) && p.GetBoolean();
                if (primary)
                    foreach (var sibling in Notes.Where(n => n.ModelId == modelId)) sibling.Primary = false;

                var note = AddNote(modelId, primary, root.GetProperty("content").GetString() ?? "");
                note.ModelType = root.GetProperty("model_type").GetString();
                note.Title = root.GetProperty("title").GetString() ?? "";
                return Respond(HttpStatusCode.Created, note.ToJson());
            }

            private HttpResponseMessage PatchNote(int pk, string body)
            {
                if (NoteWriteStatus != HttpStatusCode.OK) return Respond(NoteWriteStatus, new { });

                var note = Notes.SingleOrDefault(n => n.Pk == pk);
                if (note == null) return Respond(HttpStatusCode.NotFound, new { });

                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("content", out var c)) note.Content = c.GetString() ?? "";
                return Respond(HttpStatusCode.OK, note.ToJson());
            }

            private static Dictionary<string, string> ParseQuery(string query) =>
                query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(kv => kv.Split('='))
                    .ToDictionary(kv => Uri.UnescapeDataString(kv[0]), kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "");

            private static HttpResponseMessage Respond(HttpStatusCode status, object payload) =>
                new HttpResponseMessage(status)
                {
                    Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json")
                };
        }

        private sealed class FakeNote
        {
            public int Pk { get; set; }
            public string? ModelType { get; set; }
            public int? ModelId { get; set; }
            public bool Primary { get; set; }
            public bool Template { get; set; }
            public string Title { get; set; } = string.Empty;
            public string Content { get; set; } = string.Empty;

            public object ToJson() => new Dictionary<string, object?>
            {
                ["pk"] = Pk,
                ["template"] = Template,
                ["model_type"] = ModelType,
                ["model_id"] = ModelId,
                ["primary"] = Primary,
                ["title"] = Title,
                ["content"] = Content,
            };
        }
    }
}
