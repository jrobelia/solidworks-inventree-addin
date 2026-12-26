using System;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.SolidWorks;
using SwInventreeAddin.Tests.Stubs;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.Tests
{
    /// <summary>
    /// Tests for TaskPaneViewModel — the business logic layer of the task pane.
    /// No WinForms, no STA thread requirement, no UI controls to create or dispose.
    /// </summary>
    [TestFixture]
    public class TaskPaneViewModelTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;
        private TaskPaneViewModel _vm;

        private static readonly InventreePart SamplePart = new InventreePart
        {
            Pk = 42,
            Name = "Resistor 10k",
            Description = "10k ohm 1% 0402",
            Notes = "SMD 0402",
            Revision = "A",
            Ipn = "R-10K-0402",
        };

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
        }

        private static PropertyMappingConfig DefaultMapping => PropertyMappingConfig.WithDefaults();

        private void CreateVm(string seedIpn = "R-10K-0402")
        {
            _propertyService.Seed(DefaultMapping.IpnProperty!, seedIpn);
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
        }

        private TaskPaneViewModel CreateVmWithMapping(
            string? ipn = null,
            string? pk = null,
            string schemaVersion = "2",
            IInventreeClient? client = null,
            DocumentType? docType = null)
        {
            var config = PropertyMappingConfig.WithDefaults();
            config.SchemaVersion = schemaVersion;
            var provider = new StubPropertyMappingProvider { Config = config };

            if (docType != null)
                _propertyService.DocumentTypeToReturn = docType.Value;
            if (ipn != null)
                _propertyService.Seed(config.IpnProperty!, ipn);
            if (pk != null)
                _propertyService.Seed(config.PkProperty!, pk);

            _pair = VmFactory.Create(client ?? _client, _propertyService, provider, createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        private void AssertMappingHealthWarning(string expectedText)
        {
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain(expectedText));
        }

        private async Task FetchSamplePart(Uri? partWebUrl = null)
        {
            _client.PartToReturn = SamplePart;
            _client.PartWebUrlToReturn = partWebUrl;
            CreateVm();

            await _vm.FetchPartAsync();
        }

        // ── Initialisation ─────────────────────────────────────────────────────

        [Test]
        public void OnInitialisation_PartNumber_IsPopulatedFromCustomProperty()
        {
            CreateVm("R-10K-0402");

            Assert.That(_vm.PartNumber, Is.EqualTo("R-10K-0402"));
        }

        [Test]
        public void OnInitialisation_ApplyEnabled_IsFalse()
        {
            CreateVm();

            Assert.That(_vm.ApplyEnabled, Is.False);
        }

        [Test]
        public void OnInitialisation_PushRevisionVisible_IsFalse()
        {
            CreateVm();

            Assert.That(_vm.PushRevisionVisible, Is.False);
        }

        [Test]
        public void OnInitialisation_PushImageVisible_IsFalse()
        {
            CreateVm();

            Assert.That(_vm.PushImageVisible, Is.False);
        }

        [Test]
        public void OnInitialisation_WithNoClient_FetchEnabled_IsFalse()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(null, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            Assert.That(_vm.FetchEnabled, Is.False);
        }

        [Test]
        public void OnInitialisation_WithClient_FetchEnabled_IsTrue()
        {
            CreateVm();

            Assert.That(_vm.FetchEnabled, Is.True);
        }

        // ── After successful fetch ─────────────────────────────────────────────

        [Test]
        public async Task AfterSuccessfulFetch_NamePreview_IsPopulated()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.NamePreview, Is.EqualTo("Resistor 10k"));
        }

        [Test]
        public async Task AfterSuccessfulFetch_NotesPreview_IsPopulated()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.NotesPreview, Is.EqualTo("SMD 0402"));
        }

        [Test]
        public async Task AfterSuccessfulFetch_RevisionPreview_IsPopulated()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionPreview, Is.EqualTo("A"));
        }

        [Test]
        public async Task AfterSuccessfulFetch_ApplyEnabled_IsTrue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task AfterSuccessfulFetch_PushRevisionVisible_IsTrue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.PushRevisionVisible, Is.True);
        }

        [Test]
        public async Task AfterSuccessfulFetch_PushImageVisible_IsTrue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.PushImageVisible, Is.True);
        }

        [Test]
        public async Task AfterSuccessfulFetch_PropertiesSectionVisible_IsTrue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public async Task AfterSuccessfulFetch_StatusText_IsEmpty()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText, Is.Empty);
        }

        // ── Part not found ─────────────────────────────────────────────────────

        [Test]
        public async Task WhenPartNotFound_ApplyEnabled_RemainsDisabled()
        {
            _client.PartToReturn = null;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task WhenPartNotFound_StatusText_ShowsNotFoundMessage()
        {
            _client.PartToReturn = null;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText,
                Does.Contain("not found").IgnoreCase
                .Or.Contain("no part").IgnoreCase);
        }

        // ── Fetch error ────────────────────────────────────────────────────────

        [Test]
        public async Task WhenFetchThrows_StatusText_ShowsError()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(new ThrowingStubClient(), _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText, Does.Contain("Error").IgnoreCase);
        }

        // ── Document close ────────────────────────────────────────────────────

        [Test]
        public async Task AfterCloseDocument_PushRevisionVisible_IsFalse()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.PushRevisionVisible, Is.False);
        }

        [Test]
        public async Task AfterCloseDocument_PushImageVisible_IsFalse()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.PushImageVisible, Is.False);
        }

        [Test]
        public async Task AfterCloseDocument_ApplyEnabled_IsFalse()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task AfterCloseDocument_PartNumber_IsEmpty()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.PartNumber, Is.Empty);
        }

        // ── Apply ─────────────────────────────────────────────────────────────

        [Test]
        public async Task ApplyNameToDocument_SetsDescription()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyNameToDocument();

            Assert.That(_propertyService.GetCustomProperty("Description"),
                Is.EqualTo("Resistor 10k"));
        }

        [Test]
        public async Task ApplyNotesToDocument_SetsNotes()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyNotesToDocument();

            Assert.That(_propertyService.GetCustomProperty("Notes"),
                Is.EqualTo("SMD 0402"));
        }

        // ── ApplyDescriptionToDocument ────────────────────────────────────────

        [Test]
        public async Task ApplyDescriptionToDocument_WritesDescriptionLongProperty()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyDescriptionToDocument();

            Assert.That(_propertyService.GetCustomProperty("Description Long"),
                Is.EqualTo("10k ohm 1% 0402"));
        }

        [Test]
        public async Task ApplyDescriptionToDocument_UpdatesCurrentDescription()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyDescriptionToDocument();

            Assert.That(_vm.CurrentDescription, Is.EqualTo("10k ohm 1% 0402"));
        }

        // ── ApplyPkToDocument ─────────────────────────────────────────────────

        [Test]
        public async Task ApplyPkToDocument_WritesPkProperty()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyPkToDocument();

            Assert.That(_propertyService.GetCustomProperty("InvenTree PK"),
                Is.EqualTo("42"));
        }

        [Test]
        public async Task ApplyPkToDocument_UpdatesCurrentPk()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyPkToDocument();

            Assert.That(_vm.CurrentPk, Is.EqualTo("42"));
        }

        // ── Document property changed ──────────────────────────────────────────

        [Test]
        public async Task PropertyChanged_AfterApplyName_KeepsPreviewAndStatus()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;
            _vm.ApplyNameToDocument();
            Assert.That(_vm.StatusText, Does.Contain("applied"));

            _pair.PropertyChanged(DefaultMapping.NameProperty!, SamplePart.Name);

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
            Assert.That(_vm.NamePreview, Is.EqualTo(SamplePart.Name));
            Assert.That(_vm.CurrentName, Is.EqualTo(SamplePart.Name));
            Assert.That(_vm.NameMatch, Is.True);
            Assert.That(_vm.StatusText, Does.Contain("applied"));
        }

        [Test]
        public async Task PropertyChanged_AfterPushDescription_KeepsPreviewAndStatus()
        {
            _propertyService.Seed(DefaultMapping.DescriptionProperty!, "Updated desc");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushDescriptionToInvenTreeAsync();
            Assert.That(_vm.StatusText, Does.Contain("pushed"));

            _pair.PropertyChanged(DefaultMapping.DescriptionProperty!, "Updated desc");

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
            Assert.That(_vm.DescriptionPreview, Is.EqualTo("Updated desc"));
            Assert.That(_vm.CurrentDescription, Is.EqualTo("Updated desc"));
            Assert.That(_vm.DescriptionMatch, Is.True);
            Assert.That(_vm.StatusText, Does.Contain("pushed"));
        }

        [Test]
        public async Task PropertyChanged_UserEditOfName_UpdatesMatchButDoesNotClearSession()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _propertyService.Seed(DefaultMapping.NameProperty!, "User edited name");
            _pair.PropertyChanged(DefaultMapping.NameProperty!, "User edited name");

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
            Assert.That(_vm.NamePreview, Is.EqualTo(SamplePart.Name));
            Assert.That(_vm.CurrentName, Is.EqualTo("User edited name"));
            Assert.That(_vm.NameMatch, Is.False);
        }

        [Test]
        public async Task PropertyChanged_IpnChanged_ClearsSession()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _propertyService.Seed(DefaultMapping.IpnProperty!, "NEW-IPN");
            _pair.PropertyChanged(DefaultMapping.IpnProperty!, "NEW-IPN");

            Assert.That(_vm.NamePreview, Is.Empty);
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
            Assert.That(_vm.PartNumber, Is.EqualTo("NEW-IPN"));
        }

        // ── Apply with stale read (assembly caching bug) ──────────────────────

        [Test]
        public async Task ApplyNameToDocument_WhenGetCustomPropertyIsStale_UsesWrittenValue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();
            _propertyService.Seed("Description", "stale name");
            _propertyService.ReturnStaleReads = true;
            _propertyService.StaleValue = "stale name";

            _vm.ApplyNameToDocument();

            Assert.That(_vm.CurrentName, Is.EqualTo("Resistor 10k"));
            Assert.That(_vm.NameMatch, Is.True);
        }

        [Test]
        public async Task ApplyNotesToDocument_WhenGetCustomPropertyIsStale_UsesWrittenValue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();
            _propertyService.Seed("Notes", "stale notes");
            _propertyService.ReturnStaleReads = true;
            _propertyService.StaleValue = "stale notes";

            _vm.ApplyNotesToDocument();

            Assert.That(_vm.CurrentNotes, Is.EqualTo("SMD 0402"));
            Assert.That(_vm.NotesMatch, Is.True);
        }

        [Test]
        public async Task ApplyDescriptionToDocument_WhenGetCustomPropertyIsStale_UsesWrittenValue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();
            _propertyService.Seed("Description Long", "stale description");
            _propertyService.ReturnStaleReads = true;
            _propertyService.StaleValue = "stale description";

            _vm.ApplyDescriptionToDocument();

            Assert.That(_vm.CurrentDescription, Is.EqualTo("10k ohm 1% 0402"));
            Assert.That(_vm.DescriptionMatch, Is.True);
        }

        [Test]
        public async Task ApplyPkToDocument_WhenGetCustomPropertyIsStale_UsesWrittenValue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();
            _propertyService.Seed("InvenTree PK", "9999");
            _propertyService.ReturnStaleReads = true;
            _propertyService.StaleValue = "9999";

            _vm.ApplyPkToDocument();

            Assert.That(_vm.CurrentPk, Is.EqualTo("42"));
            Assert.That(_vm.PkMatch, Is.True);
        }

        // ── PushDescription ───────────────────────────────────────────────────

        [Test]
        public async Task PushDescription_WhenNoPartFetched_DoesNotCallClient()
        {
            CreateVm();

            await _vm.PushDescriptionToInvenTreeAsync();

            Assert.That(_client.LastPushedPk, Is.EqualTo(0));
        }

        [Test]
        public async Task PushDescription_WhenPartFetched_CallsClientWithSwValue()
        {
            _propertyService.Seed("Description Long", "Custom description");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushDescriptionToInvenTreeAsync();

            Assert.That(_client.LastPushedPk, Is.EqualTo(42));
            Assert.That(_client.LastPushedDescription, Is.EqualTo("Custom description"));
        }

        [Test]
        public async Task PushDescription_OnSuccess_UpdatesDescriptionPreview()
        {
            _propertyService.Seed("Description Long", "Updated desc");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushDescriptionToInvenTreeAsync();

            Assert.That(_vm.DescriptionPreview, Is.EqualTo("Updated desc"));
        }

        [Test]
        public async Task PushNotes_AfterFailedNamePush_ToolTipRetainsNameError()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();
            _client.ThrowOnUpdate = null;

            await _vm.PushNotesToInvenTreeAsync();

            Assert.That(_vm.StatusToolTip, Does.Contain("Name write failed"));
        }

        [Test]
        public async Task UpdateDocument_AfterFailedPush_DifferentDocumentRemovesPreviousDocumentError()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";

            _pair.UpdateDocument();

            Assert.That((_vm.StatusText, _vm.StatusToolTip), Is.EqualTo((string.Empty, (string?)null)));
        }

        [TestCase(true)]
        [TestCase(false)]
        public async Task UpdateDocument_SameDocumentRefresh_KeepsActionFeedback(bool hasIpn)
        {
            await FetchSamplePart();
            _propertyService.Seed(DefaultMapping.PkProperty!, SamplePart.Pk.ToString());
            if (!hasIpn)
                _propertyService.Seed(DefaultMapping.IpnProperty!, string.Empty);
            _pair.UpdateDocument();
            await _vm.PushNameToInvenTreeAsync();

            _pair.UpdateDocument();

            Assert.That(_vm.StatusText, Is.EqualTo("Name pushed to InvenTree."));
        }

        [TestCase("Client")]
        [TestCase("Mapping")]
        [TestCase("Close")]
        [TestCase("Identity")]
        public async Task StatusFeedback_InvalidatingEvent_DecaysSuccess(string invalidation)
        {
            await FetchSamplePart();
            await _vm.PushNameToInvenTreeAsync();

            switch (invalidation)
            {
                case "Client":
                    _pair.UpdateClient(new StubInventreeClient());
                    break;
                case "Mapping":
                    _pair.UpdateMapping(new StubPropertyMappingProvider());
                    break;
                case "Close":
                    _propertyService.DocumentTypeToReturn = DocumentType.Unknown;
                    _pair.CloseDocument();
                    break;
                case "Identity":
                    _propertyService.Seed(DefaultMapping.IpnProperty!, "DIFFERENT-IPN");
                    _pair.PropertyChanged(DefaultMapping.IpnProperty!, "DIFFERENT-IPN");
                    break;
            }

            Assert.That(_vm.StatusText, Does.Not.Contain("pushed"));
        }

        [Test]
        public async Task FetchPartAsync_SuccessfulRetry_ResolvesFetchErrorWithoutNewText()
        {
            _client.ThrowOnGetPartsByIpn = new InvalidOperationException("Fetch failed");
            CreateVm();
            await _vm.FetchPartAsync();
            var failedStatus = _vm.StatusText;
            _client.ThrowOnGetPartsByIpn = null;
            _client.PartToReturn = SamplePart;

            await _vm.FetchPartAsync();

            Assert.That((failedStatus, _vm.StatusText, _vm.StatusSeverity, _vm.StatusToolTip),
                Is.EqualTo(("Error: Fetch failed", string.Empty, StatusSeverity.None, (string?)null)));
        }

        [Test]
        public async Task PropertyChanged_UnrelatedEditAfterFailedFetch_DoesNotResolveFetchError()
        {
            _client.ThrowOnGetPartsByIpn = new InvalidOperationException("Fetch failed");
            CreateVm();
            await _vm.FetchPartAsync();
            _propertyService.Seed(DefaultMapping.NameProperty!, "Edited name");

            _pair.PropertyChanged(DefaultMapping.NameProperty!, "Edited name");

            Assert.That(_vm.StatusText, Does.Contain("Fetch failed"));
        }

        [Test]
        public async Task UpdateClient_SameClientWithoutRemedy_DoesNotResolvePushError()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();

            _pair.UpdateClient(_client);

            Assert.That(_vm.StatusText, Does.Contain("Name write failed"));
        }

        [Test]
        public async Task UpdateMapping_UnresolvedPushError_RemainsAfterMappingRefresh()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();

            _pair.UpdateMapping(new StubPropertyMappingProvider());

            Assert.That(_vm.StatusText, Does.Contain("Name write failed"));
        }

        [Test]
        public async Task PushNameToInvenTreeAsync_SuccessfulRetry_ResolvesNameError()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();
            _client.ThrowOnUpdate = null;

            await _vm.PushNameToInvenTreeAsync();

            Assert.That(_vm.StatusToolTip, Is.Null);
        }

        [Test]
        public void UpdateMapping_ProviderRemoved_ResolvesPreviousMappingError()
        {
            CreateVm();
            _pair.UpdateMapping(new StubPropertyMappingProvider { Health = MappingHealth.Invalid });

            _pair.UpdateMapping(null);

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public async Task PushDescription_OnHttpError_StatusText_ShowsError()
        {
            _client.PartToReturn = SamplePart;
            _client.ThrowOnUpdate = new System.Net.Http.HttpRequestException("500");
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushDescriptionToInvenTreeAsync();

            Assert.That(_vm.StatusText, Does.Contain("Error").IgnoreCase);
        }

        // ── Settings Save outcome ────────────────────────────────────────────

        [Test]
        public void NotifySettingsSaveCompleted_ConnectedOutcome_ProjectsSettingsSavedEntry()
        {
            CreateVm();

            _pair.NotifySettingsSaveCompleted(StatusSeverity.Success, "Saved — connection successful.");

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo("Settings saved — connection successful."));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
            });
        }

        [Test]
        public void NotifySettingsSaveCompleted_FailedApply_ProjectsVerbatimError()
        {
            CreateVm();

            _pair.NotifySettingsSaveCompleted(StatusSeverity.Error, "Failed to apply settings: access is denied.");

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo("Failed to apply settings: access is denied."));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void NotifySettingsSaveCompleted_MappingFailedSave_ProjectsSavedPrefixWithError()
        {
            CreateVm();

            _pair.NotifySettingsSaveCompleted(StatusSeverity.Error,
                "Saved — connection successful; the Property Mapping file could not be loaded.");

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(
                    "Settings saved — connection successful; the Property Mapping file could not be loaded."));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void NotifySettingsSaveCompleted_AuthenticationRequired_ProjectsDegradedSaveText()
        {
            CreateVm();

            _pair.NotifySettingsSaveCompleted(StatusSeverity.Warning, "Saved — authentication required (invalid API key).");

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(
                    "Settings saved — authentication required (invalid API key)."));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            });
        }

        [Test]
        public async Task NotifySettingsSaveCompleted_NextActionResult_ReplacesEntry()
        {
            await FetchSamplePart();
            _pair.NotifySettingsSaveCompleted(StatusSeverity.Success, "Saved — connection successful.");

            await _vm.PushNameToInvenTreeAsync();

            Assert.That(_vm.StatusText, Is.EqualTo("Name pushed to InvenTree."));
        }

        [TestCase("Client")]
        [TestCase("Mapping")]
        [TestCase("Close")]
        [TestCase("Identity")]
        public async Task NotifySettingsSaveCompleted_InvalidatingEvent_DecaysEntry(string invalidation)
        {
            await FetchSamplePart();
            _pair.NotifySettingsSaveCompleted(StatusSeverity.Success, "Saved — connection successful.");

            switch (invalidation)
            {
                case "Client":
                    _pair.UpdateClient(new StubInventreeClient());
                    break;
                case "Mapping":
                    _pair.UpdateMapping(new StubPropertyMappingProvider());
                    break;
                case "Close":
                    _propertyService.DocumentTypeToReturn = DocumentType.Unknown;
                    _pair.CloseDocument();
                    break;
                case "Identity":
                    _propertyService.Seed(DefaultMapping.IpnProperty!, "DIFFERENT-IPN");
                    _pair.PropertyChanged(DefaultMapping.IpnProperty!, "DIFFERENT-IPN");
                    break;
            }

            Assert.That(_vm.StatusText, Does.Not.Contain("saved"));
        }

        [Test]
        public async Task NotifySettingsSaveCompleted_FailedSave_RemainsInToolTipWhileNewResultReigns()
        {
            await FetchSamplePart();
            _pair.NotifySettingsSaveCompleted(StatusSeverity.Error, "Failed to apply settings: access is denied.");

            await _vm.PushNameToInvenTreeAsync();

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo("Name pushed to InvenTree."));
                Assert.That(_vm.StatusToolTip, Does.Contain("Failed to apply settings: access is denied."));
            });
        }

        [Test]
        public void NotifySettingsSaveCompleted_SuccessAfterFailure_ResolvesRetainedFailure()
        {
            CreateVm();
            _pair.NotifySettingsSaveCompleted(StatusSeverity.Error, "Failed to apply settings: access is denied.");

            _pair.NotifySettingsSaveCompleted(StatusSeverity.Success, "Saved — connection successful.");

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo("Settings saved — connection successful."));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
                Assert.That(_vm.StatusToolTip ?? string.Empty,
                    Does.Not.Contain("Failed to apply settings"));
            });
        }

        // ── Connection verdict projection (#241) ──────────────────────────────

        private static ServerConfig SavedConnectionConfig(string? apiKey = "saved-key") =>
            new ServerConfig { Url = "https://inventree.example.com", ApiKey = apiKey ?? string.Empty };

        private static ServerConnectionStatus ConnectionVerdict(
            ConnectionProbeStatus probeStatus, string message = "probe detail",
            ServerConfig? config = null, bool probeInFlight = false) =>
            ServerConnectionStatus.From(
                config ?? SavedConnectionConfig(),
                new ConnectionProbeResult(probeStatus, message),
                probeInFlight);

        [Test]
        public void ProjectConnectionState_FailedVerdict_ProjectsPersistentErrorEntry()
        {
            CreateVm();
            var status = ConnectionVerdict(
                ConnectionProbeStatus.Unreachable, "Could not reach the InvenTree server.");

            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(status.Title));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
                Assert.That(_vm.StatusToolTip, Does.Contain("Could not reach the InvenTree server."));
            });
        }

        [Test]
        public void ProjectConnectionState_CredentialRejected_ProjectsAuthenticationRequired()
        {
            CreateVm();
            var status = ConnectionVerdict(
                ConnectionProbeStatus.CredentialRejected,
                "The server rejected the API key (401 Unauthorized).");

            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(status.Title));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
                Assert.That(_vm.StatusToolTip, Does.Contain("The server rejected the API key"));
            });
        }

        [Test]
        public void ProjectConnectionState_SavedUrlWithoutKey_ProjectsAuthenticationRequired()
        {
            CreateVm();
            var status = ServerConnectionStatus.From(SavedConnectionConfig(apiKey: null));

            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(status.Title));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void ProjectConnectionState_ServerError_ProjectsConnectionFailed()
        {
            CreateVm();
            var status = ConnectionVerdict(
                ConnectionProbeStatus.ServerError, "Server responded: 500 Internal Server Error");

            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(status.Title));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void ProjectConnectionState_ConnectedVerdict_RemovesStandingEntry()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));

            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Connected, "Connection successful."));

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Does.Not.Contain("Connection failed"));
                Assert.That(_vm.StatusSeverity, Is.Not.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void ProjectConnectionState_Unconfigured_RemovesStandingEntry()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));

            _pair.ProjectConnectionState(ServerConnectionStatus.From(null));

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Does.Not.Contain("Connection failed"));
                Assert.That(_vm.StatusSeverity, Is.Not.EqualTo(StatusSeverity.Error));
            });
        }

        [Test]
        public void ProjectConnectionState_Unconfigured_LeavesGuidanceAndAddsNoEntry()
        {
            CreateVm();
            var guidance = _vm.StatusText;

            _pair.ProjectConnectionState(ServerConnectionStatus.From(null));

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(guidance));
                Assert.That(_vm.StatusSeverity, Is.Not.EqualTo(StatusSeverity.Error));
            });
        }

        [TestCase("NeverProbed")]
        [TestCase("Skipped")]
        [TestCase("Testing")]
        public void ProjectConnectionState_NonVerdictState_KeepsStandingEntry(string state)
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));

            _pair.ProjectConnectionState(NonVerdictState(state));

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo("Connection failed"));
                Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            });
        }

        [TestCase("NeverProbed")]
        [TestCase("Skipped")]
        [TestCase("Testing")]
        public void ProjectConnectionState_NonVerdictState_AddsNoEntry(string state)
        {
            CreateVm();
            var before = (_vm.StatusText, _vm.StatusToolTip, _vm.StatusSeverity);

            _pair.ProjectConnectionState(NonVerdictState(state));

            Assert.That((_vm.StatusText, _vm.StatusToolTip, _vm.StatusSeverity),
                Is.EqualTo(before));
        }

        [Test]
        public void ProjectConnectionState_DocumentReprojection_KeepsEntry()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));

            _pair.UpdateDocument();
            _pair.CloseDocument();

            Assert.That(_vm.StatusText, Is.EqualTo("Connection failed"));
        }

        [Test]
        public void ProjectConnectionState_GuidanceReprojection_KeepsEntry()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));

            // The Settings-apply path: client swap re-projects guidance and
            // resolves the whole Configuration domain — the connection entry
            // must survive it (#241).
            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(_vm.StatusText, Is.EqualTo("Connection failed"));
        }

        [Test]
        public void ProjectConnectionState_TransientReignEnds_EntryReemerges()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ConnectionVerdict(ConnectionProbeStatus.Unreachable, "still down"));
            _pair.NotifySettingsSaveCompleted(StatusSeverity.Success, "Saved — connection successful.");
            Assert.That(_vm.StatusText, Is.EqualTo("Settings saved — connection successful."));

            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(_vm.StatusText, Is.EqualTo("Connection failed"));
        }

        [Test]
        public void ProjectConnectionState_FailureVerdict_ReplacesStandingEntry()
        {
            CreateVm();
            _pair.ProjectConnectionState(
                ServerConnectionStatus.From(SavedConnectionConfig(apiKey: null)));

            var status = ConnectionVerdict(ConnectionProbeStatus.Unreachable, "now unreachable");
            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Is.EqualTo(status.Title));
                Assert.That(_vm.StatusToolTip, Does.Contain("now unreachable"));
            });
        }

        [Test]
        public void ProjectConnectionState_EntryStrings_NeverContainApiKey()
        {
            CreateVm();
            var status = ConnectionVerdict(
                ConnectionProbeStatus.ServerError, "Server responded: 500 Internal Server Error",
                config: SavedConnectionConfig(apiKey: "super-secret-key"));

            _pair.ProjectConnectionState(status);

            Assert.Multiple(() =>
            {
                Assert.That(_vm.StatusText, Does.Not.Contain("super-secret-key"));
                Assert.That(_vm.StatusToolTip ?? string.Empty,
                    Does.Not.Contain("super-secret-key"));
            });
        }

        private static ServerConnectionStatus NonVerdictState(string state)
        {
            switch (state)
            {
                case "NeverProbed":
                    return ServerConnectionStatus.From(SavedConnectionConfig());
                case "Skipped":
                    return ConnectionVerdict(ConnectionProbeStatus.NotProbed, "Settings saved — the connection was not probed.");
                default: // "Testing"
                    return ServerConnectionStatus.From(SavedConnectionConfig(), probeInFlight: true);
            }
        }

        // ── PushRevision ──────────────────────────────────────────────────────

        [Test]
        public async Task PushRevision_WhenNoPartFetched_DoesNotCallClient()
        {
            CreateVm();

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_client.LastPushedPk, Is.EqualTo(0));
        }

        [Test]
        public async Task PushRevision_CallsClientWithCorrectPkAndRevision()
        {
            _propertyService.Seed("Revision", "C");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_client.LastPushedPk, Is.EqualTo(42));
            Assert.That(_client.LastPushedRevision, Is.EqualTo("C"));
        }

        [Test]
        public async Task PushRevision_OnSuccess_UpdatesRevisionPreview()
        {
            _propertyService.Seed("Revision", "D");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_vm.RevisionPreview, Is.EqualTo("D"));
        }

        [Test]
        public async Task PushRevision_OnSuccess_StatusText_ShowsSuccess()
        {
            _propertyService.Seed("Revision", "E");
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_vm.StatusText,
                Does.Contain("pushed").IgnoreCase
                .Or.Contain("\u2713"));
        }

        [Test]
        public async Task PushRevision_OnHttpError_StatusText_ShowsError()
        {
            _client.PartToReturn = SamplePart;
            _client.ThrowOnUpdate = new System.Net.Http.HttpRequestException("500");
            CreateVm();
            await _vm.FetchPartAsync();

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_vm.StatusText, Does.Contain("Error").IgnoreCase);
        }

        [Test]
        public async Task PushRevision_OnHttpError_DocumentSwitchBeforeCommit_DoesNotOverwriteNewPaneStatus()
        {
            // A stale failure must never reach the pane as a status write:
            // the parked commit revalidates inside the dispatcher callback
            // and returns Stale, which the status mapping ignores — the new
            // document's own status stays intact.
            var dispatcher = new StubHostStaDispatcher();
            _propertyService.Seed(DefaultMapping.IpnProperty!, "R-10K-0402");
            _propertyService.Seed("Revision", "C");
            _client.PartToReturn = SamplePart;
            _pair = VmFactory.Create(
                _client, _propertyService,
                createPartValidator: _createPartValidator,
                dispatcher: dispatcher);
            _vm = _pair.ViewModel;
            await _vm.FetchPartAsync();

            _client.ThrowOnUpdate = new System.Net.Http.HttpRequestException("500");
            dispatcher.DeferRun = true;
            var push = _vm.PushRevisionToInventreeAsync();
            Assert.That(dispatcher.QueuedCount, Is.EqualTo(1),
                "the failing push's commit is parked on the STA queue");

            // Delivered document switch — the new document's pane state wins.
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _pair.UpdateDocument();

            dispatcher.DeferRun = false;
            dispatcher.RunAll();
            await push;

            Assert.That(_vm.StatusSeverity, Is.Not.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Not.Contain("Error").IgnoreCase,
                "the old document's failed push must not overwrite the new pane's status");
        }

        // ── PushImage ─────────────────────────────────────────────────────────

        [Test]
        public async Task PushImage_WhenNoPartFetched_DoesNotCallUpload()
        {
            CreateVm();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_client.LastUploadedPk, Is.EqualTo(0));
        }

        [Test]
        public async Task PushImage_CallsUploadWithCorrectPk()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_client.LastUploadedPk, Is.EqualTo(42));
        }

        [Test]
        public async Task PushImage_CallsUploadWithNonEmptyPngData()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_client.LastUploadedImageData, Is.Not.Null.And.Not.Empty);
            // PNG magic bytes
            Assert.That(_client.LastUploadedImageData![0], Is.EqualTo(137));
            Assert.That(_client.LastUploadedImageData![1], Is.EqualTo(80));
        }

        [Test]
        public async Task PushImage_OnSuccess_StatusText_ShowsSuccess()
        {
            _client.PartToReturn = SamplePart;
            _client.PartByPkToReturn = new InventreePart
            {
                Pk = SamplePart.Pk,
                ThumbnailUrl = "/media/test.png",
            };
            _client.ThumbnailBytesToReturn = new byte[] { 1, 2, 3 };
            CreateVm();
            await _vm.FetchPartAsync();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_vm.StatusText, Does.Contain("Image pushed to InvenTree."));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
        }

        [Test]
        public async Task PushImage_UploadRetrySucceedsWithPreviewWarning_ResolvesUploadError()
        {
            await FetchSamplePart();
            using var image = new Bitmap(2, 2);
            _client.ThrowOnUpload = new InvalidOperationException("Upload failed");
            await _vm.PushImageAsync(image);
            _client.ThrowOnUpload = null;

            await _vm.PushImageAsync(image);

            Assert.That(_vm.StatusToolTip, Is.Null);
        }

        [Test]
        public async Task PushImage_WhenDownloadFails_StatusText_ShowsWarning()
        {
            _client.PartToReturn = SamplePart;
            _client.PartByPkToReturn = new InventreePart
            {
                Pk = SamplePart.Pk,
                ThumbnailUrl = "/media/test.png",
            };
            _client.ThrowOnDownload = new Exception("download failed");
            CreateVm();
            await _vm.FetchPartAsync();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_vm.StatusText, Does.Contain("could not be refreshed").IgnoreCase);
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public async Task PushImage_OnUploadError_StatusText_ShowsError()
        {
            _client.PartToReturn = SamplePart;
            _client.ThrowOnUpload = new System.Net.Http.HttpRequestException("upload failed");
            CreateVm();
            await _vm.FetchPartAsync();

            using (var img = new Bitmap(100, 100))
                await _vm.PushImageAsync(imageOverride: img);

            Assert.That(_vm.StatusText, Does.Contain("Error").IgnoreCase);
        }

        [Test]
        public async Task PushImage_WhenClientIsNull_DoesNotThrow()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(null, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            using (var img = new Bitmap(100, 100))
                Assert.DoesNotThrowAsync(() => _vm.PushImageAsync(imageOverride: img));
        }

        // ── UpdateClient ──────────────────────────────────────────────────────

        [Test]
        public void UpdateClient_ToNull_FetchEnabled_IsFalse()
        {
            CreateVm();

            _pair.UpdateClient(null);

            Assert.That(_vm.FetchEnabled, Is.False);
        }

        [Test]
        public void UpdateClient_ToNull_StatusText_ShowsConfigureMessage()
        {
            CreateVm();

            _pair.UpdateClient(null);

            Assert.That(_vm.StatusText,
                Does.Contain("Settings").IgnoreCase
                .Or.Contain("configured").IgnoreCase);
        }

        [Test]
        public void UpdateClient_ToNewClient_FetchEnabled_IsTrue()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(null, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(_vm.FetchEnabled, Is.True);
        }

        [Test]
        public void UpdateClient_ToNewClient_UnlinkedDocument_FetchDisabled()
        {
            // UNLINKED: no IPN, no PK — Load Properties should stay disabled.
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", string.Empty);
            _pair = VmFactory.Create(null, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.CreatePartEnabled, Is.True);
        }

        // ── BOM Compare state ──────────────────────────────────────────────────

        private TaskPaneViewModel CreateVmWithConfig(StubConfigProvider configProvider)
        {
            _pair = VmFactory.Create(_client, _propertyService,
                configProvider: configProvider, createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        [Test]
        public void CreateBomCompareReadinessCheck_NoBomService_ReturnsNull()
        {
            CreateVm();

            Assert.That(_vm.CreateBomCompareReadinessCheck(), Is.Null);
        }

        [Test]
        public async Task CreateBomCompareReadinessCheck_AfterKeywordResaved_UsesLatestKeyword()
        {
            var bomService = new StubAssemblyBomService { HasBomTableResult = false };
            var configProvider = new StubConfigProvider();
            _vm = CreateVmWithConfig(configProvider);
            _vm.UpdateBomState(bomService);

            var first = _vm.CreateBomCompareReadinessCheck();
            Assert.That(first, Is.Not.Null);
            await first!.CheckAsync();
            Assert.That(bomService.LastKeywordUsed, Is.EqualTo("inventree"));

            configProvider.Config!.BomKeyword = "mycompany";

            var second = _vm.CreateBomCompareReadinessCheck();
            Assert.That(second, Is.Not.Null);
            await second!.CheckAsync();
            Assert.That(bomService.LastKeywordUsed, Is.EqualTo("mycompany"));
        }

        [Test]
        public void BomKeyword_NoConfigProvider_DefaultsToInventree()
        {
            CreateVm();

            Assert.That(_vm.BomKeyword, Is.EqualTo("inventree"));
        }

        [Test]
        public void BomKeyword_SavedKeyword_ReturnsSavedKeyword()
        {
            var configProvider = new StubConfigProvider();
            configProvider.Config!.BomKeyword = "mycompany";
            _vm = CreateVmWithConfig(configProvider);

            Assert.That(_vm.BomKeyword, Is.EqualTo("mycompany"));
        }

        [Test]
        public void GetBomTableName_UsesSavedKeyword()
        {
            var bomService = new StubAssemblyBomService();
            var configProvider = new StubConfigProvider();
            configProvider.Config!.BomKeyword = "mycompany";
            _vm = CreateVmWithConfig(configProvider);
            _vm.UpdateBomState(bomService);

            _vm.GetBomTableName();

            Assert.That(bomService.LastKeywordUsed, Is.EqualTo("mycompany"));
        }

        [Test]
        public void GetBomTableName_NoBomService_ReturnsNull()
        {
            CreateVm();

            Assert.That(_vm.GetBomTableName(), Is.Null);
        }

        // ── Mapping schema check ───────────────────────────────────────────────────

        [Test]
        public void OnInitialisation_MappingSchemaMatches_NoWarning()
        {
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion }
            };
            _propertyService.Seed("PartNo", "");
            _pair = VmFactory.Create(_client, _propertyService, provider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void OnInitialisation_MappingSchemaNeedsUpgrade_SetsWarningStatus()
        {
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            };
            _propertyService.Seed("PartNo", "");
            _pair = VmFactory.Create(_client, _propertyService, provider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("out of date"));
        }

        [Test]
        public void OnInitialisation_MappingSchemaNewer_SetsWarningStatusWithUpgradePrompt()
        {
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = MappingSchemaVersions.Newer }
            };
            _propertyService.Seed("PartNo", "");
            _pair = VmFactory.Create(_client, _propertyService, provider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("newer").IgnoreCase);
            Assert.That(_vm.StatusText, Does.Contain("add-in").IgnoreCase);
        }

        [Test]
        public void UpdateDocument_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(ipn: "R-10K-0402");

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateDocument_NoDocument_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(docType: DocumentType.Unknown);

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateDocument_Unlinked_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(ipn: string.Empty, pk: string.Empty);

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateDocument_Drawing_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(docType: DocumentType.Drawing);

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateDocument_LinkedByPk_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(ipn: string.Empty, pk: "12345");

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateClient_WithNeedsUpgradeMapping_SetsWarningStatus()
        {
            _vm = CreateVmWithMapping(ipn: string.Empty, pk: string.Empty, client: null);

            _pair.UpdateClient(new StubInventreeClient());

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateMapping_SchemaNeedsUpgrade_SetsWarningStatus()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("out of date"));
        }

        [Test]
        public void UpdateMapping_SchemaNeedsUpgrade_DisablesFetch()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.FetchEnabled, Is.False);
        }

        [Test]
        public void UpdateMapping_SchemaNewer_ShowsUpgradePrompt()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = MappingSchemaVersions.Newer }
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("newer").IgnoreCase);
            Assert.That(_vm.StatusText, Does.Contain("add-in").IgnoreCase);
        }

        [Test]
        public void UpdateMapping_SchemaNewer_DisablesFetchAndWrites()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = MappingSchemaVersions.Newer }
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.CreatePartEnabled, Is.False);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public void UpdateMapping_SchemaInvalid_SetsErrorStatus()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Contain("Invalid").IgnoreCase);
        }

        [Test]
        public void UpdateMapping_InvalidMappingBecomesHealthy_ResolvesMappingError()
        {
            CreateVm();
            _pair.UpdateMapping(new StubPropertyMappingProvider { Health = MappingHealth.Invalid });

            _pair.UpdateMapping(new StubPropertyMappingProvider());

            Assert.That((_vm.StatusText, _vm.StatusSeverity),
                Is.EqualTo((string.Empty, StatusSeverity.None)));
        }

        [Test]
        public void UpdateMapping_SchemaInvalid_DisablesAllActions()
        {
            CreateVm();
            var provider = new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            };

            _pair.UpdateMapping(provider);

            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.CreatePartEnabled, Is.False);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public async Task UpdateMapping_SchemaInvalid_WhenSessionExists_PushRevisionVisible_IsFalse()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.UpdateMapping(new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            });

            Assert.That(_vm.PushRevisionVisible, Is.False);
        }

        [Test]
        public async Task UpdateMapping_SchemaHealthy_WithSession_KeepsPartSyncActions()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _pair.UpdateMapping(new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion }
            });

            Assert.That(_vm.ApplyEnabled, Is.True);
            Assert.That(_vm.PushNameEnabled, Is.True);
            Assert.That(_vm.PushNotesEnabled, Is.True);
            Assert.That(_vm.PushDescriptionEnabled, Is.True);
            Assert.That(_vm.PushImageVisible, Is.True);
            Assert.That(_vm.BomButtonEnabled, Is.False);
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public async Task UpdateMapping_NeedsUpgradeAfterFailedPush_SuppressedHealthWarningListedInToolTip()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();

            _pair.UpdateMapping(new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            });

            Assert.That(_vm.StatusText, Does.Contain("Name write failed"));
            Assert.That(_vm.StatusToolTip, Does.Contain("out of date"));
        }

        [Test]
        public async Task UpdateMapping_NeedsUpgradeAfterFailedPush_HealthWarningReemergesWhenActionErrorDecays()
        {
            await FetchSamplePart();
            _client.ThrowOnUpdate = new InvalidOperationException("Name write failed");
            await _vm.PushNameToInvenTreeAsync();
            _pair.UpdateMapping(new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            });
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";

            _pair.UpdateDocument();

            AssertMappingHealthWarning("out of date");
        }

        [Test]
        public void UpdateMapping_SchemaInvalid_StatusToolTipCarriesMappingDetail()
        {
            CreateVm();

            _pair.UpdateMapping(new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            });

            Assert.That(_vm.StatusToolTip, Does.Contain(MappingResult.InvalidMappingHelp));
        }

        [Test]
        public void UpdateMapping_SchemaVersionMatches_ClearsWarning()
        {
            // Start with a mismatch, then update to a matching provider
            var bad = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = "2" }
            };
            _propertyService.Seed("PartNo", "");
            _pair = VmFactory.Create(_client, _propertyService, bad, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            var good = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion }
            };
            _pair.UpdateMapping(good);

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void UpdateMapping_WhenDocumentOpen_RefreshesCurrentProperties()
        {
            // Arrange: document open with default mapping property names
            _propertyService.Seed("PartNo", "R-10K-0402");
            _propertyService.Seed("Description", "Resistor original");
            _propertyService.Seed("Notes", "Old notes");
            _propertyService.Seed("Revision", "A");
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            // Seed renamed properties that the new mapping will point to
            _propertyService.Seed("MyName", "Resistor remapped");
            _propertyService.Seed("MyNotes", "New notes");
            _propertyService.Seed("MyRevision", "B");

            // Act: switch to a provider with different property names
            var remapped = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig
                {
                    SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion,
                    IpnProperty = "PartNo",
                    NameProperty = "MyName",
                    NotesProperty = "MyNotes",
                    RevisionProperty = "MyRevision",
                }
            };
            _pair.UpdateMapping(remapped);

            // Assert: SW property text boxes now reflect the remapped names
            Assert.That(_vm.CurrentName, Is.EqualTo("Resistor remapped"));
            Assert.That(_vm.CurrentNotes, Is.EqualTo("New notes"));
            Assert.That(_vm.CurrentRevision, Is.EqualTo("B"));
        }

        // ── MappingChanged ─────────────────────────────────────────────────────

        [Test]
        public void MappingChanged_RefreshesStatusAndCommandStates()
        {
            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig
                {
                    SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion,
                    IpnProperty = "PartNo",
                    NameProperty = "Description",
                    NotesProperty = "Notes",
                    RevisionProperty = "Revision",
                    DescriptionProperty = "Description Long",
                    PkProperty = "InvenTree PK"
                }
            };
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(_client, _propertyService, provider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));

            provider.Config.SchemaVersion = "2";
            provider.SaveMapping(provider.Config);
            _pair.UpdateMapping(provider);   // the routed equivalent of the host's MappingChanged callback

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("out of date"));
            Assert.That(_vm.FetchEnabled, Is.False);
        }

        [Test]
        public async Task MappingChanged_AfterFetch_ToNewerSchema_DisablesFetchAndWrites()
        {
            _client.PartToReturn = SamplePart;

            var provider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig
                {
                    SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion,
                    IpnProperty = "PartNo",
                    NameProperty = "Description",
                    NotesProperty = "Notes",
                    RevisionProperty = "Revision",
                    DescriptionProperty = "Description Long",
                    PkProperty = "InvenTree PK"
                }
            };
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(_client, _propertyService, provider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ApplyEnabled, Is.True);
            Assert.That(_vm.FetchEnabled, Is.True);

            provider.Config.SchemaVersion = MappingSchemaVersions.Newer;
            provider.SaveMapping(provider.Config);
            _pair.UpdateMapping(provider);   // the routed equivalent of the host's MappingChanged callback

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusText, Does.Contain("newer").IgnoreCase);
            Assert.That(_vm.StatusText, Does.Contain("add-in").IgnoreCase);
            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public void MappingChanged_AfterUpdateMapping_UsesNewProvider()
        {
            _vm = CreateVmWithMapping(ipn: "R-10K-0402");

            var newProvider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = MappingSchemaVersions.Newer }
            };

            _pair.UpdateMapping(newProvider);

            newProvider.Config.SchemaVersion = "2";
            newProvider.SaveMapping(newProvider.Config);
            _pair.UpdateMapping(newProvider);   // file change on the new provider routes through

            Assert.That(_vm.StatusText, Does.Contain("out of date"));
        }

        [Test]
        public void MappingChanged_AfterUpdateMapping_DetachesFromOldProvider()
        {
            var oldProvider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion }
            };
            _propertyService.Seed("PartNo", "R-10K-0402");
            _pair = VmFactory.Create(_client, _propertyService, oldProvider, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;

            // The host's composition: a MappingChangedSubscription re-bound to
            // the current provider on each mapping update routes the file
            // change through the pair.
            IPropertyMappingProvider current = oldProvider;
            MappingChangedSubscription? sub = null;
            MappingChangedSubscription.SubscribeTo(ref sub, current, () => _pair.UpdateMapping(current));

            var newProvider = new StubPropertyMappingProvider
            {
                Config = new PropertyMappingConfig { SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion }
            };
            current = newProvider;
            _pair.UpdateMapping(current);
            MappingChangedSubscription.SubscribeTo(ref sub, current, () => _pair.UpdateMapping(current));

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));

            oldProvider.Config.SchemaVersion = MappingSchemaVersions.Newer;
            oldProvider.SaveMapping(oldProvider.Config);   // fires MappingChanged — old sub is detached

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void MappingChanged_MarshalsThroughTheCapturedSyncContext()
        {
            var stubContext = new StubSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stubContext);
            try
            {
                var provider = new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() };
                var dispatcher = new SynchronizationContextStaDispatcher();
                _pair = VmFactory.Create(_client, _propertyService, provider,
                                            createPartValidator: _createPartValidator,
                                            dispatcher: dispatcher);
                _vm = _pair.ViewModel;

                // The host's composition: MappingChanged → dispatcher.Run → routed update.
                var sub = new MappingChangedSubscription(provider,
                    () => dispatcher.Run(() => _pair.UpdateMapping(provider)));
                sub.Subscribe();

                // A caller on another thread marshals through Send.
                Task.Run(provider.RaiseMappingChanged).Wait();

                Assert.That(stubContext.SendCount, Is.GreaterThan(0));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public void MappingChanged_OnTheCapturedThread_RunsInline()
        {
            // Same-thread callers must not Send: inside a WPF Dispatcher.Invoke
            // the current context is a fresh DispatcherSynchronizationContext
            // wrapper that never reference-equals the captured one — a Send
            // there would marshal into a context whose pump is not running.
            var stubContext = new StubSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stubContext);
            try
            {
                var provider = new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() };
                var dispatcher = new SynchronizationContextStaDispatcher();
                _pair = VmFactory.Create(_client, _propertyService, provider,
                                            createPartValidator: _createPartValidator,
                                            dispatcher: dispatcher);
                _vm = _pair.ViewModel;
                var sub = new MappingChangedSubscription(provider,
                    () => dispatcher.Run(() => _pair.UpdateMapping(provider)));
                sub.Subscribe();

                // Simulate Dispatcher.Invoke: the same thread now runs under a
                // different SynchronizationContext instance than the captured one.
                SynchronizationContext.SetSynchronizationContext(new StubSynchronizationContext());

                provider.RaiseMappingChanged();

                Assert.That(stubContext.SendCount, Is.EqualTo(0));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        // ── Task 4-B: Info panel display properties ────────────────────────────

        [Test]
        public async Task AfterFetch_InStockDisplay_IsPopulated()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, InStock = 15.5m };
            CreateVm();
            await _vm.FetchPartAsync();
            Assert.That(_vm.InStockDisplay, Is.EqualTo("15.5"));
        }

        [Test]
        public async Task AfterFetch_OrderingDisplay_IsPopulated()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ordering = 100m };
            CreateVm();
            await _vm.FetchPartAsync();
            Assert.That(_vm.OrderingDisplay, Is.EqualTo("100"));
        }

        [Test]
        public void BeforeFetch_FlagDisplays_AreEmpty()
        {
            CreateVm();
            Assert.That(_vm.ActiveDisplay, Is.Empty);
            Assert.That(_vm.AssemblyDisplay, Is.Empty);
            Assert.That(_vm.ComponentDisplay, Is.Empty);
            Assert.That(_vm.PurchaseableDisplay, Is.Empty);
            Assert.That(_vm.SalableDisplay, Is.Empty);
            Assert.That(_vm.TrackableDisplay, Is.Empty);
            Assert.That(_vm.TestableDisplay, Is.Empty);
        }

        [Test]
        public async Task AfterFetch_FlagDisplays_ShowNameAndGlyph()
        {
            _client.PartToReturn = new InventreePart
            {
                Pk = 1,
                Active = true,
                Assembly = true,
                Component = false,
                Purchaseable = true,
                Salable = false,
                Trackable = true,
                Testable = false,
            };
            CreateVm();
            await _vm.FetchPartAsync();

            Assert.That(_vm.ActiveDisplay, Is.EqualTo("Active: \u2713"));
            Assert.That(_vm.AssemblyDisplay, Is.EqualTo("Assembly: \u2713"));
            Assert.That(_vm.ComponentDisplay, Is.EqualTo("Component: \u2717"));
            Assert.That(_vm.PurchaseableDisplay, Is.EqualTo("Purchaseable: \u2713"));
            Assert.That(_vm.SalableDisplay, Is.EqualTo("Salable: \u2717"));
            Assert.That(_vm.TrackableDisplay, Is.EqualTo("Trackable: \u2713"));
            Assert.That(_vm.TestableDisplay, Is.EqualTo("Testable: \u2717"));
        }

        [Test]
        public async Task AfterFetch_FlagValues_MatchFlagValues()
        {
            _client.PartToReturn = new InventreePart
            {
                Pk = 1,
                Active = true,
                Assembly = true,
                Component = false,
                Purchaseable = true,
                Salable = false,
                Trackable = true,
                Testable = false,
            };
            CreateVm();
            await _vm.FetchPartAsync();

            Assert.That(_vm.ActiveValue, Is.True);
            Assert.That(_vm.AssemblyValue, Is.True);
            Assert.That(_vm.ComponentValue, Is.False);
            Assert.That(_vm.PurchaseableValue, Is.True);
            Assert.That(_vm.SalableValue, Is.False);
            Assert.That(_vm.TrackableValue, Is.True);
            Assert.That(_vm.TestableValue, Is.False);
        }

        [Test]
        public async Task AfterFetch_FlagDisplays_WhenActiveFalse_ShowsXGlyph()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Active = false };
            CreateVm();
            await _vm.FetchPartAsync();
            Assert.That(_vm.ActiveDisplay, Is.EqualTo("Active: \u2717"));
            Assert.That(_vm.ActiveValue, Is.False);
        }

        [Test]
        public async Task AfterFetchThenClear_FlagDisplays_AreEmpty()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Active = true };
            CreateVm();
            await _vm.FetchPartAsync();
            _pair.CloseDocument();
            Assert.That(_vm.ActiveDisplay, Is.Empty);
            Assert.That(_vm.ActiveValue, Is.Null);
        }

        [Test]
        public async Task AfterFetchThenClear_InStockDisplay_IsEmpty()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, InStock = 5m };
            CreateVm();
            await _vm.FetchPartAsync();
            _pair.CloseDocument();
            Assert.That(_vm.InStockDisplay, Is.Empty);
        }

        // ── Task 12: Property Validation ───────────────────────────────────────

        [Test]
        public async Task ApplyNameToDocument_WhenPropertyMissingAndUserCancels_DoesNotWrite()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            // "Description" (the NameProperty default) is NOT seeded — PropertyExists returns false
            _client.PartToReturn = SamplePart;
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => false;   // simulate Cancel

            _vm.ApplyNameToDocument();

            Assert.That(_propertyService.WrittenNames,
                Does.Not.Contain("Description"));
        }

        [Test]
        public async Task ApplyNameToDocument_WhenPropertyMissingAndNoDelegateWired_DoesNotWrite()
        {
            // Default-deny: with no confirmation delegate attached, a missing
            // mapped property must never be created implicitly.
            _propertyService.Seed("PartNo", "R-10K-0402");
            _client.PartToReturn = SamplePart;
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
            await _vm.FetchPartAsync();

            await _vm.ApplyNameToDocument();

            Assert.That(_propertyService.WrittenNames,
                Does.Not.Contain("Description"));
        }

        [Test]
        public async Task ApplyNameToDocument_WhenPropertyMissingAndUserConfirms_Writes()
        {
            _propertyService.Seed("PartNo", "R-10K-0402");
            // "Description" (the NameProperty default) is NOT seeded — PropertyExists returns false
            _client.PartToReturn = SamplePart;
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
            await _vm.FetchPartAsync();

            _vm.ConfirmMissingProperties = _ => true;    // simulate Write Anyway

            _vm.ApplyNameToDocument();

            Assert.That(_propertyService.WrittenNames,
                Contains.Item("Description"));
        }

        // ── FetchPartAsync — duplicate IPN handling ───────────────────────────────────

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_NoRevMatch_SetsErrorStatus()
        {
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "C" },
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText, Does.Contain("none match").IgnoreCase);
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_MultipleRevMatch_SetsErrorStatus()
        {
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "B" },
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" },
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText, Does.Contain("Resolve duplicates").IgnoreCase);
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_UserConfirms_AppliesPart()
        {
            var matched = new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B", Name = "Panel" };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");
            _vm.ConfirmDuplicateIpn = (_, __) => true;

            await _vm.FetchPartAsync();

            Assert.That(_vm.CurrentInvenTreePk, Is.EqualTo(11));
            Assert.That(_vm.NamePreview, Is.EqualTo("Panel"));
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_UserCancels_DoesNotApply()
        {
            var matched = new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B", Name = "Panel" };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");
            _vm.ConfirmDuplicateIpn = (_, __) => false;

            await _vm.FetchPartAsync();

            Assert.That(_vm.CurrentInvenTreePk, Is.EqualTo(0));
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_NoDelegateWired_DoesNotApply()
        {
            // Default-deny: a host that never attached the confirmation
            // delegate must not load the matched part.
            var matched = new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B", Name = "Panel" };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");

            await _vm.FetchPartAsync();

            Assert.That(_vm.CurrentInvenTreePk, Is.EqualTo(0));
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_ThumbnailUrl_DownloadsAndSetsThumbnail()
        {
            var matched = new InventreePart
            {
                Pk = 11,
                Ipn = "PART-001",
                Revision = "B",
                Name = "Panel",
                ThumbnailUrl = "/media/panel.png",
            };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _client.ThumbnailBytesToReturn = new byte[] { 1, 2, 3 };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");
            _vm.ConfirmDuplicateIpn = (_, __) => true;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailBytes, Is.EqualTo(new byte[] { 1, 2, 3 }));
            Assert.That(_client.DownloadImageCallCount, Is.EqualTo(1));
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_NoThumbnailUrl_ThumbnailBytesNull()
        {
            var matched = new InventreePart
            {
                Pk = 11,
                Ipn = "PART-001",
                Revision = "B",
                Name = "Panel",
            };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");
            _vm.ConfirmDuplicateIpn = (_, __) => true;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailBytes, Is.Null);
        }

        [Test]
        public async Task FetchPartAsync_DuplicateIpn_OneRevMatch_DownloadFails_ThumbnailBytesNullAndNoException()
        {
            var matched = new InventreePart
            {
                Pk = 11,
                Ipn = "PART-001",
                Revision = "B",
                Name = "Panel",
                ThumbnailUrl = "/media/panel.png",
            };
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                matched,
            };
            _client.ThumbnailBytesToReturn = new byte[] { 1, 2, 3 };
            _client.ThrowOnDownload = new System.Net.Http.HttpRequestException("network error");
            _propertyService.Seed("Revision", "B");
            CreateVm("PART-001");
            _vm.ConfirmDuplicateIpn = (_, __) => true;

            Assert.DoesNotThrowAsync(async () => await _vm.FetchPartAsync());
            Assert.That(_vm.ThumbnailBytes, Is.Null);
        }

        // ── Part link from thumbnail ───────────────────────────────────────────

        [Test]
        public void PartLinkEnabled_BeforeFetch_IsFalse()
        {
            CreateVm();

            Assert.That(_vm.PartLinkEnabled, Is.False);
        }

        [Test]
        public async Task PartLinkEnabled_AfterSuccessfulFetch_IsTrue()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();

            await _vm.FetchPartAsync();

            Assert.That(_vm.PartLinkEnabled, Is.True);
        }

        [Test]
        public void OpenPartInBrowser_WhenNoPartFetched_DoesNotOpenUrl()
        {
            CreateVm();
            string? openedUrl = null;
            _vm.OpenBrowserUrl = url => openedUrl = url?.ToString();

            _vm.OpenPartInBrowser();

            Assert.That(openedUrl, Is.Null);
        }

        [Test]
        public async Task OpenPartInBrowser_AfterSuccessfulFetch_OpensCorrectUrl()
        {
            await FetchSamplePart(new Uri("http://inventree.example.com/part/42/"));

            string? openedUrl = null;
            _vm.OpenBrowserUrl = url => openedUrl = url?.ToString();
            _vm.OpenPartInBrowser();

            Assert.That(openedUrl, Is.EqualTo("http://inventree.example.com/part/42/"));
        }

        [Test]
        public async Task OpenPartInBrowser_AfterSuccessfulFetch_PassesPartPkToClient()
        {
            await FetchSamplePart(new Uri("http://inventree.example.com/part/42/"));

            _vm.OpenBrowserUrl = _ => { };
            _vm.OpenPartInBrowser();

            Assert.That(_client.LastGetPartWebUrlPk, Is.EqualTo(42));
        }

        [Test]
        public async Task OpenPartInBrowser_WhenClientReturnsNull_DoesNotOpenUrl()
        {
            await FetchSamplePart(null);

            string? openedUrl = null;
            _vm.OpenBrowserUrl = url => openedUrl = url?.ToString();
            _vm.OpenPartInBrowser();

            Assert.That(openedUrl, Is.Null);
        }

        // ── Task-method exception guards ────────────────────────────────────
        // The Task Pane buttons discard these Tasks (_ = call sites in
        // TaskPaneView.xaml.cs) — a throw inside must surface as status text,
        // never as an unobserved faulted Task.

        [Test]
        public async Task FetchPartAsync_PropertyReadThrows_CompletesWithErrorStatus()
        {
            CreateVm();
            // Set after Create — the fixture's own UpdateDocument reads properties.
            _propertyService.ThrowOnGetCustomProperty = new Exception("read exploded");

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Contain("read exploded"));
        }

        [Test]
        public async Task ApplyNameToDocument_PropertyWriteThrows_CompletesWithErrorStatus()
        {
            _client.PartToReturn = SamplePart;
            _propertyService.Seed(DefaultMapping.NameProperty!, "old");
            CreateVm();
            await _vm.FetchPartAsync();

            _propertyService.OnSetCustomProperty = (_, __) => throw new Exception("write exploded");

            await _vm.ApplyNameToDocument();

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Contain("write exploded"));
        }

        [Test]
        public async Task PushRevisionToInventreeAsync_PropertyReadThrows_CompletesWithErrorStatus()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();

            _propertyService.ThrowOnGetCustomProperty = new Exception("read exploded");

            await _vm.PushRevisionToInventreeAsync();

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Contain("read exploded"));
        }

        [Test]
        public async Task PushImageAsync_CaptureThrows_CompletesWithErrorStatus()
        {
            _client.PartToReturn = SamplePart;
            CreateVm();
            await _vm.FetchPartAsync();
            _vm.CaptureImageForPush = () => throw new Exception("capture exploded");

            await _vm.PushImageAsync();

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(_vm.StatusText, Does.Contain("capture exploded"));
        }
    }

    /// <summary>Stub client that throws on GetPartByIpnAsync — used to test the fetch error path.</summary>
    internal sealed class ThrowingStubClient : IInventreeClient
    {
        public Task<InventreePart?> GetPartByIpnAsync(string ipn)
            => throw new System.Net.Http.HttpRequestException("simulated network error");

        public Task UpdatePartRevisionAsync(int pk, string revision)
            => Task.CompletedTask;

        public Task UpdatePartNameAsync(int pk, string name)
            => Task.CompletedTask;

        public Task UpdatePartNotesAsync(int pk, string notes)
            => Task.CompletedTask;

        public Task<string> GetPartNotesAsync(int pk)
            => throw new System.Net.Http.HttpRequestException("simulated network error");

        public Task UpdatePartDescriptionAsync(int pk, string description)
            => Task.CompletedTask;

        public Task UploadPartImageAsync(int pk, byte[] pngData)
            => Task.CompletedTask;

        public Task<byte[]?> DownloadImageAsync(string url)
            => Task.FromResult<byte[]?>(null);

        public Task<InventreeServerInfo> GetServerInfoAsync()
            => Task.FromResult(new InventreeServerInfo());

        public Task<System.Collections.Generic.IReadOnlyList<InventreeCategory>> GetCategoriesAsync(int? parentId)
            => Task.FromResult<System.Collections.Generic.IReadOnlyList<InventreeCategory>>(
                new System.Collections.Generic.List<InventreeCategory>());

        public Task<int> CreatePartAsync(int categoryPk, string name, string? ipn = null, PartCreationFlags? flags = null)
            => Task.FromResult(0);

        public Task<InventreePart?> GetPartByPkAsync(int pk)
            => Task.FromResult<InventreePart?>(null);

        public Task<System.Collections.Generic.IReadOnlyList<SwInventreeAddin.Bom.InventreeBomLine>> GetBomAsync(int assemblyPk)
            => Task.FromResult<System.Collections.Generic.IReadOnlyList<SwInventreeAddin.Bom.InventreeBomLine>>(
                new System.Collections.Generic.List<SwInventreeAddin.Bom.InventreeBomLine>());

        public Task<int> CreateBomLineAsync(int assemblyPk, int subPartPk, SwInventreeAddin.Bom.BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
            => Task.FromResult(0);

        public Task UpdateBomLineAsync(int bomLinePk, SwInventreeAddin.Bom.BomQuantity quantity,
            string reference, string note, bool consumable, bool optional)
            => Task.CompletedTask;

        public Task<System.Collections.Generic.IReadOnlyList<InventreePart>> GetPartsByIpnAsync(string ipn)
            => throw new System.Net.Http.HttpRequestException("simulated network error");

        public Uri? GetPartWebUrl(int pk)
            => null;
    }
}

