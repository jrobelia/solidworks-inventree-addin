using NUnit.Framework;
using SwInventreeAddin.UI;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class TablerIconTableTests
    {
        // Code points as InvenTree's web UI resolves them (its tabler-icons/icons.json).
        [TestCase("ti:package:outline", 0xeaff)]
        [TestCase("ti:folder:outline", 0xeaad)]
        [TestCase("ti:folder:filled", 0xf749)]
        public void FindCodePoint_KnownIcon_ReturnsWebUiCodePoint(string icon, int expected)
        {
            Assert.That(new TablerIconTable().FindCodePoint(icon), Is.EqualTo(expected));
        }

        [TestCase(null, TestName = "FindCodePoint_NoIcon_ReturnsNull")]
        [TestCase("", TestName = "FindCodePoint_BlankIcon_ReturnsNull")]
        [TestCase("ti:no-such-icon:outline", TestName = "FindCodePoint_UnknownName_ReturnsNull")]
        [TestCase("ti:package:filled", TestName = "FindCodePoint_VariantIconLacks_ReturnsNull")]
        [TestCase("fa:package:outline", TestName = "FindCodePoint_OtherPackage_ReturnsNull")]
        [TestCase("package", TestName = "FindCodePoint_NameOnly_ReturnsNull")]
        [TestCase("ti:package", TestName = "FindCodePoint_MissingVariant_ReturnsNull")]
        [TestCase("ti:package:outline:extra", TestName = "FindCodePoint_TooManyParts_ReturnsNull")]
        [TestCase("fas fa-box", TestName = "FindCodePoint_LegacyFontAwesome_ReturnsNull")]
        public void FindCodePoint_UnusableIcon_ReturnsNull(string? icon)
        {
            Assert.That(new TablerIconTable().FindCodePoint(icon), Is.Null);
        }
    }
}
