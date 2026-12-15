using NUnit.Framework;
using SwInventreeAddin.Bom;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    [SetCulture("en-US")]
    public class BomQuantityTests
    {
        // ── FromSw / FromInventree ────────────────────────────────────────────

        [Test]
        public void FromSw_PlainRow_IsOnePieceOfTheQuantity()
        {
            var q = BomQuantity.FromSw(new SwBomLine { Quantity = 3 });
            Assert.That((q.IsCutLength, q.PieceCount, q.AmountValue), Is.EqualTo((false, 1, 3m)));
        }

        [Test]
        public void FromSw_CutLengthRow_IsPiecesOfTheAmount()
        {
            var q = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" });
            Assert.That((q.IsCutLength, q.PieceCount, q.AmountValue, q.AmountUnit), Is.EqualTo((true, 4, 600m, "mm")));
        }

        [Test]
        public void FromInventree_RawAmountWithUnit_ReadsTheAmountFromIt()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm", PieceCount = 4 }, asCutLength: false);
            Assert.That((q.AmountValue, q.AmountUnit, q.PieceCount), Is.EqualTo((600m, "mm", 4)));
        }

        [Test]
        public void FromInventree_NoRawAmount_FallsBackToQuantity()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, RawAmount = "" }, asCutLength: false);
            Assert.That((q.IsCutLength, q.AmountValue), Is.EqualTo((false, 2m)));
        }

        [Test]
        public void FromInventree_PieceCountMissing_CountsAsOne()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, PieceCount = 0 }, asCutLength: true);
            Assert.That(q.PieceCount, Is.EqualTo(1));
        }

        [Test]
        public void FromInventree_SeveralPiecesNoRawAmount_IsCutLength()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, PieceCount = 4 }, asCutLength: false);
            Assert.That(q.IsCutLength, Is.True);
        }

        // ── SameAs / SameAmount ───────────────────────────────────────────────

        [Test]
        public void SameAs_PlainQuantityAgainstServerRawAmountWithTrailingZeros_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 2 });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, RawAmount = "2.00000" }, asCutLength: false);
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAs_UnitSpacingDiffers_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm", PieceCount = 4 }, asCutLength: false);
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAs_PieceCountDiffers_IsFalse()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 3 }, sw.IsCutLength);
            Assert.That(sw.SameAs(it), Is.False);
        }

        [Test]
        public void SameAmount_PieceCountDiffers_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 3 }, sw.IsCutLength);
            Assert.That(sw.SameAmount(it), Is.True);
        }

        [Test]
        public void SameAs_OnePieceCutLengthAgainstPlainServerLine_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 1, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 1 }, sw.IsCutLength);
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAmount_UnitDiffers_IsFalse()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 1, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm" }, sw.IsCutLength);
            Assert.That(sw.SameAmount(it), Is.False);
        }

        // ── Display ───────────────────────────────────────────────────────────

        [Test]
        public void Display_PlainLine_ShowsTheQuantity()
        {
            Assert.That(BomQuantity.Plain(2.5m).Display(), Is.EqualTo("2.5"));
        }

        [Test]
        public void Display_CutLengthLine_ShowsPiecesTimesAmount()
        {
            var q = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" });
            Assert.That(q.Display(), Is.EqualTo("4 × 600 mm"));
        }

        [Test]
        public void Display_OnePieceServerLineBesideCutLengthRow_ShowsOnePiece()
        {
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600" }, asCutLength: true);
            Assert.That(it.Display(), Is.EqualTo("1 \u00d7 600"));
        }

        // ── CopyTo / RawAmount ────────────────────────────────────────────────

        [Test]
        public void CopyTo_CutLength_WritesPiecesAndRawAmount()
        {
            var it = new InventreeBomLine();
            BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" }).CopyTo(it);
            Assert.That((it.PieceCount, it.RawAmount), Is.EqualTo((4, "600 mm")));
        }

        [Test]
        public void CopyTo_Plain_ResetsPiecesAndClearsRawAmount()
        {
            var it = new InventreeBomLine { PieceCount = 4, RawAmount = "600mm" };
            BomQuantity.Plain(2).CopyTo(it);
            Assert.That((it.Quantity, it.PieceCount, it.RawAmount), Is.EqualTo((2m, 1, "")));
        }

        [Test]
        [SetCulture("de-DE")]
        public void RawAmount_CommaDecimalLocale_IsSentWithAPoint()
        {
            var q = BomQuantity.FromSw(new SwBomLine { Quantity = 2, Amount = "155,51 mm" });
            Assert.That(q.RawAmount, Is.EqualTo("155.51 mm"));
        }

        [Test]
        public void RawAmount_BareNumber_HasNoUnit()
        {
            var q = BomQuantity.FromSw(new SwBomLine { Quantity = 2, Amount = "155.510" });
            Assert.That(q.RawAmount, Is.EqualTo("155.51"));
        }

        // ── Plain rows behave as before piece counts ──────────────────────────

        [Test]
        public void SameAs_PlainRowAgainstOnePieceServerLineEnteredWithUnits_ComparesTheConvertedQuantity()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 0.5m });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.5m, RawAmount = "500mm", PieceCount = 1 }, sw.IsCutLength);
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void Display_OnePieceServerLineBesidePlainRow_ShowsTheConvertedQuantity()
        {
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, RawAmount = "2.00000", PieceCount = 1 }, asCutLength: false);
            Assert.That(it.Display(), Is.EqualTo("2"));
        }

        // ── FromSw guards ─────────────────────────────────────────────────────

        [Test]
        public void FromSw_UnparsedAmount_Throws()
        {
            Assert.Throws<System.InvalidOperationException>(() =>
                BomQuantity.FromSw(new SwBomLine { Quantity = 2, UnparsedAmount = "155.51 (approx)" }));
        }

        [Test]
        public void FromSw_FractionalPieceCount_Throws()
        {
            Assert.Throws<System.InvalidOperationException>(() =>
                BomQuantity.FromSw(new SwBomLine { Quantity = 2.5m, Amount = "600" }));
        }
    }
}