// ── Document-type awareness tests ──────────────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using SwInventreeAddin.SolidWorks;

    [TestFixture]
    public class DocumentTypeAwarenessTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;
        private TaskPaneViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            // Seed a part number so the drawing block is the only thing preventing load
            _propertyService.Seed("PartNo", "DRW-001");
        }

        private void CreateVm()
        {
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
        }

        [Test]
        public void DrawingDocument_UpdateDocument_ClearsPanel()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            CreateVm();

            // PartNumber should be empty — panel should be in cleared state
            Assert.That(_vm.PartNumber, Is.Empty);
            Assert.That(_vm.PropertiesSectionVisible, Is.False);
        }

        [Test]
        public void DrawingDocument_UpdateDocument_ShowsWarningStatus()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            CreateVm();

            Assert.That(_vm.StatusText, Does.Contain("Drawings").IgnoreCase);
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public void PartDocument_UpdateDocument_LoadsNormally()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Part;
            CreateVm();

            Assert.That(_vm.PartNumber, Is.EqualTo("DRW-001"));
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public void AssemblyDocument_UpdateDocument_LoadsNormally()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm();

            Assert.That(_vm.PartNumber, Is.EqualTo("DRW-001"));
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public void SwitchingFromDrawingToPart_LoadsNormally()
        {
            // Start as drawing — panel should be blocked
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            CreateVm();
            Assert.That(_vm.PartNumber, Is.Empty);

            // Switch to part — panel should load correctly
            _propertyService.DocumentTypeToReturn = DocumentType.Part;
            _pair.UpdateDocument();

            Assert.That(_vm.PartNumber, Is.EqualTo("DRW-001"));
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }
    }
}

