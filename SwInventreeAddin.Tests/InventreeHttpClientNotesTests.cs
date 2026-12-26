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
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;

namespace SwInventreeAddin.Tests
{
    // ---------------------------------------------------------------------------
    // Issue #394: API v537 removed the Part notes field; notes live on Note
    // objects at /api/note/. The add-in owns one Note per part — the one it
    // tagged in metadata, else the oldest with the mapped title. Older servers
    // keep the notes field.
    // ---------------------------------------------------------------------------
    [TestFixture]
    public class InventreeHttpClientNotesTests
    {
        private const string BaseUrl = "http://inventree.example.com";
        private const string ApiKey = "test-api-key";
        private const int PartPk = 42;
        private const int OtherPartPk = 77;
        private const string Title = PropertyMappingConfig.DefaultNoteTitle;

        private FakeNoteServer _server = null!;
        private string? _noteTitle;

        [SetUp]
        public void SetUp()
        {
            _server = new FakeNoteServer(SwNoteStore.MinApiVersion);
            _noteTitle = Title;
        }

        private InventreeHttpClient CreateClient() =>
            new InventreeHttpClient(new HttpClient(_server) { BaseAddress = new Uri(BaseUrl) }, ApiKey,
                noteTitle: () => _noteTitle);

        private void UseLegacyServer(string partNotes)
        {
            _server = new FakeNoteServer(SwNoteStore.MinApiVersion - 1) { LegacyPartNotes = partNotes };
        }

