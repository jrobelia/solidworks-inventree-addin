using NUnit.Framework;
using SwInventreeAddin.Bom;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    [SetCulture("en-US")]
    public class SwBomLineTests
    {
        private static SwBomLine ReadRow(string qty, string? length, string? lengthUnit = null)
        {
            var line = new SwBomLine();
            line.ReadQuantityCells(qty, length, lengthUnit);
            return line;
        }

        [Test]
        public void ReadQuantityCells_NoLengthCell_IsPlainQuantity()
        {
            var line = ReadRow("3", null);
            Assert.That((line.Quantity, line.Amount), Is.EqualTo((3m, (string?)null)));
        }

        [Test]
        public void ReadQuantityCells_BlankLengthCell_IsPlainQuantity()
        {
            var line = ReadRow("3", "  ");
            Assert.That(line.Amount, Is.Null);
        }

        [TestCase("-")]
        [TestCase("N/A")]
        public void ReadQuantityCells_PlaceholderLengthCell_IsPlainQuantity(string length)
        {
            var line = ReadRow("3", length);
            Assert.That((line.Amount, line.UnparsedAmount), Is.EqualTo(((string?)null, (string?)null)));
        }

        [TestCase("155.51 (approx)")]
        [TestCase("155,51")]
        public void ReadQuantityCells_LengthCellWithDigitsThatIsNotAnAmount_IsUnparsedAmount(string length)
        {
            var line = ReadRow("2", length);
            Assert.That(line.UnparsedAmount, Is.EqualTo(length));
        }

        [Test]
        public void ReadQuantityCells_LengthCellParses_QtyIsPieceCount()
        {
            var line = ReadRow("2", "155.51");
            Assert.That((line.Quantity, line.Amount), Is.EqualTo((2m, (string?)"155.51")));
        }

        [Test]
        public void ReadQuantityCells_LengthCellWithUnit_TrimsTheCell()
        {
            var line = ReadRow("4", " 600 mm ");
            Assert.That(line.Amount, Is.EqualTo("600 mm"));
        }

        [Test]
        [SetCulture("de-DE")]
        public void ReadQuantityCells_CommaDecimalLocale_StoresTheAmountWithAPoint()
        {
            var line = ReadRow("2", "155,51 mm");
            Assert.That(line.Amount, Is.EqualTo("155.51 mm"));
        }

        [Test]
        public void ReadQuantityCells_LengthCell_IsNormalised()
        {
            var line = ReadRow("2", "600mm");
            Assert.That(line.Amount, Is.EqualTo("600 mm"));
        }

        [TestCase("2.5")]
        [TestCase("0")]
        [TestCase("")]
        [TestCase("two")]
        public void ReadQuantityCells_CutLengthQtyNotAWholePieceCount_IsUnparsed(string qty)
        {
            var line = ReadRow(qty, "600");
            Assert.That(line.UnparsedQuantity, Is.EqualTo(qty));
        }

        [Test]
        public void ReadQuantityCells_PlainQtyUnparseable_IsUnparsed()
        {
            var line = ReadRow("lots", null);
            Assert.That(line.UnparsedQuantity, Is.EqualTo("lots"));
        }

        [Test]
        public void ReadQuantityCells_BareLengthWithDocumentUnit_AddsTheUnit()
        {
            var line = ReadRow("2", "155.51", lengthUnit: "mm");
            Assert.That(line.Amount, Is.EqualTo("155.51 mm"));
        }

        [Test]
        public void ReadQuantityCells_LengthWithItsOwnUnit_KeepsItsUnit()
        {
            var line = ReadRow("2", "6 in", lengthUnit: "mm");
            Assert.That(line.Amount, Is.EqualTo("6 in"));
        }

        [Test]
        public void ReadQuantityCells_BareLengthWithNoDocumentUnit_StaysBare()
        {
            var line = ReadRow("2", "155.51", lengthUnit: null);
            Assert.That(line.Amount, Is.EqualTo("155.51"));
        }
    }
}