// ── Bidirectional property push tests ──────────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using System.Threading.Tasks;

    [TestFixture]
    public class BidirectionalPropertyTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;
        private TaskPaneViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            _propertyService.Seed("PartNo", "ABC-001");

            _client.PartToReturn = new InventreePart
            {
                Pk = 42,
                Ipn = "ABC-001",
                Name = "Widget",
                Notes = "Some notes",
                Revision = "A"
            };

            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
        }

        // ── NotesMatch ─────────────────────────────────────────────────────────

        [Test]
        public async Task NotesMatch_WhenOnlyLineEndingsAndTrailingSpacesDiffer_IsTrue()
        {
            _client.PartToReturn!.Notes = "Line one\nLine two";
            _propertyService.Seed("Notes", "Line one  \r\nLine two");
            await _vm.FetchPartAsync();

            Assert.That(_vm.NotesMatch, Is.True);
        }

        [Test]
        public async Task NotesMatch_WhenLineTextDiffers_IsFalse()
        {
            _client.PartToReturn!.Notes = "Line one\nLine two";
            _propertyService.Seed("Notes", "Line one\r\nLine 2");
            await _vm.FetchPartAsync();

            Assert.That(_vm.NotesMatch, Is.False);
        }

        // ── RevisionMatch ──────────────────────────────────────────────────────

        [Test]
        public async Task RevisionMatch_WhenEqual_IsTrue()
        {
            _propertyService.Seed("Revision", "A");
            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionMatch, Is.True);
        }

        [Test]
        public async Task RevisionMatch_WhenDifferent_IsFalse()
        {
            _propertyService.Seed("Revision", "B");
            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionMatch, Is.False);
        }

        [Test]
        public async Task RevisionMatch_WhenCaseDiffers_IsTrue()
        {
            _propertyService.Seed("Revision", "a");
            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionMatch, Is.True);
        }

        [Test]
        public async Task RevisionMatch_WhenWhitespacePadded_IsTrue()
        {
            _propertyService.Seed("Revision", " A ");
            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionMatch, Is.True);
        }

        [Test]
        public async Task RevisionMatch_WhenBothBlank_IsTrue()
        {
            _client.PartToReturn = new InventreePart
            {
                Pk = 42,
                Ipn = "ABC-001",
                Name = "Widget",
                Revision = ""
            };
            await _vm.FetchPartAsync();

            Assert.That(_vm.RevisionMatch, Is.True);
        }

        // ── PushNameEnabled ────────────────────────────────────────────────────

        [Test]
        public async Task PushNameEnabled_WhenPartLoaded_IsTrue()
        {
            await _vm.FetchPartAsync();

            Assert.That(_vm.PushNameEnabled, Is.True);
        }

        // ── PushNameToInvenTreeAsync ───────────────────────────────────────────

        [Test]
        public async Task PushName_CallsClientWithSwValue()
        {

            _propertyService.Seed("Description", "My Part Name");
            await _vm.FetchPartAsync();

            await _vm.PushNameToInvenTreeAsync();

            Assert.That(_client.LastPushedName, Is.EqualTo("My Part Name"));
        }

        // ── PushNotesToInvenTreeAsync ──────────────────────────────────────────

        [Test]
        public async Task PushNotes_CallsClientWithSwValue()
        {
            _propertyService.Seed("Notes", "Custom notes here");
            await _vm.FetchPartAsync();

            await _vm.PushNotesToInvenTreeAsync();

            Assert.That(_client.LastPushedNotes, Is.EqualTo("Custom notes here"));
        }
    }
}

