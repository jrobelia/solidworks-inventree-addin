using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media;

namespace SwInventreeAddin.UI
{
    /// <summary>
    /// Converts an InvenTree icon string ("ti:package:outline") into the icon's
    /// outline, drawn on a <see cref="GridSize"/>-unit square.
    /// Returns <c>null</c> when the icon cannot be shown, which causes the XAML
    /// placeholder (folder glyph) to be shown instead.
    /// </summary>
    /// <remarks>
    /// An outline rather than text: about a third of the Tabler icons sit on
    /// Arabic, combining-mark or zero-width code points, which WPF text layout
    /// reshapes or hides.
    /// </remarks>
    [ValueConversion(typeof(string), typeof(Geometry))]
    public class CategoryIconConverter : IValueConverter
    {
        /// <summary>Side of the square, in units, that Tabler icons are designed on.</summary>
        internal const double GridSize = 24;

        // The font's design square runs from 0.1 em below the baseline to 0.9 em
        // above it. GlyphTypeface.Baseline is unusable here: one oversized glyph
        // inflates the font's reported ascent to 3.7 em.
        private const double BaselineFromTop = 0.9 * GridSize;

        private static readonly Uri FontUri = new Uri(
            "pack://application:,,,/SwInventreeAddin;component/Resources/Tabler/tabler-icons.ttf");

        private readonly TablerIconTable _icons = new TablerIconTable();
        private readonly Lazy<GlyphTypeface?> _font = new Lazy<GlyphTypeface?>(LoadFont);

        public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        {
            var codePoint = _icons.FindCodePoint(value as string);
            if (codePoint == null
                || _font.Value == null
                || !_font.Value.CharacterToGlyphMap.TryGetValue(codePoint.Value, out var glyph))
                return null;

            var outline = _font.Value.GetGlyphOutline(glyph, GridSize, GridSize).Clone();
            outline.Transform = new TranslateTransform(0, BaselineFromTop);
            outline.Freeze();
            return outline;
        }

        public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
            => throw new NotSupportedException();

        private static GlyphTypeface? LoadFont()
        {
            try
            {
                return new GlyphTypeface(FontUri);
            }
            catch
            {
                // Windows policy can block fonts that are not installed. A throw here
                // would surface in WPF layout and take the SolidWorks host down over
                // a decoration, so every row shows the placeholder instead.
                return null;
            }
        }
    }
}
