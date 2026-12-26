using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using SwInventreeAddin.Bom;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.Logging;
using SwInventreeAddin.SolidWorks;

namespace SwInventreeAddin.UI
{
    /// <summary>
    /// Presentation layer for the InvenTree task pane.
    /// Pure C# — no WinForms or WPF types so it is fully unit-testable
    /// without an STA thread or UI handle.
    /// </summary>
    /// <remarks>
    /// Part Sync session lifecycle and workflow live in
    /// <see cref="IPartSyncCoordinator"/> — this ViewModel owns only WPF
    /// property notifications, status wording, confirmation prompts, and
    /// command routing. Every bindable document/session projection reads the
    /// coordinator's immutable surface; the only retained state is the
    /// projection watermark (<c>_projectedGeneration</c>) recording which
    /// document generation the stored fields were built from.
    /// <para>
    /// SolidWorks host callbacks are routed by <see cref="TaskPaneControl"/>:
    /// it invokes the coordinator's lifecycle methods and hands the typed
    /// results to the <c>Project*</c> entry points below. The ViewModel never
    /// calls document-lifecycle members itself.
    /// </para>
    /// </remarks>
    public class TaskPaneViewModel : INotifyPropertyChanged, IDisposable
    {
        // ── INotifyPropertyChanged ─────────────────────────────────────────────

        public event PropertyChangedEventHandler? PropertyChanged;

        private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (Equals(field, value)) return;
            field = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }

        // ── Dependencies ──────────────────────────────────────────────────────

        private readonly TaskPaneStatusModel _statusModel = new TaskPaneStatusModel();
        private readonly IPartSyncCoordinator _coordinator;
        private readonly IBomReadinessContext _bomReadinessContext;
        private readonly IHostStaDispatcher _dispatcher;
        private readonly IAddinLogger _logger;
        private IInventreeClient? _client;
        private IPropertyMappingProvider? _mappingProvider;
        private readonly IConfigProvider? _configProvider;
        private ICreatePartValidationErrorService? _validationService;

        /// <summary>Raised when the user triggers the Settings action.</summary>
        public event EventHandler? SettingsRequested;

        /// <summary>Raised when the user clicks Compare BOM.</summary>
        public event EventHandler? CompareBomRequested;

        /// <summary>
        /// Called before any write to SW when one or more mapped property names don't already
        /// exist in the document. Return true to proceed (property will be created), false to
        /// abort. Default denies — a host that never wires the dialog must not proceed.
        /// </summary>
        public Func<IReadOnlyList<string>, bool> ConfirmMissingProperties { get; set; } = _ => false;

        /// <summary>
        /// Called when an IPN resolves to multiple parts and exactly one revision matches SW.
        /// Receives (allCandidates, matchedCandidate) as immutable projections.
        /// Return true to load the matched part, false to cancel.
        /// Default denies — a host that never wires the dialog must not proceed.
        /// </summary>
        public Func<IReadOnlyList<PartSnapshot>, PartSnapshot, bool> ConfirmDuplicateIpn { get; set; } = (_, __) => false;

        /// <summary>
        /// Called on the PK fetch path when the fetched part's IPN or Revision disagrees
        /// with the document's stamped values — a Link Mismatch. Receives
        /// (documentIpn, documentRevision, fetchedPart). Return true to load the
        /// PK-addressed part, false to leave the document LINKED with no session.
        /// Default denies — a host that never wires the dialog must not proceed.
        /// </summary>
        public Func<string, string, PartSnapshot, bool> ConfirmLinkMismatch { get; set; } = (_, __, ___) => false;