// ── Thumbnail tests ────────────────────────────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using System.Threading.Tasks;

    [TestFixture]
    public class ThumbnailTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;
        private TaskPaneViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            _propertyService.Seed("PartNo", "TEST-001");

            _client.PartToReturn = new InventreePart
            {
                Pk = 7,
                Ipn = "TEST-001",
                Name = "Widget",
                Notes = string.Empty,
                Revision = "A",
                ThumbnailUrl = "/media/thumbnails/widget.png"
            };

            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
        }

        [Test]
        public async Task ThumbnailBytes_AfterFetch_WhenClientReturnsBytes_IsSet()
        {
            var fakeBytes = new byte[] { 1, 2, 3 };
            _client.ThumbnailBytesToReturn = fakeBytes;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailBytes, Is.EqualTo(fakeBytes));
        }

        [Test]
        public async Task ThumbnailBytes_AfterFetch_WhenClientReturnsNull_IsNull()
        {
            _client.ThumbnailBytesToReturn = null;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailBytes, Is.Null);
        }

        [Test]
        public async Task ThumbnailBytes_AfterReset_IsNull()
        {
            _client.ThumbnailBytesToReturn = new byte[] { 9, 8, 7 };
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.ThumbnailBytes, Is.Null);
        }

        [Test]
        public async Task ThumbnailBytes_WhenPartHasNoThumbnailUrl_DownloadNotCalled()
        {
            _client.PartToReturn!.ThumbnailUrl = null;

            await _vm.FetchPartAsync();

            Assert.That(_client.DownloadImageCallCount, Is.Zero);
        }

        [Test]
        public async Task ThumbnailBytes_WhenDownloadThrows_IsNullAndNoException()
        {
            _client.ThrowOnDownload = new System.Net.Http.HttpRequestException("network error");

            // Should complete without throwing and leave ThumbnailBytes null
            Assert.DoesNotThrowAsync(async () => await _vm.FetchPartAsync());
            Assert.That(_vm.ThumbnailBytes, Is.Null);
        }

        [Test]
        public void ThumbnailPlaceholderVisible_OnInitialisation_IsFalse()
        {
            Assert.That(_vm.ThumbnailPlaceholderVisible, Is.False);
        }

        [Test]
        public async Task ThumbnailPlaceholderVisible_AfterFetch_WithThumbnail_IsFalse()
        {
            _client.ThumbnailBytesToReturn = new byte[] { 1, 2, 3 };

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailPlaceholderVisible, Is.False);
        }

        [Test]
        public async Task ThumbnailPlaceholderVisible_AfterFetch_WithNoThumbnail_IsTrue()
        {
            _client.ThumbnailBytesToReturn = null;

            await _vm.FetchPartAsync();

            Assert.That(_vm.ThumbnailPlaceholderVisible, Is.True);
        }

        [Test]
        public async Task ThumbnailPlaceholderVisible_AfterCloseDocument_IsFalse()
        {
            _client.ThumbnailBytesToReturn = new byte[] { 1, 2, 3 };
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.ThumbnailPlaceholderVisible, Is.False);
        }
    }
}

// ============================================================================
// TaskPaneViewModel — CreatePartEnabled + OpenCreatePartWindow
// ============================================================================

namespace SwInventreeAddin.Tests
{
    using SwInventreeAddin.InvenTree;
    using SwInventreeAddin.SolidWorks;
    using SwInventreeAddin.Tests.Stubs;
    using SwInventreeAddin.UI;

    [TestFixture]
    public class TaskPaneViewModelCreatePartTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            // Seed a populated document so UpdateDocument doesn't immediately reset the panel.
            _propertyService.Seed("PartNo", "TST-001");
        }

        private TaskPaneViewModel CreateVm(bool withClient = true)
        {
            _pair = VmFactory.Create(
                withClient ? _client : null,
                _propertyService,

                createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        // ── CreatePartEnabled ────────────────────────────────────────────────

        [Test]
        public void CreatePartEnabled_NoClient_IsFalse()
        {
            var vm = CreateVm(withClient: false);
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void CreatePartEnabled_WithClient_AndEmptyIpn_IsTrue()
        {
            // No IPN on the document — Create should be available.
            _propertyService.Seed("PartNo", string.Empty);
            var vm = CreateVm();
            Assert.That(vm.CreatePartEnabled, Is.True);
        }

        [Test]
        public void CreatePartEnabled_WithNonEmptyIpn_IsFalse()
        {
            // Part already has an IPN — Create would overwrite it.
            var vm = CreateVm();   // SetUp seeds PartNo="TST-001"
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void CreatePartEnabled_DrawingDocument_IsFalse()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            var vm = CreateVm();
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void CreatePartEnabled_UnknownDocument_IsFalse()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.DocumentTypeToReturn = DocumentType.Unknown;
            var vm = CreateVm();
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void UpdateClient_ToNull_DisablesCreatePart()
        {
            // Start with a blank document so CreatePart is initially enabled.
            _propertyService.Seed("PartNo", string.Empty);
            var vm = CreateVm();
            Assert.That(vm.CreatePartEnabled, Is.True);

            _pair.UpdateClient(null);

            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void CloseDocument_WithNoDocument_DisablesCreatePart()
        {
            // Closing the last document represents "no document open" — Create
            // should be disabled even when a client exists, because there is no
            // document to write IPN to.
            _propertyService.Seed("PartNo", string.Empty);
            var vm = CreateVm();
            _pair.CloseDocument();
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void UpdateDocument_BlankPart_KeepsCreatePartEnabled()
        {
            // A document IS open but has no IPN yet — Create should be enabled.
            _propertyService.Seed("PartNo", string.Empty);
            var vm = CreateVm();
            Assert.That(vm.CreatePartEnabled, Is.True);
        }

        // ── OpenCreatePartWindow ─────────────────────────────────────────────

        [Test]
        public void OpenCreatePartWindow_OnPartCreated_PopulatesTaskPane()
        {
            var createdPart = new InventreePart
            {
                Pk = 1,
                Ipn = "R-NEW-001",
                Name = "New Resistor",
                Notes = string.Empty,
                Revision = string.Empty,
            };

            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("Description", string.Empty);
            _client.PartToReturn = createdPart;   // FetchPartAsync looks up by IPN after create
            var vm = CreateVm();
            bool dialogOpened = false;

            vm.OpenCreatePartWindow(createVm =>
            {
                dialogOpened = true;

                // Fire the PartCreated event via its backing field (field-like event).
                var backingField = typeof(CreatePartViewModel)
                    .GetField("PartCreated",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public);
                var handler = backingField?.GetValue(createVm) as
                    System.EventHandler<InventreePart>;
                handler?.Invoke(createVm, createdPart);
            });

            Assert.That(dialogOpened, Is.True);
            Assert.That(vm.PartNumber, Is.EqualTo("R-NEW-001"));
            Assert.That(vm.NamePreview, Is.EqualTo("New Resistor"));
            Assert.That(vm.ApplyEnabled, Is.True);           // fields unlocked via FetchPartAsync
            Assert.That(vm.CreatePartEnabled, Is.False);          // IPN now set — Create disabled
            Assert.That(_propertyService.WrittenNames,
                Does.Contain("InvenTree PK")); // PK written on create
        }

        [Test]
        public void OpenCreatePartWindow_OnPartCreated_PopulatesFlagChips()
        {
            var createdPart = new InventreePart
            {
                Pk = 1,
                Ipn = "R-NEW-001",
                Name = "New Resistor",
                Assembly = true,
                Component = true,
                Purchaseable = true,
                Salable = false,
                Trackable = true,
                Testable = false,
            };

            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("Description", string.Empty);
            _client.PartToReturn = createdPart;
            var vm = CreateVm();

            vm.OpenCreatePartWindow(createVm =>
            {
                var backingField = typeof(CreatePartViewModel)
                    .GetField("PartCreated",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public);
                var handler = backingField?.GetValue(createVm) as
                    System.EventHandler<InventreePart>;
                handler?.Invoke(createVm, createdPart);
            });

            Assert.That(vm.ActiveDisplay, Is.EqualTo("Active: \u2717")); // Active defaults to false
            Assert.That(vm.AssemblyDisplay, Is.EqualTo("Assembly: \u2713"));
            Assert.That(vm.ComponentDisplay, Is.EqualTo("Component: \u2713"));
            Assert.That(vm.PurchaseableDisplay, Is.EqualTo("Purchaseable: \u2713"));
            Assert.That(vm.SalableDisplay, Is.EqualTo("Salable: \u2717"));
            Assert.That(vm.TrackableDisplay, Is.EqualTo("Trackable: \u2713"));
            Assert.That(vm.TestableDisplay, Is.EqualTo("Testable: \u2717"));
        }

        [Test]
        public void OpenCreatePartWindow_NullClient_DoesNotOpenDialog()
        {
            int callCount = 0;
            var vm = CreateVm(withClient: false);
            vm.OpenCreatePartWindow(_ => callCount++);
            Assert.That(callCount, Is.EqualTo(0));
        }

        [Test]
        public void OpenCreatePartWindow_UnknownDocument_DoesNotOpenDialog()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Unknown;
            int callCount = 0;
            var vm = CreateVm();
            vm.OpenCreatePartWindow(_ => callCount++);
            Assert.That(callCount, Is.EqualTo(0));
        }

        [Test]
        public void OpenCreatePartWindow_DrawingDocument_DoesNotOpenDialog()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            int callCount = 0;
            var vm = CreateVm();
            vm.OpenCreatePartWindow(_ => callCount++);
            Assert.That(callCount, Is.EqualTo(0));
        }

        [Test]
        public void OpenCreatePartWindow_WhenCheckboxToggled_SavesPreference()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("Description", string.Empty);

            var configProvider = new StubConfigProvider();
            var pair = VmFactory.Create(_client, _propertyService, null, configProvider, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;
            vm.WaitForServerAssignedIpn = true;

            bool dialogOpened = false;
            vm.OpenCreatePartWindow(createVm =>
            {
                dialogOpened = true;
                createVm.WaitForServerAssignedIpn = false;
            });

            Assert.That(dialogOpened, Is.True);
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);
            Assert.That(configProvider.LastSavedConfig, Is.Not.Null);
            Assert.That(configProvider.LastSavedConfig!.WaitForServerAssignedIpn, Is.False);
        }
    }
}

// ── BOM visibility tests ────────────────────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using SwInventreeAddin.InvenTree;
    using SwInventreeAddin.SolidWorks;

    [TestFixture]
    public class BomVisibilityTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;
        private TaskPaneViewModel _vm;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
        }

        private static PropertyMappingConfig DefaultMapping => PropertyMappingConfig.WithDefaults();

        private void CreateVm(string seedIpn = "ASSY-001", string? pk = null)
        {
            _propertyService.Seed(DefaultMapping.IpnProperty!, seedIpn);
            if (pk != null)
                _propertyService.Seed(DefaultMapping.PkProperty!, pk);
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            _vm = _pair.ViewModel;
        }

        // ── BOM visibility ─────────────────────────────────────────────────

        [Test]
        public void BomButtonEnabled_AssemblyWithNoSession_IsFalse()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public async Task BomButtonEnabled_AssemblyAfterFetch_IsTrue()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ipn = "ASSY-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            await _vm.FetchPartAsync();

            Assert.That(_vm.BomButtonEnabled, Is.True);
        }

        [Test]
        public void BomButtonEnabled_PartDocument_IsFalse()
        {
            // StubDocumentPropertyService defaults to DocumentType.Part
            CreateVm("R-10K-0402");

            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public async Task BomButtonEnabled_AfterFetch_RaisesPropertyChanged()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ipn = "ASSY-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            var raised = new List<string>();
            _vm.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            await _vm.FetchPartAsync();

            Assert.That(raised, Does.Contain("BomButtonEnabled"));
        }

        // ── BOM section visible ────────────────────────────────────────────────

        [Test]
        public void BomSectionVisible_UnlinkedAssembly_IsFalse()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm(string.Empty);

            Assert.That(_vm.BomSectionVisible, Is.False);
        }

        [Test]
        public void BomSectionVisible_LinkedAssembly_IsTrue()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            Assert.That(_vm.BomSectionVisible, Is.True);
        }

        [Test]
        public void BomSectionVisible_LinkedByPkOnlyAssembly_IsTrue()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.BomSectionVisible, Is.True);
        }

        [Test]
        public void BomButtonEnabled_LinkedByPkOnlyAssembly_IsFalse()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.BomButtonEnabled, Is.False);
        }

        [Test]
        public void BomSectionVisible_LinkedByPkOnlyPart_IsFalse()
        {
            // StubDocumentPropertyService defaults to DocumentType.Part
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.BomSectionVisible, Is.False);
        }

        // ── PK-only linked state (#222) ────────────────────────────────────

        [Test]
        public void PropertiesSectionVisible_LinkedByPkOnlyPart_IsTrue()
        {
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public void PropertiesSectionVisible_LinkedByPkOnlyAssembly_IsTrue()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public void CurrentPk_LinkedByPkOnly_ShowsStampedPk()
        {
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.CurrentPk, Is.EqualTo("42"));
        }

        [Test]
        public void LinkedByPkOnly_FetchEnabled_ApplyAndApplyPkDisabled()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm(seedIpn: string.Empty, pk: "42");

            Assert.That(_vm.FetchEnabled, Is.True);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.ApplyPkEnabled, Is.False);
        }

        [Test]
        public async Task BomSectionVisible_AssemblyAfterFetch_IsTrue()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ipn = "ASSY-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            await _vm.FetchPartAsync();

            Assert.That(_vm.BomSectionVisible, Is.True);
        }

        [Test]
        public void BomSectionVisible_PartDocument_IsFalse()
        {
            // StubDocumentPropertyService defaults to DocumentType.Part
            CreateVm("R-10K-0402");

            Assert.That(_vm.BomSectionVisible, Is.False);
        }

        [Test]
        public async Task BomSectionVisible_AfterFetch_RaisesPropertyChanged()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ipn = "ASSY-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");

            var raised = new List<string>();
            _vm.PropertyChanged += (s, e) => raised.Add(e.PropertyName);

            await _vm.FetchPartAsync();

            Assert.That(raised, Does.Contain("BomSectionVisible"));
        }

        [Test]
        public async Task BomSectionVisible_AfterCloseDocument_ForAssembly_IsFalse()
        {
            _client.PartToReturn = new InventreePart { Pk = 1, Ipn = "ASSY-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            CreateVm("ASSY-001");
            await _vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(_vm.BomSectionVisible, Is.False);
        }

        [Test]
        public async Task BomButtonEnabled_SwitchToSameStampedAssembly_DisabledUntilFetch()
        {
            // A session fetched for a Part does NOT survive the switch to an
            // Assembly stamped with the same IPN/PK — a document switch drops
            // the session unconditionally (#292). The assembly lands LINKED:
            // the section shows, but Compare BOM stays disabled until a Fetch
            // on the assembly itself.
            _client.PartByPkToReturn = new InventreePart { Pk = 1, Ipn = "SHARED-001" };
            _propertyService.DocumentTypeToReturn = DocumentType.Part;
            CreateVm("SHARED-001", pk: "1");
            await _vm.FetchPartAsync();

            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _pair.UpdateDocument();

            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(_vm.BomSectionVisible, Is.True);
            Assert.That(_vm.BomButtonEnabled, Is.False);

            await _vm.FetchPartAsync();

            Assert.That(_vm.BomButtonEnabled, Is.True);
        }
    }
}

