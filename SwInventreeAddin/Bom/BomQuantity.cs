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
        // degree/micro sign or inch/foot mark): "155.51", "600 mm", "2.5m".
        // The number is checked against a culture afterwards, so "155,51"
        // passes the shape test and fails or parses by locale.
        private static readonly Regex AmountPattern = new Regex(
            @"^\s*(?<number>[+-]?[\d.,]*\d(?:[eE][+-]?\d+)?)\s*(?<unit>(?:[A-Za-z°µ""'].*)?)$",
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
        internal decimal AmountValue { get; }

        /// <summary>The unit of the per-piece amount, inner spaces collapsed; empty when none was given.</summary>
        internal string AmountUnit { get; }

        // What Display() shows per piece: the quantity, or on a cut-length line the
        // amount normalised, so "600mm" on one side reads like "600 mm" on the other.
        private string AmountText { get; }

        /// <summary>Number of pieces; 1 on a plain line.</summary>
        public int PieceCount { get; }

        /// <summary>True when the line is N pieces of a per-piece amount rather than a plain quantity.</summary>
        public bool IsCutLength { get; }

        /// <summary>
        /// The per-piece amount as a cut-length Push sends it in <c>raw_amount</c>: an
        /// invariant-culture number plus the unit, which the server converts against
        /// the sub-part's units. A bare number is read in the sub-part's units.
        /// </summary>
        public string RawAmount => FormatAmount(AmountValue, AmountUnit);

        /// <summary>A plain quantity: one piece of <paramref name="quantity"/>.</summary>
        public static BomQuantity Plain(decimal quantity) =>
            new BomQuantity(quantity, string.Empty, quantity.ToString("G29"), 1, false);

        /// <summary>
        /// The quantity a SolidWorks BOM row asks for. Only valid for a row whose cells
        /// read cleanly (<see cref="SwBomLine.IsQuantityReadable"/>); any other row
        /// throws, because it must never reach a compare or a Push.
        /// </summary>
        public static BomQuantity FromSw(SwBomLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            if (!line.IsQuantityReadable)
                throw new InvalidOperationException("A BOM row with an unreadable Qty or Length cell has no quantity.");
            if (line.Amount == null)
                return Plain(line.Quantity);

            if (!TryParseAmount(line.Amount, CultureInfo.InvariantCulture, out var value, out var unit)
                || !IsPieceCount(line.Quantity))
                throw new InvalidOperationException(
                    $"Cut-length row \"{line.Quantity} × {line.Amount}\" is not a whole piece count of an amount.");
            return new BomQuantity(value, unit, FormatAmount(value, unit), (int)line.Quantity, true);
        }

        /// <summary>
        /// Reads an InvenTree BOM line the way this SolidWorks quantity compares with it:
        /// as cut-length when this row is cut-length, otherwise per <see cref="FromInventree"/>.
        /// </summary>
        public BomQuantity ReadInventreeLine(InventreeBomLine line) => FromInventree(line, IsCutLength);

        /// <summary>
        /// The quantity an InvenTree BOM line holds. A line with several pieces, or one
        /// compared against a cut-length row (<paramref name="asCutLength"/>), reads its
        /// per-piece amount from <c>raw_amount</c> (falling back to <c>quantity</c>) so
        /// the unit shows. Any other line reads as a plain <c>quantity</c>, exactly as
        /// before piece counts existed. A piece count below 1 (servers older than 1.6.0
        /// do not send it) counts as 1.
        /// </summary>
        public static BomQuantity FromInventree(InventreeBomLine line, bool asCutLength)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            int pieces = line.PieceCount < 1 ? 1 : line.PieceCount;
            if (!asCutLength && pieces == 1)
                return Plain(line.Quantity);
            if (TryParseAmount(line.RawAmount, CultureInfo.InvariantCulture, out var value, out var unit))
                return new BomQuantity(value, unit, FormatAmount(value, unit), pieces, true);
            return new BomQuantity(line.Quantity, string.Empty, line.Quantity.ToString("G29"), pieces, true);
        }

        /// <summary>True when both per-piece amounts are the same number in the same unit.</summary>
        public bool SameAmount(BomQuantity other) =>
            other != null
            && AmountValue == other.AmountValue
            && string.Equals(AmountUnit.Replace(" ", string.Empty), other.AmountUnit.Replace(" ", string.Empty), StringComparison.Ordinal);

        /// <summary>True when both the per-piece amount and the piece count agree.</summary>
        public bool SameAs(BomQuantity other) =>
            SameAmount(other) && PieceCount == other.PieceCount;

        /// <summary>"2" for a plain line; "4 × 600 mm" for a cut-length line.</summary>
        public string Display() =>
            IsCutLength ? $"{PieceCount} × {AmountText}" : AmountText;

        /// <summary>Copies this quantity onto an InvenTree BOM line, as the server stores it after a Push.</summary>
        public void CopyTo(InventreeBomLine line)
        {
            if (line == null) throw new ArgumentNullException(nameof(line));
            line.Quantity = AmountValue;
            line.PieceCount = PieceCount;
            line.RawAmount = IsCutLength ? RawAmount : string.Empty;
        }

        /// <summary>
        /// True when <paramref name="text"/> is an amount: a number in
        /// <paramref name="culture"/>, optionally followed by a unit.
        /// </summary>
        private static bool TryParseAmount(string? text, IFormatProvider culture, out decimal value, out string unit)
        {
            value = 0;
            unit = string.Empty;
            if (string.IsNullOrWhiteSpace(text)) return false;
            var match = AmountPattern.Match(text);
            if (!match.Success) return false;
            if (!decimal.TryParse(match.Groups["number"].Value, NumberStyles.Float, culture, out value))
                return false;
            unit = Regex.Replace(match.Groups["unit"].Value.Trim(), @"\s+", " ");
            return true;
        }

        /// <summary>
        /// Reads <paramref name="text"/> as an amount in <paramref name="culture"/> and
        /// returns it normalised: an invariant-culture number plus the unit, the form
        /// <see cref="SwBomLine.Amount"/> holds and a Push sends. A text with no unit
        /// takes <paramref name="defaultUnit"/> when one is given.
        /// </summary>
        internal static bool TryNormalizeAmount(string? text, IFormatProvider culture, string? defaultUnit, out string normalized)
        {
            normalized = string.Empty;
            if (!TryParseAmount(text, culture, out var value, out var unit)) return false;
            if (unit.Length == 0 && !string.IsNullOrWhiteSpace(defaultUnit)) unit = defaultUnit!.Trim();
            normalized = FormatAmount(value, unit);
            return true;
        }

        /// <summary>True when <paramref name="count"/> is a whole number of pieces, at least 1.</summary>
        internal static bool IsPieceCount(decimal count) =>
            count >= 1 && count <= int.MaxValue && count == decimal.Truncate(count);

        private static string FormatAmount(decimal value, string unit)
        {
            var number = value.ToString("G29", CultureInfo.InvariantCulture);
            return unit.Length == 0 ? number : $"{number} {unit}";
        }
    }
}
