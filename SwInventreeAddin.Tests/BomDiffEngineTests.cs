using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SwInventreeAddin.Bom;
using SwInventreeAddin.InvenTree;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class BomDiffEngineTests
    {
        private static SwBomLine SwLine(string ipn, decimal qty = 1, int pk = 0,
            string reference = "", string note = "", string revision = "") =>
            new SwBomLine
            {
                Ipn = ipn,
                Quantity = qty,
                SubPartPk = pk,
                Reference = reference,
                Note = note,
                Revision = revision
            };

        private static InventreeBomLine ItLine(int subPartPk, decimal qty = 1,
            string ipn = "", string reference = "", string note = "") =>
            new InventreeBomLine
            {
                Pk = subPartPk * 10,
                SubPartPk = subPartPk,
                Quantity = qty,
                SubPartIpn = ipn,
                Reference = reference,
                Note = note
            };

        private static Dictionary<string, IReadOnlyList<InventreePart>> NoLookups =>
            new Dictionary<string, IReadOnlyList<InventreePart>>();

        private static Dictionary<int, string> NoServerIpns =>
            new Dictionary<int, string>();

        private static Dictionary<string, IReadOnlyList<InventreePart>> Lookup(string ipn, int pk) =>
            new Dictionary<string, IReadOnlyList<InventreePart>>
            { [ipn] = new List<InventreePart> { new InventreePart { Pk = pk, Ipn = ipn } } };

        private static Dictionary<string, IReadOnlyList<InventreePart>> AmbiguousLookup(string ipn) =>
            new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                [ipn] = new List<InventreePart>
                {
                    new InventreePart { Pk = 1, Ipn = ipn },
                    new InventreePart { Pk = 2, Ipn = ipn },
                }
            };

        [Test]
        public void Diff_SamePkAllFieldsEqual_IsMatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 2, pk: 10) },
                new[] { ItLine(10, qty: 2, ipn: "ABC") },
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

        [Test]
        public void Diff_SamePkQtyDiffers_IsConflict()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 2, pk: 10) },
                new[] { ItLine(10, qty: 3, ipn: "ABC") },
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Conflict));
        }

        [Test]
        public void Diff_SwPkNotInInventree_IsNew()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", pk: 10) },
                new InventreeBomLine[0],
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.New));
        }

        [Test]
        public void Diff_InventreeLineNotInSw_IsInventreeOnly()
        {
            var result = BomDiffEngine.Diff(
                new SwBomLine[0],
                new[] { ItLine(10) },
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.InvenTreeOnly));
        }

        [Test]
        public void Diff_BlankIpnAndNoPk_IsNoIpn()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("", pk: 0) },
                new InventreeBomLine[0],
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.NoIpn));
        }

        [Test]
        public void Diff_IpnWithZeroResults_IsIpnNotFound()
        {
            var lookups = new Dictionary<string, IReadOnlyList<InventreePart>>
            { ["MISSING"] = new List<InventreePart>() };
            var result = BomDiffEngine.Diff(
                new[] { SwLine("MISSING", pk: 0) },
                new InventreeBomLine[0],
                lookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnNotFound));
        }

        [Test]
        public void Diff_IpnWithMultipleResults_IsAmbiguous()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("DUP", pk: 0) },
                new InventreeBomLine[0],
                AmbiguousLookup("DUP"), NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }


        [Test]
        public void Diff_DuplicateIpnWithUniqueRevisionMatch_UsesMatchingPart()
        {
            var lookups = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["DUP"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 1, Ipn = "DUP", Revision = "A" },
                    new InventreePart { Pk = 2, Ipn = "DUP", Revision = "B" },
                }
            };

            var result = BomDiffEngine.Diff(
                new[] { SwLine("DUP", pk: 0, revision: "B") },
                new[] { ItLine(2, qty: 1) },
                lookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(result[0].SubPartPk, Is.EqualTo(2));
        }

        [Test]
        public void Diff_MultipleAmbiguousRows_AllReported()
        {
            var lookups = AmbiguousLookup("DUP");
            lookups["DUP2"] = new List<InventreePart>
            {
                new InventreePart { Pk = 3, Ipn = "DUP2" },
                new InventreePart { Pk = 4, Ipn = "DUP2" },
            };
            var result = BomDiffEngine.Diff(
                new[] { SwLine("DUP", pk: 0), SwLine("DUP2", pk: 0) },
                new InventreeBomLine[0],
                lookups, NoServerIpns);
            Assert.That(result.Count, Is.EqualTo(2));
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
            Assert.That(result[1].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_UnparsedQuantityCell_IsAmbiguous()
        {
            var sw = SwLine("ABC", pk: 10);
            sw.UnparsedQuantity = "two";   // cell text that failed decimal parse
            var result = BomDiffEngine.Diff(
                new[] { sw },
                new[] { ItLine(10, qty: 1, ipn: "ABC") },
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_UnparsedQuantityCell_WouldOtherwiseMatch_StillAmbiguous()
        {
            // The silent-0 bug: a parse failure left Quantity = 0, which could
            // read as Match and be pushed. The flag must win over field equality.
            var sw = SwLine("ABC", qty: 0, pk: 10);
            sw.UnparsedQuantity = "N/A";
            var result = BomDiffEngine.Diff(
                new[] { sw },
                new[] { ItLine(10, qty: 0, ipn: "ABC") },
                NoLookups, NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_IpnResolvesToMatch_UsesLookupPk()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 1, pk: 0) },
                new[] { ItLine(99, qty: 1) },
                Lookup("ABC", 99), NoServerIpns);
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(result[0].SubPartPk, Is.EqualTo(99));
        }

        [Test]
        public void Diff_ConflictRowHasSwAndItLinePopulated()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 2, pk: 10) },
                new[] { ItLine(10, qty: 5) },
                NoLookups, NoServerIpns);
            Assert.That(result[0].SwLine, Is.Not.Null);
            Assert.That(result[0].ItLine, Is.Not.Null);
        }

        [Test]
        public void Diff_InventreeOnlyRowHasNullSwLine()
        {
            var result = BomDiffEngine.Diff(
                new SwBomLine[0],
                new[] { ItLine(10) },
                NoLookups, NoServerIpns);
            Assert.That(result[0].SwLine, Is.Null);
            Assert.That(result[0].ItLine, Is.Not.Null);
        }

        [Test]
        public void Diff_DuplicateIpn_RevisionOrderingEquivalenceIsNotIdentityMatch()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", Revision = "1" };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "01" },
                    new InventreePart { Pk = 102, Revision = "" }
                }
            };

            var result = BomDiffEngine.Diff(new[] { sw }, new InventreeBomLine[0], lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous),
                "Identity resolution uses exact Revision text, not revision ordering equivalence");
        }


        [Test]
        public void Diff_DuplicateIpnWithUniqueBlankRevisionMatch_UsesMatchingPart()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", Revision = "" };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "A" },
                    new InventreePart { Pk = 102, Revision = "" }
                }
            };

            var result = BomDiffEngine.Diff(new[] { sw }, new InventreeBomLine[0], lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.New));
            Assert.That(result[0].SubPartPk, Is.EqualTo(102));
        }

        [Test]
        public void Diff_DuplicateIpnWithNoRevisionMatch_IsAmbiguous()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", Revision = "B" };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "A" },
                    new InventreePart { Pk = 102, Revision = "C" }
                }
            };

            var result = BomDiffEngine.Diff(new[] { sw }, new InventreeBomLine[0], lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_DuplicateIpnWithSeveralRevisionMatches_IsAmbiguous()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", Revision = "B" };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "B" },
                    new InventreePart { Pk = 102, Revision = "b" }
                }
            };

            var result = BomDiffEngine.Diff(new[] { sw }, new InventreeBomLine[0], lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_PkWinsBeforeDuplicateIpnRevisionResolution()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", SubPartPk = 102, Quantity = 1, Revision = "A" };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "A" },
                    new InventreePart { Pk = 102, Revision = "B" }
                }
            };

            var result = BomDiffEngine.Diff(
                new[] { sw },
                new[] { ItLine(102, qty: 1, ipn: "OA-00777") },
                lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
            Assert.That(result[0].SubPartPk, Is.EqualTo(102));
        }


        [Test]
        public void Diff_DuplicateIpnUnreadableBlankRevision_DoesNotMatchBlankCandidate()
        {
            var sw = new SwBomLine { Ipn = "OA-00777", Revision = "", RevisionUnreadable = true };
            var lookup = new Dictionary<string, IReadOnlyList<InventreePart>>
            {
                ["OA-00777"] = new List<InventreePart>
                {
                    new InventreePart { Pk = 101, Revision = "A" },
                    new InventreePart { Pk = 102, Revision = "" }
                }
            };

            var result = BomDiffEngine.Diff(new[] { sw }, new InventreeBomLine[0], lookup, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous),
                "An unreadable SolidWorks Revision is not a true blank Revision");
        }


        [Test]
        public void Diff_PkRowWithDifferentServerIpn_IsIpnMismatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("SW-IPN", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "IT-IPN") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
        }


        [Test]
        public void Diff_PkNewRowWithDifferentServerIpn_IsIpnMismatch()
        {
            var serverIpnByPk = new Dictionary<int, string> { [10] = "IT-IPN" };

            var result = BomDiffEngine.Diff(
                new[] { SwLine("SW-IPN", qty: 1, pk: 10) },
                new InventreeBomLine[0],
                NoLookups,
                serverIpnByPk);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
        }


        [Test]
        public void Diff_PkNewRowWithDifferentServerIpn_CarriesResolvedPartIpn()
        {
            var serverIpnByPk = new Dictionary<int, string> { [10] = "IT-IPN" };

            var result = BomDiffEngine.Diff(
                new[] { SwLine("SW-IPN", qty: 1, pk: 10) },
                new InventreeBomLine[0],
                NoLookups,
                serverIpnByPk);

            Assert.That(result[0].ResolvedPartIpn, Is.EqualTo("IT-IPN"));
        }


        [Test]
        public void Diff_PkRowBlankSwIpnAgainstPopulatedServerIpn_IsIpnMismatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "IT-IPN") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
        }

        [Test]
        public void Diff_PkRowPopulatedSwIpnAgainstBlankServerIpn_IsIpnMismatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("SW-IPN", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
        }

        [Test]
        public void Diff_PkRowBlankIpnsOnBothSides_IsNotIpnMismatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

        [Test]
        public void Diff_PkRowIpnCaseDifference_IsNotIpnMismatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("abc", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "ABC") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

        [Test]
        public void Diff_PkRowIpnMismatch_ConsumesInventreeLine()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("SW-IPN", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "IT-IPN") },
                NoLookups, NoServerIpns);

            Assert.That(result.Count, Is.EqualTo(1));
            Assert.That(result[0].State, Is.EqualTo(BomDiffState.IpnMismatch));
        }

        [Test]
        public void Diff_CopyWithStalePkListedFirst_LeavesTheLineToTheRealRow()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("COPY", qty: 1, pk: 10), SwLine("REAL", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 1, ipn: "REAL") },
                NoLookups, NoServerIpns);

            Assert.That(result.Select(l => l.State),
                Is.EqualTo(new[] { BomDiffState.IpnMismatch, BomDiffState.Match }));
        }

        [Test]
        public void Diff_CopyWithStalePkMatchingTheOldQuantity_LeavesTheChangedRealRowAsConflict()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("REAL", qty: 3, pk: 10), SwLine("COPY", qty: 2, pk: 10) },
                new[] { ItLine(10, qty: 2, ipn: "REAL") },
                NoLookups, NoServerIpns);

            Assert.That(result.Select(l => l.State),
                Is.EqualTo(new[] { BomDiffState.Conflict, BomDiffState.IpnMismatch }));
        }

        [Test]
        public void Diff_CopyWithStalePkBesideTwoUnpairedRealRows_LeavesTheLineInvenTreeOnly()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("REAL", qty: 2, pk: 10), SwLine("REAL", qty: 3, pk: 10), SwLine("COPY", qty: 1, pk: 10) },
                new[] { ItLine(10, qty: 5, ipn: "REAL") },
                NoLookups, NoServerIpns);

            Assert.That(result.Select(l => l.State), Is.EqualTo(new[]
            {
                BomDiffState.New, BomDiffState.New, BomDiffState.IpnMismatch, BomDiffState.InvenTreeOnly,
            }));
        }

        [Test]
        public void Diff_CopyWithStalePkBesideRealRowFoundByIpn_LeavesTheLineToTheRealRow()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("COPY", qty: 1, pk: 10), SwLine("REAL", qty: 1) },
                new[] { ItLine(10, qty: 1, ipn: "REAL") },
                Lookup("REAL", 10), NoServerIpns);

            Assert.That(result.Select(l => l.State),
                Is.EqualTo(new[] { BomDiffState.IpnMismatch, BomDiffState.Match }));
        }

        // ── Cut-length lines (#393) ───────────────────────────────────────────

        private static SwBomLine CutSwLine(int pk, int pieces, string amount) =>
            new SwBomLine { Ipn = "STOCK", SubPartPk = pk, Quantity = pieces, Amount = amount };

        private static InventreeBomLine CutItLine(int linePk, int subPartPk, int pieces, string rawAmount) =>
            new InventreeBomLine
            {
                Pk = linePk,
                SubPartPk = subPartPk,
                SubPartIpn = "STOCK",
                PieceCount = pieces,
                RawAmount = rawAmount,
            };

        [Test]
        public void Diff_CutLengthSamePiecesAndAmount_IsMatch()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 4, "600 mm") },
                new[] { CutItLine(100, 10, 4, "600mm") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

        [Test]
        public void Diff_CutLengthPieceCountDiffers_IsConflict()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 4, "600") },
                new[] { CutItLine(100, 10, 3, "600") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Conflict));
        }

        [Test]
        public void Diff_CutLengthOneLineEachSideLengthDiffers_IsConflict()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 2, "650") },
                new[] { CutItLine(100, 10, 2, "600") },
                NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Conflict));
        }

        [Test]
        public void Diff_TwoLengthsOfOnePart_PairsEachRowWithItsOwnLength()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 2, "600"), CutSwLine(10, 1, "300") },
                new[] { CutItLine(101, 10, 1, "300"), CutItLine(100, 10, 2, "600") },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => (r.State, r.ItLine?.Pk)),
                Is.EqualTo(new[] { (BomDiffState.Match, (int?)100), (BomDiffState.Match, (int?)101) }));
        }

        [Test]
        public void Diff_TwoServerLinesForOnePartOneMatchesTheRow_OtherIsInvenTreeOnly()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 2, pk: 10) },
                new[] { ItLine(10, qty: 5, ipn: "ABC"), new InventreeBomLine { Pk = 101, SubPartPk = 10, SubPartIpn = "ABC", Quantity = 2 } },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => r.State),
                Is.EqualTo(new[] { BomDiffState.Match, BomDiffState.InvenTreeOnly }));
        }

        [Test]
        public void Diff_NoAmountMatchAndSeveralServerLinesLeft_RowIsNewAndServerLinesStay()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 1, "700") },
                new[] { CutItLine(100, 10, 1, "600"), CutItLine(101, 10, 1, "650") },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => r.State),
                Is.EqualTo(new[] { BomDiffState.New, BomDiffState.InvenTreeOnly, BomDiffState.InvenTreeOnly }));
        }

        [Test]
        public void Diff_ServerPieceCountOneAgainstPlainRow_IsMatch()
        {
            var it = ItLine(10, qty: 2, ipn: "ABC");
            it.PieceCount = 1;
            it.RawAmount = "2";

            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 2, pk: 10) }, new[] { it }, NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

        [Test]
        public void Diff_MixedTable_ComparesEachRowByItsOwnKind()
        {
            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 3, pk: 20), CutSwLine(10, 2, "600") },
                new[] { ItLine(20, qty: 3, ipn: "ABC"), CutItLine(100, 10, 2, "600") },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => r.State),
                Is.EqualTo(new[] { BomDiffState.Match, BomDiffState.Match }));
        }

        [Test]
        public void Diff_UnparsedQuantityWithSeveralServerLines_IsAmbiguousAndServerLinesStay()
        {
            var sw = CutSwLine(10, 0, "600");
            sw.UnparsedQuantity = "2.5";

            var result = BomDiffEngine.Diff(
                new[] { sw },
                new[] { CutItLine(100, 10, 1, "600"), CutItLine(101, 10, 1, "650") },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => r.State),
                Is.EqualTo(new[] { BomDiffState.Ambiguous, BomDiffState.InvenTreeOnly, BomDiffState.InvenTreeOnly }));
        }

        [Test]
        public void Diff_SameLengthDifferentCounts_PairsTheExactQuantitiesFirst()
        {
            var result = BomDiffEngine.Diff(
                new[] { CutSwLine(10, 2, "600"), CutSwLine(10, 4, "600") },
                new[] { CutItLine(100, 10, 4, "600"), CutItLine(101, 10, 2, "600") },
                NoLookups, NoServerIpns);

            Assert.That(
                result.Select(r => (r.State, r.ItLine?.Pk)),
                Is.EqualTo(new[] { (BomDiffState.Match, (int?)101), (BomDiffState.Match, (int?)100) }));
        }

        [Test]
        public void Diff_UnreadableLengthCell_IsAmbiguous()
        {
            var sw = SwLine("STOCK", qty: 2, pk: 10);
            sw.UnparsedAmount = "155.51 (approx)";

            var result = BomDiffEngine.Diff(
                new[] { sw }, new[] { CutItLine(100, 10, 2, "155.51") }, NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Ambiguous));
        }

        [Test]
        public void Diff_PlainRowAgainstServerLineEnteredWithUnits_IsMatch()
        {
            var it = ItLine(10, qty: 0.5m, ipn: "ABC");
            it.RawAmount = "500mm";
            it.PieceCount = 1;

            var result = BomDiffEngine.Diff(
                new[] { SwLine("ABC", qty: 0.5m, pk: 10) }, new[] { it }, NoLookups, NoServerIpns);

            Assert.That(result[0].State, Is.EqualTo(BomDiffState.Match));
        }

    }
}
