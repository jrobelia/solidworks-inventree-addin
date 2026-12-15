using NUnit.Framework;
using SwInventreeAddin.Bom;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class BomQuantityTests
    {
        private static SwBomLine ReadRow(string qty, string? length)
        {
            var line = new SwBomLine();
            BomQuantity.ReadCells(line, qty, length);
            return line;
        }

        // ── ReadCells ──────────────────────────────────────────────────────────

        [Test]
        public void ReadCells_NoLengthCell_IsPlainQuantity()
        {
            var line = ReadRow("3", null);
            Assert.That((line.Quantity, line.Amount), Is.EqualTo((3m, (string?)null)));
        }

        [Test]
        public void ReadCells_BlankLengthCell_IsPlainQuantity()
        {
            var line = ReadRow("3", "  ");
            Assert.That(line.Amount, Is.Null);
        }

        [Test]
        public void ReadCells_LengthCellNotAnAmount_IsPlainQuantity()
        {
            var line = ReadRow("3", "see drawing");
            Assert.That(line.Amount, Is.Null);
        }

        [Test]
        public void ReadCells_LengthCellParses_QtyIsPieceCount()
        {
            var line = ReadRow("2", "155.51");
            Assert.That((line.Quantity, line.Amount), Is.EqualTo((2m, (string?)"155.51")));
        }

        [Test]
        public void ReadCells_LengthCellWithUnit_KeepsTheTextAsWritten()
        {
            var line = ReadRow("4", " 600 mm ");
            Assert.That(line.Amount, Is.EqualTo("600 mm"));
        }

        [TestCase("2.5")]
        [TestCase("0")]
        [TestCase("")]
        [TestCase("two")]
        public void ReadCells_CutLengthQtyNotAWholePieceCount_IsUnparsed(string qty)
        {
            var line = ReadRow(qty, "600");
            Assert.That(line.UnparsedQuantity, Is.EqualTo(qty));
        }

        [Test]
        public void ReadCells_PlainQtyUnparseable_IsUnparsed()
        {
            var line = ReadRow("lots", null);
            Assert.That(line.UnparsedQuantity, Is.EqualTo("lots"));
        }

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
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm", PieceCount = 4 });
            Assert.That((q.AmountValue, q.AmountUnit, q.PieceCount), Is.EqualTo((600m, "mm", 4)));
        }

        [Test]
        public void FromInventree_NoRawAmount_FallsBackToQuantity()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, RawAmount = "" });
            Assert.That((q.IsCutLength, q.AmountValue), Is.EqualTo((false, 2m)));
        }

        [Test]
        public void FromInventree_PieceCountMissing_CountsAsOne()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, PieceCount = 0 });
            Assert.That(q.PieceCount, Is.EqualTo(1));
        }

        [Test]
        public void FromInventree_SeveralPiecesNoRawAmount_IsCutLength()
        {
            var q = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, PieceCount = 4 });
            Assert.That(q.IsCutLength, Is.True);
        }

        // ── SameAs / SameAmount ───────────────────────────────────────────────

        [Test]
        public void SameAs_PlainQuantityAgainstServerRawAmountWithTrailingZeros_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 2 });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 2, RawAmount = "2.00000" });
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAs_UnitSpacingDiffers_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm", PieceCount = 4 });
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAs_PieceCountDiffers_IsFalse()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 3 });
            Assert.That(sw.SameAs(it), Is.False);
        }

        [Test]
        public void SameAmount_PieceCountDiffers_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 3 });
            Assert.That(sw.SameAmount(it), Is.True);
        }

        [Test]
        public void SameAs_OnePieceCutLengthAgainstPlainServerLine_IsTrue()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 1, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 600, RawAmount = "600", PieceCount = 1 });
            Assert.That(sw.SameAs(it), Is.True);
        }

        [Test]
        public void SameAmount_UnitDiffers_IsFalse()
        {
            var sw = BomQuantity.FromSw(new SwBomLine { Quantity = 1, Amount = "600" });
            var it = BomQuantity.FromInventree(new InventreeBomLine { Quantity = 0.6m, RawAmount = "600mm" });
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
        public void Display_PlainLineAsCutLength_ShowsOnePiece()
        {
            Assert.That(BomQuantity.Plain(600).Display(asCutLength: true), Is.EqualTo("1 × 600"));
        }

        // ── ApplyTo ───────────────────────────────────────────────────────────

        [Test]
        public void ApplyTo_CutLength_WritesPiecesAndRawAmount()
        {
            var it = new InventreeBomLine();
            BomQuantity.FromSw(new SwBomLine { Quantity = 4, Amount = "600 mm" }).ApplyTo(it);
            Assert.That((it.PieceCount, it.RawAmount), Is.EqualTo((4, "600 mm")));
        }

        [Test]
        public void ApplyTo_Plain_ResetsPiecesAndClearsRawAmount()
        {
            var it = new InventreeBomLine { PieceCount = 4, RawAmount = "600mm" };
            BomQuantity.Plain(2).ApplyTo(it);
            Assert.That((it.Quantity, it.PieceCount, it.RawAmount), Is.EqualTo((2m, 1, "")));
        }
    }
}
