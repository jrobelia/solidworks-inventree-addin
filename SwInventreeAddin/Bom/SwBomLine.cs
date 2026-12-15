using System.Globalization;

namespace SwInventreeAddin.Bom
{
    public class SwBomLine
    {
        public string Reference { get; set; } = string.Empty;
        public string Ipn { get; set; } = string.Empty;   // empty = no IPN in table
        public int SubPartPk { get; set; }                   // 0 = not resolved from custom property

        // Quantity and Amount stay the cell values the SolidWorks adapter and the
        // stubs fill in; BomQuantity.FromSw interprets them. Revisit if a third
        // quantity form appears beside plain and cut-length rows.

        /// <summary>
        /// The Qty cell: the quantity on a plain row, the piece count on a
        /// cut-length row (<see cref="Amount"/> set).
        /// </summary>
        public decimal Quantity { get; set; }

        /// <summary>
        /// The per-piece amount from the mapped Length column (for example "600 mm")
        /// when the cell parses as an amount; null on a plain row. Read with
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

        /// <summary>
        /// Reads the row's Qty and Length cells. A Length cell that reads as an amount
        /// makes the row cut-length: Qty is then the piece count and must be a whole
        /// number of at least 1. A blank Length cell, or one with no digits (a "-"
        /// placeholder), leaves the row plain and Qty is the quantity. Cells that fail
        /// these rules land in <see cref="UnparsedQuantity"/> or <see cref="UnparsedAmount"/>.
        /// </summary>
        public void ReadQuantityCells(string qtyText, string? lengthText)
        {
            qtyText = (qtyText ?? string.Empty).Trim();
            lengthText = lengthText?.Trim() ?? string.Empty;

            bool qtyParsed = decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.CurrentCulture, out var qty);
            if (qtyParsed) Quantity = qty;

            if (!BomQuantity.HasDigit(lengthText))
            {
                if (!qtyParsed) UnparsedQuantity = qtyText;
                return;
            }

            if (!BomQuantity.TryParseAmount(lengthText, CultureInfo.CurrentCulture, out _, out _))
            {
                UnparsedAmount = lengthText;
                return;
            }

            Amount = lengthText;
            if (!qtyParsed || qty < 1 || qty > int.MaxValue || qty != decimal.Truncate(qty))
                UnparsedQuantity = qtyText;
        }
    }
}