// ── LINKED-by-PK state tests (issue #19) ───────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using SwInventreeAddin.Tests.Stubs;
    using SwInventreeAddin.UI;

    [TestFixture]
    public class LinkedByPkStateTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
        }

        private TaskPaneViewModel CreateVm()
        {
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        // ── UNLINKED (IPN blank, PK blank) ────────────────────────────────────

        [Test]
        public void UpdateDocument_BlankIpn_BlankPk_FetchDisabled()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", string.Empty);

            var vm = CreateVm();

            Assert.That(vm.FetchEnabled, Is.False);
        }

        [Test]
        public void UpdateDocument_BlankIpn_BlankPk_CreateEnabled()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", string.Empty);

            var vm = CreateVm();

            Assert.That(vm.CreatePartEnabled, Is.True);
        }

        // ── LINKED-by-PK (IPN blank, PK present) ─────────────────────────────

        [Test]
        public void UpdateDocument_BlankIpn_PositivePk_FetchEnabled()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", "42");

            var vm = CreateVm();

            Assert.That(vm.FetchEnabled, Is.True);
        }

        [Test]
        public void UpdateDocument_BlankIpn_PositivePk_CreateDisabled()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", "42");

            var vm = CreateVm();

            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        [Test]
        public void UpdateDocument_BlankIpn_ZeroPk_NotLinkedByPk()
        {
            // Zero is not a valid PK — should behave as UNLINKED.
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", "0");

            var vm = CreateVm();

            Assert.That(vm.FetchEnabled, Is.False);
            Assert.That(vm.CreatePartEnabled, Is.True);
        }

        // ── LINKED-by-IPN (IPN present — existing behaviour unchanged) ────────

        [Test]
        public void UpdateDocument_NonBlankIpn_FetchEnabled()
        {
            _propertyService.Seed("PartNo", "TST-001");
            _propertyService.Seed("InvenTree PK", string.Empty);

            var vm = CreateVm();

            Assert.That(vm.FetchEnabled, Is.True);
        }

        [Test]
        public void UpdateDocument_NonBlankIpn_CreateDisabled()
        {
            _propertyService.Seed("PartNo", "TST-001");
            _propertyService.Seed("InvenTree PK", string.Empty);

            var vm = CreateVm();

            Assert.That(vm.CreatePartEnabled, Is.False);
        }
    }
}

// ── Fetch-by-PK tests (issue #20) ──────────────────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using System.Threading.Tasks;
    using SwInventreeAddin.InvenTree;
    using SwInventreeAddin.Tests.Stubs;
    using SwInventreeAddin.UI;

    [TestFixture]
    public class FetchByPkTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            // Seed LINKED-by-PK state: blank IPN + PK present
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", "42");
        }

        private TaskPaneViewModel CreateVm()
        {
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        // ── Fetch uses PK, not IPN ────────────────────────────────────────────

        [Test]
        public async Task FetchPartAsync_LinkedByPk_CallsGetPartByPk()
        {
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "TST-001" };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(42));
        }

        // ── IPN write-back ────────────────────────────────────────────────────

        [Test]
        public async Task FetchPartAsync_LinkedByPk_ServerHasIpn_WritesIpnToDocument()
        {
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "TST-001" };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_propertyService.GetCustomProperty("PartNo"), Is.EqualTo("TST-001"));
        }

        [Test]
        public async Task FetchPartAsync_LinkedByPk_ServerHasNoIpn_DoesNotWriteIpn()
        {
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = string.Empty };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_propertyService.GetCustomProperty("PartNo"), Is.EqualTo(string.Empty));
        }

        // ── POPULATED state ────────────────────────────────────────────────────

        [Test]
        public async Task FetchPartAsync_LinkedByPk_EntersPopulatedState()
        {
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "TST-001", Name = "Widget" };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_LinkedByPk_NoIpnFromServer_EntersPopulatedState()
        {
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = string.Empty, Name = "Widget" };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(vm.ApplyEnabled, Is.True);
        }
    }

    // ── Link Mismatch on PK Fetch (issue #194) ────────────────────────────────

    [TestFixture]
    public class FetchLinkMismatchTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            // LINKED-by-PK with a stamped IPN and Revision to verify against.
            _propertyService.Seed("PartNo", "DOC-001");
            _propertyService.Seed("Revision", "B");
            _propertyService.Seed("InvenTree PK", "42");
        }

        private TaskPaneViewModel CreateVm()
        {
            _pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        [Test]
        public async Task FetchPartAsync_LinkMismatch_IpnDiffers_UserConfirms_EntersPopulatedState()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "RENAMED-001", Revision = "B", Name = "Widget" };
            var vm = CreateVm();
            (string Ipn, string Rev, PartSnapshot Part)? seen = null;
            vm.ConfirmLinkMismatch = (ipn, rev, part) => { seen = (ipn, rev, part); return true; };

            await vm.FetchPartAsync();

            Assert.That(seen, Is.Not.Null);
            Assert.That(seen!.Value.Ipn, Is.EqualTo("DOC-001"));
            Assert.That(seen!.Value.Rev, Is.EqualTo("B"));
            Assert.That(seen!.Value.Part.Pk, Is.EqualTo(_client.PartByPkToReturn.Pk));
            Assert.That(seen!.Value.Part.Ipn, Is.EqualTo(_client.PartByPkToReturn.Ipn));
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_LinkMismatch_UserCancels_StaysLinked()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "RENAMED-001", Revision = "B" };
            var vm = CreateVm();
            vm.ConfirmLinkMismatch = (_, __, ___) => false;

            await vm.FetchPartAsync();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.StatusText, Does.Contain("cancel").IgnoreCase);
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public async Task FetchPartAsync_LinkMismatch_NoDelegateWired_StaysLinked()
        {
            // Default-deny: with no confirmation delegate attached the
            // PK-addressed part must not be loaded over the mismatch.
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "RENAMED-001", Revision = "B" };
            var vm = CreateVm();

            await vm.FetchPartAsync();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task FetchPartAsync_LinkMismatch_UserCancels_DoesNotWriteIpnToDocument()
        {
            // Doc IPN blank → IPN can't be verified; the Revision mismatch still prompts,
            // and Cancel must abort before the PK path's IPN write-back runs.
            _propertyService.Seed("PartNo", string.Empty);
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "RENAMED-001", Revision = "C" };
            var vm = CreateVm();
            vm.ConfirmLinkMismatch = (_, __, ___) => false;

            await vm.FetchPartAsync();

            Assert.That(_propertyService.GetCustomProperty("PartNo"), Is.EqualTo(string.Empty));
            Assert.That(_propertyService.WrittenNames,
                Does.Not.Contain("PartNo"));
        }

        [Test]
        public async Task FetchPartAsync_LinkMismatch_OnlyRevisionDiffers_Prompts()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = "C" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_RevisionSchemesIncomparable_Prompts()
        {
            // Both sides stamped but RevisionComparer can't order them (Ambiguous:
            // "B" is alpha, "1.2" is dot-numeric) — can't prove agreement, so warn.
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = "1.2" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_DocRevisionBlank_NoPrompt()
        {
            _propertyService.Seed("Revision", string.Empty);
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = "C" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_PartRevisionBlank_NoPrompt()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = string.Empty };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_DocIpnBlank_NoPromptAndWritesIpn()
        {
            _propertyService.Seed("PartNo", string.Empty);
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "RENAMED-001", Revision = "B" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(_propertyService.GetCustomProperty("PartNo"), Is.EqualTo("RENAMED-001"));
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_PartIpnBlank_NoPrompt()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = string.Empty, Revision = "B" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_AgreeingValues_NoPrompt()
        {
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = "B" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_RevisionDiffersOnlyByCase_NoPrompt()
        {
            // Revision ordering goes through RevisionComparer, not raw string equality:
            // "b" and "B" are the same revision.
            _propertyService.Seed("Revision", "b");
            _client.PartByPkToReturn = new InventreePart
            { Pk = 42, Ipn = "DOC-001", Revision = "B" };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
        }

        [Test]
        public async Task FetchPartAsync_IpnResolutionPath_NeverPrompts()
        {
            // No stamped PK → the IPN path runs and must not consult ConfirmLinkMismatch.
            _propertyService.Seed("InvenTree PK", string.Empty);
            _client.PartsByIpnToReturn = new System.Collections.Generic.List<InventreePart>
            {
                new InventreePart { Pk = 7, Ipn = "OTHER-999", Revision = "Z" },
            };
            var vm = CreateVm();
            var prompted = false;
            vm.ConfirmLinkMismatch = (_, __, ___) => { prompted = true; return true; };

            await vm.FetchPartAsync();

            Assert.That(prompted, Is.False);
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(7));
        }
    }
}

// ── PartCreated handler state (issue #17 / #19) ─────────────────────────────────
namespace SwInventreeAddin.Tests
{
    using System.Collections.Generic;
    using System.Threading.Tasks;
    using SwInventreeAddin.Config;
    using SwInventreeAddin.InvenTree;
    using SwInventreeAddin.Tests.Stubs;
    using SwInventreeAddin.UI;

