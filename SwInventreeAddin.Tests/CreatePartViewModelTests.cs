using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Net;
using System.Net.Http;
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
    [TestFixture]
    public class CreatePartViewModelTests
    {
        private StubInventreeClient _client = null!;
        private StubCreatePartValidationErrorService _validationService = null!;
        private StubPropertyMappingProvider _mappingProvider = null!;
        private const string DefaultName = "10K Resistor";

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _validationService = new StubCreatePartValidationErrorService();
            _mappingProvider = new StubPropertyMappingProvider
            {
                Config = PropertyMappingConfig.WithDefaults()
            };
        }

        private CreatePartViewModel CreateVm(
            string name = DefaultName,
            bool waitForServerAssignedIpn = false,
            DocumentType documentType = DocumentType.Part,
            IPropertyMappingProvider? mappingProvider = null,
            ICreatePartValidationErrorService? validationService = null) =>
            new CreatePartViewModel(_client, validationService ?? _validationService, name, mappingProvider: mappingProvider ?? _mappingProvider, ipnPollDelayMs: 0, waitForServerAssignedIpn: waitForServerAssignedIpn, documentType: documentType);

        private static CategoryNode MakeNode(int pk = 1, string name = "Resistors") =>
            new CategoryNode(new InventreeCategory { Pk = pk, Name = name });

        // ── CreateEnabled gate ───────────────────────────────────────────────

        [Test]
        public void CreateEnabled_NoCategory_IsFalse()
        {
            var vm = CreateVm();
            Assert.That(vm.CreateEnabled, Is.False);
        }

        [Test]
        public void CreateEnabled_EmptyName_IsFalse()
        {
            var vm = CreateVm(string.Empty);
            vm.SelectedCategory = MakeNode();
            Assert.That(vm.CreateEnabled, Is.False);
        }

        [Test]
        public void CreateEnabled_NameAndCategory_IsTrue()
        {
            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            Assert.That(vm.CreateEnabled, Is.True);
        }

        [Test]
        public void CreateEnabled_WhileBusy_IsFalse()
        {
            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            Assert.That(vm.CreateEnabled, Is.True);

            // Simulate busy by starting a long-running async op via a blocking stub.
            // Easier to verify via the CanCreate logic: set IsBusy through reflection.
            var isBusyField = typeof(CreatePartViewModel)
                .GetField("_isBusy",
                    System.Reflection.BindingFlags.NonPublic |
                    System.Reflection.BindingFlags.Instance);
            isBusyField!.SetValue(vm, true);
            // Re-evaluate CreateEnabled by triggering the setter path.
            vm.SelectedCategory = MakeNode();          // re-triggers CanCreate()

            Assert.That(vm.CreateEnabled, Is.False);
        }

        // ── LoadRootCategoriesAsync ──────────────────────────────────────────

        [Test]
        public async Task LoadRootCategoriesAsync_PopulatesRootCategories()
        {
            _client.CategoriesToReturn = new List<InventreeCategory>
            {
                new InventreeCategory { Pk = 7, Name = "Resistors", HasChildren = true  },
                new InventreeCategory { Pk = 8, Name = "Capacitors", HasChildren = false },
            };

            var vm = CreateVm();

            int changes = 0;
            vm.RootCategories.CollectionChanged += (sender, e) => changes++;

            await vm.LoadRootCategoriesAsync();

            Assert.That(vm.RootCategories.Count, Is.EqualTo(2));
            Assert.That(vm.RootCategories[0].Category.Name, Is.EqualTo("Resistors"));
            // HasChildren=true → sentinel child added
            Assert.That(vm.RootCategories[0].Children.Count, Is.EqualTo(1));
            // HasChildren=false → no sentinel
            Assert.That(vm.RootCategories[1].Children.Count, Is.EqualTo(0));
            Assert.That(changes, Is.EqualTo(1), "LoadRootCategoriesAsync should refresh RootCategories with a single CollectionChanged/Reset.");
        }

        [Test]
        public async Task LoadRootCategoriesAsync_CategoryWithIcon_NodeCarriesIcon()
        {
            _client.CategoriesToReturn = new List<InventreeCategory>
            {
                new InventreeCategory { Pk = 7, Name = "Resistors", Icon = "ti:package:outline" },
            };

            var vm = CreateVm();
            await vm.LoadRootCategoriesAsync();

            Assert.That(vm.RootCategories[0].Category.Icon, Is.EqualTo("ti:package:outline"));
        }

        [Test]
        public async Task LoadRootCategoriesAsync_OnError_SetsStatusText()
        {
            _client.ThrowOnGetCategories = true;
            var vm = CreateVm();
            await vm.LoadRootCategoriesAsync();

            Assert.That(vm.StatusText, Does.Contain("Error"));
            Assert.That(vm.IsBusy, Is.False);
            Assert.That(vm.IsLoadingCategories, Is.False);
        }

        [Test]
        public async Task LoadRootCategoriesAsync_WhenDone_ClearsIsLoadingCategories()
        {
            _client.CategoriesToReturn = new List<InventreeCategory>
            {
                new InventreeCategory { Pk = 7, Name = "Resistors" },
            };

            var vm = CreateVm();
            await vm.LoadRootCategoriesAsync();

            Assert.That(vm.IsLoadingCategories, Is.False);
        }

        [Test]
        public async Task CreateAsync_DoesNotSetIsLoadingCategories()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart
            {
                Pk = 99,
                Ipn = "R-NEW-001",
                Name = "New Resistor",
            };

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(vm.IsLoadingCategories, Is.False);
        }

        // ── LoadChildrenAsync ────────────────────────────────────────────────

        [Test]
        public async Task LoadChildrenAsync_HasSentinel_ReplacesWithChildren()
        {
            _client.CategoriesToReturn = new List<InventreeCategory>
            {
                new InventreeCategory { Pk = 10, Name = "SMD" },
            };

            // A node with HasChildren=true starts with one sentinel null child.
            var node = new CategoryNode(new InventreeCategory { Pk = 7, Name = "Resistors", HasChildren = true });
            Assert.That(node.Children.Count, Is.EqualTo(1));

            var vm = CreateVm();

            int changes = 0;
            node.Children.CollectionChanged += (sender, e) => changes++;

            await vm.LoadChildrenAsync(node);

            Assert.That(node.Children.Count, Is.EqualTo(1));
            Assert.That(node.Children[0]!.Category.Name, Is.EqualTo("SMD"));
            Assert.That(node.IsLoading, Is.False);
            Assert.That(changes, Is.EqualTo(1), "LoadChildrenAsync should refresh Children with a single CollectionChanged/Reset.");
        }

        [Test]
        public async Task LoadChildrenAsync_ChildWithIcon_NodeCarriesIcon()
        {
            _client.CategoriesToReturn = new List<InventreeCategory>
            {
                new InventreeCategory { Pk = 10, Name = "SMD", Icon = "ti:cpu:outline" },
            };
            var node = new CategoryNode(new InventreeCategory { Pk = 7, Name = "Resistors", HasChildren = true });

            var vm = CreateVm();
            await vm.LoadChildrenAsync(node);

            Assert.That(node.Children[0]!.Category.Icon, Is.EqualTo("ti:cpu:outline"));
        }

        [Test]
        public async Task LoadChildrenAsync_AlreadyLoaded_DoesNotCallClient()
        {
            // Node with no sentinel (already loaded / truly empty)
            var node = new CategoryNode(new InventreeCategory { Pk = 7, Name = "Resistors", HasChildren = false });
            Assert.That(node.Children.Count, Is.EqualTo(0));

            var vm = CreateVm();
            await vm.LoadChildrenAsync(node);

            // GetCategoriesAsync should NOT have been called
            Assert.That(_client.LastGetCategoriesParentId, Is.Null);
        }

        // ── CreateAsync ──────────────────────────────────────────────────────

        [Test]
        public async Task CreateAsync_Success_RaisesPartCreatedWithIpnAndName()
        {
            // Document writes moved to the coordinator's CompleteCreatePart —
            // the ViewModel only hands the created part back.
            const int newPk = 99;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart
            {
                Pk = newPk,
                Ipn = "R-NEW-001",
                Name = "New Resistor",
            };

            InventreePart? raisedPart = null;
            var vm = CreateVm();
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Not.Null);
            Assert.That(raisedPart!.Ipn, Is.EqualTo("R-NEW-001"));
            Assert.That(raisedPart.Name, Is.EqualTo("New Resistor"));
        }

        [Test]
        public async Task CreateAsync_Success_RaisesPartCreatedWithPart()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" };

            InventreePart? raisedPart = null;
            var vm = CreateVm();
            vm.PartCreated += (_, part) => raisedPart = part;
            vm.SelectedCategory = MakeNode(pk: 7);

            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Not.Null);
            Assert.That(raisedPart!.Ipn, Is.EqualTo("R-NEW-001"));
        }

        [Test]
        public async Task CreateAsync_CreateFails_SetsStatusText_DoesNotRaisePartCreated()
        {
            _client.ThrowOnCreate = true;

            InventreePart? raisedPart = null;
            var vm = CreateVm();
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(vm.StatusText, Does.Contain("Error"));
            Assert.That(vm.IsBusy, Is.False);
            Assert.That(raisedPart, Is.Null);
        }

        [Test]
        public async Task CreateAsync_ServerValidationError_StatusTextContainsResponseBody()
        {
            const string errorBody = @"{""IPN"": [""Part with this IPN already exists.""]}";
            _client.ThrowOnCreateException = new HttpRequestException(
                $"InvenTree API returned 400 BadRequest: {errorBody}");
            _validationService.ExtractedError = "Part with this IPN already exists.";

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode(pk: 7);
            vm.IpnEntry = "DUP-001";
            await vm.CreateAsync();

            Assert.That(vm.StatusText, Does.Contain("Part with this IPN already exists."));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public async Task CreateAsync_TransportError_ExtractedTextFeedsIpnErrorAndStatus()
        {
            // #354: the extracted text feeds both ExtractIpnError and the
            // Error: fallback — a transport failure must fall through to
            // Error: <socket cause>, not the envelope's generic message.
            _client.ThrowOnCreateException = new HttpRequestException(
                "An error occurred while sending the request.",
                new WebException("The remote name could not be resolved"));

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.Multiple(() =>
            {
                Assert.That(vm.StatusText,
                    Is.EqualTo("Error: The remote name could not be resolved"));
                Assert.That(_validationService.LastExtractIpnErrorMessage,
                    Is.EqualTo("The remote name could not be resolved"),
                    "ExtractIpnError receives the same extracted text as the fallback");
            });
        }

        [Test]
        public async Task CreateAsync_RefetchReturnsNull_SetsStatusText_DoesNotRaisePartCreated()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = null;   // re-fetch fails

            InventreePart? raisedPart = null;
            var vm = CreateVm();
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(vm.StatusText, Does.Contain("IPN not yet written"));
            Assert.That(vm.IsBusy, Is.False);
            Assert.That(raisedPart, Is.Null);
        }

        [Test]
        public async Task CreateAsync_IpnAppearsOnSecondPoll_RaisesEventWithIpn()
        {
            // First fetch returns no IPN (plugin not yet run); second fetch has it.
            _client.PkToReturnOnCreate = 99;
            _client.QueuePartByPkResponses(
                new InventreePart { Pk = 99, Ipn = string.Empty, Name = "New Resistor" },
                new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" });

            InventreePart? raisedPart = null;
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);

            await vm.CreateAsync();

            Assert.That(raisedPart?.Ipn, Is.EqualTo("R-NEW-001"),
                "The raised part carries the IPN once the poll succeeds");
        }

        [Test]
        public async Task CreateAsync_IpnNeverArrives_SetsStatusText_RaisesPartWithBlankIpn()
        {
            // All poll fetches return empty IPN — simulates plugin not installed.
            const int newPk = 99;
            _client.PkToReturnOnCreate = newPk;
            // Seed the queue with enough empty responses to exhaust the 20-attempt poll.
            var emptyParts = new InventreePart[21];
            for (int i = 0; i < emptyParts.Length; i++)
                emptyParts[i] = new InventreePart { Pk = newPk, Ipn = string.Empty, Name = "New Part" };
            _client.QueuePartByPkResponses(emptyParts);

            InventreePart? raisedPart = null;
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Not.Null);
            Assert.That(raisedPart!.Ipn, Is.EqualTo(string.Empty).Or.Null,
                "The raised part carries whatever the server assigned — possibly no IPN yet");
            Assert.That(vm.StatusText, Does.Contain("refresh manually"));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public async Task CreateAsync_WhileNotEnabled_DoesNothing()
        {
            // No category selected → CreateEnabled=false
            var vm = CreateVm();
            await vm.CreateAsync();

            Assert.That(_client.LastCreateCategoryPk, Is.EqualTo(0));
        }

        [Test]
        public async Task CreateAsync_UserProvidesIpn_PassesIpnToClient()
        {
            _client.PkToReturnOnCreate = 42;
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "FAB-001", Name = "Custom" };

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "FAB-001";
            await vm.CreateAsync();

            Assert.That(_client.LastCreateIpn, Is.EqualTo("FAB-001"));
        }

        [Test]
        public async Task CreateAsync_AssignedIpnDiffersFromEntered_SetsMismatchNotice()
        {
            // The server may ignore or overwrite the entered IPN (e.g. an IPN
            // plugin). The user must be told the assigned value differs.
            _client.PkToReturnOnCreate = 42;
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "R-NEW-001", Name = "Custom" };

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "FAB-001";
            await vm.CreateAsync();

            Assert.That(vm.IpnMismatchNotice, Is.Not.Null.And.Not.Empty);
            Assert.That(vm.IpnMismatchNotice, Does.Contain("FAB-001"));
            Assert.That(vm.IpnMismatchNotice, Does.Contain("R-NEW-001"));
        }

        [Test]
        public async Task CreateAsync_AssignedIpnMatchesEntered_NoMismatchNotice()
        {
            _client.PkToReturnOnCreate = 42;
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "FAB-001", Name = "Custom" };

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "FAB-001";
            await vm.CreateAsync();

            Assert.That(vm.IpnMismatchNotice, Is.Null);
        }

        [Test]
        public async Task CreateAsync_BlankIpnEntry_NoMismatchNotice()
        {
            _client.PkToReturnOnCreate = 42;
            _client.PartByPkToReturn = new InventreePart { Pk = 42, Ipn = "R-NEW-001", Name = "Custom" };

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            await vm.CreateAsync();

            Assert.That(vm.IpnMismatchNotice, Is.Null);
        }

        // ── WaitForServerAssignedIpn toggle ─────────────────────────────────────

        [Test]
        public async Task CreateAsync_WaitOff_BlankIpn_SkipsPollAndRaisesPartCreated()
        {
            // Toggle off: poll is skipped even when initial re-fetch returns no IPN.
            const int newPk = 55;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = string.Empty, Name = "IPN-less Part" };

            InventreePart? raisedPart = null;
            var vm = CreateVm(waitForServerAssignedIpn: false);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode();
            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Not.Null, "PartCreated must fire even with blank IPN");
            Assert.That(vm.IsBusy, Is.False);
            Assert.That(vm.StatusText, Does.Not.Contain("refresh manually"),
                "refresh-manually message only appears when the poll ran and timed out");
        }

        [Test]
        public async Task CreateAsync_WaitOff_BlankIpn_RaisesPartCreatedWithPk()
        {
            // After a poll-skipped creation the part carries the PK; the
            // coordinator stamps it onto the document in CompleteCreatePart.
            const int newPk = 55;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = string.Empty, Name = "IPN-less Part" };

            InventreePart? raisedPart = null;
            var vm = CreateVm(waitForServerAssignedIpn: false);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode();
            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Not.Null);
            Assert.That(raisedPart!.Pk, Is.EqualTo(newPk));
        }

        [Test]
        public async Task CreateAsync_ManualIpn_WaitOn_ClosesImmediatelyWithoutPoll()
        {
            // When user enters an IPN manually the poll never runs — toggle has no effect.
            const int newPk = 77;
            _client.PkToReturnOnCreate = newPk;
            _client.PartByPkToReturn = new InventreePart { Pk = newPk, Ipn = "FAB-123", Name = "Manual Part" };

            InventreePart? raisedPart = null;
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "FAB-123";
            await vm.CreateAsync();

            Assert.That(_client.LastCreateIpn, Is.EqualTo("FAB-123"));
            Assert.That(raisedPart?.Ipn, Is.EqualTo("FAB-123"));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public async Task CreateAsync_DuplicateIpn_CallsServer_AndShowsServerError()
        {
            // The server rejects the IPN the user entered; the Create Part workflow should
            // attempt creation, recover from the error, and display the server message.
            const string errorBody = @"{""IPN"": [""Part with this IPN already exists.""]}";
            _client.ThrowOnCreateException = new HttpRequestException(
                $"InvenTree API returned 400 BadRequest: {errorBody}");
            _validationService.ExtractedError = "Part with this IPN already exists.";

            var category = MakeNode();
            var vm = CreateVm();
            vm.SelectedCategory = category;
            vm.IpnEntry = "DUP-001";
            await vm.CreateAsync();

            Assert.That(_client.LastCreateCategoryPk, Is.EqualTo(category.Category.Pk),
                "CreatePartAsync should be called so the server can validate the IPN.");
            Assert.That(_client.LastCreateIpn, Is.EqualTo("DUP-001"));
            Assert.That(vm.IpnErrorText, Does.Contain("Part with this IPN already exists."));
            Assert.That(vm.StatusText, Does.Contain("Part with this IPN already exists."));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public void CreateAsync_UserSuppliedUniqueIpn_DoesNotUpdatePropertiesOffUiThread()
        {
            var previousContext = SynchronizationContext.Current;
            var uiContext = new PumpingSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(uiContext);
            try
            {
                _client.ForceAsynchronous = true;
                _client.PkToReturnOnCreate = 77;
                _client.PartByPkToReturn = new InventreePart { Pk = 77, Ipn = "UNIQUE-001", Name = "Custom" };

                var vm = CreateVm("Custom Part");
                int offUiPropertyChangedCount = 0;
                vm.PropertyChanged += (_, __) =>
                {
                    if (!uiContext.IsOnUiThread)
                        Interlocked.Increment(ref offUiPropertyChangedCount);
                };

                vm.SelectedCategory = MakeNode(pk: 7);
                vm.IpnEntry = "UNIQUE-001";

                var createTask = vm.CreateAsync();
                Assert.That(createTask.Wait(TimeSpan.FromSeconds(5)), Is.True, "CreateAsync did not complete");

                uiContext.PumpAll(TimeSpan.FromMilliseconds(50));

                Assert.That(offUiPropertyChangedCount, Is.EqualTo(0), "A bound property was updated off the UI thread");
                Assert.That(_client.LastCreateIpn, Is.EqualTo("UNIQUE-001"));
                Assert.That(vm.IsBusy, Is.False);
                Assert.That(vm.StatusText, Does.Not.Contain("Error"));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previousContext);
            }
        }

        [Test]
        public async Task CreateAsync_InvalidMapping_HaltsWithError()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" };

            var mappingProvider = new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            };

            var vm = CreateVm(mappingProvider: mappingProvider);
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(vm.StatusText, Does.Contain("The Property Mapping file is invalid."));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public async Task CreateAsync_InvalidMapping_DoesNotRaisePartCreated()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" };

            var mappingProvider = new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            };

            InventreePart? raisedPart = null;
            var vm = CreateVm(mappingProvider: mappingProvider);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Null,
                "PartCreated must not fire when the mapping is not healthy.");
        }

        [Test]
        public async Task CreateAsync_InvalidMapping_DoesNotCreatePart()
        {
            _client.PkToReturnOnCreate = 99;

            var mappingProvider = new StubPropertyMappingProvider
            {
                Health = MappingHealth.Invalid,
            };

            var vm = CreateVm(mappingProvider: mappingProvider);
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(_client.LastCreateCategoryPk, Is.EqualTo(0),
                "CreatePartAsync must not be called when the mapping is invalid.");
            Assert.That(_client.LastIpnRequested, Is.EqualTo(string.Empty),
                "GetPartByIpnAsync must not be called when the mapping is invalid.");
        }

        [Test]
        public void CreateAsync_OffThread_MarshalsThroughTheCapturedSyncContext()
        {
            var stubContext = new StubSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stubContext);
            try
            {
                // An invalid mapping reaches RunOnUiThread in CreateAsync's
                // synchronous prefix — before any await, so no pump is needed.
                var mappingProvider = new StubPropertyMappingProvider
                {
                    Health = MappingHealth.Invalid,
                };
                var vm = CreateVm(mappingProvider: mappingProvider);
                vm.SelectedCategory = MakeNode(pk: 7);

                // A caller on another thread marshals through Post.
                Task.Run(() => vm.CreateAsync()).Wait();

                Assert.That(stubContext.PostCount, Is.GreaterThan(0));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [Test]
        public void CreateAsync_OnTheCapturedThread_RunsInline()
        {
            // Same-thread callers must not Post: inside a WPF Dispatcher.Invoke
            // the current context is a fresh DispatcherSynchronizationContext
            // wrapper that never reference-equals the captured one — a Post
            // there would queue into a context whose pump is not running,
            // silently dropping the update.
            var stubContext = new StubSynchronizationContext();
            var previous = SynchronizationContext.Current;
            SynchronizationContext.SetSynchronizationContext(stubContext);
            try
            {
                var mappingProvider = new StubPropertyMappingProvider
                {
                    Health = MappingHealth.Invalid,
                };
                var vm = CreateVm(mappingProvider: mappingProvider);
                vm.SelectedCategory = MakeNode(pk: 7);

                // Simulate Dispatcher.Invoke: the same thread now runs under a
                // different SynchronizationContext instance than the captured one.
                SynchronizationContext.SetSynchronizationContext(new StubSynchronizationContext());

                vm.CreateAsync().Wait();

                Assert.That(stubContext.PostCount, Is.EqualTo(0));
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(previous);
            }
        }

        [TestCase("2", "Property Mapping Schema is out of date")]
        [TestCase("4", "Property Mapping Schema is newer")]
        public async Task CreateAsync_NonHealthyMapping_HaltsAndDoesNotRaisePartCreated(
            string schemaVersion, string expectedMessage)
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" };

            var config = PropertyMappingConfig.WithDefaults();
            config.SchemaVersion = schemaVersion;
            var mappingProvider = new StubPropertyMappingProvider { Config = config };

            InventreePart? raisedPart = null;
            var vm = CreateVm(mappingProvider: mappingProvider);
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode(pk: 7);
            await vm.CreateAsync();

            Assert.That(vm.StatusText, Does.Contain(expectedMessage));
            Assert.That(raisedPart, Is.Null,
                "PartCreated must not fire when the mapping is not Healthy.");
            Assert.That(vm.IsBusy, Is.False,
                "IsBusy must be cleared when the mapping is not Healthy.");
        }

        // ── Wait for server-assigned IPN ───────────────────────────────────────

        [Test]
        public void WaitForServerAssignedIpn_DefaultsToConstructorArgument()
        {
            var vmOn = CreateVm(waitForServerAssignedIpn: true);
            var vmOff = CreateVm(waitForServerAssignedIpn: false);

            Assert.That(vmOn.WaitForServerAssignedIpn, Is.True);
            Assert.That(vmOff.WaitForServerAssignedIpn, Is.False);
        }

        [Test]
        public void WaitForServerAssignedIpn_CanBeChanged()
        {
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.WaitForServerAssignedIpn = false;

            Assert.That(vm.WaitForServerAssignedIpn, Is.False);
        }

        [Test]
        public void IsWaitForServerIpnEnabled_WhenIpnEntryBlank_IsTrue()
        {
            var vm = CreateVm();
            Assert.That(vm.IsWaitForServerIpnEnabled, Is.True);
        }

        [Test]
        public void IsWaitForServerIpnEnabled_WhenIpnEntryNotBlank_IsFalse()
        {
            var vm = CreateVm();
            vm.IpnEntry = "FAB-001";

            Assert.That(vm.IsWaitForServerIpnEnabled, Is.False);
        }

        [Test]
        public void IsWaitForServerIpnEnabled_WhenIpnEntryCleared_ReturnsTrue()
        {
            var vm = CreateVm();
            vm.IpnEntry = "FAB-001";
            vm.IpnEntry = string.Empty;

            Assert.That(vm.IsWaitForServerIpnEnabled, Is.True);
        }

        [Test]
        public void WaitForServerAssignedIpn_WhenIpnEntryBecomesNonBlank_UnchecksAndRemembersOriginal()
        {
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.IpnEntry = "FAB-001";

            Assert.That(vm.IsWaitForServerIpnEnabled, Is.False);
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);

            vm.IpnEntry = string.Empty;

            Assert.That(vm.WaitForServerAssignedIpn, Is.True);
        }

        [Test]
        public void WaitForServerAssignedIpn_WhenToggledWhileBlank_RemembersUserChoice()
        {
            var vm = CreateVm(waitForServerAssignedIpn: true);
            vm.WaitForServerAssignedIpn = false;

            vm.IpnEntry = "FAB-001";
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);

            vm.IpnEntry = string.Empty;
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);
        }

        [Test]
        public void WaitForServerAssignedIpn_WhenInitiallyFalse_StaysFalseAfterEditAndClear()
        {
            var vm = CreateVm(waitForServerAssignedIpn: false);
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);

            vm.IpnEntry = "FAB-001";
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);

            vm.IpnEntry = string.Empty;
            Assert.That(vm.WaitForServerAssignedIpn, Is.False);
        }

        [Test]
        public async Task CreateAsync_RejectedIpn_SetsIpnErrorText_AndDoesNotRaisePartCreated()
        {
            const string errorBody = @"{""IPN"": [""IPN does not match required pattern.""]}";
            _client.ThrowOnCreateException = new HttpRequestException(
                $"InvenTree API returned 400 BadRequest: {errorBody}");
            _validationService.ExtractedError = "IPN does not match required pattern.";

            InventreePart? raisedPart = null;
            var vm = CreateVm();
            vm.PartCreated += (_, p) => raisedPart = p;
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "BAD-IPN";

            await vm.CreateAsync();

            Assert.That(raisedPart, Is.Null);
            Assert.That(vm.IpnErrorText, Does.Contain("IPN does not match required pattern"));
            Assert.That(vm.StatusText, Does.Contain("IPN does not match required pattern"));
            Assert.That(vm.IsBusy, Is.False);
        }

        [Test]
        public async Task CreateAsync_RejectedIpn_WhenIpnEdited_ClearsIpnErrorText()
        {
            const string errorBody = @"{""IPN"": [""IPN does not match required pattern.""]}";
            _client.ThrowOnCreateException = new HttpRequestException(
                $"InvenTree API returned 400 BadRequest: {errorBody}");
            _validationService.ExtractedError = "IPN does not match required pattern.";

            var vm = CreateVm();
            vm.SelectedCategory = MakeNode();
            vm.IpnEntry = "BAD-IPN";
            await vm.CreateAsync();

            Assert.That(vm.IpnErrorText, Does.Contain("IPN does not match required pattern"));

            _client.ThrowOnCreateException = null;
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "GOOD-001", Name = "Good Part" };
            vm.IpnEntry = "GOOD-001";

            Assert.That(vm.IpnErrorText, Is.Empty);
        }

        // ── Part flags ─────────────────────────────────────────────────────────

        [Test]
        public void Defaults_ForPartDocument_AssemblyOff_ComponentOn_OthersOff()
        {
            var vm = CreateVm(documentType: DocumentType.Part);

            Assert.That(vm.Assembly, Is.False);
            Assert.That(vm.Component, Is.True);
            Assert.That(vm.Purchaseable, Is.False);
            Assert.That(vm.Salable, Is.False);
            Assert.That(vm.Trackable, Is.False);
            Assert.That(vm.Testable, Is.False);
            Assert.That(vm.CopyCategoryParameters, Is.False);
        }

        [Test]
        public void Defaults_ForAssemblyDocument_AssemblyOn_ComponentOn_OthersOff()
        {
            var vm = CreateVm(documentType: DocumentType.Assembly);

            Assert.That(vm.Assembly, Is.True);
            Assert.That(vm.Component, Is.True);
            Assert.That(vm.Purchaseable, Is.False);
            Assert.That(vm.Salable, Is.False);
            Assert.That(vm.Trackable, Is.False);
            Assert.That(vm.Testable, Is.False);
            Assert.That(vm.CopyCategoryParameters, Is.False);
        }

        [Test]
        public void Defaults_ForUnknownDocument_AllFlagsOff()
        {
            var vm = CreateVm(documentType: DocumentType.Unknown);

            Assert.That(vm.Assembly, Is.False);
            Assert.That(vm.Component, Is.False);
            Assert.That(vm.Purchaseable, Is.False);
            Assert.That(vm.Salable, Is.False);
            Assert.That(vm.Trackable, Is.False);
            Assert.That(vm.Testable, Is.False);
            Assert.That(vm.CopyCategoryParameters, Is.False);
        }

        [Test]
        public void Assembly_And_Component_AreIndependent()
        {
            var vm = CreateVm(documentType: DocumentType.Assembly);
            Assert.That(vm.Assembly, Is.True);

            vm.Component = true;
            Assert.That(vm.Assembly, Is.True);
            Assert.That(vm.Component, Is.True);

            vm.Assembly = false;
            Assert.That(vm.Assembly, Is.False);
            Assert.That(vm.Component, Is.True);
        }

        [Test]
        public async Task CreateAsync_SendsAllFlagsToClient()
        {
            _client.PkToReturnOnCreate = 99;
            _client.PartByPkToReturn = new InventreePart { Pk = 99, Ipn = "R-NEW-001", Name = "New Resistor" };

            var vm = CreateVm(documentType: DocumentType.Assembly);
            vm.SelectedCategory = MakeNode(pk: 7);
            vm.Purchaseable = true;
            vm.Trackable = true;
            vm.CopyCategoryParameters = true;

            await vm.CreateAsync();

            Assert.That(_client.LastCreateFlags, Is.Not.Null);
            Assert.That(_client.LastCreateFlags!.Assembly, Is.True);
            Assert.That(_client.LastCreateFlags.Component, Is.True);
            Assert.That(_client.LastCreateFlags.Purchaseable, Is.True);
            Assert.That(_client.LastCreateFlags.Salable, Is.False);
            Assert.That(_client.LastCreateFlags.Trackable, Is.True);
            Assert.That(_client.LastCreateFlags.Testable, Is.False);
            Assert.That(_client.LastCreateFlags.CopyCategoryParameters, Is.True);
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private sealed class PumpingSynchronizationContext : SynchronizationContext
        {
            private readonly Thread _uiThread;
            private readonly ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _queue
                = new ConcurrentQueue<(SendOrPostCallback, object?)>();

            public PumpingSynchronizationContext() => _uiThread = Thread.CurrentThread;

            public bool IsOnUiThread => Thread.CurrentThread == _uiThread;

            public override void Post(SendOrPostCallback d, object? state)
                => _queue.Enqueue((d, state));

            public void PumpAll(TimeSpan idleTimeout)
            {
                var sw = Stopwatch.StartNew();
                while (true)
                {
                    if (_queue.TryDequeue(out var work))
                    {
                        SetSynchronizationContext(this);
                        work.Callback(work.State);
                        sw = Stopwatch.StartNew();
                        continue;
                    }

                    if (sw.Elapsed >= idleTimeout)
                        break;

                    Thread.Sleep(1);
                }
            }
        }

    }
}
