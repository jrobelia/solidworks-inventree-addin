using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Threading.Tasks;
using NUnit.Framework;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.Tests.Stubs;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class PartSyncSessionTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private PropertyMappingConfig _mapping;

        private static readonly InventreePart SamplePart = new InventreePart
        {
            Pk = 7,
            Name = "Resistor 10k",
            Description = "10k ohm 1% 0402",
            Notes = "SMD 0402",
            Revision = "B",
            Ipn = "R-10K-0402",
        };

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _mapping = PropertyMappingConfig.WithDefaults();
        }

        private readonly Dictionary<string, string> _pendingWrites =
            new Dictionary<string, string>();

        private PartSyncSession CreateSession(byte[]? thumbnailBytes = null) =>
            new PartSyncSession(
                new InventreePart
                {
                    Pk = SamplePart.Pk,
                    Name = SamplePart.Name,
                    Description = SamplePart.Description,
                    Notes = SamplePart.Notes,
                    Revision = SamplePart.Revision,
                    Ipn = SamplePart.Ipn,
                },
                _client,
                _propertyService,
                _mapping,
                _pendingWrites,
                thumbnailBytes);

        /// <summary>Writes every Apply field — the loop the coordinator's Apply-all path runs.</summary>
        private static void ApplyAll(PartSyncSession session)
        {
            session.Apply(ApplyField.Name);
            session.Apply(ApplyField.Notes);
            session.Apply(ApplyField.Description);
            session.Apply(ApplyField.Pk);
        }

        /// <summary>Composes the decomposed Push path — capture → send → commit — the way the coordinator drives it.</summary>
        private static async Task PushAsync(PartSyncSession session, PushField field)
        {
            var value = session.CapturePushValue(field);
            if (value == null) return;

            await session.PushValueAsync(field, value).ConfigureAwait(false);
            session.CommitPushedValue(field, value);
        }

        // ── Constructor ───────────────────────────────────────────────────────

        [Test]
        public void Constructor_Part_IsAccessible()
        {
            var session = CreateSession();

            Assert.That(session.Part.Pk, Is.EqualTo(SamplePart.Pk));
        }

        [Test]
        public void Constructor_ThumbnailBytes_IsNullWhenNotProvided()
        {
            var session = CreateSession();

            Assert.That(session.ThumbnailBytes, Is.Null);
        }

        [Test]
        public void Constructor_ThumbnailBytes_IsSetWhenProvided()
        {
            var bytes = new byte[] { 1, 2, 3 };
            var session = CreateSession(thumbnailBytes: bytes);

            Assert.That(session.ThumbnailBytes, Is.EqualTo(bytes));
        }

        // ── Session-owned inputs ──────────────────────────────────────────────

        [Test]
        public void Constructor_MappingMutatedAfterConstruction_SessionKeepsCapturedNames()
        {
            var capturedName = _mapping.NameProperty;
            var session = CreateSession();

            // The provider's config instance is caller state — mutating it
            // post-construction must not rewrite the session's field table.
            _mapping.NameProperty = "POISONED";

            Assert.That(session.ApplyPropertyName(ApplyField.Name), Is.EqualTo(capturedName));
        }

        [Test]
        public void Apply_MappingMutatedAfterConstruction_WritesCapturedProperty()
        {
            var capturedName = _mapping.NameProperty!;
            _propertyService.Seed(capturedName, "old");
            var session = CreateSession();

            _mapping.NameProperty = "POISONED";
            session.Apply(ApplyField.Name);

            Assert.That(_propertyService.DidWrite(capturedName, SamplePart.Name), Is.True);
            Assert.That(_propertyService.DidWrite("POISONED"), Is.False);
        }

        [Test]
        public void Constructor_ThumbnailBytes_CopiesCallerArray()
        {
            var bytes = new byte[] { 1, 2, 3 };
            var session = CreateSession(thumbnailBytes: bytes);

            bytes[0] = 99;

            Assert.That(session.ThumbnailBytes![0], Is.EqualTo(1));
        }

        // ── Apply ─────────────────────────────────────────────────────────────

        [Test]
        public void Apply_WritesNameToDocument()
        {
            var session = CreateSession();

            ApplyAll(session);

            Assert.That(_propertyService.GetCustomProperty(_mapping.NameProperty!),
                        Is.EqualTo(SamplePart.Name));
        }

        [Test]
        public void Apply_WritesNotesToDocument()
        {
            var session = CreateSession();

            ApplyAll(session);

            Assert.That(_propertyService.GetCustomProperty(_mapping.NotesProperty!),
                        Is.EqualTo(SamplePart.Notes));
        }

        [Test]
        public void Apply_WritesDescriptionToDocument()
        {
            var session = CreateSession();

            ApplyAll(session);

            Assert.That(_propertyService.GetCustomProperty(_mapping.DescriptionProperty!),
                        Is.EqualTo(SamplePart.Description));
        }

        // ── ApplyName ─────────────────────────────────────────────────────────

        [Test]
        public void ApplyName_WritesNameToMappedProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Name);

            Assert.That(_propertyService.GetCustomProperty(_mapping.NameProperty!),
                        Is.EqualTo(SamplePart.Name));
        }

        [Test]
        public void ApplyName_DoesNotWriteNotesProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Name);

            Assert.That(_propertyService.WrittenNames,
                Does.Not.Contain(_mapping.NotesProperty!));
        }

        // ── ApplyNotes ────────────────────────────────────────────────────────

        [Test]
        public void ApplyNotes_WritesNotesToMappedProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Notes);

            Assert.That(_propertyService.GetCustomProperty(_mapping.NotesProperty!),
                        Is.EqualTo(SamplePart.Notes));
        }

        [Test]
        public void ApplyNotes_DoesNotWriteNameProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Notes);

            Assert.That(_propertyService.WrittenNames,
                Does.Not.Contain(_mapping.NameProperty!));
        }

        // ── ApplyDescription ──────────────────────────────────────────────────

        [Test]
        public void ApplyDescription_WritesDescriptionToMappedProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Description);

            Assert.That(_propertyService.GetCustomProperty(_mapping.DescriptionProperty!),
                        Is.EqualTo(SamplePart.Description));
        }

        // ── ApplyPk ───────────────────────────────────────────────────────────

        [Test]
        public void ApplyPk_WritesPkAsStringToMappedProperty()
        {
            var session = CreateSession();

            session.Apply(ApplyField.Pk);

            Assert.That(_propertyService.GetCustomProperty(_mapping.PkProperty!),
                        Is.EqualTo(SamplePart.Pk.ToString()));
        }

        // ── Apply returns written value ─────────────────────────────────────────

        [Test]
        public void ApplyName_ReturnsWrittenValue()
        {
            var session = CreateSession();

            var value = session.Apply(ApplyField.Name);

            Assert.That(value, Is.EqualTo(SamplePart.Name));
        }

        [Test]
        public void ApplyNotes_ReturnsWrittenValue()
        {
            var session = CreateSession();

            var value = session.Apply(ApplyField.Notes);

            Assert.That(value, Is.EqualTo(SamplePart.Notes));
        }

        [Test]
        public void ApplyDescription_ReturnsWrittenValue()
        {
            var session = CreateSession();

            var value = session.Apply(ApplyField.Description);

            Assert.That(value, Is.EqualTo(SamplePart.Description));
        }

        [Test]
        public void ApplyPk_ReturnsWrittenValue()
        {
            var session = CreateSession();

            var value = session.Apply(ApplyField.Pk);

            Assert.That(value, Is.EqualTo(SamplePart.Pk.ToString()));
        }

        // ── GetMissingApplyProperties ─────────────────────────────────────────

        [Test]
        public void GetMissingApplyProperties_PropertyExists_ReturnsEmpty()
        {
            _propertyService.Seed(_mapping.NameProperty!, "existing");
            var session = CreateSession();

            var missing = session.GetMissingApplyProperties(_mapping.NameProperty!);

            Assert.That(missing, Is.Empty);
        }

        [Test]
        public void GetMissingApplyProperties_PropertyMissing_ReturnsPropertyName()
        {
            var session = CreateSession();

            var missing = session.GetMissingApplyProperties(_mapping.NameProperty!);

            Assert.That(missing, Contains.Item(_mapping.NameProperty!));
        }

        [Test]
        public void GetMissingApplyProperties_EmptyPropertyName_ReturnsEmpty()
        {
            var session = CreateSession();

            var missing = session.GetMissingApplyProperties(string.Empty);

            Assert.That(missing, Is.Empty);
        }

        // ── Push: Name ─────────────────────────────────────────────────────

        [Test]
        public async Task PushName_CallsClientWithCorrectPkAndValue()
        {
            _propertyService.Seed(_mapping.NameProperty!, "Updated Name");
            var session = CreateSession();

            await PushAsync(session, PushField.Name);

            Assert.That(_client.LastPushedPk, Is.EqualTo(SamplePart.Pk));
            Assert.That(_client.LastPushedName, Is.EqualTo("Updated Name"));
        }

        [Test]
        public async Task PushName_UpdatesPartNameOnSuccess()
        {
            _propertyService.Seed(_mapping.NameProperty!, "New Name");
            var session = CreateSession();

            await PushAsync(session, PushField.Name);

            Assert.That(session.Part.Name, Is.EqualTo("New Name"));
        }

        [Test]
        public void PushName_PropagatesExceptionOnFailure()
        {
            _client.ThrowOnUpdate = new HttpRequestException("server error");
            var session = CreateSession();

            Assert.ThrowsAsync<HttpRequestException>(() => PushAsync(session, PushField.Name));
        }

        // ── Push: Notes ────────────────────────────────────────────────────

        [Test]
        public async Task PushNotes_CallsClientWithCorrectPkAndValue()
        {
            _propertyService.Seed(_mapping.NotesProperty!, "Updated Notes");
            var session = CreateSession();

            await PushAsync(session, PushField.Notes);

            Assert.That(_client.LastPushedPk, Is.EqualTo(SamplePart.Pk));
            Assert.That(_client.LastPushedNotes, Is.EqualTo("Updated Notes"));
        }

        [Test]
        public async Task PushNotes_PassesMappingNoteTitle()
        {
            _mapping.NoteTitle = "Notiz SW";
            _propertyService.Seed(_mapping.NotesProperty!, "Updated Notes");
            var session = CreateSession();

            await PushAsync(session, PushField.Notes);

            Assert.That(_client.LastPushedNoteTitle, Is.EqualTo(_mapping.EffectiveNoteTitle));
        }

        [Test]
        public async Task PushNotes_BlankNoteTitle_PassesDefaultNoteTitle()
        {
            _mapping.NoteTitle = " ";
            _propertyService.Seed(_mapping.NotesProperty!, "Updated Notes");
            var session = CreateSession();

            await PushAsync(session, PushField.Notes);

            Assert.That(_client.LastPushedNoteTitle, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }

        [Test]
        public async Task PushNotes_UpdatesPartNotesOnSuccess()
        {
            _propertyService.Seed(_mapping.NotesProperty!, "New Notes");
            var session = CreateSession();

            await PushAsync(session, PushField.Notes);

            Assert.That(session.Part.Notes, Is.EqualTo("New Notes"));
        }

        [Test]
        public void PushNotes_PropagatesExceptionOnFailure()
        {
            _client.ThrowOnUpdate = new HttpRequestException("server error");
            var session = CreateSession();

            Assert.ThrowsAsync<HttpRequestException>(() => PushAsync(session, PushField.Notes));
        }

        // ── Push: Description ──────────────────────────────────────────────

        [Test]
        public async Task PushDescription_CallsClientWithCorrectPkAndValue()
        {
            _propertyService.Seed(_mapping.DescriptionProperty!, "Updated Description");
            var session = CreateSession();

            await PushAsync(session, PushField.Description);

            Assert.That(_client.LastPushedPk, Is.EqualTo(SamplePart.Pk));
            Assert.That(_client.LastPushedDescription, Is.EqualTo("Updated Description"));
        }

        [Test]
        public async Task PushDescription_UpdatesPartDescriptionOnSuccess()
        {
            _propertyService.Seed(_mapping.DescriptionProperty!, "New Description");
            var session = CreateSession();

            await PushAsync(session, PushField.Description);

            Assert.That(session.Part.Description, Is.EqualTo("New Description"));
        }

        [Test]
        public void PushDescription_PropagatesExceptionOnFailure()
        {
            _client.ThrowOnUpdate = new HttpRequestException("server error");
            var session = CreateSession();

            Assert.ThrowsAsync<HttpRequestException>(() => PushAsync(session, PushField.Description));
        }

        // ── Push: Revision ─────────────────────────────────────────────────

        [Test]
        public async Task PushRevision_CallsClientWithCorrectPkAndValue()
        {
            _propertyService.Seed(_mapping.RevisionProperty!, "C");
            var session = CreateSession();

            await PushAsync(session, PushField.Revision);

            Assert.That(_client.LastPushedPk, Is.EqualTo(SamplePart.Pk));
            Assert.That(_client.LastPushedRevision, Is.EqualTo("C"));
        }

        [Test]
        public async Task PushRevision_UpdatesPartRevisionOnSuccess()
        {
            _propertyService.Seed(_mapping.RevisionProperty!, "C");
            var session = CreateSession();

            await PushAsync(session, PushField.Revision);

            Assert.That(session.Part.Revision, Is.EqualTo("C"));
        }

        [Test]
        public void PushRevision_PropagatesExceptionOnFailure()
        {
            _client.ThrowOnUpdate = new HttpRequestException("server error");
            var session = CreateSession();

            Assert.ThrowsAsync<HttpRequestException>(() => PushAsync(session, PushField.Revision));
        }

        // ── SetThumbnail ──────────────────────────────────────────────────────

        [Test]
        public void SetThumbnail_UpdatesThumbnailBytes()
        {
            var session = CreateSession();
            var newBytes = new byte[] { 9, 8, 7 };

            session.SetThumbnail(newBytes);

            Assert.That(session.ThumbnailBytes, Is.EqualTo(newBytes));
        }

        [Test]
        public void SetThumbnail_ReplacesExistingThumbnailBytes()
        {
            var original = new byte[] { 1, 2, 3 };
            var session = CreateSession(thumbnailBytes: original);
            var updated = new byte[] { 4, 5, 6 };

            session.SetThumbnail(updated);

            Assert.That(session.ThumbnailBytes, Is.EqualTo(updated));
        }

        [Test]
        public void SetThumbnail_CopiesCallerArray()
        {
            var session = CreateSession();
            var bytes = new byte[] { 4, 5, 6 };

            session.SetThumbnail(bytes);
            bytes[0] = 99;

            Assert.That(session.ThumbnailBytes![0], Is.EqualTo(4));
        }
    }
}
