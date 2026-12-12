using System;
using System.IO;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swpublished;
using SwInventreeAddin;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.Logging;
using SwInventreeAddin.SolidWorks;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.AddIn
{
    /// <summary>
    /// Entry point for the SolidWorks COM add-in.
    /// SolidWorks instantiates this class via COM when the add-in loads.
    /// 
    /// The ComRegisterFunction / ComUnregisterFunction methods are called
    /// automatically by RegAsm and write the SolidWorks-specific registry
    /// entries that make this add-in visible in the SolidWorks Add-ins dialog.
    /// </summary>
    [ComVisible(true)]
    [Guid("7C3E9A2F-4B61-4D8F-A2E5-1F6C9B3D8E47")]
    public class SwAddin : ISwAddin
    {
        /// <summary>
        /// Static constructor — runs once when SolidWorks first loads this class,
        /// before any instance is created or any HttpClient is allocated.
        /// </summary>
        static SwAddin()
        {
            // .NET Framework 4.8 defaults to TLS 1.0; InvenTree requires TLS 1.2+.
            // Setting this here (rather than in ConnectToSW) guarantees it covers every
            // HttpClient in the process, including those in SettingsWindow.
            System.Net.ServicePointManager.SecurityProtocol =
                System.Net.SecurityProtocolType.Tls12 | System.Net.SecurityProtocolType.Tls13;

            // Registers an assembly resolver so .NET can find dependency DLLs
            // in the add-in's own folder, not just the SolidWorks installation folder.
            AppDomain.CurrentDomain.AssemblyResolve += (sender, args) =>
            {
                var addinDir = Path.GetDirectoryName(
                    Assembly.GetExecutingAssembly().Location) ?? string.Empty;

                // Strip the version/culture info to get just the DLL name
                var assemblyName = new AssemblyName(args.Name).Name + ".dll";
                var fullPath = Path.Combine(addinDir, assemblyName);

                return File.Exists(fullPath)
                    ? Assembly.LoadFrom(fullPath)
                    : null;  // return null = let .NET try its normal search
            };
        }

        private const string AddinGuid = "7C3E9A2F-4B61-4D8F-A2E5-1F6C9B3D8E47";
        private const string AddinTitle = "InvenTree Link";
        private const string AddinDescription = "Exchange part and assembly data between SOLIDWORKS and InvenTree.";

        /// <summary>
        /// Called automatically by RegAsm /codebase — writes the registry keys
        /// that tell SolidWorks this add-in exists and should appear in its menu.
        /// </summary>
        [ComRegisterFunction]
        public static void RegisterFunction(System.Type t)
        {
            // HKLM key: SolidWorks reads this to discover the add-in
            using (var hklm = Registry.LocalMachine.CreateSubKey(
                $@"SOFTWARE\SolidWorks\Addins\{{{AddinGuid}}}"))
            {
                hklm.SetValue(null, 0);               // 0 = don't force load at startup
                hklm.SetValue("Title", AddinTitle);
                hklm.SetValue("Description", AddinDescription);
            }

            // HKCU key: per-user load-at-startup preference (1 = enabled)
            using (var hkcu = Registry.CurrentUser.CreateSubKey(
                $@"Software\SolidWorks\Addins\{{{AddinGuid}}}"))
            {
                hkcu.SetValue(null, 1);   // 1 = load automatically on SolidWorks start
            }
        }

        /// <summary>
        /// Called automatically by RegAsm /u — removes the SolidWorks registry
        /// entries when the add-in is unregistered.
        /// </summary>
        [ComUnregisterFunction]
        public static void UnregisterFunction(System.Type t)
        {
            Registry.LocalMachine.DeleteSubKey(
                $@"SOFTWARE\SolidWorks\Addins\{{{AddinGuid}}}", throwOnMissingSubKey: false);
            Registry.CurrentUser.DeleteSubKey(
                $@"Software\SolidWorks\Addins\{{{AddinGuid}}}", throwOnMissingSubKey: false);
        }

        private ISldWorks? _swApp;
        private SldWorks? _swEvents;   // concrete class needed to subscribe to COM events
        private PartDoc? _partDocEvents;
        private AssemblyDoc? _assemblyDocEvents;
        private bool _hasActiveDoc;  // tracks whether a document was open on last check
        private TaskPaneControl? _taskPaneControl;
        private ITaskpaneView? _taskPaneView;
        private System.Net.Http.HttpClient? _httpClient;
        private int _addinCookie;
        private EncryptedConfigProvider? _configProvider;
        // Volatile: replaced on the STA thread, read by the SW Note title source off it.
        private volatile IPropertyMappingProvider? _mappingProvider;
        private FileAddinLogger? _logger;

        public bool ConnectToSW(object thisSW, int cookie)
        {
            try
            {
                _swApp = (ISldWorks)thisSW;
                _addinCookie = cookie;

                // Capture the SolidWorks main window handle for reliable WPF dialog parenting.
                // Process.MainWindowHandle is unreliable inside SW (returns IntPtr.Zero on SW 2026),
                // so we use the COM API instead. See issue #82.
                try
                {
                    var frame = _swApp.IFrameObject() as IFrame;
                    if (frame != null)
                        SolidWorksWindowHandle.Set(new IntPtr(frame.GetHWndx64()));
                }
                catch { /* fallback in SolidWorksWindowHandle.Get handles this */ }

                // Tell SolidWorks our cookie so it can track us
                _swApp.SetAddinCallbackInfo2(0, this, cookie);

                var configProvider = new EncryptedConfigProvider();
                _configProvider = configProvider;
                var config = configProvider.GetServerConfig();

                // One logger for the add-in's lifetime (ADR-0020); the saved
                // API key is registered for redaction before anything is logged.
                _logger = new FileAddinLogger();
                _logger.RegisterSecret(config?.ApiKey);
                _logger.LogInformation("SwAddin connected to SolidWorks.");

                IInventreeClient? inventreeClient = RebuildClient(config);

                var propertyService = new SwDocumentPropertyService(_swApp);
                var viewportService = new SwViewportCaptureService(_swApp);

                _mappingProvider = new PropertyMappingProvider(config?.MappingSourcePath);

                var createPartValidator = new InventreeClientCreatePartValidationErrorService();
                _taskPaneControl = new TaskPaneControl(
                    inventreeClient, propertyService, viewportService, _mappingProvider, _configProvider, createPartValidator,
                    _logger);
                _taskPaneControl.SettingsRequested += OnSettingsRequested;

                _taskPaneControl.UpdateBomState(new SwAssemblyBomService(_swApp, _logger));
                _taskPaneControl.UpdateWaitForServerAssignedIpn(config?.WaitForServerAssignedIpn ?? ServerConfig.DefaultWaitForServerAssignedIpn);

                // #241: the config-derived connection state lands now — a
                // saved URL with no key is already Authentication required.
                // A complete saved config gets one bounded startup probe on a
                // worker thread; ConnectToSW and the SolidWorks load never wait.
                var startupConnectionState = ServerConnectionStatus.From(config);
                _taskPaneControl.ProjectConnectionState(startupConnectionState);
                if (startupConnectionState.IsComplete)
                    StartStartupProbe(config!, configProvider);

                // Refresh the PartNo field whenever the user opens or switches documents.
                // OnIdleNotify detects when the last document is closed (ActiveDoc becomes null).
                _swEvents = (SldWorks)thisSW;
                _swEvents.ActiveDocChangeNotify += OnActiveDocChange;
                _swEvents.DocumentLoadNotify2 += OnDocumentLoad;
                _swEvents.OnIdleNotify += OnIdle;

                var iconPath = System.IO.Path.Combine(
                    System.IO.Path.GetDirectoryName(
                        System.Reflection.Assembly.GetExecutingAssembly().Location) ?? string.Empty,
                    "Resources", "inventree_icon.png");

                _taskPaneView = (ITaskpaneView)_swApp.CreateTaskpaneView2(iconPath, AddinTitle);
                _taskPaneView.DisplayWindowFromHandlex64(_taskPaneControl.Handle.ToInt64());

                return true;
            }
            catch (Exception ex)
            {
                _logger?.LogError("ConnectToSW failed.", ex);
                _logger?.Dispose();
                _logger = null;
                MessageDialog.ShowOK(
                    SolidWorksWindowHandle.Get(),
                    $"InvenTree Link failed to load:{System.Environment.NewLine}{ex.Message}",
                    "InvenTree Link Error",
                    System.Windows.Forms.MessageBoxIcon.Error);
                return false;
            }
        }

        public bool DisconnectFromSW()
        {
            _logger?.LogInformation("SwAddin disconnecting from SolidWorks.");
            try
            {
                DisconnectCore();
            }
            catch (Exception ex)
            {
                _logger?.LogError("DisconnectFromSW failed.", ex);
            }
            finally
            {
                _logger?.Dispose();
                _logger = null;
            }
            return true;
        }

        private void DisconnectCore()
        {
            if (_swEvents != null)
            {
                _swEvents.ActiveDocChangeNotify -= OnActiveDocChange;
                _swEvents.DocumentLoadNotify2 -= OnDocumentLoad;
                _swEvents.OnIdleNotify -= OnIdle;
                _swEvents = null;
            }

            UnsubscribeFromDocumentEvents();
            _taskPaneView?.DeleteView();
            if (_taskPaneView != null)
            {
                Marshal.ReleaseComObject(_taskPaneView);
                _taskPaneView = null;
            }

            if (_taskPaneControl != null)
            {
                _taskPaneControl.SettingsRequested -= OnSettingsRequested;
                _taskPaneControl.Dispose();
                _taskPaneControl = null;
            }

            _httpClient?.Dispose();
            _httpClient = null;

            if (_swApp != null)
            {
                Marshal.ReleaseComObject(_swApp);
                _swApp = null;
            }
        }

        // ── SolidWorks event callbacks ───────────────────────────────────────
        // A throw inside any COM event callback propagates into the SolidWorks
        // host and is silently swallowed — every callback catches, logs, and
        // returns 0. One identical pattern for all of them.

        private int OnActiveDocChange()
        {
            try
            {
                _hasActiveDoc = (_swApp?.ActiveDoc != null);
                SubscribeToDocumentEvents();
                _taskPaneControl?.NotifyActiveDocumentChanged();
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnActiveDocChange failed.", ex);
                return 0;
            }
        }

        private int OnDocumentLoad(string title, string path)
        {
            try
            {
                _hasActiveDoc = true;
                SubscribeToDocumentEvents();
                _taskPaneControl?.NotifyActiveDocumentChanged();
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocumentLoad failed.", ex);
                return 0;
            }
        }

        /// <summary>
        /// Fires repeatedly when SolidWorks is idle. Checks whether the last document
        /// has been closed — ActiveDoc transitions from non-null to null.
        /// This is the only reliable way to detect "last document closed" because
        /// FileCloseNotify and ActiveDocChangeNotify do NOT fire in that scenario.
        /// </summary>
        private int OnIdle()
        {
            try
            {
                bool hasDoc = (_swApp?.ActiveDoc != null);
                if (_hasActiveDoc && !hasDoc)
                    _taskPaneControl?.NotifyLastDocumentClosed();
                _hasActiveDoc = hasDoc;
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnIdle failed.", ex);
                return 0;
            }
        }

        private void SubscribeToDocumentEvents()
        {
            UnsubscribeFromDocumentEvents();
            var doc = _swApp?.ActiveDoc;
            if (doc == null) return;

            try
            {
                if (doc is PartDoc part)
                {
                    _partDocEvents = part;
                    _partDocEvents.AddCustomPropertyNotify += OnDocCustomPropertyAdd;
                    _partDocEvents.ChangeCustomPropertyNotify += OnDocCustomPropertyChange;
                    _partDocEvents.DeleteCustomPropertyNotify += OnDocCustomPropertyDelete;
                    _partDocEvents.FileSaveAsNotify2 += OnDocFileSaveAs;
                    _partDocEvents.FileSavePostNotify += OnDocSavePost;
                    _partDocEvents.RenamedDocumentNotify += OnDocRenamed;
                }
                else if (doc is AssemblyDoc asm)
                {
                    _assemblyDocEvents = asm;
                    _assemblyDocEvents.AddCustomPropertyNotify += OnDocCustomPropertyAdd;
                    _assemblyDocEvents.ChangeCustomPropertyNotify += OnDocCustomPropertyChange;
                    _assemblyDocEvents.DeleteCustomPropertyNotify += OnDocCustomPropertyDelete;
                    _assemblyDocEvents.FileSaveAsNotify2 += OnDocFileSaveAs;
                    _assemblyDocEvents.FileSavePostNotify += OnDocSavePost;
                    _assemblyDocEvents.RenamedDocumentNotify += OnDocRenamed;
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError("SubscribeToDocumentEvents failed.", ex);
            }
        }

        private void UnsubscribeFromDocumentEvents()
        {
            if (_partDocEvents != null)
            {
                _partDocEvents.AddCustomPropertyNotify -= OnDocCustomPropertyAdd;
                _partDocEvents.ChangeCustomPropertyNotify -= OnDocCustomPropertyChange;
                _partDocEvents.DeleteCustomPropertyNotify -= OnDocCustomPropertyDelete;
                _partDocEvents.FileSaveAsNotify2 -= OnDocFileSaveAs;
                _partDocEvents.FileSavePostNotify -= OnDocSavePost;
                _partDocEvents.RenamedDocumentNotify -= OnDocRenamed;
                Marshal.ReleaseComObject(_partDocEvents);
                _partDocEvents = null;
            }

            if (_assemblyDocEvents != null)
            {
                _assemblyDocEvents.AddCustomPropertyNotify -= OnDocCustomPropertyAdd;
                _assemblyDocEvents.ChangeCustomPropertyNotify -= OnDocCustomPropertyChange;
                _assemblyDocEvents.DeleteCustomPropertyNotify -= OnDocCustomPropertyDelete;
                _assemblyDocEvents.FileSaveAsNotify2 -= OnDocFileSaveAs;
                _assemblyDocEvents.FileSavePostNotify -= OnDocSavePost;
                _assemblyDocEvents.RenamedDocumentNotify -= OnDocRenamed;
                Marshal.ReleaseComObject(_assemblyDocEvents);
                _assemblyDocEvents = null;
            }
        }

        private int OnDocCustomPropertyAdd(string propName, string configuration, string value, int valueType)
        {
            try
            {
                _taskPaneControl?.OnDocumentPropertyChanged(propName, value);
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocCustomPropertyAdd failed.", ex);
                return 0;
            }
        }

        private int OnDocCustomPropertyChange(string propName, string configuration, string oldValue, string newValue, int valueType)
        {
            try
            {
                _taskPaneControl?.OnDocumentPropertyChanged(propName, newValue);
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocCustomPropertyChange failed.", ex);
                return 0;
            }
        }

        private int OnDocCustomPropertyDelete(string propName, string configuration, string value, int valueType)
        {
            try
            {
                _taskPaneControl?.OnDocumentPropertyChanged(propName, string.Empty);
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocCustomPropertyDelete failed.", ex);
                return 0;
            }
        }

        // FileSaveAsNotify2 is the post-notification: it nominally fires after
        // the path has changed, so the recapture inside UpdateDocument sees
        // the new Document Token. FileSaveAsNotify (the pre-notification)
        // would still see the old one; on versions where Notify2 fires early
        // or not at all, FileSavePostNotify below is the backstop.
        private int OnDocFileSaveAs(string fileName)
        {
            try
            {
                _taskPaneControl?.NotifyActiveDocumentChanged();
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocFileSaveAs failed.", ex);
                return 0;
            }
        }

        // FileSaveAsNotify2 is not a reliable post-save signal on some
        // SolidWorks versions (observed on 2023 SP05 assemblies, and on parts
        // in the field): it fires before the path changes — or not at all —
        // so the recapture still sees the old Document Token.
        // FileSavePostNotify fires after every completed save: a rename
        // recaptures the new token and drops the session, while a plain save
        // recaptures an unchanged token, a no-op refresh.
        private int OnDocSavePost(int saveType, string fileName)
        {
            try
            {
                _taskPaneControl?.NotifyActiveDocumentChanged();
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocSavePost failed.", ex);
                return 0;
            }
        }

        private int OnDocRenamed(ref object renamedDocumentInterface)
        {
            try
            {
                _taskPaneControl?.NotifyActiveDocumentChanged();
                return 0;
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnDocRenamed failed.", ex);
                return 0;
            }
        }

        private void OnSettingsRequested(object sender, EventArgs e)
        {
            try
            {
                if (_configProvider == null || _mappingProvider == null)
                {
                    _logger?.LogError("OnSettingsRequested: provider not initialised — settings dialog suppressed.");
                    return;
                }

                using (var settingsHttpClient = new System.Net.Http.HttpClient())
                {
                    var tokenService = new InventreeTokenService(settingsHttpClient);
                    var settingsService = new SettingsApplyService(_configProvider, tokenService);
                    var mappingFactory = new PropertyMappingProviderFactory();
                    var form = new SettingsWindow(
                        _configProvider,
                        _mappingProvider,
                        new AssemblyVersionInfo(),
                        settingsService,
                        mappingFactory);
                    var settingsApplied = false;
                    form.MappingApplied += (_, provider) =>
                    {
                        settingsApplied = true;
                        _mappingProvider = provider;
                        _taskPaneControl?.UpdateMapping(provider);
                    };

                    // #241: the dialog's connection state streams to the strip
                    // live — a Testing state leaves a standing entry untouched,
                    // a verdict publishes or removes it.
                    form.ConnectionStateChanged += (_, status) =>
                        _taskPaneControl?.ProjectConnectionState(status);

                    bool? dialogSaved = form.ShowDialog();

                    // Apply saves without closing the dialog, so propagate whenever
                    // an apply ran — not only when the dialog returns true.
                    if (settingsApplied)
                    {
                        var newConfig = _configProvider.GetServerConfig();
                        _logger?.RegisterSecret(newConfig?.ApiKey);
                        _taskPaneControl?.UpdateClient(RebuildClient(newConfig));
                        _taskPaneControl?.UpdateWaitForServerAssignedIpn(newConfig?.WaitForServerAssignedIpn ?? ServerConfig.DefaultWaitForServerAssignedIpn);
                    }

                    // The event fires only on change — an already-failed state
                    // opened-and-closed never re-emitted — so the closing read
                    // forwards the final state after the client/mapping
                    // propagation (#241).
                    if (_taskPaneControl != null)
                        _taskPaneControl.ProjectConnectionState(form.ViewModel.ConnectionState);

                    // A Save's outcome reports only now — after the client/mapping
                    // propagation above, whose Configuration-domain resolution and
                    // transient invalidation would erase the entry before the
                    // engineer saw it — and only when the Save itself closed the
                    // dialog. A failed Save stays open and reports in the footer;
                    // carrying that fact to the strip on a cancel would read as a
                    // live failure over a config nothing changed.
                    if (dialogSaved == true && form.SaveOutcome is { } saveOutcome)
                        _taskPaneControl?.NotifySettingsSaveCompleted(saveOutcome.Severity, saveOutcome.Diagnostic);
                }
            }
            catch (Exception ex)
            {
                _logger?.LogError("OnSettingsRequested failed.", ex);
                MessageDialog.ShowOK(
                    SolidWorksWindowHandle.Get(),
                    $"The Settings window failed:{System.Environment.NewLine}{ex.Message}",
                    "InvenTree Link Settings",
                    System.Windows.Forms.MessageBoxIcon.Error);
            }
        }

        // A saved config is "configured" only when its URL is non-empty — a
        // cleared URL is a legal save (#253) and must never reach Uri
        // construction. The Task Pane tracks the cleared state through a null
        // client, so it shows its unconfigured state.
        private IInventreeClient? RebuildClient(ServerConfig? config)
        {
            _httpClient?.Dispose();
            _httpClient = null;

            if (config?.IsConfigured != true)
                return null;

            _httpClient = new System.Net.Http.HttpClient
            {
                BaseAddress = new System.Uri(config.Url),
            };
            return new InventreeHttpClient(_httpClient, config.ApiKey, _logger, ReadNoteTitle);
        }

        // The SW Note title source (SwNoteStore): read through the field per notes
        // operation, so a mapping swapped in by Settings applies at once. PeekConfig,
        // not GetMappingResult, because it runs off the STA thread. Null — an
        // unreadable mapping — makes the notes operation fail instead of guessing.
        private string? ReadNoteTitle()
        {
            var provider = _mappingProvider;
            if (provider == null)
                return string.Empty;
            var mapping = provider.PeekConfig();
            return mapping == null ? null : mapping.NoteTitle ?? string.Empty;
        }

        // One bounded probe per session (#241) — the same ~4s machinery the
        // Settings window reuses, never a second probe implementation. A
        // thrown probe (an unparsable saved URL, a credential the token
        // service cannot resolve) lands as an Unreachable verdict like the
        // open-probe rule (#234), so the strip can never stay silent on a
        // config the card would report as failed. The verdict feeds the same
        // projection the Settings probes use; there is no repeat or
        // document-activation probing.
        private void StartStartupProbe(ServerConfig config, IConfigProvider configProvider)
        {
            var input = new SettingsApplyInput
            {
                Url = config.Url,
                RawApiKey = config.ApiKey,
            };

            _ = Task.Run(async () =>
            {
                ConnectionProbeResult verdict;
                try
                {
                    using (var probeClient = new System.Net.Http.HttpClient())
                    {
                        var service = new SettingsApplyService(
                            configProvider, new InventreeTokenService(probeClient));
                        verdict = await service.TestConnectionAsync(
                            input, probeClient, CancellationToken.None)
                            .ConfigureAwait(false);
                    }
                }
                catch (Exception ex)
                {
                    verdict = ConnectionProbeResult.UnreachableFromException(ex);
                }

                // A Settings save inside the probe window already forwarded the
                // newer state — a stale verdict must not overwrite it and sit on
                // the strip as a retained Error for the rest of the session (the
                // open-probe superseded rule in SettingsViewModel).
                try
                {
                    var saved = configProvider.GetServerConfig();
                    if (!string.Equals(saved?.Url, input.Url, StringComparison.Ordinal) ||
                        !string.Equals(saved?.ApiKey, input.RawApiKey, StringComparison.Ordinal))
                        return;

                    _taskPaneControl?.ProjectConnectionState(
                        ServerConnectionStatus.From(config, verdict));
                }
                catch (Exception)
                {
                    // The freshness re-read failed (unproven — don't publish)
                    // or the pane's dispatcher is gone (host teardown) —
                    // nothing left to report to.
                }
            });
        }
    }
}
