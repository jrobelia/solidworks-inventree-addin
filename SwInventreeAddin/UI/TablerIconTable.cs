using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text.Json;

namespace SwInventreeAddin.UI
{
    /// <summary>
    /// Looks up InvenTree icon strings ("ti:package:outline") in the name table
    /// InvenTree ships beside its Tabler icon font, so the add-in picks the same
    /// character the web UI does. Pure C# — no WPF types.
    /// </summary>
    public sealed class TablerIconTable
    {
        private const string TableResourceName = "Tabler.icons.json";
        private const string TablerPackage = "ti";

        private readonly Lazy<IReadOnlyDictionary<string, int>> _codePoints =
            new Lazy<IReadOnlyDictionary<string, int>>(ReadCodePoints);

        /// <summary>
        /// The icon's code point in the Tabler font, or null when the string is
        /// blank, malformed, from another icon package, or names an icon or
        /// variant this table does not have (e.g. from a newer server).
        /// </summary>
        public int? FindCodePoint(string? icon)
        {
            var parts = (icon ?? string.Empty).Split(':');
            if (parts.Length != 3 || parts[0] != TablerPackage)
                return null;

            return _codePoints.Value.TryGetValue(Key(parts[1], parts[2]), out var codePoint)
                ? codePoint
                : (int?)null;
        }

        /// <summary>Every icon string this table can resolve.</summary>
        internal IEnumerable<string> KnownIcons
        {
            get
            {
                foreach (var key in _codePoints.Value.Keys)
                    yield return $"{TablerPackage}:{key}";
            }
        }

        private static string Key(string name, string variant) => $"{name}:{variant}";

        private static IReadOnlyDictionary<string, int> ReadCodePoints()
        {
            using var stream = typeof(TablerIconTable).Assembly.GetManifestResourceStream(TableResourceName)
                ?? throw new InvalidOperationException($"Embedded resource {TableResourceName} is missing.");
            using var doc = JsonDocument.Parse(stream);

            var codePoints = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var icon in doc.RootElement.EnumerateObject())
            {
                foreach (var variant in icon.Value.GetProperty("variants").EnumerateObject())
                {
                    codePoints[Key(icon.Name, variant.Name)] = int.Parse(
                        variant.Value.GetString()!, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                }
            }
            return codePoints;
        }
    }
}
