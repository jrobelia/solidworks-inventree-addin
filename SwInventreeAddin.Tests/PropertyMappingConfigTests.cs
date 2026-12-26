using NUnit.Framework;
using SwInventreeAddin.Config;

namespace SwInventreeAddin.Tests
{
    // ---------------------------------------------------------------------------
    // Issue #394: the Note Title setting defaults to "SW Note".
    // ---------------------------------------------------------------------------
    [TestFixture]
    public class PropertyMappingConfigTests
    {
        [Test]
        public void WithDefaults_NoteTitle_IsDefaultNoteTitle()
        {
            Assert.That(PropertyMappingConfig.WithDefaults().NoteTitle,
                Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }

        [Test]
        public void WithDefaultsOverrides_OlderFileWithoutNoteTitle_GetsDefaultNoteTitle()
        {
            var merged = PropertyMappingConfig.WithDefaults(new PropertyMappingConfig { IpnProperty = "PartNo" });

            Assert.That(merged.NoteTitle, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }
    }
}