        /// <summary>
        /// Called when the InvenTree thumbnail is clicked and a part URL is available.
        /// Defaults to opening the URL in the system's default browser.
        /// </summary>
        public Action<Uri?> OpenBrowserUrl { get; set; } = url =>
        {
            if (url == null) return;
            using var _ = Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true });
        };

        /// <summary>
        /// Host-provided viewport capture + crop: returns the image to push and
        /// the crop rectangle, or null when the user cancels or capture is
        /// unavailable. Wired by <see cref="TaskPaneControl"/>; the returned
        /// image is disposed by <see cref="PushImageAsync"/> after the push.
        /// </summary>
        public Func<(Image Image, Rectangle CropRect)?>? CaptureImageForPush { get; set; }

        // ── Bindable properties ───────────────────────────────────────────────

        private string _partNumber = string.Empty;
        private string _statusText = string.Empty;
        private string? _statusToolTip;
        private bool _fetchEnabled;
        private bool _createPartEnabled;
        private bool _propertiesSectionVisible;
        private StatusSeverity _statusSeverity = StatusSeverity.None;

        /// <summary>
        /// The document generation the stored projections above were last
        /// built from — a projection cursor, not document data. -1 until the
        /// first projection. A coordinator <see cref="IPartSyncCoordinator.Changed"/>
        /// that arrives with a newer generation means a document transition
        /// the host has not routed yet (a commit's recapture discovered it);
        /// the pane re-projects rather than keep the superseded values.
        /// </summary>
        private int _projectedGeneration = -1;

        /// <summary>User-editable IPN entry box.</summary>
        public string PartNumber
        {
            get => _partNumber;
            set
            {
                Set(ref _partNumber, value);
                CreatePartEnabled = CanCreatePart();
            }
        }

        // ── Preview properties (computed from the coordinator's session projection) ──

        private PartSnapshot? Fetched => _coordinator.FetchedPart;

        /// <summary>Name fetched from InvenTree.</summary>
        public string NamePreview => Fetched?.Name ?? string.Empty;

        /// <summary>Notes fetched from InvenTree.</summary>
        public string NotesPreview => Fetched?.Notes ?? string.Empty;

        /// <summary>Revision fetched from InvenTree (or pushed).</summary>
        public string RevisionPreview => Fetched?.Revision ?? string.Empty;

        /// <summary>Description fetched from InvenTree.</summary>
        public string DescriptionPreview => Fetched?.Description ?? string.Empty;

        /// <summary>InvenTree PK as a display string.</summary>
        public string PkPreview => Fetched?.Pk > 0 ? Fetched!.Pk.ToString() : string.Empty;

        /// <summary>Raw PNG/JPEG bytes of the InvenTree part thumbnail. Null when none fetched.</summary>
        public byte[]? ThumbnailBytes => _coordinator.ThumbnailBytes;

        /// <summary>In-stock quantity display string (e.g. "15.5").</summary>
        public string InStockDisplay => Fetched?.InStock.ToString("G29") ?? string.Empty;

        /// <summary>On-order quantity display string (e.g. "100").</summary>
        public string OrderingDisplay => Fetched?.Ordering.ToString("G29") ?? string.Empty;

        // ── Flag chips (computed from the session projection) ─────────────────

        /// <summary>"Active: ✓" / "Active: ✗" display text for the Active flag chip.</summary>
        public string ActiveDisplay => FormatFlag("Active", Fetched?.Active);
        public bool? ActiveValue => Fetched?.Active;
        public string AssemblyDisplay => FormatFlag("Assembly", Fetched?.Assembly);
        public bool? AssemblyValue => Fetched?.Assembly;
        public string ComponentDisplay => FormatFlag("Component", Fetched?.Component);
        public bool? ComponentValue => Fetched?.Component;
        public string PurchaseableDisplay => FormatFlag("Purchaseable", Fetched?.Purchaseable);
        public bool? PurchaseableValue => Fetched?.Purchaseable;
        public string SalableDisplay => FormatFlag("Salable", Fetched?.Salable);
        public bool? SalableValue => Fetched?.Salable;
        public string TrackableDisplay => FormatFlag("Trackable", Fetched?.Trackable);
        public bool? TrackableValue => Fetched?.Trackable;
        public string TestableDisplay => FormatFlag("Testable", Fetched?.Testable);
        public bool? TestableValue => Fetched?.Testable;

        private static string FormatFlag(string name, bool? value) =>
            value == null ? string.Empty : $"{name}: {(value.Value ? "✓" : "✗")}";

        // ── Enabled / visible flags ───────────────────────────────────────────

        private bool HasSessionAndHealthyMapping =>
            Fetched != null && _mappingResult?.CanUseForPartSync == true;

        /// <summary>True when a part has been fetched and Apply is meaningful.</summary>
        public bool ApplyEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when individual Name apply is available.</summary>
        public bool ApplyNameEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when individual Notes apply is available.</summary>
        public bool ApplyNotesEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when individual Description apply is available.</summary>
        public bool ApplyDescriptionEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when a part has been fetched and applying PK to SW doc is meaningful.</summary>
        public bool ApplyPkEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when a part has been fetched and pushing Name to InvenTree is meaningful.</summary>
        public bool PushNameEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when a part has been fetched and pushing Notes to InvenTree is meaningful.</summary>
        public bool PushNotesEnabled => HasSessionAndHealthyMapping;

        /// <summary>True when a part has been fetched and pushing Description to InvenTree is meaningful.</summary>
        public bool PushDescriptionEnabled => HasSessionAndHealthyMapping;

        /// <summary>Controls Push Revision button visibility.</summary>
        public bool PushRevisionVisible => HasSessionAndHealthyMapping;

        /// <summary>Controls Push Image button visibility.</summary>
        public bool PushImageVisible => HasSessionAndHealthyMapping;

        /// <summary>True when the no-image placeholder icon should be shown.</summary>
        public bool ThumbnailPlaceholderVisible =>
            Fetched != null && (ThumbnailBytes == null || ThumbnailBytes.Length == 0);

        /// <summary>True when the InvenTree thumbnail is clickable and links to the part page.</summary>
        public bool PartLinkEnabled => (Fetched?.Pk ?? 0) > 0;

        /// <summary>Current SolidWorks document Name value — projected from the coordinator's document snapshot.</summary>
        public string CurrentName => _coordinator.Document?.Name ?? string.Empty;

        /// <summary>Current SolidWorks document Notes value — projected from the coordinator's document snapshot.</summary>
        public string CurrentNotes => _coordinator.Document?.Notes ?? string.Empty;

        /// <summary>Current SolidWorks document Revision value — projected from the coordinator's document snapshot.</summary>
        public string CurrentRevision => _coordinator.Document?.Revision ?? string.Empty;

        /// <summary>Current SolidWorks document Description Long value — projected from the coordinator's document snapshot.</summary>
        public string CurrentDescription => _coordinator.Document?.Description ?? string.Empty;

        /// <summary>Current SolidWorks InvenTree PK property value — projected from the coordinator's document snapshot.</summary>
        public string CurrentPk => _coordinator.Document?.PkText ?? string.Empty;

        /// <summary>Status bar message.</summary>
        public string StatusText
        {
            get => _statusText;
            private set => Set(ref _statusText, value);
        }

        /// <summary>Status bar tooltip, typically the detail behind a mapping-health message.</summary>
        public string? StatusToolTip
        {
            get => _statusToolTip;
            private set => Set(ref _statusToolTip, value);
        }

        /// <summary>Colour signal for the status bar stripe.</summary>
        public StatusSeverity StatusSeverity
        {
            get => _statusSeverity;
            private set => Set(ref _statusSeverity, value);
        }

        /// <summary>Controls Load button enabled state.</summary>
        public bool FetchEnabled
        {
            get => _fetchEnabled;
            private set => Set(ref _fetchEnabled, value);
        }

        /// <summary>Controls Create Part button enabled state.</summary>
        public bool CreatePartEnabled
        {
            get => _createPartEnabled;
            private set => Set(ref _createPartEnabled, value);
        }

        private DocumentType? ActiveDocumentType => _coordinator.Document?.DocumentType;

        /// <summary>True when the active document carries a positive stamped InvenTree Part PK.</summary>
        private bool DocumentHasStampedPk => (_coordinator.Document?.StampedPartPk ?? 0) > 0;

        private bool IsPartOrAssemblyDocument =>
            ActiveDocumentType == DocumentType.Part || ActiveDocumentType == DocumentType.Assembly;

        private bool CanCreatePart() =>
            _client != null
            && _validationService != null
            && string.IsNullOrEmpty(_partNumber)
            && IsPartOrAssemblyDocument
            && !DocumentHasStampedPk
            && _mappingResult?.CanUseForPartSync == true;

        private bool ShouldEnableFetch() =>
            _client != null
            && IsPartOrAssemblyDocument
            && _mappingResult?.CanFetch == true
            && (DocumentHasStampedPk || !string.IsNullOrEmpty(_partNumber));

        /// <summary>True when an assembly is open and the linked-data sections are showing — the Compare BOM button stays disabled until a Part Sync session exists.</summary>
        public bool BomSectionVisible =>
            ActiveDocumentType == DocumentType.Assembly && _propertiesSectionVisible;

        /// <summary>True when BOM compare button should be enabled.</summary>
        public bool BomButtonEnabled =>
            ActiveDocumentType == DocumentType.Assembly
            && _client != null && Fetched != null
            && _mappingResult?.CanUseForPartSync == true;

        /// <summary>The InvenTree PK of the currently fetched part. Zero when none fetched.</summary>
        public int CurrentInvenTreePk => Fetched?.Pk ?? 0;

        /// <summary>True once a document is open (shows the comparison grid).</summary>
        public bool PropertiesSectionVisible
        {
            get => _propertiesSectionVisible;
            private set
            {
                Set(ref _propertiesSectionVisible, value);
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameMatch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesMatch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RevisionMatch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DescriptionMatch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PkMatch)));
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BomSectionVisible)));
            }
        }

        // ── Match indicators ──────────────────────────────────────────────────

        /// <summary>
        /// Null = not yet fetched. True = SW and InvenTree values match. False = mismatch.
        /// </summary>
        public bool? NameMatch =>
            PropertiesSectionVisible
                ? string.Equals(CurrentName.Trim(), NamePreview.Trim(), StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

        /// <summary>
        /// Null = not yet fetched. True = SW and InvenTree values match. False = mismatch.
        /// </summary>
        public bool? NotesMatch =>
            PropertiesSectionVisible
                ? string.Equals(ComparableNotes(CurrentNotes), ComparableNotes(NotesPreview), StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

        // InvenTree v537+ keeps notes as HTML, so fetched notes come back with
        // "\n" line breaks and no trailing spaces on a line (ADR 0026). Compare
        // on that shape, or a just-pushed note would show as different.
        private static string ComparableNotes(string notes)
        {
            var lines = notes.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (var i = 0; i < lines.Length; i++)
                lines[i] = lines[i].TrimEnd();
            return string.Join("\n", lines).Trim();
        }

        /// <summary>
        /// Null = not yet fetched. True = SW and InvenTree revisions match. False = mismatch.
        /// </summary>
        public bool? RevisionMatch =>
            PropertiesSectionVisible
                ? string.Equals(CurrentRevision.Trim(), RevisionPreview.Trim(), StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

        /// <summary>
        /// Null = not yet fetched. True = SW and InvenTree descriptions match. False = mismatch.
        /// </summary>
        public bool? DescriptionMatch =>
            PropertiesSectionVisible
                ? string.Equals(CurrentDescription.Trim(), DescriptionPreview.Trim(), StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

        /// <summary>
        /// Null = not yet fetched. True = SW and InvenTree PK values match. False = mismatch.
        /// </summary>
        public bool? PkMatch =>
            PropertiesSectionVisible
                ? string.Equals(_coordinator.Document?.PkText?.Trim(), PkPreview.Trim(),
                      StringComparison.OrdinalIgnoreCase)
                : (bool?)null;

        // ── BOM compare state ─────────────────────────────────────────────────

        private IAssemblyBomService? _assemblyBomService;

        /// <summary>
        /// Part Sync keyword to match against BOM-column names. Read live from
        /// the server config; corrupt settings fall back to the default.
        /// </summary>
        public string BomKeyword
        {
            get
            {
                // Corrupt settings surface in the Settings window; Compare falls back to the default.
                try { return _configProvider?.GetServerConfig()?.BomKeyword ?? "inventree"; }
                catch { return "inventree"; }
            }
        }

        /// <summary>Wires the SolidWorks BOM table service used by BOM Compare.</summary>
        public void UpdateBomState(IAssemblyBomService bomService)
            => _assemblyBomService = bomService;

        /// <summary>
        /// Builds the BOM Compare pre-flight check over the narrow readiness
        /// context composed at the host — the check reaches SolidWorks only
        /// through the coordinator's STA dispatcher. Null when no BOM service
        /// is wired.
        /// </summary>
        internal BomCompareReadinessCheck? CreateBomCompareReadinessCheck()
            => _assemblyBomService == null
                ? null
                : new BomCompareReadinessCheck(
                    _bomReadinessContext,
                    _assemblyBomService,
                    BomKeyword);

        /// <summary>Builds the BOM Compare ViewModel; null when the client or BOM service is missing.</summary>
        internal BomCompareViewModel? CreateBomCompareViewModel(PropertyMappingConfig mapping, int assemblyPk)
            => (_client == null || _assemblyBomService == null)
                ? null
                : new BomCompareViewModel(_client, _assemblyBomService, mapping, assemblyPk, BomKeyword, _logger);

        /// <summary>Returns the matched BOM table's feature name; null when no BOM service is wired.</summary>
        internal string? GetBomTableName()
            => _assemblyBomService?.GetBomTableName(BomKeyword);

        // ── Constructor ───────────────────────────────────────────────────────

        /// <summary>
        /// Builds the task pane ViewModel over the injected Part Sync modules.
        /// The coordinator owns the document model and all Part Sync workflow;
        /// the ViewModel only projects it into bindable properties. The host
        /// drives the initial document evaluation — construction leaves the
        /// pane unprojected until <see cref="ProjectDocumentUpdate"/> runs.
        /// </summary>
        /// <param name="coordinator">Part Sync coordinator owning state and workflow.</param>
        /// <param name="bomReadinessContext">
        /// The narrow readiness context BOM Compare consumes — composed by the
        /// host over the concrete coordinator.
        /// </param>
        /// <param name="dispatcher">STA dispatcher for marshalling UI-thread work.</param>
        /// <param name="client">Active InvenTree client, or null when no server is configured.</param>
        /// <param name="mappingProvider">Current property mapping provider.</param>
        /// <param name="configProvider">Config persistence (BOM keyword), or null.</param>
        /// <param name="createPartValidator">Create Part validation service, or null to hide the button.</param>
        /// <param name="logger">Diagnostic seam for presentation-boundary failures; defaults to no-op.</param>
        internal TaskPaneViewModel(
            IPartSyncCoordinator coordinator,
            IBomReadinessContext bomReadinessContext,
            IHostStaDispatcher dispatcher,
            IInventreeClient? client,
            IPropertyMappingProvider? mappingProvider = null,
            IConfigProvider? configProvider = null,
            ICreatePartValidationErrorService? createPartValidator = null,
            IAddinLogger? logger = null)
        {
            _coordinator = coordinator ?? throw new ArgumentNullException(nameof(coordinator));
            _bomReadinessContext = bomReadinessContext ?? throw new ArgumentNullException(nameof(bomReadinessContext));
            _dispatcher = dispatcher ?? throw new ArgumentNullException(nameof(dispatcher));
            _logger = logger ?? new NullAddinLogger();
            _client = client;
            _mappingProvider = mappingProvider;
            _configProvider = configProvider;
            _validationService = createPartValidator;

            _coordinator.Changed += OnCoordinatorChanged;
            RefreshMappingResult();
        }

        // ── Host-routed projection entry points ───────────────────────────────
        // TaskPaneControl invokes the coordinator's lifecycle methods on each
        // SolidWorks callback and hands the results here; these methods never
        // call document-lifecycle members themselves.

        /// <summary>
        /// Projects the pane for the coordinator's current document state:
        /// Task Pane State kind → status wording, enabled flags, the IPN text
        /// box, and section visibility. Called by the host after
        /// <see cref="IPartSyncCoordinator.UpdateDocument"/>.
        /// </summary>
        internal void ProjectDocumentUpdate()
        {
            if (_projectedGeneration != _coordinator.Generation)
            {
                _statusModel.Resolve("Document");
                InvalidateStatus();
            }
            _projectedGeneration = _coordinator.Generation;
            RefreshMappingResult();
            ProjectGuidance();

            if (_coordinator.Kind == TaskPaneStateKind.Empty)
            {
                ResetDocumentPanel();
                NotifyBomVisibility();
                RefreshStatus();
                return;
            }

            var document = _coordinator.Document!;

            if (_coordinator.Kind == TaskPaneStateKind.Unsupported)
            {
                ResetDocumentPanel();
                RefreshStatus();
                return;
            }

            if (_coordinator.Kind == TaskPaneStateKind.Unlinked)
            {
                ResetDocumentPanel();
                CreatePartEnabled = CanCreatePart();
                NotifyBomVisibility();
                RefreshStatus();
                return;
            }

            // LINKED or POPULATED: a session that survived document revalidation
            // is projected by the coordinator Changed event; presentation only
            // needs enable/disable state and status wording.

            if (string.IsNullOrEmpty(document.Ipn))
            {
                // LINKED-by-PK — no IPN property to show.
                PartNumber = string.Empty;
                FetchEnabled = ShouldEnableFetch();
                CreatePartEnabled = false;
                PropertiesSectionVisible = true;
                NotifyBomVisibility();
                RefreshStatus();
                return;
            }

            // LINKED-by-IPN (or POPULATED on an IPN-bearing document).
            PartNumber = document.Ipn;
            PropertiesSectionVisible = true;
            FetchEnabled = ShouldEnableFetch();
            CreatePartEnabled = CanCreatePart();
            NotifyBomVisibility();
            RefreshStatus();
        }

        /// <summary>
        /// Maps a document-property-change classification onto presentation:
        /// a re-evaluation re-projects the pane, a divergent refresh clears a
        /// stale status, everything else is a no-op. Called by the host after
        /// <see cref="IPartSyncCoordinator.NotifyDocumentPropertyChanged"/>.
        /// </summary>
        internal void ProjectPropertyChange(PartSyncPropertyChange change)
        {
            RefreshMappingResult();
            switch (change)
            {
                case PartSyncPropertyChange.EchoConsumed:
                case PartSyncPropertyChange.Ignored:
                    return;
                case PartSyncPropertyChange.Reevaluated:
                    InvalidateStatus();
                    ProjectDocumentUpdate();
                    return;
                case PartSyncPropertyChange.RefreshedDivergent:
                    InvalidateStatus();
                    return;
                case PartSyncPropertyChange.Refreshed:
                    return;
            }
        }

        /// <summary>
        /// Clears the projected pane when the last document is closed. Called
        /// by the host after <see cref="IPartSyncCoordinator.NotifyDocumentClosed"/>.
        /// </summary>
        internal void ProjectDocumentClosed()
        {
            _projectedGeneration = _coordinator.Generation;
            ResetDocumentPanel();
            ProjectGuidance();
            NotifyBomVisibility();
        }

        /// <summary>
        /// Updates the client this pane composes dialogs against and re-projects.
        /// Called by the host after <see cref="IPartSyncCoordinator.UpdateClient"/>
        /// — in-flight work is already invalidated there.
        /// </summary>
        public void UpdateClient(IInventreeClient? client)
        {
            _client = client;
            InvalidateStatus();
            ProjectDocumentUpdate();
        }

        /// <summary>Updates the create-part validation service.</summary>
        public void UpdateCreatePartValidationService(ICreatePartValidationErrorService? service)
        {
            _validationService = service;
        }

        /// <summary>
        /// Stores the new property-mapping provider for composition, then
        /// re-projects: the full pane when no Part Sync session is installed,
        /// or the lighter session-preserving refresh otherwise. Called by the
        /// host after <see cref="IPartSyncCoordinator.UpdateMapping"/> — the
        /// coordinator has already re-captured under the new mapping.
        /// </summary>
        /// <param name="mappingProvider">The new provider, or null to clear.</param>
        public void UpdateMapping(IPropertyMappingProvider? mappingProvider)
        {
            _mappingProvider = mappingProvider;
            InvalidateStatus();
            if (_coordinator.FetchedPart == null)
                ProjectDocumentUpdate();
            else
                RefreshPreservingSession();
        }

        /// <summary>
        /// Mapping changed while a session is installed: refresh command state
        /// and status without tearing down presentation.
        /// </summary>
        private void RefreshPreservingSession()
        {
            RefreshMappingResult();
            RefreshStatus();
            RefreshCommandStates();
        }

        /// <summary>
        /// The Settings window's Save outcome — routed by the host after the
        /// dialog closes and the client/mapping propagation ran, so a resulting
        /// client update cannot resolve the entry before it shows. The caller
        /// passes the fact — the footer's severity and the diagnostic it
        /// reported — and the pane owns the wording: a "Saved …" line gains
        /// the Settings context the dialog carried itself; any other line
        /// lands verbatim.
        /// </summary>
        internal void NotifySettingsSaveCompleted(StatusSeverity severity, string? diagnostic)
        {
            SetStatus(SettingsSaveText(diagnostic), severity, "Configuration.Save");
        }

        private static string SettingsSaveText(string? diagnostic)
        {
            if (diagnostic is null || diagnostic.Length == 0)
                return "Settings saved.";
            return diagnostic.StartsWith("Saved", StringComparison.Ordinal)
                ? "Settings saved" + diagnostic.Substring("Saved".Length)
                : diagnostic;
        }

        /// <summary>
        /// The connection-domain projection (#241): the host forwards the
        /// latest <see cref="ServerConnectionStatus"/> — the Settings dialog's
        /// state stream, its closing read, or the startup probe — and the pane
        /// maps it onto the strip. A failure verdict publishes a Persistent
        /// Error-tier entry carrying the Settings card's title and the probe
        /// diagnostic; a Connected verdict or an unconfigured config resolves
        /// the domain; every other state carries no verdict and leaves a
        /// standing entry untouched. The domain sits beside Configuration so
        /// the guidance re-projections that resolve whole domains cannot
        /// sweep it — the verdict survives until a newer one arrives.
        /// </summary>
        internal void ProjectConnectionState(ServerConnectionStatus status)
        {
            if (!status.IsSaved || status.Indicator == ServerConnectionIndicator.Connected)
            {
                _statusModel.Resolve("Connection");
            }
            else if (status.Indicator == ServerConnectionIndicator.Failed
                || status.Indicator == ServerConnectionIndicator.AuthenticationRequired)
            {
                // An incomplete config has no probe diagnostic — the title
                // already names the missing credential.
                SetStatus(status.Title, StatusSeverity.Error, "Connection",
                    status.IsComplete ? status.ConnectionLine : null,
                    StatusPersistence.Persistent);
                return;
            }

            // NotTested and Testing carry no verdict: a standing entry stays.
            ProjectStatus();
        }

        // ── Create Part ───────────────────────────────────────────────────────

        /// <summary>
        /// Whether the Create Part dialog blocks until InvenTree assigns a
        /// server-generated IPN. Persisted via the config provider.
        /// </summary>
        public bool WaitForServerAssignedIpn { get; set; }

        /// <summary>
        /// Creates the Create Part dialog ViewModel and hands it to the
        /// caller-supplied show callback. The coordinator mints the session-family
        /// token up front; when the dialog produces a part, the coordinator
        /// performs the stale-validated commit (document writes + session
        /// install) so a document switch mid-dialog can never write to the
        /// wrong document.
        /// </summary>
        /// <param name="showDialog">Host callback that shows the dialog modally.</param>
        public void OpenCreatePartWindow(Action<CreatePartViewModel> showDialog)
        {
            if (_client == null || !IsPartOrAssemblyDocument || !CanCreatePart() || _validationService == null)
                return;

            var token = _coordinator.BeginCreatePart();
            var documentName = _coordinator.Document?.Name ?? string.Empty;

            var vm = new CreatePartViewModel(
                _client,
                _validationService,
                documentName,
                _mappingProvider,
                waitForServerAssignedIpn: WaitForServerAssignedIpn,
                documentType: _coordinator.Document!.DocumentType);

            vm.PartCreated += (_, part) =>
            {
                var result = _coordinator.CompleteCreatePart(token, part);
                if (result.Outcome != PartSyncOutcome.Success)
                {
                    // Stale/Cancelled stay silent — a stale completion never
                    // touches a newer operation's status — but outcomes with a
                    // diagnostic (e.g. the created part carried no server-assigned
                    // InvenTree Part PK) must surface on the status strip.
                    MapTerminalOutcome(result, "Document.CreatePart");
                    return;
                }

                PartNumber = result.Ipn ?? part.Ipn ?? string.Empty;
                FetchEnabled = ShouldEnableFetch();
                CreatePartEnabled = CanCreatePart();
                PropertiesSectionVisible = true;

                // MarkPopulated is generation-stable, so the watermark never
                // re-projects this transition — resolve the stale guidance
                // entry (e.g. an UNLINKED document's not-linked hint) here.
                ProjectGuidance();

                var ipnNotice = vm.IpnMismatchNotice;
                SetStatus(
                    ipnNotice ?? "Part created in InvenTree.",
                    ipnNotice != null ? StatusSeverity.Warning : StatusSeverity.Success,
                    "Document.CreatePart");
            };

            showDialog(vm);

            // Remember the choice for the next Create Part dialog in this SolidWorks session.
            WaitForServerAssignedIpn = vm.WaitForServerAssignedIpn;

            if (_configProvider != null)
            {
                try
                {
                    var config = _configProvider.GetServerConfig();
                    if (config != null)
                    {
                        config.WaitForServerAssignedIpn = vm.WaitForServerAssignedIpn;
                        _configProvider.SaveServerConfig(config);
                    }
                }
                catch
                {
                    // Non-fatal: the preference lives in memory for this session.
                }
            }
        }

        // ── Fetch ─────────────────────────────────────────────────────────────

        /// <summary>
        /// Fetches part data from InvenTree. The coordinator decides between the
        /// stamped-PK path and the IPN path, clears any installed session before
        /// the first await, and guards the completion against staleness; this
        /// method only maps the typed outcome onto status text and prompts.
        /// </summary>
        public async Task FetchPartAsync()
        {
            // The Task Pane buttons discard this Task — a thrown exception
            // must surface here, never as an unobserved faulted Task.
            try
            {
                // The box IPN belongs to the last projected generation: a commit's
                // recapture can install a new document while dropping nothing —
                // no Changed, no host notification yet — leaving the watermark
                // stale. Re-project before reading the box so a superseded
                // document's IPN never reaches FetchAsync (#317).
                ReprojectIfGenerationAdvanced();

                RefreshMappingResult();
                if (_mappingResult?.CanFetch != true)
                    return;

                var ipn = PartNumber;

                // Both guards stay silent: the persistent guidance entries
                // projected from document and config state already display
                // the reason — a Fetch attempt emits no transient.
                if (!DocumentHasStampedPk && string.IsNullOrEmpty(ipn))
                    return;

                if (_client == null)
                    return;

                SetStatus("Fetching from InvenTree…", StatusSeverity.None, "Document.Fetch");

                var result = await _coordinator.FetchAsync(ipn).ConfigureAwait(false);
                await ApplyFetchOutcomeAsync(result).ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                _logger.LogError("FetchPartAsync failed at the pane boundary.", ex);
                RunOnUiThread(() => SetStatus($"Error: {ExceptionText.ForUser(ex)}", StatusSeverity.Error, "Document.Fetch"));
            }
        }

        /// <summary>
        /// Maps a fetch outcome to presentation. Confirmation outcomes prompt on
        /// the UI thread, then resume through the coordinator and re-enter the
        /// loop so a resume outcome flows through the same terminal mapping.
        /// </summary>
        private async Task ApplyFetchOutcomeAsync(PartSyncResult result)
        {
            while (true)
            {
                var shouldResume = false;
                var approved = false;
                var linkMismatchDeclined = false;

                RunOnUiThread(() =>
                {
                    switch (result.Outcome)
                    {
                        case PartSyncOutcome.DuplicateIpnConfirmation:
                            shouldResume = result.Confirmation != null;
                            approved = result.MatchedCandidate != null
                                && ConfirmDuplicateIpn(
                                    result.Candidates ?? Array.Empty<PartSnapshot>(),
                                    result.MatchedCandidate);
                            break;
                        case PartSyncOutcome.LinkMismatchConfirmation:
                            shouldResume = result.Confirmation != null;
                            approved = result.FetchedPart != null
                                && ConfirmLinkMismatch(
                                    result.DocumentIpn ?? string.Empty,
                                    result.DocumentRevision ?? string.Empty,
                                    result.FetchedPart);
                            linkMismatchDeclined = shouldResume && !approved;
                            if (linkMismatchDeclined)
                                SetStatus("Fetch cancelled — Link Mismatch.", StatusSeverity.Warning, "Document.Fetch");
                            break;
                        default:
                            MapTerminalOutcome(result);
                            break;
                    }
                });

                if (!shouldResume || result.Confirmation == null)
                    return;

                result = await _coordinator
                    .ResumeConfirmationAsync(result.Confirmation, approved)
                    .ConfigureAwait(false);
            }
        }

        /// <summary>
        /// Maps a terminal (non-confirmation) outcome to status text. Stale and
        /// Cancelled intentionally do nothing — a stale completion must never
        /// touch a newer operation's status, and cancellation leaves whatever
        /// status the decline path already set.
        /// </summary>
        private void MapTerminalOutcome(PartSyncResult result, string domain = "Document.Fetch")
        {
            switch (result.Outcome)
            {
                case PartSyncOutcome.Success:
                    if (!string.IsNullOrEmpty(result.Ipn))
                        PartNumber = result.Ipn!;
                    PropertiesSectionVisible = true;
                    _statusModel.Resolve(domain);
                    InvalidateStatus();
                    break;
                case PartSyncOutcome.PartNotFound:
                    SetStatus(
                        result.PartPk > 0
                            ? $"No part found in InvenTree for PK: {result.PartPk}"
                            : $"No part found in InvenTree for: {result.Ipn}",
                        StatusSeverity.Warning, domain);
                    break;
                case PartSyncOutcome.DuplicateNoRevisionMatch:
                case PartSyncOutcome.DuplicateAmbiguous:
                    SetStatus(PartSyncWording.DuplicateIpnStatus(result), StatusSeverity.Error, domain);
                    break;
                case PartSyncOutcome.SucceededWithWarning:
                    SetStatus(result.Diagnostic ?? string.Empty, StatusSeverity.Warning, domain);
                    break;
                case PartSyncOutcome.InvalidOperation:
                    if (!string.IsNullOrEmpty(result.Diagnostic))
                        SetStatus(result.Diagnostic!, StatusSeverity.Warning, domain);
                    break;
                case PartSyncOutcome.Failed:
                    SetStatus($"Error: {result.Diagnostic}", StatusSeverity.Error, domain);
                    break;
                case PartSyncOutcome.Stale:
                case PartSyncOutcome.Cancelled:
                case PartSyncOutcome.DuplicateIpnConfirmation:
                case PartSyncOutcome.LinkMismatchConfirmation:
                case PartSyncOutcome.MissingPropertyConfirmation:
                    break;
            }
        }

        // ── Apply (InvenTree → SolidWorks) ────────────────────────────────────

        /// <summary>Applies the fetched Name to the SolidWorks document.</summary>
        public Task ApplyNameToDocument() => ApplyFieldAsync(ApplyField.Name, "Name applied.");

        /// <summary>Applies the fetched Notes to the SolidWorks document.</summary>
        public Task ApplyNotesToDocument() => ApplyFieldAsync(ApplyField.Notes, "Notes applied.");

        /// <summary>Applies the fetched Description to the SolidWorks document.</summary>
        public Task ApplyDescriptionToDocument() => ApplyFieldAsync(ApplyField.Description, "Description applied.");

        /// <summary>Applies the fetched PK to the SolidWorks document.</summary>
        public Task ApplyPkToDocument() => ApplyFieldAsync(ApplyField.Pk, "PK applied.");

        /// <summary>
        /// Applies one field. The coordinator registers write echoes before
        /// every document write; a missing mapped property produces a
        /// confirmation outcome that prompts here and resumes through the
        /// coordinator.
        /// </summary>
        private async Task ApplyFieldAsync(ApplyField field, string successText)
        {
            var domain = $"Document.Apply.{field}";
            // The Task Pane buttons discard this Task — a thrown exception
            // (e.g. a COMException from a Document Property write) must
            // surface here, never as an unobserved faulted Task.
            try
            {
                if (Fetched == null || _mappingResult?.CanUseForPartSync != true)
                    return;

                var result = _coordinator.Apply(field);

                if (result.Outcome == PartSyncOutcome.MissingPropertyConfirmation && result.Confirmation != null)
                {
                    var approved = ConfirmMissingProperties(
                        result.MissingProperties ?? Array.Empty<string>());
                    result = await _coordinator
                        .ResumeConfirmationAsync(result.Confirmation, approved)
                        .ConfigureAwait(false);
                    if (!approved)
                        return;
                }

                RunOnUiThread(() =>
                {
                    switch (result.Outcome)
                    {
                        case PartSyncOutcome.Success:
                            SetStatus(successText, StatusSeverity.Success, domain);
                            break;
                        case PartSyncOutcome.Failed:
                            SetStatus($"Error: {result.Diagnostic}", StatusSeverity.Error, domain);
                            break;
                        case PartSyncOutcome.InvalidOperation:
                            if (!string.IsNullOrEmpty(result.Diagnostic))
                                SetStatus($"Error: {result.Diagnostic}", StatusSeverity.Error, domain);
                            break;
                        case PartSyncOutcome.Stale:
                            break;
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("ApplyFieldAsync failed at the pane boundary.", ex);
                RunOnUiThread(() => SetStatus($"Error: {ExceptionText.ForUser(ex)}", StatusSeverity.Error, domain));
            }
        }

        // ── Push (SolidWorks → InvenTree) ─────────────────────────────────────

        /// <summary>Pushes the SolidWorks document Revision to the InvenTree part.</summary>
        public Task PushRevisionToInventreeAsync() =>
            PushFieldAsync(PushField.Revision, "Pushing revision to InvenTree…", "Revision pushed to InvenTree.");

        /// <summary>Pushes the SolidWorks document Name to the InvenTree part.</summary>
        public Task PushNameToInvenTreeAsync() =>
            PushFieldAsync(PushField.Name, "Pushing name to InvenTree…", "Name pushed to InvenTree.");

        /// <summary>Pushes the SolidWorks document Notes to the InvenTree part.</summary>
        public Task PushNotesToInvenTreeAsync() =>
            PushFieldAsync(PushField.Notes, "Pushing notes to InvenTree…", "Notes pushed to InvenTree.");

        /// <summary>Pushes the SolidWorks document Description to the InvenTree part.</summary>
        public Task PushDescriptionToInvenTreeAsync() =>
            PushFieldAsync(PushField.Description, "Pushing description to InvenTree…", "Description pushed to InvenTree.");

        /// <summary>
        /// Pushes one field. The coordinator captures the mapped document value
        /// on the STA thread, updates off-thread, and commits the session
        /// mutation through a validated dispatcher callback.
        /// </summary>
        private async Task PushFieldAsync(PushField field, string busyText, string successText)
        {
            var domain = $"Document.Push.{field}";
            // The Task Pane buttons discard this Task — a thrown exception
            // must surface here, never as an unobserved faulted Task.
            try
            {
                if (!HasSessionAndHealthyMapping || _client == null)
                    return;

                if (field == PushField.Revision && (Fetched?.Pk ?? 0) == 0)
                {
                    SetStatus("Error: cannot push revision — InvenTree part ID is missing.", StatusSeverity.Error, domain);
                    return;
                }

                SetStatus(busyText, StatusSeverity.None, domain);

                var result = await _coordinator.PushAsync(field).ConfigureAwait(false);

                RunOnUiThread(() =>
                {
                    switch (result.Outcome)
                    {
                        case PartSyncOutcome.Success:
                            SetStatus(successText, StatusSeverity.Success, domain);
                            break;
                        case PartSyncOutcome.Failed:
                        case PartSyncOutcome.InvalidOperation:
                            if (!string.IsNullOrEmpty(result.Diagnostic))
                                SetStatus($"Error: {result.Diagnostic}", StatusSeverity.Error, domain);
                            break;
                        case PartSyncOutcome.Stale:
                            break;
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("PushFieldAsync failed at the pane boundary.", ex);
                RunOnUiThread(() => SetStatus($"Error: {ExceptionText.ForUser(ex)}", StatusSeverity.Error, domain));
            }
        }

        /// <summary>
        /// Pushes a SolidWorks viewport screenshot to the InvenTree part's
        /// image field. When <paramref name="imageOverride"/> is null the host's
        /// <see cref="CaptureImageForPush"/> provides the capture (including the
        /// crop rectangle); the coordinator then uploads off-thread, refreshes
        /// the thumbnail, and commits it through a validated callback.
        /// </summary>
        /// <param name="imageOverride">
        /// Direct image override (tests). When supplied the image is used as-is,
        /// uncropped, and is NOT disposed by this method.
        /// </param>
        public async Task PushImageAsync(Image? imageOverride = null)
        {
            const string domain = "Document.PushImage";
            // The Task Pane buttons discard this Task — a thrown exception
            // must surface here, never as an unobserved faulted Task. The
            // catch sits beside the finally so a host-provided capture is
            // still disposed on the thrown path.
            Image? image = null;
            var ownImage = false;
            try
            {
                if (Fetched == null || _client == null || _mappingResult?.CanUseForPartSync != true)
                    return;

                image = imageOverride;
                var cropRect = Rectangle.Empty;

                if (image == null)
                {
                    var captured = CaptureImageForPush?.Invoke();
                    if (captured == null)
                        return;
                    image = captured.Value.Image;
                    cropRect = captured.Value.CropRect;
                    ownImage = true;
                }

                SetStatus("Pushing image to InvenTree…", StatusSeverity.None, domain);

                var result = await _coordinator.PushImageAsync(image, cropRect).ConfigureAwait(false);

                RunOnUiThread(() =>
                {
                    switch (result.Outcome)
                    {
                        case PartSyncOutcome.Success:
                            SetStatus("Image pushed to InvenTree.", StatusSeverity.Success, domain);
                            break;
                        case PartSyncOutcome.SucceededWithWarning:
                            _statusModel.Resolve(domain);
                            SetStatus(result.Diagnostic ?? "Image pushed.", StatusSeverity.Warning, domain);
                            break;
                        case PartSyncOutcome.Failed:
                        case PartSyncOutcome.InvalidOperation:
                            if (!string.IsNullOrEmpty(result.Diagnostic))
                                SetStatus($"Error: {result.Diagnostic}", StatusSeverity.Error, domain);
                            break;
                        case PartSyncOutcome.Stale:
                            break;
                    }
                });
            }
            catch (Exception ex)
            {
                _logger.LogError("PushImageAsync failed at the pane boundary.", ex);
                RunOnUiThread(() => SetStatus($"Error: {ExceptionText.ForUser(ex)}", StatusSeverity.Error, domain));
            }
            finally
            {
                if (ownImage)
                    image!.Dispose();
            }
        }

        // ── Property-change notifications ─────────────────────────────────────

        /// <summary>
        /// Re-raises PropertyChanged for all document-value projections.
        /// Called when the coordinator reports a document change (refresh,
        /// property change, session install/drop).
        /// </summary>
        private void NotifyDocumentProperties()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentNotes)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentRevision)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentDescription)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentPk)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RevisionMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DescriptionMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PkMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyPkEnabled)));
        }

        /// <summary>
        /// Re-raises PropertyChanged for all session-projection properties.
        /// Called whenever the coordinator's <see cref="IPartSyncCoordinator.Changed"/>
        /// event fires — session install, drop, apply, push, thumbnail update.
        /// </summary>
        private void NotifySessionProperties()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NamePreview)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesPreview)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RevisionPreview)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DescriptionPreview)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PkPreview)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailBytes)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(InStockDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(OrderingDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NotesMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(RevisionMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DescriptionMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PkMatch)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyNameEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyNotesEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyDescriptionEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ApplyPkEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PushNameEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PushNotesEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PushDescriptionEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PushRevisionVisible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PushImageVisible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ThumbnailPlaceholderVisible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PartLinkEnabled)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(CurrentInvenTreePk)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BomButtonEnabled)));
            NotifyFlagDisplays();
        }

        private void NotifyFlagDisplays()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ActiveValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AssemblyDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(AssemblyValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ComponentDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(ComponentValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PurchaseableDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(PurchaseableValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SalableDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SalableValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrackableDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TrackableValue)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TestableDisplay)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TestableValue)));
        }

        private void NotifyBomVisibility()
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BomSectionVisible)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(BomButtonEnabled)));
        }

        private void OnCoordinatorChanged(object? sender, EventArgs e) =>
            RunOnUiThread(ReprojectIfGenerationAdvanced);

        /// <summary>
        /// The single reprojection check, run on the UI thread: when the
        /// coordinator's document generation has moved past the watermark —
        /// a commit's recapture discovered a transition the host has not
        /// routed yet — the stored fields belong to the superseded document
        /// and are rebuilt through <see cref="ProjectDocumentUpdate"/>.
        /// Called both from <see cref="OnCoordinatorChanged"/> (where the
        /// generation is read at callback-execution time, after any
        /// intervening discovery) and from pane-initiated boundaries that
        /// consume a stored projection — a recapture that dropped nothing
        /// raises no Changed at all, so the watermark is the only signal.
        /// The notifies still run: ProjectDocumentUpdate alone raises
        /// nothing for the computed previews.
        /// </summary>
        private void ReprojectIfGenerationAdvanced()
        {
            if (_coordinator.Generation != _projectedGeneration)
                ProjectDocumentUpdate();
            NotifyDocumentProperties();
            NotifySessionProperties();
        }

        private void ResetDocumentPanel()
        {
            PartNumber = string.Empty;
            FetchEnabled = false;
            CreatePartEnabled = false;
            PropertiesSectionVisible = false;
        }

        // ── Commands ──────────────────────────────────────────────────────────

        /// <summary>Raises <see cref="SettingsRequested"/>.</summary>
        public void RequestSettings() => SettingsRequested?.Invoke(this, EventArgs.Empty);

        /// <summary>Raises <see cref="CompareBomRequested"/>.</summary>
        public void RequestCompareBom() => CompareBomRequested?.Invoke(this, EventArgs.Empty);

        /// <summary>Opens the current part's InvenTree page in the default browser.</summary>
        public void OpenPartInBrowser()
        {
            var url = _coordinator.GetPartWebUrl();
            if (url == null) return;
            OpenBrowserUrl(url);
        }

        // ── Mapping / status / threading internals ────────────────────────────

        private MappingResult? _mappingResult;

        private MappingResult GetMappingResultOrDefault() =>
            _mappingProvider?.GetMappingResult()
            ?? new MappingResult(MappingHealth.Healthy, PropertyMappingConfig.WithDefaults());

        private void RefreshMappingResult() =>
            _mappingResult = GetMappingResultOrDefault();

        /// <summary>
        /// Recomputes all command enable/disable flags from the current document
        /// state and mapping health, then raises the PropertyChanged events that
        /// keep the Task Pane buttons in sync.
        /// </summary>
        private void RefreshCommandStates()
        {
            FetchEnabled = ShouldEnableFetch();
            CreatePartEnabled = CanCreatePart();

            NotifySessionProperties();
            NotifyBomVisibility();
        }

        // Mapping-health warnings take precedence over document/client status messages,
        // so any state change that could hide a schema mismatch must re-evaluate here.
        private void RefreshStatus()
        {
            RefreshMappingResult();
            _statusModel.Resolve("MappingHealth");
            var status = _mappingResult!.FullStatusMessage;
            switch (_mappingResult!.Health)
            {
                case MappingHealth.Invalid:
                    PublishMappingHealth(status, StatusSeverity.Error);
                    break;
                case MappingHealth.NeedsUpgrade:
                case MappingHealth.NewerSchema:
                    PublishMappingHealth(status, StatusSeverity.Warning);
                    break;
                default:
                    ProjectStatus();
                    break;
            }
        }

        /// <summary>
        /// Re-projects the persistent guidance entries from document and
        /// config state (ADR-0024): each fact emits only while it needs
        /// attention, so a healthy state resolves its domain and publishes
        /// nothing. Called on every document or client state change — the
        /// entries decay on the same change, with no manual clears. Publish
        /// order is the tiebreak among equal severities (newest wins): the
        /// Configuration fact first so a Document Type warning outranks it.
        /// </summary>
        private void ProjectGuidance()
        {
            _statusModel.Resolve("Configuration");
            if (_client == null)
                _statusModel.Publish(new StatusEntry(
                    "No server configured — click ⚙ Settings to get started",
                    StatusSeverity.Warning, StatusPersistence.Persistent, "Configuration"));

            _statusModel.Resolve("Document.Guidance");
            switch (_coordinator.Kind)
            {
                case TaskPaneStateKind.Empty:
                    EmitGuidance(
                        "Open a part or assembly in SolidWorks to get started.",
                        StatusSeverity.None);
                    break;
                case TaskPaneStateKind.Unsupported:
                    EmitGuidance(
                        "Drawings are not supported — open a part or assembly.",
                        StatusSeverity.Warning);
                    break;
                case TaskPaneStateKind.Unlinked:
                    EmitGuidance(
                        "This document is not linked to InvenTree. Add an IPN or use Create InvenTree P/N.",
                        StatusSeverity.None);
                    break;
            }
            ProjectStatus();

            void EmitGuidance(string text, StatusSeverity severity) =>
                _statusModel.Publish(new StatusEntry(
                    text, severity, StatusPersistence.Persistent, "Document.Guidance"));
        }

        // Guidance hints still publish Transient entries until #285 re-platforms
        // them; a hint written in the same pass would reign over the persistent
        // health entry and hide it where the reading already owned the strip.
        private void PublishMappingHealth(string status, StatusSeverity severity)
        {
            _statusModel.Resolve("Document.Guidance");
            _statusModel.Resolve("Configuration");
            SetStatus(status, severity, "MappingHealth", status, StatusPersistence.Persistent);
        }

        private void SetStatus(string text, StatusSeverity severity, string domain, string? toolTip = null,
            StatusPersistence persistence = StatusPersistence.Transient)
        {
            _statusModel.Publish(new StatusEntry(text, severity, persistence, domain, toolTip));
            ProjectStatus();
        }

        private void InvalidateStatus()
        {
            _statusModel.InvalidateTransients();
            ProjectStatus();
        }

        private void ProjectStatus()
        {
            var current = _statusModel.Current;
            StatusText = current?.Text ?? string.Empty;
            StatusToolTip = _statusModel.ToolTip;
            StatusSeverity = current?.Severity ?? StatusSeverity.None;
        }

        /// <summary>Marshals an action onto the STA/UI thread via the dispatcher.</summary>
        private void RunOnUiThread(Action action) => _dispatcher.Run(action);

        /// <summary>
        /// Detaches the coordinator <see cref="IPartSyncCoordinator.Changed"/>
        /// subscription so the pane cannot be notified — or retained — after
        /// the Task Pane unloads. Called by the host before it disposes the
        /// coordinator; later calls are safe.
        /// </summary>
        public void Dispose() =>
            _coordinator.Changed -= OnCoordinatorChanged;
    }

    /// <summary>Visual severity of the status-bar message.</summary>
    public enum StatusSeverity
    {
        /// <summary>No status / neutral.</summary>
        None,
        /// <summary>Successful operation.</summary>
        Success,
        /// <summary>Non-fatal warning.</summary>
        Warning,
        /// <summary>Operation failed.</summary>
        Error,
    }
}