    [TestFixture]
    public class PartCreatedStateTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();

            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", string.Empty);
            _propertyService.Seed("Description", "IPN-less Part");
        }

        [Test]
        public void OpenCreatePartWindow_PollSkippedBlankIpn_LeavesTaskPaneLinkedByPk()
        {
            const int newPk = 55;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = string.Empty, Name = "IPN-less Part" };

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            vm.OpenCreatePartWindow(createVm =>
            {
                createVm.SelectedCategory = new CategoryNode(new InventreeCategory { Pk = 1, Name = "Resistors" });
                createVm.CreateAsync().GetAwaiter().GetResult();
            });

            Assert.That(_propertyService.GetCustomProperty("InvenTree PK"), Is.EqualTo(newPk.ToString()));
            Assert.That(vm.CurrentPk, Is.EqualTo(newPk.ToString()));
            Assert.That(vm.PartNumber, Is.EqualTo(string.Empty));
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.CreatePartEnabled, Is.False);
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        [Test]
        public void OpenCreatePartWindow_AssignedIpnDiffersFromEntered_ShowsWarningStatus()
        {
            // When the server assigns an IPN that differs from what the user
            // entered, the Task Pane status must name both values — the dialog
            // has already closed by then.
            const int newPk = 56;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = "R-NEW-001", Name = "IPN-less Part" };

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            vm.OpenCreatePartWindow(createVm =>
            {
                createVm.SelectedCategory = new CategoryNode(new InventreeCategory { Pk = 1, Name = "Resistors" });
                createVm.IpnEntry = "FAB-001";
                createVm.CreateAsync().GetAwaiter().GetResult();
            });

            Assert.That(vm.StatusText, Does.Contain("FAB-001"));
            Assert.That(vm.StatusText, Does.Contain("R-NEW-001"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public void OpenCreatePartWindow_AssignedIpnMatchesEntered_ShowsSuccessStatus()
        {
            const int newPk = 57;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = "FAB-001", Name = "IPN-less Part" };

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            vm.OpenCreatePartWindow(createVm =>
            {
                createVm.SelectedCategory = new CategoryNode(new InventreeCategory { Pk = 1, Name = "Resistors" });
                createVm.IpnEntry = "FAB-001";
                createVm.CreateAsync().GetAwaiter().GetResult();
            });

            Assert.That(vm.StatusText, Is.EqualTo("Part created in InvenTree."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
        }

        [Test]
        public void UpdateDocument_AfterPollSkippedBlankIpnCreate_PreservesPopulatedState()
        {
            const int newPk = 55;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = string.Empty, Name = "IPN-less Part" };

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            vm.OpenCreatePartWindow(createVm =>
            {
                createVm.SelectedCategory = new CategoryNode(new InventreeCategory { Pk = 1, Name = "Resistors" });
                createVm.CreateAsync().GetAwaiter().GetResult();
            });

            // Simulate SolidWorks firing ActiveDocChangeNotify after the dialog closes.
            pair.UpdateDocument();

            Assert.That(vm.NamePreview, Is.EqualTo("IPN-less Part"));
            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        // ── Non-Success completion outcomes (#317) ───────────────────────────

        [Test]
        public void PartCreated_NoServerAssignedPk_SurfacesDiagnosticOnStatusStrip()
        {
            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            // A completion carrying no valid InvenTree Part PK is an
            // InvalidOperation — its diagnostic must reach the pane, not be
            // swallowed the way Stale is.
            vm.OpenCreatePartWindow(createVm =>
            {
                var handler = typeof(CreatePartViewModel)
                    .GetField("PartCreated",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public)
                    ?.GetValue(createVm) as System.EventHandler<InventreePart>;
                handler?.Invoke(createVm, new InventreePart { Pk = 0, Ipn = "NEW-001", Name = "New Part" });
            });

            Assert.That(vm.StatusText, Does.Contain("server-assigned"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(pair.Coordinator.FetchedPart, Is.Null);
        }

        [Test]
        public async Task PartCreated_SupersededToken_Stale_LeavesStatusUntouched()
        {
            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            // Put a real status on the strip first — a Stale completion must
            // never touch a newer operation's status.
            await vm.FetchPartAsync();   // unlinked document — the persistent not-linked entry shows
            var statusBefore = vm.StatusText;
            Assert.That(statusBefore, Is.Not.Empty);

            vm.OpenCreatePartWindow(createVm =>
            {
                // A second BeginCreatePart supersedes the dialog's token.
                pair.Coordinator.BeginCreatePart();
                var handler = typeof(CreatePartViewModel)
                    .GetField("PartCreated",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public)
                    ?.GetValue(createVm) as System.EventHandler<InventreePart>;
                handler?.Invoke(createVm, new InventreePart { Pk = 99, Ipn = "NEW-001", Name = "New Part" });
            });

            Assert.That(vm.StatusText, Is.EqualTo(statusBefore));
            Assert.That(pair.Coordinator.FetchedPart, Is.Null);
        }

        [Test]
        public void PartCreated_UnlinkedDocument_NotLinkedEntryDecaysPermanently()
        {
            const int newPk = 58;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = "FAB-001", Name = "IPN-less Part" };

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            // UNLINKED — the persistent not-linked entry is on the strip.
            Assert.That(vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));

            vm.OpenCreatePartWindow(createVm =>
            {
                createVm.SelectedCategory = new CategoryNode(new InventreeCategory { Pk = 1, Name = "Resistors" });
                createVm.IpnEntry = "FAB-001";
                createVm.CreateAsync().GetAwaiter().GetResult();
            });

            // The success transient reigns; the guidance fact no longer holds,
            // so its entry must already be resolved — not lingering as a
            // suppressed tooltip line on the now-POPULATED document.
            Assert.That(vm.StatusText, Is.EqualTo("Part created in InvenTree."));
            Assert.That(vm.StatusToolTip, Is.Null);

            // The next transient decay must not re-display the stale entry.
            _propertyService.Seed("Description", "user edited name");
            pair.PropertyChanged("Description", "user edited name");

            Assert.That(vm.StatusText, Is.Empty);
            Assert.That(vm.StatusToolTip, Is.Null);
        }
    }

    [TestFixture]
    public class UpdateDocumentRegressionTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private ICreatePartValidationErrorService _createPartValidator = null!;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
        }

        [Test]
        public async Task SwitchingFromLinkedByPkToIpn_FetchesByIpn_NotStalePk()
        {
            // Document 1: blank IPN, PK 42 -> fetched part is loaded
            _propertyService.Seed("PartNo", string.Empty);
            _propertyService.Seed("InvenTree PK", "42");
            _propertyService.Seed("Description", "Old doc");

            var pair = VmFactory.Create(_client, _propertyService, createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "OLD-001", Name = "Old Part" };
            await vm.FetchPartAsync();
            Assert.That(vm.NamePreview, Is.EqualTo("Old Part"));

            // Document 2: different IPN, no PK -> should fetch by IPN, not stale PK 42
            _propertyService.Seed("PartNo", "NEW-001");
            _propertyService.Seed("InvenTree PK", string.Empty);
            _propertyService.Seed("Description", "New doc");
            pair.UpdateDocument();

            Assert.That(vm.PartNumber, Is.EqualTo("NEW-001"));
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(_propertyService.GetCustomProperty("InvenTree PK"), Is.Empty);

            _client.PartByPkToReturn = new InventreePart { Pk = 999, Ipn = "STALE-001", Name = "Stale Part" };
            _client.PartToReturn = new InventreePart { Pk = 99, Ipn = "NEW-001", Name = "New Part" };

            await vm.FetchPartAsync();

            Assert.That(vm.NamePreview, Is.EqualTo("New Part").And.Not.EqualTo("Stale Part"));
            Assert.That(vm.PartNumber, Is.EqualTo("NEW-001"));
        }
    }

    /// <summary>
    /// Issue #186: a PK stamped mid-session must be honored on the next Fetch.
    /// Reproduces the QA scenario — an IPN shared by two parts where exactly one
    /// matches the document Revision — and varies how the PK reaches the
    /// document (Apply, manual edit, no event) around the duplicate-IPN prompt.
    /// </summary>
    [TestFixture]
    public class MidSessionPkStampTests
    {
        private StubInventreeClient _client = null!;
        private StubDocumentPropertyService _propertyService = null!;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair = null!;

        private bool _promptShown;
        private IReadOnlyList<PartSnapshot>? _promptCandidates;
        private PartSnapshot? _promptMatch;

        private static readonly PropertyMappingConfig Mapping = PropertyMappingConfig.WithDefaults();

        // QA server state: two parts share the IPN; only PK 11 matches Rev B.
        private static readonly List<InventreePart> DuplicateIpnParts = new List<InventreePart>
        {
            new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A", Name = "Rev A part" },
            new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B", Name = "Rev B part" },
        };

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
            _promptShown = false;

            _propertyService.Seed(Mapping.IpnProperty!, "PART-001");
            _propertyService.Seed(Mapping.RevisionProperty!, "B");
            _client.PartsByIpnToReturn = DuplicateIpnParts;
        }

        private TaskPaneViewModel CreateVm()
        {
            _pair = VmFactory.Create(_client, _propertyService,
                                           createPartValidator: _createPartValidator);
            var vm = _pair.ViewModel;
            vm.ConfirmDuplicateIpn = (all, matched) =>
            {
                _promptShown = true;
                _promptCandidates = all;
                _promptMatch = matched;
                return true;
            };
            return vm;
        }

        // QA's first scenario: no PK stamped — the prompt is the designed safety net.
        [Test]
        public async Task NoPkStamped_DuplicatePromptShown()
        {
            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_promptShown, Is.True);
            Assert.That(_promptCandidates, Has.Count.EqualTo(2));
            Assert.That(_promptMatch!.Pk, Is.EqualTo(11));
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(11));
        }

        // PK stamped under the mapped Document Property before load: the PK path wins.
        [Test]
        public async Task PkStampedUnderMappedProperty_DuplicatePromptSkipped()
        {
            _propertyService.Seed(Mapping.PkProperty!, "11");
            _client.PartByPkToReturn =
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B", Name = "Rev B part" };

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(11));
            Assert.That(_promptShown, Is.False);
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(11));
        }

        // A PK under a Document Property name the Property Mapping does not map
        // is invisible to the add-in — Fetch still resolves by IPN.
        [Test]
        public async Task PkStampedUnderUnmappedPropertyName_DuplicatePromptShown()
        {
            _propertyService.Seed("SomeOtherPkProperty", "11");

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_promptShown, Is.True);
        }

        // A stamped value that is not a positive integer is not a valid PK.
        [TestCase("TBD")]
        [TestCase("0")]
        [TestCase("-7")]
        public async Task PkStampedAsNonPositiveOrNonNumeric_DuplicatePromptShown(string pk)
        {
            _propertyService.Seed(Mapping.PkProperty!, pk);

            var vm = CreateVm();
            await vm.FetchPartAsync();

            Assert.That(_promptShown, Is.True);
        }

        // QA's actual sequence: Fetch by IPN shows the prompt, the user confirms,
        // then Apply stamps the PK onto the document. A second Fetch must take
        // the PK path — the property-changed handler treats the add-in's own
        // write as a no-op light refresh, so the flag never caught up.
        [Test]
        public async Task PkStampedByApply_ThenRefetch_DuplicatePromptShouldNotReappear()
        {
            var vm = CreateVm();
            await vm.FetchPartAsync();                  // prompt → confirm → session = PK 11
            Assert.That(_promptShown, Is.True);

            _promptShown = false;
            vm.ConfirmMissingProperties = _ => true;    // PK property doesn't exist yet
            vm.ApplyPkToDocument();
            Assert.That(_propertyService.GetCustomProperty(Mapping.PkProperty!), Is.EqualTo("11"));

            _pair.PropertyChanged(Mapping.PkProperty!, "11");
            _client.PartByPkToReturn =
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" };

            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(11));
            Assert.That(_promptShown, Is.False);
        }

        // Manual edit in the SW properties window while a session is loaded:
        // typing the same PK the session holds is classified as an add-in write
        // (values match) and only gets a light refresh — the PK shows in the
        // Task Pane but the next Fetch must still honor it.
        [Test]
        public async Task ManualPkEditMatchingSession_ThenRefetch_PromptShouldNotReappear()
        {
            var vm = CreateVm();
            await vm.FetchPartAsync();                    // session = PK 11
            _promptShown = false;

            _propertyService.SetCustomProperty(Mapping.PkProperty!, "11");
            _pair.PropertyChanged(Mapping.PkProperty!, "11");
            _client.PartByPkToReturn =
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" };

            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(11));
            Assert.That(_promptShown, Is.False);
        }

        // Editing the PK to a value that differs from the loaded session takes
        // the identity-change branch and forces a full reload — already worked.
        [Test]
        public async Task ManualPkEditDifferentFromSession_HonoredOnNextFetch()
        {
            var vm = CreateVm();
            await vm.FetchPartAsync();                    // session = PK 11
            _promptShown = false;

            _propertyService.SetCustomProperty(Mapping.PkProperty!, "42");
            _pair.PropertyChanged(Mapping.PkProperty!, "42");
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "OTHER-042" };

            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(42));
            Assert.That(_promptShown, Is.False);
        }

        // The PK can also appear after the last UpdateDocument with no property
        // event at all. Fetch re-reads it at decision time, so the PK path wins
        // even when the change notification never arrived.
        [Test]
        public async Task PkStampedAfterLastUpdateDocument_HonoredOnNextFetch()
        {
            var vm = CreateVm();                           // loads with no PK
            _propertyService.Seed(Mapping.PkProperty!, "11"); // stamped later, no event
            _client.PartByPkToReturn =
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" };

            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(11));
            Assert.That(_promptShown, Is.False);
        }

        // Switching to another document and back routes UpdateDocument, which
        // re-reads the stamped PK — the workaround QA observed.
        [Test]
        public async Task ManualPkEditMatchingSession_DocumentSwitchResyncs()
        {
            var vm = CreateVm();
            await vm.FetchPartAsync();                    // session = PK 11
            _promptShown = false;

            _propertyService.SetCustomProperty(Mapping.PkProperty!, "11");
            _pair.PropertyChanged(Mapping.PkProperty!, "11");

            _pair.UpdateDocument();                       // switch away and back
            _client.PartByPkToReturn =
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" };
            await vm.FetchPartAsync();

            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(11));
            Assert.That(_promptShown, Is.False);
        }

        // ResetDocumentPanel() inside the LINKED-by-PK branch wipes the flag the reload
        // just synced; a later command-state refresh must not disable Fetch or
        // enable Create Part on a PK-linked document.
        [Test]
        public void LinkedByPk_MappingRefresh_KeepsFetchEnabledAndCreateDisabled()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty);
            _propertyService.Seed(Mapping.PkProperty!, "42");
            var vm = CreateVm();

            _pair.UpdateMapping(new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() });

            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.CreatePartEnabled, Is.False);
        }

        // #224: a Settings Apply must re-read the document identity — a PK
        // stamped after the last UpdateDocument, with the property event
        // missed, still picks up the LINKED-by-PK state.
        [Test]
        public void PkStampedAfterUpdateDocument_SettingsApplyRefreshesPanel()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty); // doc starts unlinked
            var vm = CreateVm();
            Assert.That(vm.PropertiesSectionVisible, Is.False);

            _propertyService.Seed(Mapping.PkProperty!, "42");
            _pair.UpdateMapping(new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() });

            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.CurrentPk, Is.EqualTo("42"));
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        // #224 IPN twin: an IPN stamped after the last UpdateDocument is
        // picked up on Settings Apply the same way.
        [Test]
        public void IpnStampedAfterUpdateDocument_SettingsApplyRefreshesPanel()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty); // doc starts unlinked
            var vm = CreateVm();
            Assert.That(vm.PropertiesSectionVisible, Is.False);

            _propertyService.Seed(Mapping.IpnProperty!, "PART-001");
            _pair.UpdateMapping(new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() });

            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.PartNumber, Is.EqualTo("PART-001"));
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        // #224: the mapping-changed path has the same staleness gap — a
        // mapping-editor SaveMapping or external file edit on a document whose
        // link was stamped after the last UpdateDocument must also re-read
        // document identity when no session is loaded.
        [Test]
        public void MappingChanged_NoSession_PicksUpStampedPk()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty); // doc starts unlinked
            var provider = new StubPropertyMappingProvider { Config = PropertyMappingConfig.WithDefaults() };
            var pair = VmFactory.Create(_client, _propertyService, provider,
                                           createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;
            Assert.That(vm.PropertiesSectionVisible, Is.False);

            _propertyService.Seed(Mapping.PkProperty!, "42");
            pair.UpdateMapping(provider);   // the routed equivalent of the host's MappingChanged callback

            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.CurrentPk, Is.EqualTo("42"));
        }

        // The Option-B gap documented by #186: on the PK path the fetched part's
        // IPN and Revision are never compared to the document — a stale PK is
        // followed silently. Characterizes current behavior, not a target.
        [Test]
        public async Task StalePk_PartIpnAndRevisionDiffer_FollowedSilently()
        {
            _propertyService.Seed(Mapping.PkProperty!, "99");
            _client.PartByPkToReturn =
                new InventreePart { Pk = 99, Ipn = "RENAMED-999", Revision = "C", Name = "Renamed part" };

            var vm = CreateVm();
            vm.ConfirmLinkMismatch = (_, __, ___) => true;   // host approves — the characterization is the follow path
            await vm.FetchPartAsync();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(99));
            Assert.That(_promptShown, Is.False);
            Assert.That(vm.StatusText, Is.Empty);
        }
    }
}

// ── Task Pane lifecycle characterization (issue #90, parent spec #89) ─────────
namespace SwInventreeAddin.Tests
{
    using System.Collections.Generic;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using SwInventreeAddin.Bom;
    using SwInventreeAddin.Config;
    using SwInventreeAddin.InvenTree;
    using SwInventreeAddin.SolidWorks;
    using SwInventreeAddin.Tests.Stubs;
    using SwInventreeAddin.UI;

    /// <summary>
    /// Characterization of the Task Pane lifecycle behind #89's state model:
    /// the five Task Pane State kinds as observable ViewModel state, the
    /// completed-session rules from the #90 addendum, and the controlled-async
    /// surface the #92 stale-result matrix (docs/agents/task-pane-lifecycle.md)
    /// will build on.
    ///
    /// Facts pinned elsewhere are referenced, not duplicated:
    /// Part → Assembly same-stamp switch drops the session, Compare BOM
    ///   stays disabled until a fresh Fetch —
    ///   <see cref="BomVisibilityTests.BomButtonEnabled_SwitchToSameStampedAssembly_DisabledUntilFetch"/>;
    /// UpdateMapping with a loaded session —
    ///   TaskPaneViewModelTests.UpdateMapping_SchemaHealthy_WithSession_KeepsPartSyncActions;
    /// duplicate-IPN revision resolution — TaskPaneViewModelTests.FetchPartAsync_DuplicateIpn_*;
    /// Create Part completion — PartCreatedStateTests and OpenCreatePartWindow_*;
    /// Link Mismatch cancel — FetchLinkMismatchTests.
    /// </summary>
    [TestFixture]
    public class TaskPaneLifecycleCharacterizationTests
    {
        private StubInventreeClient _client = null!;
        private StubDocumentPropertyService _propertyService = null!;
        private ICreatePartValidationErrorService _createPartValidator = null!;
        private TaskPanePair _pair = null!;

        private static readonly PropertyMappingConfig Mapping = PropertyMappingConfig.WithDefaults();

        private static readonly InventreePart FetchedPart = new InventreePart
        {
            Pk = 42,
            Ipn = "R-10K-0402",
            Name = "Resistor 10k",
            Notes = "SMD 0402",
            Revision = "A",
            Description = "10k ohm 1% 0402",
        };

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _createPartValidator = new StubCreatePartValidationErrorService();
        }

        private TaskPaneViewModel CreateVm(IPropertyMappingProvider? provider = null)
        {
            _pair = VmFactory.Create(_client, _propertyService, provider,
                                  createPartValidator: _createPartValidator);
            return _pair.ViewModel;
        }

        private TaskPaneViewModel CreateLinkedByIpnVm(string ipn = "R-10K-0402")
        {
            _propertyService.Seed(Mapping.IpnProperty!, ipn);
            return CreateVm();
        }

