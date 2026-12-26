using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using NUnit.Framework;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    [Apartment(ApartmentState.STA)]
    public class CategoryIconConverterTests
    {
        private CategoryIconConverter _converter = null!;

        [SetUp]
        public void SetUp()
        {
            // Touching Application registers the pack: scheme the font URI uses;
            // in the add-in, loading any window has already done so.
            _ = Application.Current;
            _converter = new CategoryIconConverter();
        }

        private Geometry? Convert(object? icon) =>
            (Geometry?)_converter.Convert(icon, typeof(Geometry), null, CultureInfo.InvariantCulture);

        // binoculars, align-right-2 and package sit on an Arabic-block, a
        // zero-width and a private-use code point.
        [TestCase("ti:package:outline")]
        [TestCase("ti:folder:filled")]
        [TestCase("ti:binoculars:outline")]
        [TestCase("ti:align-right-2:outline")]
        public void Convert_KnownIcon_DrawsInsideTheGrid(string icon)
        {
            var grid = new Rect(0, 0, CategoryIconConverter.GridSize, CategoryIconConverter.GridSize);

            var outline = Convert(icon);

            Assert.That(outline, Is.Not.Null);
            Assert.That(outline!.Bounds.IsEmpty, Is.False);
            Assert.That(grid.Contains(outline.Bounds), Is.True, $"{icon} drew at {outline.Bounds}");
        }

        [Test]
        public void Convert_FilledVariant_DiffersFromOutline()
        {
            Assert.That(Convert("ti:folder:filled")!.GetArea(),
                Is.GreaterThan(Convert("ti:folder:outline")!.GetArea()));
        }

        [Test]
        public void Convert_EveryKnownIcon_HasAnOutlineInTheFont()
        {
            var blank = new TablerIconTable().KnownIcons
                .Where(icon => Convert(icon)?.Bounds.IsEmpty != false)
                .ToList();

            Assert.That(blank, Is.Empty);
        }

        [Test]
        public void Convert_FontCannotLoad_ReturnsNull()
        {
            var converter = new CategoryIconConverter(() => throw new IOException("Font blocked by policy."));

            var outline = converter.Convert(
                "ti:package:outline", typeof(Geometry), null, CultureInfo.InvariantCulture);

            Assert.That(outline, Is.Null);
        }

        [TestCase(null)]
        [TestCase("")]
        [TestCase("ti:no-such-icon:outline")]
        [TestCase(42)]
        public void Convert_UnusableIcon_ReturnsNull(object? icon)
        {
            Assert.That(Convert(icon), Is.Null);
        }
    }
}
