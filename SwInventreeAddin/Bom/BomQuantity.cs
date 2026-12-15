using System;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SwInventreeAddin.Bom
{
    /// <summary>
    /// A BOM line's quantity the way InvenTree splits it: an amount per piece
    /// times a piece count. A plain line is its quantity times one piece; a
    /// cut-length line is N pieces of a per-piece amount such as "600 mm".
    /// Both sides of BOM Compare read, compare, and display through this type,
    /// so the two can never disagree about what "the same quantity" means.
    /// </summary>
    public sealed class BomQuantity
    {
        // A number, then optionally a unit that starts with a letter (or a
        // degree/micro sign or inch/foot mark). "155.51", "600 mm", "2.5m" parse;
        // "155,51" and "abc" do not, so such a Length cell leaves the row plain.
        private static readonly Regex AmountPattern = new Regex(
            @"^\s*(?<number>[+-]?(?:\d+(?:\.\d*)?|\.\d+)(?:[eE][+-]?\d+)?)\s*(?<unit>(?:[A-Za-z°µ""'].*)?)$",
            RegexOptions.CultureInvariant);

        private BomQuantity(decimal amountValue, string amountUnit, string amountText, int pieceCount, bool isCutLength)
        {
            AmountValue = amountValue;
            AmountUnit = amountUnit;
            AmountText = amountText;
            PieceCount = pieceCount;
            IsCutLength = isCutLength;
        }

        /// <summary>The numeric part of the per-piece amount (the quantity on a plain line).</summary>
        public decimal AmountValue { get; }

        /// <summary>The unit of the per-piece amount, whitespace removed; empty when none was given.</summary>
        public string AmountUnit { get; }

        /// <summary>The per-piece amount as written — what a cut-length Push sends as <c>raw_amount</c>.</summary>
        public string AmountText { get; }

        /// <summary>Number of pieces; 1 on a plain line.</summary>
        public int PieceCount { get; }

        /// <summary>True when the line is N pieces of a per-piece amount rather than a plain quantity.</summary>
        public bool IsCutLength { get; }

        /// <summary>A plain quantity: one piece of <paramref name="quantity"/>.</summary>
        public static BomQuantity Plain(decimal quantity) =>
            new BomQuantity(quantity, string.Empty, quantity.ToString("G29", CultureInfo.InvariantCulture), 1, false);

        /// <summary>The quantity a SolidWorks BOM row asks for.</summary>
        public static BomQuantity FromSw(SwBomLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (line.Amount != null && TryParseAmount(line.Amount, out var value, out var unit))
                return new BomQuantity(value, unit, line.Amount.Trim(), (int)line.Quantity, true);
            return Plain(line.Quantity);
        }

        /// <summary>
        /// The quantity an InvenTree BOM line holds. The per-piece amount comes from
        /// <c>raw_amount</c> when it parses, otherwise from <c>quantity</c>; a piece
        /// count of 0 (field absent on servers older than 1.5.1) counts as 1.
        /// </summary>
        public static BomQuantity FromInventree(InventreeBomLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            int pieces = line.PieceCount < 1 ? 1 : line.PieceCount;
            if (TryParseAmount(line.RawAmount, out var value, out var unit))
                return new BomQuantity(value, unit, line.RawAmount.Trim(), pieces, pieces != 1 || unit.Length > 0);
            var plain = Plain(line.Quantity);
            return pieces == 1
                ? plain
                : new BomQuantity(plain.AmountValue, string.Empty, plain.AmountText, pieces, true);
        }

        /// <summary>
        /// Reads a SolidWorks BOM row's Qty and Length cells into <paramref name="line"/>.
        /// A Length cell that parses as an amount makes the row cut-length: Qty is then
        /// the piece count and must be a whole number of at least 1. Otherwise the row is
        /// plain and Qty is the quantity. A Qty that fails either rule is kept in
        /// <see cref="SwBomLine.UnparsedQuantity"/> so the row can never push a silent 0.
        /// </summary>
        public static void ReadCells(SwBomLine line, string qtyText, string? lengthText)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            qtyText = (qtyText ?? string.Empty).Trim();
            lengthText = lengthText?.Trim();

            if (string.IsNullOrEmpty(lengthText) || !TryParseAmount(lengthText!, out _, out _))
            {
                if (decimal.TryParse(qtyText, out var qty))
                    line.Quantity = qty;
                else
                    line.UnparsedQuantity = qtyText;
                return;
            }

            line.Amount = lengthText;
            if (decimal.TryParse(qtyText, NumberStyles.Number, CultureInfo.InvariantCulture, out var pieces)
                && pieces >= 1 && pieces <= int.MaxValue && pieces == decimal.Truncate(pieces))
                line.Quantity = pieces;
            else
                line.UnparsedQuantity = qtyText;
        }

        /// <summary>True when both per-piece amounts are the same number in the same unit.</summary>
        public bool SameAmount(BomQuantity other) =>
            other != null
            && AmountValue == other.AmountValue
            && string.Equals(AmountUnit, other.AmountUnit, StringComparison.Ordinal);

        /// <summary>True when both the per-piece amount and the piece count agree.</summary>
        public bool SameAs(BomQuantity other) =>
            SameAmount(other) && PieceCount == other.PieceCount;

        /// <summary>
        /// "2" for a plain line; "4 × 600 mm" for a cut-length line, or for a plain
        /// line shown beside a cut-length one when <paramref name="asCutLength"/> is true.
        /// </summary>
        public string Display(bool asCutLength = false) =>
            IsCutLength || asCutLength ? $"{PieceCount} × {AmountText}" : AmountText;

        /// <summary>Copies this quantity onto an InvenTree BOM line, as the server stores it after a Push.</summary>
        public void ApplyTo(InventreeBomLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            line.Quantity = AmountValue;
            line.PieceCount = PieceCount;
            line.RawAmount = IsCutLength ? AmountText : string.Empty;
        }

        private static bool TryParseAmount(string? text, out decimal value, out string unit)
        {
            value = 0;
            unit = string.Empty;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var match = AmountPattern.Match(text);
            if (!match.Success) return false;
            if (!decimal.TryParse(match.Groups["number"].Value, NumberStyles.Float,
                    CultureInfo.InvariantCulture, out value))
                return false;
            unit = Regex.Replace(match.Groups["unit"].Value, @"\s+", string.Empty);
            return true;
        }
    }
}
