using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NUnit.Framework;
using SwInventreeAddin.Bom;
using SwInventreeAddin.Config;
using SwInventreeAddin.InvenTree;
using SwInventreeAddin.Tests.Stubs;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class BomCompareViewModelTests
    {
        private StubInventreeClient _client;
        private StubAssemblyBomService _bomService;
        private PropertyMappingConfig _mapping;

        [SetUp]
        public void SetUp()
        {
            _client = new StubInventreeClient();
            _bomService = new StubAssemblyBomService();
            _mapping = PropertyMappingConfig.WithDefaults();

            // Default: assembly part exists and is flagged as Assembly so ApplyAsync guard passes.
            // Component PKs return null unless a test configures them, which preserves
            // the pre-redesign New-row fixture behavior without masquerading as a blank-IPN part.
            _client.PartByPkToReturn = null;
            _client.PartsByPkToReturn[42] = new InventreePart { Pk = 42, Assembly = true };

            // Each test starts with the default (null) SynchronizationContext.
            SynchronizationContext.SetSynchronizationContext(null);
        }

        [TearDown]
        public void TearDown()
        {
            SynchronizationContext.SetSynchronizationContext(null);
        }

        private BomCompareViewModel CreateVm(int assemblyPk = 42) =>
            new BomCompareViewModel(_client, _bomService, _mapping, assemblyPk, "inventree");

        [Test]
        public async Task Constructor_DoesNotBackfillBomColumnAliases()
        {
            var partialMapping = new PropertyMappingConfig
            {
                SchemaVersion = PropertyMappingConfig.CurrentSchemaVersion,
                IpnProperty = "PartNo",
            };

            _mapping = partialMapping;
            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(_bomService.ReceivedMapping, Is.SameAs(partialMapping),
                "BomCompareViewModel must pass the supplied PropertyMappingConfig through without copying or backfilling it.");
            Assert.That(_bomService.ReceivedMapping!.BomColumnIpn, Is.Null,
                "Missing BOM column aliases must remain missing; they must not be silently backfilled with defaults at runtime.");
        }

        // ── LoadAsync ─────────────────────────────────────────────────────────

        [Test]
        public async Task LoadAsync_PopulatesMatchRow()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 } };

            var vm = CreateVm();

            int changes = 0;
            vm.Lines.CollectionChanged += (sender, e) => changes++;

            await vm.LoadAsync();

            Assert.That(vm.Lines.Count, Is.EqualTo(1));
            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(changes, Is.EqualTo(1), "LoadAsync should refresh Lines with a single CollectionChanged/Reset.");
        }

        [Test]
        public async Task LoadAsync_MatchRow_CanCheckIsFalse()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, SubPartIpn = "A", Quantity = 1 } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].CanCheck, Is.False);
        }

        [Test]
        public async Task LoadAsync_MatchRow_CanCheckFalse_EvenWhenItValidatedFalse()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, SubPartIpn = "A", Quantity = 1, Validated = false } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(vm.Lines[0].CanCheck, Is.False,
                "Match rows are never pushable, regardless of Validated");
        }

        [Test]
        public async Task LoadAsync_PkNewRowWithDifferentServerIpn_IsIpnMismatchAndNotCheckable()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "SW-IPN", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();
            _client.PartByPkToReturn = new InventreePart { Pk = 10, Ipn = "IT-IPN" };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
            Assert.That(vm.Lines[0].CanCheck, Is.False);
        }

        [Test]
        public async Task LoadAsync_InventreeOnlyRow_CanCheckIsFalse()
        {
            _bomService.LinesToReturn = new List<SwBomLine>();
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 1, SubPartPk = 10, Quantity = 1 } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].CanCheck, Is.False);
        }

        [Test]
        public async Task LoadAsync_NewRow_CanCheckIsTrue()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.New));
            Assert.That(vm.Lines[0].CanCheck, Is.True);
        }


        [Test]
        public async Task LoadAsync_RowExposesRevisionsAndDifference()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "A",
                SubPartPk = 10,
                Quantity = 1,
                Revision = "A"
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubPartRevision = "C" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].SwRevision, Is.EqualTo("A"));
            Assert.That(vm.Lines[0].ItRevision, Is.EqualTo("C"));
            Assert.That(vm.Lines[0].RevisionDifference, Is.True);
            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Match),
                "Revision difference stays display-only after identity resolution");
        }



        [Test]
        public async Task LoadAsync_RevisionDifference_UsesExactTextNotOrderingEquivalence()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "A",
                SubPartPk = 10,
                Quantity = 1,
                Revision = "1"
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubPartRevision = "01" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].RevisionDifference, Is.True);
        }


        [Test]
        public async Task LoadAsync_BlankRevisionsOnBothSides_NoRevisionDifference()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].RevisionDifference, Is.False);
        }

        [Test]
        public async Task LoadAsync_BlankRevisionOnOneSide_CountsAsDifference()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubPartRevision = "A" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].RevisionDifference, Is.True);
        }

        [Test]
        public async Task LoadAsync_OneSidedRows_LeaveOppositeRevisionBlank()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "NEW",
                SubPartPk = 10,
                Quantity = 1,
                Revision = "A"
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 20, Quantity = 1, SubPartRevision = "C" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            var newRow = vm.Lines.Single(l => l.State == BomDiffState.New);
            var itOnlyRow = vm.Lines.Single(l => l.State == BomDiffState.InvenTreeOnly);
            Assert.That(newRow.ItRevision, Is.EqualTo(string.Empty));
            Assert.That(itOnlyRow.SwRevision, Is.EqualTo(string.Empty));
        }

        [Test]
        public async Task LoadAsync_UnreadableSwRevision_ExposesBlankAndUnreadableFlag()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "A",
                SubPartPk = 10,
                Quantity = 1,
                RevisionUnreadable = true
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubPartRevision = "B" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].SwRevision, Is.EqualTo(string.Empty));
            Assert.That(vm.Lines[0].SwRevisionUnreadable, Is.True);
        }

        [Test]
        public async Task LoadAsync_ItOnlyRow_SwColumnsEmpty()
        {
            _bomService.LinesToReturn = new List<SwBomLine>();
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, Quantity = 2, Reference = "R1" } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].SwQty, Is.EqualTo(string.Empty));
            Assert.That(vm.Lines[0].SwReference, Is.EqualTo(string.Empty));
        }

        [Test]
        public async Task LoadAsync_NullItLine_ItFieldsReturnDefaults()
        {
            // New row — ItLine is null
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].ItQty, Is.EqualTo(string.Empty));
            Assert.That(vm.Lines[0].ItReference, Is.EqualTo(string.Empty));
            Assert.That(vm.Lines[0].ItNote, Is.EqualTo(string.Empty));
            Assert.That(vm.Lines[0].ItConsumable, Is.False);
            Assert.That(vm.Lines[0].ItOptional, Is.False);
            Assert.That(vm.Lines[0].ItValidated, Is.False);
            Assert.That(vm.Lines[0].HasSubstitutes, Is.False);
        }

        [Test]
        public async Task LoadAsync_ItOnlyWithSubstitutes_HasSubstitutesTrue()
        {
            _bomService.LinesToReturn = new List<SwBomLine>();
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, Quantity = 1, HasSubstitutes = true } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].HasSubstitutes, Is.True);
        }

        [Test]
        public async Task LoadAsync_SubstitutesOmitted_WarnsWithThePermissionToGrant()
        {
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, Quantity = 1, SubstitutesOmitted = true } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.SubstitutesWarning, Does.Contain("'Bills of Material' permission"));
        }

        [Test]
        public async Task LoadAsync_SubstitutesSent_HasNoWarning()
        {
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, Quantity = 1 } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.SubstitutesWarning, Is.Empty);
        }

        // A Push refreshes only the pushed rows, so the warning follows what is on screen.
        [TestCase(true, false, true, TestName = "PushAsync_PermissionGrantedMeanwhile_KeepsWarningForUnpushedRows")]
        [TestCase(false, false, false, TestName = "PushAsync_SubstitutesSent_HasNoWarning")]
        [TestCase(false, true, true, TestName = "PushAsync_PushedRowComesBackWithoutSubstitutes_Warns")]
        public async Task PushAsync_SubstitutesWarning(bool omittedAtLoad, bool omittedAfterPush, bool expected)
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 },
                new SwBomLine { Ipn = "B", SubPartPk = 20, Quantity = 1 },
            };
            _client.PartsByPkToReturn[20] = new InventreePart { Pk = 20, Ipn = "B" };
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubstitutesOmitted = omittedAtLoad },
            };
            var vm = CreateVm();
            await vm.LoadAsync();
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubstitutesOmitted = omittedAfterPush },
                new InventreeBomLine { Pk = 2, SubPartPk = 20, SubPartIpn = "B", Quantity = 1, SubstitutesOmitted = omittedAfterPush },
            };

            vm.ConfirmPush = (_, __) => true;
            vm.Lines.Single(l => l.State == BomDiffState.New).IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.SubstitutesWarning.Length > 0, Is.EqualTo(expected));
        }

        [Test]
        public async Task PushAsync_RefreshFails_KeepsSubstitutesWarning()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 2 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1, SubstitutesOmitted = true } };
            var vm = CreateVm();
            await vm.LoadAsync();

            _client.ThrowOnGetBom = true;
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.SubstitutesWarning, Is.Not.Empty);
        }

        [Test]
        public async Task LoadAsync_UnparsedQuantityRow_IsAmbiguousAndNotCheckable()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "A",
                SubPartPk = 10,
                UnparsedQuantity = "cut to length"
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 0 }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Ambiguous));
            Assert.That(vm.Lines[0].CanCheck, Is.False,
                "an unreadable quantity must never reach a push");
            Assert.That(vm.Lines[0].SwQty, Is.EqualTo("cut to length"),
                "the grid shows the actual cell text, not a silent 0");
        }

        [Test]
        public async Task StateLabel_InventreeOnly_IsInvOnly()
        {
            _bomService.LinesToReturn = new List<SwBomLine>();
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { SubPartPk = 10, Quantity = 1 } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].StateLabel, Is.EqualTo("Inv Only"));
        }

        // ── GuidanceText ──────────────────────────────────────────────────────

        [Test]
        public async Task LoadAsync_NoIpnRow_ShowsEditPropertyGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Quantity = 2, Reference = "MISC-HDW" });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.NoIpn));
            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("Part has no IPN assigned in SolidWorks — edit custom property"));
        }

        [Test]
        public async Task LoadAsync_IpnNotFoundRow_ShowsCreatePartGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "SW-404", Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.IpnNotFound));
            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("IPN not found in InvenTree — create the part first"));
        }

        [Test]
        public async Task LoadAsync_AmbiguousIpnRow_ShowsResolveDuplicatesGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "DUP", Quantity = 1 });
            _client.PartsByIpnToReturn = new List<InventreePart>
            {
                new InventreePart { Pk = 1, Ipn = "DUP" },
                new InventreePart { Pk = 2, Ipn = "DUP" },
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Ambiguous));
            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("IPN matches multiple InvenTree parts — set InvenTree Part PK or a unique Revision"));
        }

        [Test]
        public async Task LoadAsync_UnparsedQuantityRow_ShowsFixQuantityGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "A",
                SubPartPk = 10,
                UnparsedQuantity = "cut to length"
            });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 0 }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Ambiguous));
            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("Quantity could not be parsed — fix the BOM quantity value"));
        }

        [Test]
        public async Task LoadAsync_IpnMismatchRow_ShowsBothIpnsInGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "SW-IPN", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, Quantity = 1, SubPartIpn = "IT-IPN" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
            Assert.That(vm.Lines[0].StateLabel, Is.EqualTo("IPN Mismatch"));
            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("IPN mismatch — SolidWorks SW-IPN, InvenTree IT-IPN — correct the link before Push"));
            Assert.That(vm.Lines[0].CanCheck, Is.False);
            Assert.That(vm.Lines[0].IsProblemState, Is.True);
        }

        [Test]
        public async Task LoadAsync_MatchRow_GuidanceTextIsEmpty()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].GuidanceText, Is.EqualTo(string.Empty));
        }

        [Test]
        public async Task LoadAsync_IpnMismatchRow_CountsAsNeedAttention()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "SW-IPN", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, Quantity = 1, SubPartIpn = "IT-IPN" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.StatusText, Is.EqualTo("1 need attention"));
        }

        [Test]
        public async Task LoadAsync_IpnMismatchRow_BlankSwIpn_ShowsBlankLabelInGuidance()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, Quantity = 1, SubPartIpn = "IT-IPN" }
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].GuidanceText,
                Is.EqualTo("IPN mismatch — SolidWorks (blank), InvenTree IT-IPN — correct the link before Push"));
        }

        // ── Load status summary ───────────────────────────────────────────────

        [Test]
        public async Task LoadAsync_PopulatesStatusTextWithStateSummary()
        {
            // One row per BOM Diff State — the same spread the .pen mock's
            // status line counts: "1 matched · 1 conflict · 1 new ·
            // 1 InvenTree-only · 3 need attention".
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 101, Quantity = 2, Reference = "BRK" });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "B", SubPartPk = 102, Quantity = 4, Reference = "CAP" });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "C", SubPartPk = 103, Quantity = 1, Reference = "RES" });
            _bomService.LinesToReturn.Add(new SwBomLine { Quantity = 2, Reference = "MISC" });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "D", Quantity = 1, Reference = "GHOST" });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "E", SubPartPk = 105, UnparsedQuantity = "abc", Reference = "QTY" });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 11, SubPartPk = 101, SubPartIpn = "A", Quantity = 2, Reference = "BRK" },
                new InventreeBomLine { Pk = 12, SubPartPk = 102, SubPartIpn = "B", Quantity = 1, Reference = "CAP" },
                new InventreeBomLine { Pk = 13, SubPartPk = 104, Quantity = 1, Reference = "EXTRA" },
                new InventreeBomLine { Pk = 14, SubPartPk = 105, SubPartIpn = "E", Quantity = 3, Reference = "QTY" },
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.StatusText,
                Is.EqualTo("1 matched · 1 conflict · 1 new · 1 InvenTree-only · 3 need attention"));
        }

        [Test]
        public async Task LoadAsync_AllMatch_StatusTextCountsMatchesOnly()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "B", SubPartPk = 20, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 },
                new InventreeBomLine { Pk = 2, SubPartPk = 20, SubPartIpn = "B", Quantity = 1 },
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.StatusText, Is.EqualTo("2 matched"));
        }

        [Test]
        public async Task LoadAsync_ConflictRows_PluralizesSummary()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 4 });
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "B", SubPartPk = 20, Quantity = 3 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 },
                new InventreeBomLine { Pk = 2, SubPartPk = 20, SubPartIpn = "B", Quantity = 1 },
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.StatusText, Is.EqualTo("2 conflicts"));
        }

        [Test]
        public async Task LoadAsync_NoLines_StatusTextStaysEmpty()
        {
            _bomService.LinesToReturn = new List<SwBomLine>();
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.StatusText, Is.EqualTo(string.Empty));
        }

        // ── ApplyAsync ────────────────────────────────────────────────────────

        [Test]
        public async Task ApplyAsync_OnlyPushesCheckedRows()
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 },
                new SwBomLine { Ipn = "B", SubPartPk = 20, Quantity = 2 },
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            vm.Lines[1].IsChecked = false;
            await vm.PushAsync();

            Assert.That(_client.CreatedBomLines.Count, Is.EqualTo(1));
            Assert.That(_client.CreatedBomLines[0].SubPartPk, Is.EqualTo(10));
        }

        [Test]
        public async Task ApplyAsync_NewRow_PushedWithFalseConsumableAndOptional()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(_client.CreatedBomLines[0].Consumable, Is.False);
            Assert.That(_client.CreatedBomLines[0].Optional, Is.False);
        }

        [Test]
        public async Task ApplyAsync_ConflictRow_PreservesItConsumableAndOptional()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 2 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 5, SubPartPk = 10, SubPartIpn = "A", Quantity = 1,
                    Consumable = true, Optional = true }
            };

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(_client.UpdatedBomLines.Count, Is.EqualTo(1));
            var call = _client.UpdatedBomLines[0];
            Assert.That(call.Pk, Is.EqualTo(5));
            Assert.That(call.Consumable, Is.True);
            Assert.That(call.Optional, Is.True);
        }

        [Test]
        public async Task ApplyAsync_UsesSubPartPkFromDiff_NotIpnLookup()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 99, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(_client.CreatedBomLines[0].SubPartPk, Is.EqualTo(99));
        }

        [Test]
        public async Task ApplyAsync_PerRowFailure_ContinuesAndReportsInStatusText()
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { SubPartPk = 10, Quantity = 1 },
                new SwBomLine { SubPartPk = 20, Quantity = 1 },
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();
            _client.ThrowOnCreateBom = true;

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            foreach (var line in vm.Lines) line.IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.StatusText, Does.Contain("failed"));
        }

        [Test]
        public async Task ApplyAsync_RefetchesAndRebindsAfterPush()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.Lines, Is.Not.Null);
        }


        [Test]
        public async Task PushAsync_NewRow_PopulatesSharedIpnAndRevisionFromRefetchedServerData()
        {
            var serverLines = new List<InventreeBomLine>();
            _bomService.LinesToReturn.Add(new SwBomLine
            {
                Ipn = "server-ipn",
                SubPartPk = 10,
                Quantity = 1,
                Revision = "A"
            });
            _client.BomLinesToReturn = serverLines;
            // Letter case alone is not an IPN mismatch, so this row stays pushable
            // while still proving that the post-Push display comes from server data.
            _client.PartsByPkToReturn[10] = new InventreePart { Pk = 10, Ipn = "SERVER-IPN" };

            var vm = CreateVm();
            await vm.LoadAsync();
            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.New));
            Assert.That(vm.Lines[0].DisplayIpn, Is.EqualTo("server-ipn"));
            serverLines.Add(new InventreeBomLine
            {
                Pk = 1,
                SubPartPk = 10,
                SubPartIpn = "SERVER-IPN",
                SubPartRevision = "C",
                Quantity = 1
            });

            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.Lines[0].DisplayIpn, Is.EqualTo("SERVER-IPN"));
            Assert.That(vm.Lines[0].ItRevision, Is.EqualTo("C"));
            Assert.That(vm.Lines[0].DiffLine.ItLine!.Pk, Is.EqualTo(1));
        }

        [Test]
        public async Task ApplyAsync_Cancelled_MakesNoApiCalls()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.Lines[0].IsChecked = true;
            vm.ConfirmPush = (created, updated) => false;
            await vm.PushAsync();

            Assert.That(_client.CreatedBomLines.Count, Is.EqualTo(0));
        }

        [Test]
        public void IsPushing_WhenSet_RaisesPushEnabledChanged()
        {
            var vm = CreateVm();
            var changed = new List<string>();
            vm.PropertyChanged += (_, e) => changed.Add(e.PropertyName!);

            vm.IsPushing = true;

            Assert.That(changed, Has.Member(nameof(BomCompareViewModel.PushEnabled)));
        }

        [Test]
        public async Task PushAsync_SetsWorkingStatusBeforeConfirm()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.Lines[0].IsChecked = true;

            string? statusAtConfirm = null;
            vm.ConfirmPush = (created, updated) =>
            {
                statusAtConfirm = vm.StatusText;
                return true;
            };

            await vm.PushAsync();

            Assert.That(statusAtConfirm, Does.Contain("Pushing selected lines to InvenTree"));
            Assert.That(vm.StatusText, Does.Contain("created"));
        }

        [Test]
        public async Task PushAsync_WhenCancelled_ClearsWorkingStatus()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.Lines[0].IsChecked = true;
            vm.ConfirmPush = (created, updated) => false;
            await vm.PushAsync();

            Assert.That(vm.StatusText, Is.EqualTo(string.Empty));
        }

        [Test]
        public async Task PushAsync_ConflictRow_BecomesUnselectableAfterPush()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 2 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 5, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 }
            };

            var vm = CreateVm();
            await vm.LoadAsync();
            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Conflict));
            Assert.That(vm.Lines[0].CanCheck, Is.True, "Conflict row is selectable before push");

            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(vm.Lines[0].CanCheck, Is.False,
                "CanCheck must reflect current State — pushed row is no longer selectable");
            Assert.That(vm.Lines[0].IsChecked, Is.False,
                "Checkbox must be cleared after a successful push");
        }

        [Test]
        public async Task PushAsync_NewRow_BecomesUnselectableAfterPush()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.New));
            Assert.That(vm.Lines[0].CanCheck, Is.True);

            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.Lines[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(vm.Lines[0].CanCheck, Is.False,
                "Pushed New row must become unselectable");
            Assert.That(vm.Lines[0].IsChecked, Is.False);
        }

        [Test]
        public async Task PushAsync_SelectAllAfterPush_DoesNotReselectPushedRows()
        {
            // One pushable Conflict row + one pushable New row. Push only the Conflict row,
            // then simulate Select All and assert the pushed row stays unchecked.
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 2 }, // Conflict
                new SwBomLine { Ipn = "B", SubPartPk = 20, Quantity = 1 }, // New
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>
            {
                new InventreeBomLine { Pk = 5, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 }
            };

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;   // Conflict
            vm.Lines[1].IsChecked = false;  // New
            await vm.PushAsync();

            // Mirror BomCompareWindow.SelectAll_Click: check every row where CanCheck.
            foreach (var line in vm.Lines.Where(l => l.CanCheck))
                line.IsChecked = true;

            Assert.That(vm.Lines[0].IsChecked, Is.False,
                "Pushed Conflict row must not be re-checkable by Select All");
            Assert.That(vm.Lines[1].IsChecked, Is.True,
                "Unpushed New row should still be selectable");
        }

        // Off-thread marshalling is the only RunOnUiThread direction reachable
        // through the public surface — every call site sits behind
        // await Task.Run(...), so no public member invokes it on the caller's
        // thread and a same-thread "runs inline" test cannot distinguish the
        // mechanism (#264). This test stands as the off-thread regression.
        [Test]
        public async Task PushAsync_MarshalsUiUpdatesToSynchronizationContext()
        {
            var countingContext = new StubSynchronizationContext();
            SynchronizationContext.SetSynchronizationContext(countingContext);

            try
            {
                _client.BomLinesToReturn = new List<InventreeBomLine>();
                var vm = CreateVm();
                var diffLine = new BomDiffLine
                {
                    State = BomDiffState.New,
                    SubPartPk = 10,
                    DisplayIpn = "A",
                    SwLine = new SwBomLine { Quantity = 1, Reference = string.Empty, Note = string.Empty },
                };
                var line = new BomDiffLineViewModel(diffLine) { IsChecked = true };
                vm.Lines.Add(line);
                vm.ConfirmPush = (_, __) => true;

                await vm.PushAsync();

                Assert.That(countingContext.SendCount, Is.GreaterThan(0),
                    "UI-bound updates after HTTP awaits must be marshalled through the captured SynchronizationContext.");
            }
            finally
            {
                SynchronizationContext.SetSynchronizationContext(null);
            }
        }

        [Test]
        public async Task PushAsync_NoSelectedRows_StatusText_SaysNoChangesPushed()
        {
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            vm.ConfirmPush = (_, __) => true;
            await vm.PushAsync();

            Assert.That(vm.StatusText, Is.EqualTo("No changes pushed"));
        }

        [Test]
        public async Task PushAsync_NoConfirmWired_DeniesByDefault()
        {
            // The default confirmation must deny: an unwired ViewModel (a host
            // that never attached the dialog delegate) can never push.
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(_client.CreatedBomLines.Count, Is.EqualTo(0));
        }

        // ── Sort ──────────────────────────────────────────────────────────────

        [Test]
        public async Task SortCommand_SortsByIpnAscending()
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "Z", SubPartPk = 20, Quantity = 1 },
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 },
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.SortCommand("IPN");

            Assert.That(string.Compare(vm.Lines[0].DisplayIpn, vm.Lines[1].DisplayIpn,
                System.StringComparison.Ordinal), Is.LessThan(0),
                "First IPN should be less than second after ascending sort");
        }

        [Test]
        public async Task SortCommand_SecondCallOnSameColumn_TogglesToDescending()
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 },
                new SwBomLine { Ipn = "Z", SubPartPk = 20, Quantity = 1 },
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.SortCommand("IPN"); // asc
            vm.SortCommand("IPN"); // desc

            Assert.That(string.Compare(vm.Lines[0].DisplayIpn, vm.Lines[1].DisplayIpn,
                System.StringComparison.Ordinal), Is.GreaterThan(0),
                "After toggle, first IPN should be greater");
        }

        [Test]
        public async Task SortCommand_ProblemRowsAlwaysLast()
        {
            _bomService.LinesToReturn = new List<SwBomLine>
            {
                new SwBomLine { Ipn = "", SubPartPk = 0, Quantity = 1 },   // NoIpn
                new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 }, // New
            };
            _client.BomLinesToReturn = new List<InventreeBomLine>();

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.SortCommand("IPN");

            Assert.That(vm.Lines.Last().State,
                Is.EqualTo(BomDiffState.NoIpn)
                    .Or.EqualTo(BomDiffState.IpnNotFound)
                    .Or.EqualTo(BomDiffState.Ambiguous));
        }

        // ── Diagnostic logging (ADR-0020) ────────────────────────────────────

        private BomCompareViewModel CreateVmWithLogger(StubAddinLogger logger, int assemblyPk = 42) =>
            new BomCompareViewModel(_client, _bomService, _mapping, assemblyPk, "inventree", logger);

        [Test]
        public async Task LoadAsync_LogsStartAndCompletion()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 1, SubPartPk = 10, SubPartIpn = "A", Quantity = 1 } };
            var logger = new StubAddinLogger();
            var vm = CreateVmWithLogger(logger);

            await vm.LoadAsync();

            Assert.That(
                logger.Entries.Any(e => e.Level == "Information"
                    && e.Message.Contains("BOM Compare") && e.Message.Contains("load")),
                Is.True, "the load start entry is recorded");
            Assert.That(
                logger.Entries.Any(e => e.Level == "Information"
                    && e.Message.Contains("BOM Compare") && e.Message.Contains("completed")),
                Is.True, "the load outcome entry is recorded");
        }

        [Test]
        public void LoadAsync_GetBomThrows_LogsErrorAndRethrows()
        {
            _client.ThrowOnGetBom = true;
            var logger = new StubAddinLogger();
            var vm = CreateVmWithLogger(logger);

            Assert.ThrowsAsync<System.Net.Http.HttpRequestException>(() => vm.LoadAsync());
            Assert.That(
                logger.Entries.Any(e => e.Level == "Error"
                    && e.Message.Contains("BOM Compare") && e.Exception != null),
                Is.True, "the load failure produces an error entry with the exception");
        }

        [Test]
        public async Task PushAsync_Succeeds_LogsStartAndOutcome()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();
            var logger = new StubAddinLogger();
            var vm = CreateVmWithLogger(logger);
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;

            await vm.PushAsync();

            Assert.That(
                logger.Entries.Any(e => e.Level == "Information"
                    && e.Message.Contains("BOM Compare") && e.Message.Contains("push")),
                Is.True, "the push start entry is recorded");
            Assert.That(
                logger.Entries.Any(e => e.Level == "Information"
                    && e.Message.Contains("1 created")),
                Is.True, "the push outcome entry records the counts");
        }

        [Test]
        public async Task PushAsync_LineFails_LogsErrorEntry()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "A", SubPartPk = 10, Quantity = 1 });
            _client.BomLinesToReturn = new List<InventreeBomLine>();
            _client.ThrowOnCreateBom = true;
            var logger = new StubAddinLogger();
            var vm = CreateVmWithLogger(logger);
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;

            await vm.PushAsync();

            Assert.That(
                logger.Entries.Any(e => e.Level == "Error" && e.Message.Contains("A")),
                Is.True, "a failed BOM line produces an error entry naming it");
        }

        // ── Cut-length lines (#393) ───────────────────────────────────────────

        private static SwBomLine CutRow(int pk, int pieces, string amount) =>
            new SwBomLine { Ipn = "STOCK", SubPartPk = pk, Quantity = pieces, Amount = amount };

        private static InventreeBomLine CutServerLine(int linePk, int subPartPk, int pieces, string rawAmount) =>
            new InventreeBomLine
            {
                Pk = linePk,
                SubPartPk = subPartPk,
                SubPartIpn = "STOCK",
                PieceCount = pieces,
                RawAmount = rawAmount,
            };

        [Test]
        public async Task SwQty_CutLengthRow_ShowsPiecesTimesAmount()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 4, "600 mm"));

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].SwQty, Is.EqualTo("4 \u00d7 600 mm"));
        }

        [Test]
        public async Task ItQty_CutLengthServerLineWithoutSpace_ReadsLikeTheSwSide()
        {
            _client.BomLinesToReturn = new List<InventreeBomLine> { CutServerLine(100, 10, 4, "600mm") };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].ItQty, Is.EqualTo("4 \u00d7 600 mm"));
        }

        [Test]
        public async Task ItQty_PlainServerLineBesideCutLengthRow_ShowsOnePiece()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 1, "600"));
            _client.BomLinesToReturn = new List<InventreeBomLine>
                { new InventreeBomLine { Pk = 100, SubPartPk = 10, SubPartIpn = "STOCK", Quantity = 600, Reference = "R" } };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].ItQty, Is.EqualTo("1 \u00d7 600"));
        }

        [Test]
        public async Task QtyConflict_PieceCountDiffers_IsTrue()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 4, "600"));
            _client.BomLinesToReturn = new List<InventreeBomLine> { CutServerLine(100, 10, 3, "600") };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].QtyConflict, Is.True);
        }

        [Test]
        public async Task QtyConflict_SameQuantityWrittenDifferently_IsFalse()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "STOCK", SubPartPk = 10, Quantity = 4, Amount = "600 mm", Reference = "R1" });
            _client.BomLinesToReturn = new List<InventreeBomLine> { CutServerLine(100, 10, 4, "600mm") };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].QtyConflict, Is.False);
        }

        [Test]
        public async Task PushAsync_NewCutLengthRow_CreatesLineWithPiecesAndAmount()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 2, "155.51"));

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            var created = _client.CreatedBomLines[0];
            Assert.That((created.PieceCount, created.RawAmount), Is.EqualTo((2, "155.51")));
        }

        [Test]
        public async Task PushAsync_ConflictCutLengthRow_UpdatesWithPiecesAndAmount()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 4, "600"));
            _client.BomLinesToReturn = new List<InventreeBomLine> { CutServerLine(100, 10, 3, "600") };

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            var pushed = _client.UpdatedBomLines[0].Qty;
            Assert.That((pushed.PieceCount, pushed.RawAmount), Is.EqualTo((4, "600")));
        }

        [Test]
        public async Task PushAsync_NewCutLengthRowWithoutServerRefresh_ShowsThePushedQuantity()
        {
            _bomService.LinesToReturn.Add(CutRow(10, 2, "155.51"));

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.Lines[0].ItQty, Is.EqualTo("2 \u00d7 155.51"));
        }

        [Test]
        public async Task GuidanceText_UnreadableLengthCell_AsksToFixTheLength()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "STOCK", SubPartPk = 10, Quantity = 2, UnparsedAmount = "155.51 (approx)" });

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].GuidanceText, Does.StartWith("Length could not be parsed"));
        }

        [Test]
        public async Task PushAsync_CutLengthRowFails_StatusNamesTheRowByItsQuantity()
        {
            var row = CutRow(10, 2, "155.51");
            _bomService.LinesToReturn.Add(row);
            _client.ThrowOnCreateBom = true;

            var vm = CreateVm();
            await vm.LoadAsync();
            vm.ConfirmPush = (_, __) => true;
            vm.Lines[0].IsChecked = true;
            await vm.PushAsync();

            Assert.That(vm.StatusText, Does.Contain($"{row.Ipn} {BomQuantity.FromSw(row).Display()} ("));
        }

        [Test]
        public async Task GuidanceText_AmbiguousIpnRowWithUnreadableLength_AsksToResolveTheIpnFirst()
        {
            _bomService.LinesToReturn.Add(new SwBomLine { Ipn = "DUP", Quantity = 1, UnparsedAmount = "155.51 (approx)" });
            _client.PartsByIpnToReturn = new List<InventreePart>
            {
                new InventreePart { Pk = 1, Ipn = "DUP" },
                new InventreePart { Pk = 2, Ipn = "DUP" },
            };

            var vm = CreateVm();
            await vm.LoadAsync();

            Assert.That(vm.Lines[0].GuidanceText, Does.StartWith("IPN matches multiple InvenTree parts"));
        }
    }
}
