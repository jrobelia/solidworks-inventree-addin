using System.Globalization;
using System.Linq;

namespace SwInventreeAddin.Bom
{
    public class SwBomLine
    {
        public string Reference { get; set; } = string.Empty;
        public string Ipn { get; set; } = string.Empty;   // empty = no IPN in table
        public int SubPartPk { get; set; }                   // 0 = not resolved from custom property

        // Quantity and Amount stay plain values the SolidWorks adapter (through
        // ReadQuantityCells) and the stubs fill in; BomQuantity.FromSw interprets
        // them. Revisit if a third quantity form appears beside plain and cut-length rows.

        /// <summary>
        /// The Qty cell: the quantity on a plain row, the piece count on a
        /// cut-length row (<see cref="Amount"/> set).
        /// </summary>
        public decimal Quantity { get; set; }

        /// <summary>
        /// The per-piece amount from the mapped Length column when the cell parses as an
        /// amount, normalised to an invariant-culture number plus unit ("155.51",
        /// "600 mm") so it reads the same on any thread; null on a plain row. Read with
        /// <see cref="BomQuantity.FromSw"/>.
        /// </summary>
        public string? Amount { get; set; }

        /// <summary>
        /// The raw quantity cell text when a mapped Qty column existed but did
        /// not parse (as a decimal, or as a whole piece count on a cut-length row);
        /// null when the cell parsed or no column is mapped. A non-null value means
        /// <see cref="Quantity"/> was never read — the line must surface as
        /// Ambiguous, never push the silent 0.
        /// </summary>
        public string? UnparsedQuantity { get; set; }

        /// <summary>
        /// The raw Length cell text when it holds digits but does not read as an
        /// amount (for example "155.51 (approx)"); null otherwise. Like
        /// <see cref="UnparsedQuantity"/>, the line must surface as Ambiguous: pushing
        /// it as a plain row would send the piece count as the quantity.
        /// </summary>
        public string? UnparsedAmount { get; set; }

        public string Note { get; set; } = string.Empty;
        public string Revision { get; set; } = string.Empty;
        public bool RevisionUnreadable { get; set; }

        /// <summary>True when the Qty and Length cells read cleanly, so the row has a quantity to compare or Push.</summary>
        public bool IsQuantityReadable => UnparsedQuantity == null && UnparsedAmount == null;

        /// <summary>
        /// Reads the row's Qty and Length cells. A Length cell that reads as an amount
        /// makes the row cut-length: Qty is then the piece count and must be a whole
        /// number of at least 1. A blank Length cell, or one with no digits (a "-"
        /// placeholder), leaves the row plain and Qty is the quantity. Cells that fail
        /// these rules land in <see cref="UnparsedQuantity"/> or <see cref="UnparsedAmount"/>.
        /// Both cells read in the current culture, as SolidWorks formats them. A Length
        /// with no unit mark gets <paramref name="lengthUnit"/>, the SolidWorks document's
        /// length unit, so InvenTree can convert it to the stock part's units; null leaves
        /// it bare, read in the part's own units.
        /// </summary>
        public void ReadQuantityCells(string qtyText, string? lengthText, string? lengthUnit = null)
        {
            qtyText = (qtyText ?? string.Empty).Trim();
            lengthText = lengthText?.Trim() ?? string.Empty;

            bool qtyParsed = decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.CurrentCulture, out var qty);
            if (qtyParsed) Quantity = qty;

            // A cell with no digit is a placeholder ("-", "N/A") on a row without a length.
            if (!lengthText.Any(char.IsDigit))
            {
                if (!qtyParsed) UnparsedQuantity = qtyText;
                return;
            }

            if (!BomQuantity.TryNormalizeAmount(lengthText, CultureInfo.CurrentCulture, lengthUnit, out var amount))
            {
                UnparsedAmount = lengthText;
                return;
            }

            Amount = amount;
            if (!qtyParsed || !BomQuantity.IsPieceCount(qty))
                UnparsedQuantity = qtyText;
        }
    }
}