        // ── Fetch ─────────────────────────────────────────────────────────────

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_ReturnsTitledNoteContent()
        {
            _server.AddNote(PartPk, Title, "<p>SMD 0402</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("SMD 0402"));
        }

        [Test]
        public async Task GetPartsByIpnAsync_NoteApiServer_SendsNoNoteRequest()
        {
            _server.AddNote(PartPk, Title, "<p>SMD 0402</p>");

            await CreateClient().GetPartsByIpnAsync(FakeNoteServer.Ipn);

            Assert.That(_server.NoteRequests, Is.Empty);
        }

        [Test]
        public async Task GetPartByPkAsync_NoteApiServer_SendsNoNoteRequest()
        {
            _server.AddNote(PartPk, Title, "<p>SMD 0402</p>");

            await CreateClient().GetPartByPkAsync(PartPk);

            Assert.That(_server.NoteRequests, Is.Empty);
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_TaggedNoteWinsOverTitleMatch()
        {
            _server.AddNote(PartPk, Title, "<p>by title</p>");
            _server.AddNote(PartPk, "Renamed", "<p>tagged</p>").Tag();

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("tagged"));
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_TitleMatchIgnoresCaseAndSpaces()
        {
            _server.AddNote(PartPk, "  sw note ", "<p>SMD 0402</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("SMD 0402"));
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_DuplicateTitles_OldestWins()
        {
            _server.AddNote(PartPk, Title, "<p>oldest</p>");
            _server.AddNote(PartPk, Title, "<p>newer</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("oldest"));
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_IgnoresPrimaryFlag()
        {
            _server.AddNote(PartPk, "Note", "<p>primary</p>", primary: true);
            _server.AddNote(PartPk, Title, "<p>titled</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("titled"));
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_NoMatchingNote_ReturnsEmpty()
        {
            _server.AddNote(PartPk, "Note", "<p>other</p>", primary: true);

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.Empty);
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_IgnoresTemplateNotes()
        {
            _server.AddTemplate(Title, "<p>template</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.Empty);
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_DoesNotTagNote()
        {
            var note = _server.AddNote(PartPk, Title, "<p>SMD 0402</p>");

            await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(note.IsTagged, Is.False);
        }

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_ConvertsMigratedHtmlToPlainText()
        {
            _server.AddNote(PartPk, Title,
                "<h2>Finish</h2><p>Anodise &amp; seal<br>Ra &lt; 1.6</p><ul><li>Black</li></ul>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("Finish\nAnodise & seal\nRa < 1.6\nBlack"));
        }

        // The web editor wraps item and cell text in <p>; notes converted by the server
        // upgrade have line breaks between tags, and a blank line there was typed.
        [TestCase("<ul><li><p>one</p></li><li><p>two</p></li></ul><p>after</p>", "one\ntwo\nafter")]
        [TestCase("<table><tbody><tr><th><p>Size</p></th><th><p>Qty</p></th></tr><tr><td><p>M3</p></td><td><p>4</p></td></tr></tbody></table>", "Size Qty\nM3 4")]
        [TestCase("<ul>\n<li>one<ul>\n<li>sub</li>\n</ul>\n</li>\n<li>two</li>\n</ul>", "one\nsub\ntwo")]
        [TestCase("<ul><li><p>one</p><ul><li><p>sub</p></li></ul></li></ul>", "one\nsub")]
        [TestCase("<blockquote>Intro <b>bold</b>\n<ol><li>a</li></ol></blockquote>", "Intro bold\na")]
        [TestCase("<p>one</p><p></p><p>two</p>", "one\n\ntwo")]
        [TestCase("<p>one</p>\n<p>two</p>\n<ul>\n<li>a</li>\n<li>b</li>\n</ul>\n<p>end</p>", "one\n\ntwo\na\nb\nend")]
        public async Task GetPartNotesAsync_NoteApiServer_BlockMarkup_KeepsOneLinePerBlock(string html, string expected)
        {
            _server.AddNote(PartPk, Title, html);

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo(expected));
        }

        [Test]
        public void GetPartNotesAsync_NoteApiServer_NoteListFails_Throws()
        {
            _server.NoteListStatus = HttpStatusCode.InternalServerError;
            Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().GetPartNotesAsync(PartPk));
        }

        [Test]
        public async Task GetPartNotesAsync_LegacyServer_ReadsNotesField()
        {
            UseLegacyServer("legacy notes");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo(_server.LegacyPartNotes));
        }

        [Test]
        public async Task GetPartNotesAsync_LegacyServer_SendsNoNoteRequest()
        {
            UseLegacyServer("legacy notes");

            await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(_server.NoteRequests, Is.Empty);
        }

        [Test]
        public async Task GetBomAsync_NoteApiServer_SendsNoNoteRequest()
        {
            _server.AddNote(PartPk, Title, "<p>SMD 0402</p>");

            await CreateClient().GetBomAsync(OtherPartPk);

            Assert.That(_server.NoteRequests, Is.Empty);
        }

        // ── Push ──────────────────────────────────────────────────────────────

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_PatchesTitledNote()
        {
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(note.Content, Is.EqualTo("<p>new</p>"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TagsMatchedNote()
        {
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(note.IsTagged, Is.True);
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TaggingKeepsOtherMetadata()
        {
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");
            note.Metadata["other_plugin"] = "keep";

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(note.Metadata["other_plugin"], Is.EqualTo("keep"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_AlreadyTagged_DoesNotRewriteMetadata()
        {
            _server.AddNote(PartPk, Title, "<p>old</p>").Tag();

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Requests.Any(r => r.Method == "PATCH" && r.Path.StartsWith("/api/metadata/", StringComparison.Ordinal)),
                Is.False);
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TaggedNoteRenamed_StillUpdated()
        {
            var client = CreateClient();
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");
            await client.UpdatePartNotesAsync(PartPk, "first");
            note.Title = "Renamed in InvenTree";

            await client.UpdatePartNotesAsync(PartPk, "second");

            Assert.That(note.Content, Is.EqualTo("<p>second</p>"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TaggedNoteRenamed_CreatesNoSecondNote()
        {
            var client = CreateClient();
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");
            await client.UpdatePartNotesAsync(PartPk, "first");
            note.Title = "Renamed in InvenTree";

            await client.UpdatePartNotesAsync(PartPk, "second");

            Assert.That(_server.Notes, Has.Count.EqualTo(1));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_LeavesOtherNotesUntouched()
        {
            _server.AddNote(PartPk, Title, "<p>old</p>");
            var other = _server.AddNote(PartPk, "Note", "<p>keep me</p>", primary: true);

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That((other.Content, other.IsTagged), Is.EqualTo(("<p>keep me</p>", false)));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_NoMatchingNote_CreatesTaggedNote()
        {
            _server.AddNote(PartPk, "Note", "<p>keep me</p>", primary: true);

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            var created = _server.Notes.Last();
            Assert.That(
                (created.ModelType, created.ModelId, created.Title, created.Content, created.IsTagged),
                Is.EqualTo(("part", (int?)PartPk, Title, "<p>new</p>", true)));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_NoMatchingNoteAndEmptyNotes_CreatesNothing()
        {
            await CreateClient().UpdatePartNotesAsync(PartPk, "  ");

            Assert.That(_server.Notes, Is.Empty);
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_EmptyNotes_ClearsMatchedNote()
        {
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");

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

        [Test]
        public void UpdatePartNotesAsync_NoteApiServer_TagWriteFails_Throws()
        {
            _server.AddNote(PartPk, Title, "<p>old</p>");
            _server.MetadataWriteStatus = HttpStatusCode.Forbidden;
            Assert.ThrowsAsync<HttpRequestException>(() => CreateClient().UpdatePartNotesAsync(PartPk, "new"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_ContentWriteFails_NoteIsStillTagged()
        {
            var note = _server.AddNote(PartPk, Title, "<p>old</p>");
            _server.NoteWriteStatus = HttpStatusCode.InternalServerError;

            try { await CreateClient().UpdatePartNotesAsync(PartPk, "new"); }
            catch (HttpRequestException) { }

            Assert.That(note.IsTagged, Is.True);
        }

        [Test]
        public void UpdatePartNotesAsync_NoteApiServer_CreatedNoteHasNoPk_Throws()
        {
            _server.OmitPkOnCreate = true;
            Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient().UpdatePartNotesAsync(PartPk, "new"));
        }

        [Test]
        public void UpdatePartNotesAsync_NoteApiServer_ContentTooLong_Throws()
        {
            var notes = new string('x', SwNoteStore.MaxContentLength);
            Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient().UpdatePartNotesAsync(PartPk, notes));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_ContentTooLong_SendsNoNoteWrite()
        {
            var notes = new string('x', SwNoteStore.MaxContentLength);
            try { await CreateClient().UpdatePartNotesAsync(PartPk, notes); }
            catch (InvalidOperationException) { }

            Assert.That(_server.NoteRequests.Any(r => r.Method != "GET"), Is.False);
        }

        [TestCase("SMD 0402")]
        [TestCase("Line 1\nLine 2")]
        [TestCase("Ra < 1.6 & \"sealed\"")]
        public async Task UpdatePartNotesAsync_NoteApiServer_RoundTripsThroughFetch(string notes)
        {
            var client = CreateClient();

            await client.UpdatePartNotesAsync(PartPk, notes);
            var fetched = await client.GetPartNotesAsync(PartPk);

            Assert.That(fetched, Is.EqualTo(notes));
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

            Assert.That(_server.NoteRequests, Is.Empty);
        }

        // ── Note title ────────────────────────────────────────────────────────

        [Test]
        public async Task GetPartNotesAsync_NoteApiServer_MatchesConfiguredTitle()
        {
            _noteTitle = "Notiz SW";
            _server.AddNote(PartPk, Title, "<p>default title</p>");
            _server.AddNote(PartPk, "Notiz SW", "<p>configured title</p>");

            var notes = await CreateClient().GetPartNotesAsync(PartPk);

            Assert.That(notes, Is.EqualTo("configured title"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TitleChangedAfterConstruction_UsesNewTitle()
        {
            var client = CreateClient();
            _noteTitle = "Notiz SW";

            await client.UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Notes.Single().Title, Is.EqualTo("Notiz SW"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_PaddedTitle_CreatesTrimmedTitle()
        {
            _noteTitle = "  Notiz SW ";

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Notes.Single().Title, Is.EqualTo("Notiz SW"));
        }

        [TestCase("")]
        [TestCase("   ")]
        public async Task UpdatePartNotesAsync_NoteApiServer_BlankTitle_CreatesDefaultTitle(string blank)
        {
            _noteTitle = blank;

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Notes.Single().Title, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }

        [Test]
        public void UpdatePartNotesAsync_NoteApiServer_TitleUnreadable_Throws()
        {
            _noteTitle = null;
            Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient().UpdatePartNotesAsync(PartPk, "new"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_TitleUnreadable_CreatesNoNote()
        {
            _noteTitle = null;
            try { await CreateClient().UpdatePartNotesAsync(PartPk, "new"); }
            catch (InvalidOperationException) { }

            Assert.That(_server.Notes, Is.Empty);
        }

        [Test]
        public void GetPartNotesAsync_NoteApiServer_TitleUnreadable_Throws()
        {
            _noteTitle = null;
            Assert.ThrowsAsync<InvalidOperationException>(() => CreateClient().GetPartNotesAsync(PartPk));
        }

        [Test]
        public async Task UpdatePartNotesAsync_LegacyServer_TitleUnreadable_StillPatchesPartNotesField()
        {
            UseLegacyServer("old");
            _noteTitle = null;

            await CreateClient().UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.LegacyPartNotes, Is.EqualTo("new"));
        }

        [Test]
        public async Task UpdatePartNotesAsync_NoteApiServer_NoTitleSource_CreatesDefaultTitle()
        {
            var client = new InventreeHttpClient(new HttpClient(_server) { BaseAddress = new Uri(BaseUrl) }, ApiKey);

            await client.UpdatePartNotesAsync(PartPk, "new");

            Assert.That(_server.Notes.Single().Title, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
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
        /// and later reads reflect them. Like the real server, the model_type
        /// filter on /api/note/ also returns global templates, the note list
        /// carries no metadata, and a metadata PATCH merges top-level keys.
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
            public HttpStatusCode MetadataWriteStatus { get; set; } = HttpStatusCode.OK;

            /// <summary>Misbehave knob: a note create answers without the new note's pk.</summary>
            public bool OmitPkOnCreate { get; set; }
            public List<FakeNote> Notes { get; } = new List<FakeNote>();
            public List<(string Method, string Path)> Requests { get; } = new List<(string, string)>();

            public IEnumerable<(string Method, string Path)> NoteRequests => Requests.Where(r =>
                r.Path.StartsWith("/api/note/", StringComparison.Ordinal) ||
                r.Path.StartsWith("/api/metadata/", StringComparison.Ordinal));

            private bool IsLegacy => _apiVersion < SwNoteStore.MinApiVersion;

            public FakeNote AddNote(int modelId, string title, string content, bool primary = false)
            {
                // The server makes a part's only note its primary one.
                if (!Notes.Any(n => n.ModelId == modelId && !n.Template)) primary = true;
                if (primary)
                    foreach (var sibling in Notes.Where(n => n.ModelId == modelId)) sibling.Primary = false;

                var note = new FakeNote
                {
                    Pk = _nextNotePk++,
                    ModelType = "part",
                    ModelId = modelId,
                    Primary = primary,
                    Title = title,
                    Content = content,
                };
                Notes.Add(note);
                return note;
            }

            public void AddTemplate(string title, string content) =>
                Notes.Add(new FakeNote { Pk = _nextNotePk++, Template = true, Title = title, Content = content });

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

                if (IsLegacy)
                    return NotFound();

                if (path == "/api/note/" && method == "GET")
                    return ListNotes(request.RequestUri);

                if (path == "/api/note/" && method == "POST")
                    return CreateNote(body!);

                var notePath = Regex.Match(path, @"^/api/note/(\d+)/$");
                if (notePath.Success && method == "PATCH")
                    return PatchNote(int.Parse(notePath.Groups[1].Value), body!);

                var metadataPath = Regex.Match(path, @"^/api/metadata/note/(\d+)/$");
                if (metadataPath.Success)
                    return Metadata(int.Parse(metadataPath.Groups[1].Value), method, body);

                return NotFound();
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
                    .Where(n => (n.ModelType == query["model_type"] && n.ModelId == modelId) || n.ModelType == null)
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
                var primary = root.TryGetProperty("primary", out var p) && p.GetBoolean();
                var note = AddNote(
                    root.GetProperty("model_id").GetInt32(),
                    root.GetProperty("title").GetString() ?? "",
                    root.GetProperty("content").GetString() ?? "",
                    primary);
                note.ModelType = root.GetProperty("model_type").GetString();
                return Respond(HttpStatusCode.Created, OmitPkOnCreate ? new { title = note.Title } : note.ToJson());
            }

            private HttpResponseMessage PatchNote(int pk, string body)
            {
                if (NoteWriteStatus != HttpStatusCode.OK) return Respond(NoteWriteStatus, new { });

                var note = Notes.SingleOrDefault(n => n.Pk == pk);
                if (note == null) return NotFound();

                using var doc = JsonDocument.Parse(body);
                if (doc.RootElement.TryGetProperty("content", out var c)) note.Content = c.GetString() ?? "";
                return Respond(HttpStatusCode.OK, note.ToJson());
            }

            private HttpResponseMessage Metadata(int pk, string method, string? body)
            {
                var note = Notes.SingleOrDefault(n => n.Pk == pk);
                if (note == null) return NotFound();

                if (method == "PATCH")
                {
                    if (MetadataWriteStatus != HttpStatusCode.OK) return Respond(MetadataWriteStatus, new { });
                    using var doc = JsonDocument.Parse(body!);
                    foreach (var entry in doc.RootElement.GetProperty("metadata").EnumerateObject())
                        note.Metadata[entry.Name] = entry.Value.Clone();
                }
                return Respond(HttpStatusCode.OK, new { metadata = note.Metadata });
            }

            private static Dictionary<string, string> ParseQuery(string query) =>
                query.TrimStart('?').Split(new[] { '&' }, StringSplitOptions.RemoveEmptyEntries)
                    .Select(kv => kv.Split('='))
                    .ToDictionary(kv => Uri.UnescapeDataString(kv[0]), kv => kv.Length > 1 ? Uri.UnescapeDataString(kv[1]) : "");

            private static HttpResponseMessage NotFound() =>
                new HttpResponseMessage(HttpStatusCode.NotFound) { Content = new StringContent("") };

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
            public Dictionary<string, object> Metadata { get; } = new Dictionary<string, object>();

            public bool IsTagged =>
                Metadata.TryGetValue(SwNoteStore.MetadataKey, out var v) &&
                (v is true || (v is JsonElement e && e.ValueKind == JsonValueKind.True));

            public FakeNote Tag()
            {
                Metadata[SwNoteStore.MetadataKey] = true;
                return this;
            }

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
