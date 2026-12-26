using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using NUnit.Framework;
using SwInventreeAddin.Bom;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.SolidWorks;
using SwInventreeAddin.Tests.Stubs;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.Tests.Capture
{
    /// <summary>
    /// Render catalog for agent visual-feedback loops. Each <see cref="Entry"/>
    /// builds one add-in surface in a named state; <see cref="RenderToPng"/> writes
    /// it to <c>&lt;test output&gt;/Captures/&lt;Surface&gt;-&lt;state&gt;.png</c>.
    /// Runs only through the [Explicit] <c>SurfaceCaptureTests</c> fixture:
    /// <c>dotnet test --filter "Name~Capture_"</c> renders the whole catalog, and
    /// <c>"Name~Capture_&lt;Surface&gt;"</c> scopes to the surfaces a diff touched.
    /// Adding a surface or state is additive: one <see cref="Entry"/> plus its
    /// stub wiring — the render plumbing here does not change.
    /// </summary>
    public static class SurfaceCapture
    {
        public sealed class Entry
        {
            public Entry(string surface, string state, Func<Window> create)
            {
                Surface = surface;
                State = state;
                Create = create;
            }

            /// <summary>The surface under capture, e.g. "SettingsWindow".</summary>
            public string Surface { get; }

            /// <summary>The named state the surface is driven into, e.g. "fresh".</summary>
            public string State { get; }

            /// <summary>
            /// Builds the surface on the test stubs and drives it into
            /// <see cref="State"/>. Runs on the STA thread inside the capture test.
            /// </summary>
            public Func<Window> Create { get; }
        }

        public static IReadOnlyList<Entry> Catalog { get; } = new[]
        {
            new Entry("SettingsWindow", "fresh",
                () => CreateSettingsWindow(StubConfigProvider.WithNoSavedConfig())),
            new Entry("SettingsWindow", "configured",
                () => CreateSettingsWindow(SavedConfig())),
            new Entry("SettingsWindow", "change-credential", () =>
            {
                var window = CreateSettingsWindow(SavedConfig());
                var button = (ButtonBase)LogicalTreeHelper.FindLogicalNode(window, "ChangeCredentialButton")!;
                button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                return window;
            }),
            // #342: a shared file is applied, a different one is browsed into
            // the path field but never applied — Edit Mappings is disabled.
            new Entry("SettingsWindow", "shared-draft-unapplied", () =>
            {
                var config = SavedConfig();
                config.Config!.MappingSourcePath = "\\\\share\\map-a.json";
                var sharedProvider = new StubPropertyMappingProvider
                {
                    SourceFilePath = "\\\\share\\map-a.json",
                    SourceFileExists = true,
                };
                var window = CreateSettingsWindow(config, sharedProvider);
                ((TextBox)LogicalTreeHelper.FindLogicalNode(window, "SharedPathBox")!).Text =
                    "\\\\share\\map-b.json";
                return window;
            }),
            new Entry("TaskPaneView", "suppressed-error", () => CreateTaskPaneWindow(false)),
            new Entry("TaskPaneView", "mapping-error", () => CreateTaskPaneWindow(true)),
            new Entry("TaskPaneView", "assembly",
                () => CreateTaskPaneWindow(false, DocumentType.Assembly, height: 1160)),
            new Entry("TaskPaneView", "populated",
                () => CreateTaskPaneWindow(false, withSuppressedError: false, height: 1000)),
            // #376 gate render: an unlinked document leaves Create enabled —
            // the state that actually shows the button's treatment.
            new Entry("TaskPaneView", "unlinked",
                () => CreateTaskPaneWindow(false, fetch: false,
                    createPartValidator: new StubCreatePartValidationErrorService(), height: 260)),
            new Entry("TaskPaneView", "connection-failed",
                () => CreateTaskPaneWindowWithConnectionFailure()),
            // #334 audit surfaces — one representative state per shipped window.
            new Entry("PropertyMappingEditorWindow", "default",
                () => new PropertyMappingEditorWindow(new StubPropertyMappingProvider())),
            // #377 gate render: an empty mapping leaves every field on its
            // italic placeholder — the treatment the finding targets.
            new Entry("PropertyMappingEditorWindow", "placeholders",
                () => new PropertyMappingEditorWindow(new StubPropertyMappingProvider
                {
                    Config = new PropertyMappingConfig
                    {
                        SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion,
                    },
                })),
            new Entry("PushRevisionConfirmDialog", "default",
                () => new PushRevisionConfirmDialog(
                    "Push revision \"B\" of CAP-100 (Bracket, Front) to InvenTree?\r\n\r\n" +
                    "The InvenTree revision will be updated to \"B\".",
                    "Push Revision")),
            new Entry("BomCompareWindow", "loaded", CreateBomCompareWindow),
            // A refused Push is the longest text the footer shows; the fix it names comes last.
            new Entry("BomCompareWindow", "push-refused", () =>
            {
                var window = CreateBomCompareWindow();
                window.Loaded += (_, __) => ((BomCompareViewModel)window.DataContext).StatusText =
                    "2 failed (SW-002 (InvenTree refused (403 Forbidden): the API token's user needs 'Bills of Material' permission to change BOM lines. "
                    + "An InvenTree admin can grant it to the user's group.), SW-003 (InvenTree refused (403 Forbidden): the API token's user needs "
                    + "'Bills of Material' permission to add BOM lines. An InvenTree admin can grant it to the user's group.))";
                return window;
            }),
            new Entry("BomCompareWindow", "cut-length", CreateCutLengthBomCompareWindow),
            // Sort glyphs on the column headers — the sorted column shows a
            // direction triangle. Only the header's sort direction is set:
            // driving a real data sort mid first-layout fights the render
            // plumbing, and sorting itself is verified in the QA walk.
            new Entry("BomCompareWindow", "sorted-ipn", () =>
            {
                var window = CreateBomCompareWindow();
                window.Loaded += (_, __) =>
                {
                    var grid = (DataGrid)LogicalTreeHelper.FindLogicalNode(window, "BomGrid")!;
                    grid.Columns[2].SortDirection = ListSortDirection.Ascending;
                };
                return window;
            }),
            new Entry("CreatePartWindow", "categories-loaded", CreateCreatePartWindow),
            new Entry("ImageCropWindow", "default", () =>
            {
                var bitmap = new System.Drawing.Bitmap(480, 360);
                var window = new ImageCropWindow(bitmap);
                window.Closed += (_, __) => bitmap.Dispose();
                return window;
            }),
            new Entry("MessageDialog", "question-yesno",
                () => new MessageDialog(
                    new MessageDialogViewModel(
                        "Confirm BOM Push",
                        "Push 2 new line(s) and update 1 conflict(s) to InvenTree?",
                        System.Windows.Forms.MessageBoxButtons.YesNo,
                        System.Windows.Forms.MessageBoxIcon.Question),
                    SolidWorksWindowHandle.Get())),
            // #382: the Remove API key confirm — keep the text in step with
            // the SettingsWindow wiring.
            new Entry("MessageDialog", "remove-api-key-warning",
                () => new MessageDialog(
                    new MessageDialogViewModel(
                        "Remove API Key",
                        "Remove the saved API key?\r\n\r\n"
                        + "The server address stays saved — the credential must be entered again to connect.",
                        System.Windows.Forms.MessageBoxButtons.YesNo,
                        System.Windows.Forms.MessageBoxIcon.Warning),
                    SolidWorksWindowHandle.Get())),
            new Entry("BomTableMissingDialog", "default",
                () => new BomTableMissingDialog("inventree", SolidWorksWindowHandle.Get())),
        };

        public static string PngPathFor(string surface, string state)
            => Path.Combine(
                TestContext.CurrentContext.TestDirectory,
                "Captures",
                $"{surface}-{state}.png");

        public static string RenderToPng(Entry entry)
        {
            var path = PngPathFor(entry.Surface, entry.State);
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);

            var window = entry.Create();
            try
            {
                window.Show();
                window.UpdateLayout();
                // A DataGrid widens its star columns in a deferred layout step.
                window.Dispatcher.Invoke(() => { }, DispatcherPriority.Render);

                var rect = HiddenTestWindow.GetRect(new WindowInteropHelper(window).Handle);
                Assert.That(HiddenTestWindow.IsOnScreen(rect), Is.False,
                    $"{entry.Surface}:{entry.State} must render off every monitor (rect {rect})");

                var content = (FrameworkElement)window.Content!;
                var width = (int)Math.Ceiling(content.ActualWidth);
                var height = (int)Math.Ceiling(content.ActualHeight);
                var bmp = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                bmp.Render(content);

                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(bmp));
                using var stream = File.Create(path);
                encoder.Save(stream);
            }
            finally
            {
                window.Close();
            }

            return path;
        }

        private static Window CreateTaskPaneWindow(
            bool mappingError,
            DocumentType documentType = DocumentType.Part,
            double height = 720,
            bool fetch = true,
            bool withSuppressedError = true,
            ICreatePartValidationErrorService? createPartValidator = null)
        {
            var mapping = new StubPropertyMappingProvider();
            var properties = new StubDocumentPropertyService
            {
                DocumentTypeToReturn = documentType,
            };
            var part = new InvenTree.InventreePart { Pk = 42, Ipn = "CAPTURE", Name = "Captured part" };
            if (fetch)
                properties.Seed(mapping.Config.IpnProperty!, part.Ipn);
            var client = new StubInventreeClient { PartToReturn = part };
            if (mappingError)
                mapping.Health = MappingHealth.Invalid;
            var pair = VmFactory.Create(client, properties, mapping,
                createPartValidator: createPartValidator,
                dispatcher: new StubHostStaDispatcher());
            if (!mappingError && fetch)
            {
                pair.ViewModel.FetchPartAsync().GetAwaiter().GetResult();
                if (withSuppressedError)
                {
                    client.ThrowOnUpdate = new InvalidOperationException("InvenTree could not accept Name.");
                    pair.ViewModel.PushNameToInvenTreeAsync().GetAwaiter().GetResult();
                    client.ThrowOnUpdate = null;
                    pair.ViewModel.PushNotesToInvenTreeAsync().GetAwaiter().GetResult();
                }
            }

            return WrapTaskPaneView(pair, height);
        }

        private static Window CreateBomCompareWindow()
        {
            var bomService = new StubAssemblyBomService
            {
                LinesToReturn =
                {
                    // One row per diff state so every row colour in the mock
                    // renders in a single capture.
                    new SwBomLine { SubPartPk = 101, Ipn = "SW-001", Quantity = 2, Reference = "BRK-101", Revision = "A" },
                    new SwBomLine { SubPartPk = 102, Ipn = "SW-002", Quantity = 4, Reference = "CAP-10uF", Revision = "B" },
                    new SwBomLine { SubPartPk = 103, Ipn = "SW-003", Quantity = 1, Reference = "RES-1k", Note = "new line", Revision = "A" },
                    new SwBomLine { Quantity = 2, Reference = "MISC-HDW" },
                    new SwBomLine { Ipn = "SW-404", Quantity = 1, Reference = "GHOST", RevisionUnreadable = true },
                    new SwBomLine { SubPartPk = 105, Ipn = "SW-005", UnparsedQuantity = "abc", Reference = "QTY?", Revision = "D" },
                    new SwBomLine { SubPartPk = 106, Ipn = "SW-006", Quantity = 1, Reference = "MISMATCH", Revision = "A" },
                },
            };
            var client = new StubInventreeClient
            {
                BomLinesToReturn = new List<InventreeBomLine>
                {
                    new InventreeBomLine { Pk = 11, SubPartPk = 101, SubPartIpn = "SW-001", SubPartRevision = "A", Quantity = 2, Reference = "BRK-101" },
                    new InventreeBomLine { Pk = 12, SubPartPk = 102, SubPartIpn = "SW-002", SubPartRevision = "C", Quantity = 1, Reference = "CAP-10uF", Consumable = true },
                    new InventreeBomLine { Pk = 13, SubPartPk = 104, SubPartIpn = "IT-900", SubPartRevision = "E", Quantity = 1, Reference = "EXTRA", Optional = true },
                    new InventreeBomLine { Pk = 14, SubPartPk = 105, SubPartIpn = "SW-005", SubPartRevision = "D", Quantity = 3, Reference = "QTY?" },
                    new InventreeBomLine { Pk = 15, SubPartPk = 106, SubPartIpn = "IT-006", SubPartRevision = "A", Quantity = 1, Reference = "MISMATCH" },
                },
            };
            return CreateBomCompareWindow(bomService, client);
        }

        // Weldment-style rows (#393): two lengths of one stock part, a changed
        // piece count, a new length, and a server length the model no longer has.
        private static Window CreateCutLengthBomCompareWindow()
        {
            var bomService = new StubAssemblyBomService
            {
                LinesToReturn =
                {
                    new SwBomLine { SubPartPk = 201, Ipn = "TUBE-25", Quantity = 4, Amount = "600 mm", Revision = "A" },
                    new SwBomLine { SubPartPk = 201, Ipn = "TUBE-25", Quantity = 2, Amount = "300 mm", Revision = "A" },
                    new SwBomLine { SubPartPk = 202, Ipn = "ANGLE-40", Quantity = 3, Amount = "1200 mm", Revision = "B" },
                    new SwBomLine { SubPartPk = 203, Ipn = "FLAT-50", Quantity = 2, Amount = "155.51", Revision = "A" },
                    new SwBomLine { SubPartPk = 101, Ipn = "SW-001", Quantity = 8, Reference = "BOLT", Revision = "A" },
                },
            };
            var client = new StubInventreeClient
            {
                BomLinesToReturn = new List<InventreeBomLine>
                {
                    new InventreeBomLine { Pk = 21, SubPartPk = 201, SubPartIpn = "TUBE-25", SubPartRevision = "A", Quantity = 0.6m, PieceCount = 4, RawAmount = "600mm" },
                    new InventreeBomLine { Pk = 22, SubPartPk = 201, SubPartIpn = "TUBE-25", SubPartRevision = "A", Quantity = 0.3m, PieceCount = 2, RawAmount = "300mm" },
                    new InventreeBomLine { Pk = 23, SubPartPk = 201, SubPartIpn = "TUBE-25", SubPartRevision = "A", Quantity = 0.45m, PieceCount = 1, RawAmount = "450mm" },
                    new InventreeBomLine { Pk = 24, SubPartPk = 202, SubPartIpn = "ANGLE-40", SubPartRevision = "B", Quantity = 1.2m, PieceCount = 2, RawAmount = "1200mm" },
                    new InventreeBomLine { Pk = 25, SubPartPk = 101, SubPartIpn = "SW-001", SubPartRevision = "A", Quantity = 8, Reference = "BOLT" },
                },
            };
            return CreateBomCompareWindow(bomService, client);
        }

        // BomCompareWindow starts its load in Window_Loaded; the extra Loaded
        // handler below pumps the dispatcher until a fresh LoadAsync completes,
        // so the loaded grid and empty status bar are settled before the
        // RenderToPng snapshot — not the "Loading…" interim state.
        private static Window CreateBomCompareWindow(StubAssemblyBomService bomService, StubInventreeClient client)
        {
            var vm = new BomCompareViewModel(
                client, bomService, PropertyMappingConfig.WithDefaults(), 42);
            var window = new BomCompareWindow(vm, "ASM-100", "Bracket Assembly", "BOM1", "B")
            {
                // An activated window parked fully off-screen gets snapped back
                // onto a monitor once a message pump runs — keep this one
                // inactive so the Loaded pump below leaves it parked.
                ShowActivated = false,
            };
            window.Loaded += (_, __) =>
            {
                PumpUntilComplete(vm.LoadAsync());
                window.Left = WindowCentering.HiddenLeft;
                window.Top = WindowCentering.HiddenTop;
            };
            return window;
        }

        private static Window CreateCreatePartWindow()
        {
            var client = new StubInventreeClient
            {
                CategoriesToReturn = new List<InventreeCategory>
                {
                    new InventreeCategory { Pk = 1, Name = "Mechanical", HasChildren = true },
                    new InventreeCategory { Pk = 2, Name = "Electronics", HasChildren = false },
                    new InventreeCategory { Pk = 3, Name = "Fasteners", HasChildren = false },
                },
            };
            var vm = new CreatePartViewModel(
                client,
                new StubCreatePartValidationErrorService(),
                "Bracket, Front",
                new StubPropertyMappingProvider(),
                documentType: DocumentType.Part);
            var window = new CreatePartWindow();
            window.Initialise(vm);
            return window;
        }

        /// <summary>
        /// Pumps the dispatcher until <paramref name="task"/> finishes, then
        /// rethrows any fault. LoadAsync marshals its collection updates through
        /// SynchronizationContext.Send — a nested frame delivers them while the
        /// caller stays on the UI thread, so the surface is settled before the
        /// capture snapshot.
        /// </summary>
        private static void PumpUntilComplete(Task task)
        {
            var frame = new DispatcherFrame();
            _ = task.ContinueWith(_ => frame.Continue = false);
            Dispatcher.PushFrame(frame);
            task.GetAwaiter().GetResult();
        }

        private static Window CreateTaskPaneWindowWithConnectionFailure()
        {
            var pair = VmFactory.Create(
                new StubInventreeClient(),
                new StubDocumentPropertyService(),
                dispatcher: new StubHostStaDispatcher());
            pair.ProjectConnectionState(ServerConnectionStatus.From(
                new ServerConfig
                {
                    Url = "https://inventree.example.com",
                    ApiKey = "saved-key",
                },
                new ConnectionProbeResult(
                    ConnectionProbeStatus.Unreachable,
                    "Could not reach the InvenTree server.")));
            return WrapTaskPaneView(pair);
        }

        private static Window WrapTaskPaneView(TaskPanePair pair, double height = 720)
        {
            var window = new Window
            {
                Content = new TaskPaneView { DataContext = pair.ViewModel, Background = SystemColors.ControlBrush },
                Width = 360,
                Height = height,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.Manual,
            };
            WindowCentering.Attach(window, SolidWorksWindowHandle.Get());
            window.Closed += (_, __) =>
            {
                pair.ViewModel.Dispose();
                pair.Coordinator.Dispose();
            };
            return window;
        }

        private static StubConfigProvider SavedConfig()
            => new StubConfigProvider("https://inventree.example.com", "saved-key");

        private static SettingsWindow CreateSettingsWindow(
            IConfigProvider configProvider, IPropertyMappingProvider? mappingProvider = null)
        {
            mappingProvider ??= new StubPropertyMappingProvider();
            return new SettingsWindow(
                configProvider,
                mappingProvider,
                new StubVersionInfo(),
                new StubSettingsApplyService(),
                new StubMappingProviderFactory { Factory = _ => mappingProvider });
        }
    }
}