        private TaskPaneViewModel CreateLinkedByPkVm(string pk = "42")
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty);
            _propertyService.Seed(Mapping.PkProperty!, pk);
            return CreateVm();
        }

        // ── Task Pane State kinds ────────────────────────────────────────────

        [Test]
        public void Empty_NoActiveDocument_PanelCleared()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Unknown;

            var vm = CreateVm();

            Assert.That(vm.PropertiesSectionVisible, Is.False);
            Assert.That(vm.FetchEnabled, Is.False);
            Assert.That(vm.CreatePartEnabled, Is.False);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.StatusText,
                Is.EqualTo("Open a part or assembly in SolidWorks to get started."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void Unsupported_DrawingDocument_WarnsAndStaysCleared()
        {
            _propertyService.Seed(Mapping.IpnProperty!, "DRW-001");
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;

            var vm = CreateVm();

            Assert.That(vm.PartNumber, Is.Empty);
            Assert.That(vm.PropertiesSectionVisible, Is.False);
            Assert.That(vm.FetchEnabled, Is.False);
            Assert.That(vm.CreatePartEnabled, Is.False);
            Assert.That(vm.StatusText,
                Is.EqualTo("Drawings are not supported \u2014 open a part or assembly."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public void Unlinked_NoIpnNoPk_FetchDisabledCreateEnabled()
        {
            // Part document, no IPN and no stamped InvenTree Part PK.
            var vm = CreateVm();

            Assert.That(vm.PropertiesSectionVisible, Is.False);
            Assert.That(vm.FetchEnabled, Is.False);
            Assert.That(vm.CreatePartEnabled, Is.True);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void Unlinked_AssemblyNoIpnNoPk_ProjectsNotLinkedEntry()
        {
            // The UNLINKED fact covers Parts and Assemblies alike — an
            // unlinked Assembly projects the same not-linked entry (#305).
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            var vm = CreateVm();

            Assert.That(vm.PropertiesSectionVisible, Is.False);
            Assert.That(vm.FetchEnabled, Is.False);
            Assert.That(vm.CreatePartEnabled, Is.True);
            Assert.That(vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void Linked_AfterUnlinked_GuidanceEntryDecaysOnStateChange()
        {
            var vm = CreateVm();   // UNLINKED — the not-linked entry displays.
            Assert.That(vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));

            // The document becomes linked on a same-document refresh: the
            // entry decays on the state change itself, with no manual clear.
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            _pair.UpdateDocument();

            Assert.That(vm.StatusText, Is.Empty);
        }

        [Test]
        public void UpdateClient_Unlinked_ProjectsAndDecaysConfigEntry()
        {
            var vm = CreateVm();   // UNLINKED with a configured client.

            _pair.UpdateClient(null);

            Assert.That(vm.StatusText,
                Is.EqualTo("No server configured \u2014 click \u2699 Settings to get started"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            // The higher-severity config entry reigns; the not-linked entry
            // stays retrievable as a suppressed entry in the tooltip.
            Assert.That(vm.StatusToolTip,
                Is.EqualTo("Document: This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));

            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
            Assert.That(vm.StatusToolTip, Is.Null);
        }

        [Test]
        public void Unlinked_NoClient_ShowsConfigureServerWarning()
        {
            var pair = VmFactory.Create(null, _propertyService,
                                           createPartValidator: _createPartValidator);
            var vm = pair.ViewModel;

            Assert.That(vm.StatusText,
                Is.EqualTo("No server configured \u2014 click \u2699 Settings to get started"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(vm.StatusToolTip,
                Is.EqualTo("Document: This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
        }

        [Test]
        public void LinkedByIpn_FetchEnabledButNoSession()
        {
            var vm = CreateLinkedByIpnVm();

            Assert.That(vm.PartNumber, Is.EqualTo("R-10K-0402"));
            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.CreatePartEnabled, Is.False);
            Assert.That(vm.ApplyEnabled, Is.False);   // LINKED: no session yet
            Assert.That(vm.StatusText, Is.Empty);
        }

        [Test]
        public void LinkedByPk_StampedPkShownFetchEnabledNoSession()
        {
            var vm = CreateLinkedByPkVm();

            Assert.That(vm.PropertiesSectionVisible, Is.True);
            Assert.That(vm.CurrentPk, Is.EqualTo("42"));
            Assert.That(vm.FetchEnabled, Is.True);
            Assert.That(vm.CreatePartEnabled, Is.False);
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task Populated_AfterFetch_PreviewsAndActionsAvailable()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();

            await vm.FetchPartAsync();

            Assert.That(vm.NamePreview, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(42));
            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.ApplyNameEnabled, Is.True);
            Assert.That(vm.PushNameEnabled, Is.True);
            Assert.That(vm.PushRevisionVisible, Is.True);
            // Observed mechanics: a successful Fetch has no terminal string —
            // it clears the in-progress phase with a blank write.
            Assert.That(vm.StatusText, Is.Empty);
        }

        // ── Completed-session rules (#90 addendum) ───────────────────────────
        // Former case 3 — a Part → Assembly switch with the same IPN and
        // InvenTree Part PK preserves the session — was withdrawn by #292: a
        // document switch drops the session unconditionally. The drop and the
        // disabled-until-Fetch Compare BOM are pinned by
        // BomVisibilityTests.BomButtonEnabled_SwitchToSameStampedAssembly_DisabledUntilFetch
        // and DocumentSwitch_SameIdentityStamps_DropsSession below.

        // Addendum case 1: an IPN-fetched session does not survive a direct
        // reload when the document carries no stamped InvenTree Part PK —
        // UpdateDocument cannot prove the session belongs to this document.
        [Test]
        public async Task CompletedSession_SameDocumentReloadWithoutStampedPk_DropsSession()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _pair.UpdateDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
            // The document stays LINKED-by-IPN — only the session is dropped.
            Assert.That(vm.PartNumber, Is.EqualTo("R-10K-0402"));
        }

        // The matching counterpart: a reload that re-reads identity stamps the
        // loaded session still matches keeps the session.
        [Test]
        public async Task CompletedSession_SameDocumentReloadWithMatchingPk_PreservesSession()
        {
            _client.PartByPkToReturn = FetchedPart;
            var vm = CreateLinkedByPkVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _pair.UpdateDocument();

            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.NamePreview, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(42));
            // The PK-path fetch wrote the server IPN back to the blank document.
            Assert.That(_propertyService.DidWrite(Mapping.IpnProperty!, "R-10K-0402"), Is.True);
        }

        // Re-baseline rule: an IPN-bearing document preserves the session only
        // when both the fetched IPN and the stamped InvenTree Part PK match —
        // a PK match alone does not rescue a different IPN.
        [Test]
        public async Task CompletedSession_DifferentIpnWithMatchingPk_DropsSession()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            // Stamped PK still matches the session; the IPN does not.
            _propertyService.Seed(Mapping.IpnProperty!, "OTHER-999");
            _propertyService.Seed(Mapping.PkProperty!, FetchedPart.Pk.ToString());
            _pair.UpdateDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.PartNumber, Is.EqualTo("OTHER-999"));
        }

        // Re-baseline rule: a PK-only document preserves the session only when
        // the stamped InvenTree Part PK matches — a different stamped PK drops
        // the session even though the fetch came from this document.
        [Test]
        public async Task CompletedSession_PkOnlyDifferentPk_DropsSession()
        {
            _client.PartByPkToReturn = FetchedPart;
            var vm = CreateLinkedByPkVm(FetchedPart.Pk.ToString());
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            // The PK-path fetch wrote the server IPN back — re-blank it so the
            // reload still reads a PK-only document, then change the stamped PK.
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty);
            _propertyService.Seed(Mapping.PkProperty!, "77");
            _pair.UpdateDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.CurrentPk, Is.EqualTo("77"));
        }

        // Addendum case 2: a Property Mapping refresh preserves the session
        // (RefreshPreservingSession, #224). The UpdateMapping half is pinned by
        // TaskPaneViewModelTests.UpdateMapping_SchemaHealthy_WithSession_KeepsPartSyncActions.
        [Test]
        public async Task CompletedSession_MappingChanged_PreservesSession()
        {
            var provider = new StubPropertyMappingProvider
            {
                Config = PropertyMappingConfig.WithDefaults()
            };
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            _client.PartToReturn = FetchedPart;
            var vm = CreateVm(provider);
            await vm.FetchPartAsync();

            _pair.UpdateMapping(provider);   // the routed equivalent of the host's MappingChanged callback

            Assert.That(vm.NamePreview, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(42));
        }

        // Addendum case 4: switching to a document with different identity
        // stamps clears the session — the panel re-links to the new identity.
        [Test]
        public async Task CompletedSession_SwitchToDifferentIdentity_ClearsSession()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            // Active-document change: different IPN and different stamped PK.
            _propertyService.Seed(Mapping.IpnProperty!, "OTHER-999");
            _propertyService.Seed(Mapping.PkProperty!, "77");
            _propertyService.Seed(Mapping.NameProperty!, "Other document");
            _pair.UpdateDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.PartNumber, Is.EqualTo("OTHER-999"));
            Assert.That(vm.CurrentPk, Is.EqualTo("77"));
        }

        // ── Document-switch token cases (#91) ────────────────────────────────
        // ActiveDocumentTokenToReturn models a real SolidWorks document switch:
        // a different token is an Activated transition (new generation), the
        // same token is a Refreshed transition.

        // A genuinely different document drops the session unconditionally —
        // even one carrying identical identity stamps (#292: two documents
        // sharing an IPN + InvenTree Part PK are a copied file with stale
        // stamps, not a state to adopt). The new document evaluates on its
        // own stamps — LINKED with Fetch armed. A new token on unchanged
        // stamps is also the Save As / rename case.
        [Test]
        public async Task DocumentSwitch_SameIdentityStamps_DropsSession()
        {
            _client.PartByPkToReturn = FetchedPart;
            var vm = CreateLinkedByPkVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _pair.UpdateDocument();

            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            // The new document is still stamped with the same identity —
            // LINKED with Fetch armed. The PK-path fetch wrote the server
            // IPN back to the document, so it surfaces here.
            Assert.That(vm.PartNumber, Is.EqualTo("R-10K-0402"));
            Assert.That(vm.FetchEnabled, Is.True);
        }

        // A genuinely different document with different identity drops the
        // session — the token, not the caller, decided this was a switch.
        [Test]
        public async Task DocumentSwitch_DifferentIdentity_DropsSession()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _propertyService.Seed(Mapping.IpnProperty!, "OTHER-999");
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _pair.UpdateDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.PartNumber, Is.EqualTo("OTHER-999"));
        }

        // A real document switch noticed on a light refresh path still drops
        // the session — the session cannot ride across documents.
        [Test]
        public async Task DocumentSwitch_OnLightRefresh_DropsMismatchedSession()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _propertyService.Seed(Mapping.IpnProperty!, "OTHER-999");
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _pair.Coordinator.RefreshDocument();   // the light path the BOM readiness context drives

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.NamePreview, Is.Empty);
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        // An InvenTree Part PK of 0 is never a value — a session whose part
        // has Pk == 0 must not satisfy "matches the stamped PK" on a document
        // carrying an IPN but no stamp (0 == 0 is not a match).
        [Test]
        public async Task RevalidateSession_IpnDocWithoutStampedPk_DropsZeroPkSession()
        {
            _client.PartToReturn = new InventreePart
            {
                Pk = 0,
                Ipn = "R-10K-0402",
                Name = "Unnumbered part",
            };
            var vm = CreateLinkedByIpnVm();          // IPN stamped, no PK property
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);   // session installed
            Assert.That(vm.NamePreview, Is.EqualTo("Unnumbered part"));

            _pair.UpdateDocument();                  // full re-evaluation, same document

            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.NamePreview, Is.Empty);
        }

        // SolidWorks echoes an add-in write back as a change notification —
        // possibly while a re-read would still return the pre-write value.
        // The self-originated notification must be consumed, not re-read into
        // a regressed snapshot.
        [Test]
        public async Task ApplyName_SelfNotificationWithStaleReads_KeepsAppliedValue()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.ApplyEnabled, Is.True);

            _propertyService.ReturnStaleReads = true;
            _propertyService.StaleValue = "PRE-WRITE";

            vm.ConfirmMissingProperties = _ => true;
            vm.ApplyNameToDocument();
            Assert.That(vm.CurrentName, Is.EqualTo("Resistor 10k"));

            _pair.PropertyChanged(Mapping.NameProperty!, "Resistor 10k");

            Assert.That(vm.CurrentName, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.ApplyEnabled, Is.True);
        }

        // A notification whose value does NOT match a pending write is a real
        // user/external edit and must proceed to a re-read, not be suppressed.
        [Test]
        public async Task ApplyName_UserEditNotification_RefreshesFromDocument()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            vm.ConfirmMissingProperties = _ => true;
            vm.ApplyNameToDocument();
            Assert.That(vm.CurrentName, Is.EqualTo("Resistor 10k"));

            // The user edits the same property in SolidWorks to a different value.
            _propertyService.SetCustomProperty(Mapping.NameProperty!, "User override");
            _pair.PropertyChanged(Mapping.NameProperty!, "User override");

            Assert.That(vm.CurrentName, Is.EqualTo("User override"));
        }

        // Notifications carry no document identity, so a pending write whose
        // echo never arrived must not outlive its document: after a switch, a
        // same-name+same-value notification belongs to the NEW document and is
        // a real edit, not our stale echo.
        [Test]
        public async Task PendingWriteEcho_AcrossDocumentSwitch_IsNotConsumed()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            vm.ConfirmMissingProperties = _ => true;
            vm.ApplyNameToDocument();   // the echo of this write never arrives
            Assert.That(vm.CurrentName, Is.EqualTo("Resistor 10k"));

            // Switch to a document with the same identity stamps but a
            // different stored Name — the session is dropped (#292), which is
            // also what routes the notification below through the re-read path.
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _propertyService.Seed(Mapping.PkProperty!, "42");
            _propertyService.Seed(Mapping.NameProperty!, "Doc-2 name");
            _pair.UpdateDocument();
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.CurrentName, Is.EqualTo("Doc-2 name"));

            // doc-2's Name is then genuinely written to the same value we
            // wrote on doc-1 — a real edit that must trigger a re-read.
            _propertyService.SetCustomProperty(Mapping.NameProperty!, "Resistor 10k");
            _pair.PropertyChanged(Mapping.NameProperty!, "Resistor 10k");

            Assert.That(vm.CurrentName, Is.EqualTo("Resistor 10k"));
        }

        // Addendum case 5: a same-document Revision edit is a property refresh,
        // not an identity change — the session stays and comparison state moves.
        [Test]
        public async Task CompletedSession_RevisionEdit_PreservesSessionAndUpdatesMatch()
        {
            _propertyService.Seed(Mapping.RevisionProperty!, "A");
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();
            Assert.That(vm.RevisionMatch, Is.True);

            _propertyService.Seed(Mapping.RevisionProperty!, "B");
            _pair.PropertyChanged(Mapping.RevisionProperty!, "B");

            Assert.That(vm.NamePreview, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.CurrentRevision, Is.EqualTo("B"));
            Assert.That(vm.RevisionMatch, Is.False);
        }

        // Client replacement is a coordinator lifecycle event: the completed
        // session is dropped and the panel re-evaluates as LINKED to the
        // still-stamped identity.
        [Test]
        public async Task UpdateClient_WithSession_ClearsSessionKeepsLink()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            _pair.UpdateClient(new StubInventreeClient());

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.PartNumber, Is.EqualTo("R-10K-0402"));
            Assert.That(vm.FetchEnabled, Is.True);
        }

        // ── Fetch lifecycle and status producers ─────────────────────────────
        // Wording pinned verbatim from docs/agents/status-producer-map.md.

        [Test]
        public async Task Fetch_InProgressThenSuccess_StatusLifecycle()
        {
            _client.DeferGetPartsByIpn = true;
            var vm = CreateLinkedByIpnVm();

            var fetch = vm.FetchPartAsync();
            var pending = _client.PendingGetPartsByIpnCalls.Single();
            Assert.That(pending.Request, Is.EqualTo("R-10K-0402"));
            Assert.That(vm.StatusText, Is.EqualTo("Fetching from InvenTree\u2026"));

            pending.Complete(new List<InventreePart> { FetchedPart });
            await fetch;

            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.StatusText, Is.Empty);
        }

        [Test]
        public async Task Fetch_PartNotFoundByIpn_WarningNamesTheIpn()
        {
            var vm = CreateLinkedByIpnVm();

            await vm.FetchPartAsync();

            Assert.That(vm.StatusText,
                Is.EqualTo("No part found in InvenTree for: R-10K-0402"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task Fetch_PartNotFoundByPk_WarningNamesThePk()
        {
            var vm = CreateLinkedByPkVm();

            await vm.FetchPartAsync();

            Assert.That(vm.StatusText,
                Is.EqualTo("No part found in InvenTree for PK: 42"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task Fetch_FaultedRequest_ErrorStatusCarriesMessage()
        {
            _client.DeferGetPartsByIpn = true;
            var vm = CreateLinkedByIpnVm();

            var fetch = vm.FetchPartAsync();
            _client.PendingGetPartsByIpnCalls.Single()
                .Fault(new HttpRequestException("connection refused"));
            await fetch;

            Assert.That(vm.StatusText, Is.EqualTo("Error: connection refused"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task Fetch_FaultedTransportError_StatusNamesTheInnerCause()
        {
            // #354: the strip must name the transport cause, not the generic
            // envelope text — "the remote name could not be resolved" points
            // at a wrong URL where the envelope's own message does not.
            _client.DeferGetPartsByIpn = true;
            var vm = CreateLinkedByIpnVm();

            var fetch = vm.FetchPartAsync();
            _client.PendingGetPartsByIpnCalls.Single()
                .Fault(new HttpRequestException(
                    "An error occurred while sending the request.",
                    new WebException("The remote name could not be resolved")));
            await fetch;

            Assert.That(vm.StatusText,
                Is.EqualTo("Error: The remote name could not be resolved"));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
        }

        // Duplicate-IPN resolution by Revision — an IPN is not unique.
        // Confirm/cancel and thumbnail paths are pinned by FetchPartAsync_DuplicateIpn_*.
        [Test]
        public async Task Fetch_DuplicateIpnNoRevisionMatch_ErrorStatusWording()
        {
            _client.PartsByIpnToReturn = new List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "A" },
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "C" },
            };
            _propertyService.Seed(Mapping.RevisionProperty!, "B");
            var vm = CreateLinkedByIpnVm("PART-001");

            await vm.FetchPartAsync();

            Assert.That(vm.StatusText, Is.EqualTo(
                "2 parts share IPN \u2018PART-001\u2019 but none match " +
                "SW revision B. Resolve in InvenTree."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task Fetch_DuplicateIpnSeveralRevisionMatches_ErrorStatusWording()
        {
            _client.PartsByIpnToReturn = new List<InventreePart>
            {
                new InventreePart { Pk = 10, Ipn = "PART-001", Revision = "B" },
                new InventreePart { Pk = 11, Ipn = "PART-001", Revision = "B" },
            };
            _propertyService.Seed(Mapping.RevisionProperty!, "B");
            var vm = CreateLinkedByIpnVm("PART-001");

            await vm.FetchPartAsync();

            Assert.That(vm.StatusText, Is.EqualTo(
                "2 parts share IPN \u2018PART-001\u2019 and revision B. " +
                "Resolve duplicates in InvenTree."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(vm.ApplyEnabled, Is.False);
        }

        // ── Clear / Apply / Push ─────────────────────────────────────────────

        [Test]
        public async Task CloseDocument_AfterPopulated_ReturnsToEmptyState()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            _pair.CloseDocument();

            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(0));
            Assert.That(vm.ApplyEnabled, Is.False);
            Assert.That(vm.PropertiesSectionVisible, Is.False);
            Assert.That(vm.StatusText,
                Is.EqualTo("Open a part or assembly in SolidWorks to get started."));
        }

        [Test]
        public async Task Apply_WritesDocumentPropertyAndReportsApplied()
        {
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            vm.ConfirmMissingProperties = _ => true;
            vm.ApplyNameToDocument();

            Assert.That(_propertyService.WriteLog, Has.Count.EqualTo(1));
            Assert.That(_propertyService.WriteLog[0].Name, Is.EqualTo(Mapping.NameProperty));
            Assert.That(_propertyService.WriteLog[0].Value, Is.EqualTo("Resistor 10k"));
            Assert.That(vm.StatusText, Is.EqualTo("Name applied."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
        }

        [Test]
        public async Task Push_WritesServerAndReportsPushed()
        {
            _propertyService.Seed(Mapping.RevisionProperty!, "C");
            _client.PartToReturn = FetchedPart;
            var vm = CreateLinkedByIpnVm();
            await vm.FetchPartAsync();

            await vm.PushRevisionToInventreeAsync();

            Assert.That(_client.LastPushedPk, Is.EqualTo(42));
            Assert.That(_client.LastPushedRevision, Is.EqualTo("C"));
            Assert.That(vm.StatusText, Is.EqualTo("Revision pushed to InvenTree."));
            Assert.That(vm.StatusSeverity, Is.EqualTo(StatusSeverity.Success));
        }

        // Create Part completion is covered by PartCreatedStateTests and
        // OpenCreatePartWindow_*; this pins it through the WriteLog seam the
        // #92 no-write assertions will use.
        [Test]
        public void CreatePartCompletion_InstallsSessionAndStampsPk()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty);
            _propertyService.Seed(Mapping.PkProperty!, string.Empty);
            _propertyService.Seed(Mapping.NameProperty!, "New Resistor");
            var createdPart = new InventreePart
            {
                Pk = 55,
                Ipn = "R-NEW-001",
                Name = "New Resistor",
            };
            var vm = CreateVm();

            vm.OpenCreatePartWindow(createVm =>
            {
                var handler = typeof(CreatePartViewModel)
                    .GetField("PartCreated",
                        System.Reflection.BindingFlags.NonPublic |
                        System.Reflection.BindingFlags.Instance |
                        System.Reflection.BindingFlags.Public)
                    ?.GetValue(createVm) as System.EventHandler<InventreePart>;
                handler?.Invoke(createVm, createdPart);
            });

            Assert.That(_propertyService.DidWrite(Mapping.PkProperty!, "55"), Is.True);
            Assert.That(vm.CurrentInvenTreePk, Is.EqualTo(55));
            Assert.That(vm.ApplyEnabled, Is.True);
            Assert.That(vm.StatusText, Is.EqualTo("Part created in InvenTree."));
        }

        // ── BOM readiness ────────────────────────────────────────────────────

        [Test]
        public async Task BomReadiness_NoSession_ReturnsSessionNotPopulated()
        {
            // The readiness check evaluates the existing session only — a
            // session-absent snapshot is the dropped-session race, never a
            // fetch trigger.
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            _propertyService.Seed(Mapping.IpnProperty!, "ASSY-001");
            _propertyService.Seed(Mapping.PkProperty!, "42");
            _client.PartToReturn = new InventreePart { Pk = 42, Ipn = "ASSY-001" };
            _client.DeferGetPartByPk = true;
            _client.DeferGetPartsByIpn = true;
            var vm = CreateVm();
            vm.UpdateBomState(new StubAssemblyBomService { HasBomTableResult = true });

            var result = await vm.CreateBomCompareReadinessCheck()!.CheckAsync();

            Assert.That(result.Outcome, Is.EqualTo(BomCompareOutcome.SessionNotPopulated));
            Assert.That(_client.PendingGetPartByPkCalls, Is.Empty, "no fetch may run");
            Assert.That(_client.PendingGetPartsByIpnCalls, Is.Empty, "no fetch may run");
            Assert.That(_client.LastIpnRequested, Is.Empty, "no fetch may run");
            Assert.That(_client.LastGetPartByPkPk, Is.EqualTo(0), "no fetch may run");
        }

        [Test]
        public async Task BomReadiness_SessionAlreadyPopulated_DoesNotFetchAgain()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Assembly;
            _propertyService.Seed(Mapping.IpnProperty!, "ASSY-001");
            _propertyService.Seed(Mapping.PkProperty!, "42");
            _propertyService.Seed(Mapping.RevisionProperty!, "A");
            _client.PartByPkToReturn =
                new InventreePart { Pk = 42, Ipn = "ASSY-001", Revision = "A", Assembly = true };
            var vm = CreateVm();
            await vm.FetchPartAsync();
            vm.UpdateBomState(new StubAssemblyBomService { HasBomTableResult = true });

            // Any further fetch would leave a pending call instead of completing.
            _client.DeferGetPartByPk = true;
            _client.DeferGetPartsByIpn = true;

            var result = await vm.CreateBomCompareReadinessCheck()!.CheckAsync();

            Assert.That(_client.PendingGetPartByPkCalls, Is.Empty);
            Assert.That(_client.PendingGetPartsByIpnCalls, Is.Empty);
            Assert.That(result.Outcome, Is.EqualTo(BomCompareOutcome.Ready));
        }

        // ── Controlled async completion (the #92 matrix surface) ─────────────

        [Test]
        public async Task FetchByIpn_TwoInFlight_CapturedAndCompletableInEitherOrder()
        {
            _client.DeferGetPartsByIpn = true;
            var vm = CreateLinkedByIpnVm();

            var first = vm.FetchPartAsync();
            var second = vm.FetchPartAsync();

            Assert.That(_client.PendingGetPartsByIpnCalls, Has.Count.EqualTo(2));
            Assert.That(_client.PendingGetPartsByIpnCalls[0].Request, Is.EqualTo("R-10K-0402"));
            Assert.That(_client.PendingGetPartsByIpnCalls[1].Request, Is.EqualTo("R-10K-0402"));

            // Completion order is the test's choice — later request resolves first.
            _client.PendingGetPartsByIpnCalls[1].Complete(new List<InventreePart>
            {
                new InventreePart { Pk = 99, Ipn = "R-10K-0402" },
            });
            await second;
            Assert.That(vm.ApplyEnabled, Is.True);   // a populated session results

            _client.PendingGetPartsByIpnCalls[0].Complete(new List<InventreePart> { FetchedPart });
            await first;
            Assert.That(vm.ApplyEnabled, Is.True);
            // Which fetch's part is installed is #92's contested behavior — not pinned here.
        }

        [Test]
        public async Task FetchByPk_TwoInFlight_CapturedAndCompletableInEitherOrder()
        {
            _client.DeferGetPartByPk = true;
            var vm = CreateLinkedByPkVm();

            var first = vm.FetchPartAsync();
            var second = vm.FetchPartAsync();

            Assert.That(_client.PendingGetPartByPkCalls, Has.Count.EqualTo(2));
            Assert.That(_client.PendingGetPartByPkCalls[0].Request, Is.EqualTo(42));
            Assert.That(_client.PendingGetPartByPkCalls[1].Request, Is.EqualTo(42));

            _client.PendingGetPartByPkCalls[1].Complete(
                new InventreePart { Pk = 42, Ipn = "TST-001" });
            await second;
            Assert.That(vm.ApplyEnabled, Is.True);

            _client.PendingGetPartByPkCalls[0].Complete(
                new InventreePart { Pk = 42, Ipn = "TST-002" });
            await first;
            Assert.That(vm.ApplyEnabled, Is.True);
            // Which fetch's part is installed is #92's contested behavior — not pinned here.
        }

        // ── STA capture → off-thread network → STA commit ────────────────────

        [Test]
        public async Task FetchCompletion_FromOffCapturedThread_CommitsThroughSend()
        {
            var stubContext = new StubSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stubContext);
            try
            {
                _client.DeferGetPartsByIpn = true;
                var vm = CreateLinkedByIpnVm();

                var fetch = vm.FetchPartAsync();
                var pending = _client.PendingGetPartsByIpnCalls.Single();

                // Completing off the captured thread models a network completion:
                // the commit must marshal back through the captured context.
                await Task.Run(() => pending.Complete(new List<InventreePart> { FetchedPart }));
                await fetch;

                Assert.That(stubContext.SendCount, Is.GreaterThan(0));
                Assert.That(vm.ApplyEnabled, Is.True);
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }
    }
}

// ── Projection-adapter surface (issue #93 — Phase D) ───────────────────────────
namespace SwInventreeAddin.Tests
{
    /// <summary>
    /// Drives the coordinator/ViewModel pair exactly the way
    /// <see cref="TaskPaneControl"/> routes SolidWorks host callbacks: the
    /// coordinator owns the document lifecycle and Part Sync workflow; the
    /// ViewModel only projects the results into bindings.
    /// </summary>
    [TestFixture]
    public class TaskPaneProjectionTests
    {
        private StubInventreeClient _client;
        private StubDocumentPropertyService _propertyService;
        private StubHostStaDispatcher _dispatcher;
        private StubPropertyMappingProvider _mappingProvider;
        private TaskPanePair _pair = null!;
        private TaskPaneViewModel _vm = null!;

        private static readonly PropertyMappingConfig Mapping = PropertyMappingConfig.WithDefaults();

        private static readonly InventreePart FetchedPart = new InventreePart
        {
            Pk = 42,
            Ipn = "R-10K-0402",
            Name = "Resistor 10k",
            Notes = "SMD 0402",
            Revision = "A",
            Description = "10k ohm 1% 0402",
        };

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _propertyService = new StubDocumentPropertyService();
            _dispatcher = new StubHostStaDispatcher();
            _mappingProvider = new StubPropertyMappingProvider
            {
                Config = PropertyMappingConfig.WithDefaults(),
            };
            _pair = VmFactory.Create(_client, _propertyService, _mappingProvider,
                dispatcher: _dispatcher);
            _vm = _pair.ViewModel;
        }

        // ── Host routing mirrors TaskPaneControl (via TaskPanePair) ───────────

        private void UpdateDocument() => _pair.UpdateDocument();

        private void CloseDocument() => _pair.CloseDocument();

        private void PropertyChanged(string name, string value) =>
            _pair.PropertyChanged(name, value);

        private void UpdateClient(IInventreeClient? client) => _pair.UpdateClient(client);

        private void UpdateMapping(IPropertyMappingProvider? provider) =>
            _pair.UpdateMapping(provider);

        private void SeedLinkedDocument()
        {
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            UpdateDocument();
        }

        // ── Document-update projection ─────────────────────────────────────────

        [Test]
        public void ProjectDocumentUpdate_LinkedDocument_ProjectsPaneState()
        {
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");

            UpdateDocument();

            Assert.That(_vm.PartNumber, Is.EqualTo("R-10K-0402"));
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
            Assert.That(_vm.FetchEnabled, Is.True);
            Assert.That(_vm.CreatePartEnabled, Is.False);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.StatusText, Is.Empty);
        }

        [Test]
        public void ProjectDocumentUpdate_NoActiveDocument_ClearedPresentation()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Unknown;

            UpdateDocument();

            Assert.That(_vm.PropertiesSectionVisible, Is.False);
            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.StatusText,
                Is.EqualTo("Open a part or assembly in SolidWorks to get started."));
        }

        [Test]
        public void ProjectDocumentUpdate_DrawingDocument_WarningStatus()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            _propertyService.Seed(Mapping.IpnProperty!, "DRW-001");

            UpdateDocument();

            Assert.That(_vm.PartNumber, Is.Empty);
            Assert.That(_vm.PropertiesSectionVisible, Is.False);
            Assert.That(_vm.StatusText,
                Is.EqualTo("Drawings are not supported \u2014 open a part or assembly."));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public void ProjectDocumentUpdate_UnlinkedDocument_ProjectsNotLinkedEntry()
        {
            UpdateDocument();

            Assert.That(_vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.None));
        }

        [Test]
        public void ProjectDocumentUpdate_DrawingNoClient_DrawingEntryReignsConfigSuppressed()
        {
            _propertyService.DocumentTypeToReturn = DocumentType.Drawing;
            UpdateClient(null);

            // The Document Type warning outranks the config fact at equal
            // severity — the suppressed entry stays retrievable in the tooltip.
            Assert.That(_vm.StatusText,
                Is.EqualTo("Drawings are not supported \u2014 open a part or assembly."));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusToolTip,
                Is.EqualTo("Settings: No server configured \u2014 click \u2699 Settings to get started"));
        }

        [Test]
        public async Task FetchPartAsync_UnlinkedDocument_EmitsNoTransient()
        {
            // UNLINKED — the persistent not-linked entry already covers the
            // state; a Fetch attempt emits nothing over it.
            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusText,
                Is.EqualTo("This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N."));
        }

        [Test]
        public async Task FetchPartAsync_LinkedNoClient_EmitsNoTransient()
        {
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            UpdateClient(null);

            await _vm.FetchPartAsync();

            // The persistent config entry was already displayed — no
            // "Fetching…" in-progress phase, no mid-Fetch literal overwrite.
            Assert.That(_vm.StatusText,
                Is.EqualTo("No server configured \u2014 click \u2699 Settings to get started"));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
            Assert.That(_vm.StatusToolTip, Is.Null,
                "a stray transient would push the persistent entry into the tooltip");
        }

        [Test]
        public async Task ProjectDocumentClosed_AfterPopulated_ReturnsToEmpty()
        {
            _client.PartToReturn = FetchedPart;
            SeedLinkedDocument();
            await _vm.FetchPartAsync();
            Assert.That(_vm.ApplyEnabled, Is.True);

            CloseDocument();

            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.PropertiesSectionVisible, Is.False);
            Assert.That(_vm.PartNumber, Is.Empty);
        }

        // ── Property-change classification mapping ─────────────────────────────

        [Test]
        public void ProjectPropertyChange_Reevaluated_RerunsFullProjection()
        {
            SeedLinkedDocument();

            _propertyService.Seed(Mapping.IpnProperty!, "NEW-IPN-01");
            PropertyChanged(Mapping.IpnProperty!, "NEW-IPN-01");

            Assert.That(_vm.PartNumber, Is.EqualTo("NEW-IPN-01"));
        }

        [Test]
        public async Task ProjectPropertyChange_RefreshedDivergent_ClearsStatus()
        {
            _client.PartToReturn = FetchedPart;
            _propertyService.Seed(Mapping.NameProperty!, "old name");
            SeedLinkedDocument();
            await _vm.FetchPartAsync();
            await _vm.ApplyNameToDocument();
            Assert.That(_vm.StatusText, Is.EqualTo("Name applied."));

            _propertyService.Seed(Mapping.NameProperty!, "user edited name");
            PropertyChanged(Mapping.NameProperty!, "user edited name");

            Assert.That(_vm.StatusText, Is.Empty);
        }

        [Test]
        public async Task ProjectPropertyChange_Ignored_KeepsStatus()
        {
            _client.PartToReturn = FetchedPart;
            _propertyService.Seed(Mapping.NameProperty!, "old name");
            SeedLinkedDocument();
            await _vm.FetchPartAsync();
            await _vm.ApplyNameToDocument();
            Assert.That(_vm.StatusText, Is.EqualTo("Name applied."));

            PropertyChanged("unmapped.property", "x");

            Assert.That(_vm.StatusText, Is.EqualTo("Name applied."));
        }

        // ── Composition updates ────────────────────────────────────────────────

        [Test]
        public void UpdateClient_ToNull_ProjectsUnconfiguredPane()
        {
            SeedLinkedDocument();

            UpdateClient(null);

            Assert.That(_vm.FetchEnabled, Is.False);
            Assert.That(_vm.StatusText,
                Is.EqualTo("No server configured \u2014 click \u2699 Settings to get started"));
            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Warning));
        }

        [Test]
        public void UpdateMapping_NoSession_RerunsFullProjection()
        {
            _propertyService.Seed(Mapping.IpnProperty!, string.Empty);
            _propertyService.Seed(Mapping.PkProperty!, "42");
            UpdateDocument();
            Assert.That(_vm.CurrentPk, Is.EqualTo("42"));

            var remapped = new StubPropertyMappingProvider
            {
                Config = PropertyMappingConfig.WithDefaults(),
            };
            remapped.Config.PkProperty = "AltPk";
            _propertyService.Seed("AltPk", "17");

            UpdateMapping(remapped);

            Assert.That(_vm.CurrentPk, Is.EqualTo("17"));
        }

        [Test]
        public async Task UpdateMapping_WithSession_PreservesPartSyncActions()
        {
            _client.PartToReturn = FetchedPart;
            SeedLinkedDocument();
            await _vm.FetchPartAsync();
            Assert.That(_vm.ApplyEnabled, Is.True);

            UpdateMapping(new StubPropertyMappingProvider
            {
                Config = PropertyMappingConfig.WithDefaults(),
            });

            Assert.That(_vm.ApplyEnabled, Is.True);
            Assert.That(_vm.PushRevisionVisible, Is.True);
        }

        // ── Notification delivery and teardown ────────────────────────────────

        [Test]
        public void CoordinatorChanged_DeliversPropertyChangedNotifications()
        {
            SeedLinkedDocument();
            var count = 0;
            _vm.PropertyChanged += (_, __) => count++;

            _pair.Coordinator.NotifyDocumentClosed();

            Assert.That(count, Is.GreaterThan(0));
        }

        [Test]
        public void Dispose_DetachesCoordinatorChanged()
        {
            SeedLinkedDocument();
            var count = 0;
            _vm.PropertyChanged += (_, __) => count++;

            _vm.Dispose();
            _pair.Coordinator.NotifyDocumentClosed();

            Assert.That(count, Is.EqualTo(0));
            Assert.That(_pair.Coordinator.Kind, Is.EqualTo(TaskPaneStateKind.Empty));
        }

        // ── Command entry point through the interface ──────────────────────────

        [Test]
        public async Task FetchPartAsync_DelegatesThroughInterface_ProjectsSession()
        {
            _client.PartToReturn = FetchedPart;
            SeedLinkedDocument();

            await _vm.FetchPartAsync();

            Assert.That(_vm.NamePreview, Is.EqualTo("Resistor 10k"));
            Assert.That(_vm.ApplyEnabled, Is.True);
        }

        // ── Changed-driven reprojection (#317) ─────────────────────────────
        // A commit's document recapture can discover a switch whose host
        // notification has not been delivered; the coordinator raises Changed
        // and the pane must re-project — the stored fields (IPN box, enabled
        // flags, status) cannot keep the superseded document's values.

        /// <summary>
        /// Installs a session on doc-1, starts a Push whose commit parks on the
        /// deferred dispatcher, then switches the active document to doc-2
        /// without delivering the host notification. Returns the push task.
        /// </summary>
        private async Task<Task> ParkedPushThenUndeliveredSwitch()
        {
            _client.PartToReturn = FetchedPart;
            _propertyService.Seed(Mapping.NameProperty!, "New Name");
            SeedLinkedDocument();
            await _vm.FetchPartAsync();
            Assert.That(_vm.ApplyEnabled, Is.True);

            _dispatcher.DeferRun = true;
            var push = _vm.PushNameToInvenTreeAsync();
            Assert.That(_dispatcher.QueuedCount, Is.EqualTo(1));
            Assert.That(_vm.StatusText, Is.EqualTo("Pushing name to InvenTree\u2026"));

            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _propertyService.Seed(Mapping.IpnProperty!, "DOC2-IPN");
            return push;
        }

        [Test]
        public async Task CoordinatorChanged_ParkedCommitDiscoversSwitch_ReprojectsStoredFields()
        {
            var push = await ParkedPushThenUndeliveredSwitch();

            // The parked commit's recapture discovers the switch, raises
            // Changed, and returns Stale — the pane must re-project doc-2 now,
            // not when the delayed host notification arrives.
            _dispatcher.RunAll();
            await push;
            _dispatcher.RunAll();   // drain the stale completion's marshalled status mapping

            Assert.That(_vm.PartNumber, Is.EqualTo("DOC2-IPN"));
            Assert.That(_vm.StatusText, Is.EqualTo(string.Empty),
                "the superseded operation's in-progress text must not survive the reprojection");
            Assert.That(_vm.FetchEnabled, Is.True);
            Assert.That(_vm.CreatePartEnabled, Is.False);
            Assert.That(_vm.ApplyEnabled, Is.False);
            Assert.That(_vm.PropertiesSectionVisible, Is.True);
        }

        [Test]
        public async Task FetchPartAsync_AfterReprojection_UsesNewDocumentIpn()
        {
            var push = await ParkedPushThenUndeliveredSwitch();
            _dispatcher.RunAll();
            await push;
            _dispatcher.RunAll();
            Assert.That(_vm.PartNumber, Is.EqualTo("DOC2-IPN"));

            _dispatcher.DeferRun = false;
            _client.PartToReturn = new InventreePart { Pk = 7, Ipn = "DOC2-IPN", Name = "Doc-2 part" };

            await _vm.FetchPartAsync();

            Assert.That(_client.LastIpnRequested, Is.EqualTo("DOC2-IPN"),
                "Fetch must use the reprojected box value, not the superseded document's IPN");
            Assert.That(_vm.NamePreview, Is.EqualTo("Doc-2 part"));
        }

        [Test]
        public async Task FetchPartAsync_EntryDiscoversSwitch_Stale_BoxReprojectsToNewIpn()
        {
            SeedLinkedDocument();
            Assert.That(_vm.PartNumber, Is.EqualTo("R-10K-0402"));

            // No commit ran first — the entry recapture inside FetchAsync
            // itself discovers the switch, so the box value it was called with
            // belongs to the superseded document.
            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _propertyService.Seed(Mapping.IpnProperty!, "DOC2-IPN");

            await _vm.FetchPartAsync();

            Assert.That(_client.LastIpnRequested, Is.Empty,
                "the stale box IPN must never reach the server");
            Assert.That(_vm.PartNumber, Is.EqualTo("DOC2-IPN"));
            Assert.That(_vm.StatusText, Is.EqualTo(string.Empty),
                "the in-progress 'Fetching' text is superseded by the reprojection");
            Assert.That(_vm.ApplyEnabled, Is.False);
        }

        [Test]
        public async Task FetchPartAsync_DroplessCommitDiscovery_ReprojectsBoxBeforeFetch()
        {
            SeedLinkedDocument();
            Assert.That(_vm.PartNumber, Is.EqualTo("R-10K-0402"));

            // Park a fetch commit on the deferred dispatcher: its recapture
            // installs doc-2 while dropping nothing — the entry mint already
            // cleared session and pending confirmation — so no Changed fires
            // and the watermark stays on doc-1's generation. The stored box
            // IPN then belongs to the superseded document.
            _client.PartToReturn = FetchedPart;
            _dispatcher.DeferRun = true;
            var parked = _vm.FetchPartAsync();
            Assert.That(_dispatcher.QueuedCount, Is.EqualTo(2),
                "the family-mint Changed marshalling plus the parked commit");

            _propertyService.ActiveDocumentTokenToReturn = "doc-2";
            _propertyService.Seed(Mapping.IpnProperty!, "DOC2-IPN");

            _dispatcher.RunAll();
            await parked;
            _dispatcher.RunAll();

            // Pin the stale window: the drop-less discovery raised no
            // Changed, so the box still shows doc-1's IPN while doc-2 is
            // the coordinator's active document.
            Assert.That(_vm.PartNumber, Is.EqualTo("R-10K-0402"));

            // The next fetch must re-project before reading the box: it goes
            // out with doc-2's IPN and its session lands under doc-2's
            // generation — the superseded IPN never reaches the server.
            _dispatcher.DeferRun = false;
            _client.PartToReturn = new InventreePart { Pk = 7, Ipn = "DOC2-IPN", Name = "Doc-2 part" };

            await _vm.FetchPartAsync();

            Assert.That(_client.LastIpnRequested, Is.EqualTo("DOC2-IPN"));
            Assert.That(_vm.PartNumber, Is.EqualTo("DOC2-IPN"));
            Assert.That(_vm.NamePreview, Is.EqualTo("Doc-2 part"),
                "the fetch installed doc-2's session under the new generation");
            Assert.That(_vm.ApplyEnabled, Is.True);
        }

        [Test]
        public void CoordinatorChanged_SameGeneration_PreservesTypedPartNumber()
        {
            SeedLinkedDocument();

            // A user edit in the IPN box must survive a Changed carrying no
            // document transition — the generation watermark, not the event,
            // decides whether to re-project.
            _vm.PartNumber = "USER-TYPED";

            _pair.Coordinator.UpdateClient(new StubInventreeClient());

            Assert.That(_vm.PartNumber, Is.EqualTo("USER-TYPED"));
        }

        // ── Diagnostic logging (ADR-0020) ────────────────────────────────────
        // The pane logs only presentation-boundary failures that escape the
        // coordinator without an outcome — operation start/outcome/exception
        // logging lives at the coordinator boundary, never per-field here.

        [Test]
        public async Task FetchPartAsync_OperationThrows_LogsPresentationFailure()
        {
            var logger = new StubAddinLogger();
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            _pair = VmFactory.Create(_client, _propertyService, _mappingProvider,
                dispatcher: _dispatcher, logger: logger);
            _vm = _pair.ViewModel;
            _propertyService.ThrowOnGetCustomProperty = new InvalidOperationException("COM dead");

            await _vm.FetchPartAsync();

            Assert.That(_vm.StatusSeverity, Is.EqualTo(StatusSeverity.Error));
            Assert.That(
                logger.Entries.Any(e => e.Level == "Error"
                    && e.Message.Contains("FetchPartAsync") && e.Exception != null),
                Is.True, "the escaped boundary failure is logged through the seam");
        }

        [Test]
        public async Task PushNameToInvenTree_Success_AddsNoViewModelLogEntry()
        {
            var logger = new StubAddinLogger();
            _propertyService.Seed(Mapping.IpnProperty!, "R-10K-0402");
            _propertyService.Seed(Mapping.NameProperty!, "New Name");
            _pair = VmFactory.Create(_client, _propertyService, _mappingProvider,
                dispatcher: _dispatcher, logger: logger);
            _vm = _pair.ViewModel;
            _client.PartToReturn = FetchedPart;
            await _vm.FetchPartAsync();
            logger.Entries.Clear();

            await _vm.PushNameToInvenTreeAsync();

            Assert.That(
                logger.Entries.Any(e => e.Level == "Information" && e.Message.Contains("Push")),
                Is.True, "the coordinator's boundary entries are recorded");
            Assert.That(
                logger.Entries.All(e => e.Level == "Information"),
                Is.True, "a clean push produces no error entries");
            Assert.That(
                logger.Entries.Any(e => e.Message.Contains("PushFieldAsync")),
                Is.False, "no per-field ViewModel logging duplicates the coordinator's boundary entries");
        }

        // ── Binding-name compatibility with the XAML ──────────────────────────

        [Test]
        public void BoundProperties_StillExist()
        {
            var bound = new[]
            {
                "ActiveDisplay", "ActiveValue", "ApplyDescriptionEnabled",
                "ApplyNameEnabled", "ApplyNotesEnabled", "ApplyPkEnabled",
                "AssemblyDisplay", "AssemblyValue", "BomButtonEnabled",
                "BomSectionVisible", "ComponentDisplay", "ComponentValue",
                "CreatePartEnabled", "CurrentDescription", "CurrentName",
                "CurrentNotes", "CurrentPk", "CurrentRevision",
                "DescriptionMatch", "DescriptionPreview", "FetchEnabled",
                "InStockDisplay", "NameMatch", "NamePreview", "NotesMatch",
                "NotesPreview", "OrderingDisplay", "PartLinkEnabled",
                "PartNumber", "PkMatch", "PkPreview", "PropertiesSectionVisible",
                "PurchaseableDisplay", "PurchaseableValue",
                "PushDescriptionEnabled", "PushImageVisible", "PushNameEnabled",
                "PushNotesEnabled", "PushRevisionVisible", "RevisionMatch",
                "RevisionPreview", "SalableDisplay", "SalableValue",
                "StatusText", "StatusToolTip", "TestableDisplay",
                "TestableValue", "ThumbnailBytes", "ThumbnailPlaceholderVisible",
                "TrackableDisplay", "TrackableValue",
            };
            var vmType = typeof(TaskPaneViewModel);

            foreach (var name in bound)
                Assert.That(vmType.GetProperty(name), Is.Not.Null, name);
        }
    }
}
