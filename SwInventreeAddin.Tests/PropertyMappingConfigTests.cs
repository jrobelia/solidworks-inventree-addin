using NUnit.Framework;
using SwInventreeAddin.Config;

namespace SwInventreeAddin.Tests
{
    // ---------------------------------------------------------------------------
    // Issue #394: the InvenTree Note title the notes path uses.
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
        public void EffectiveNoteTitle_Missing_IsDefaultNoteTitle()
        {
            var config = new PropertyMappingConfig { NoteTitle = null };

            Assert.That(config.EffectiveNoteTitle, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }

        [Test]
        public void EffectiveNoteTitle_Blank_IsDefaultNoteTitle()
        {
            var config = new PropertyMappingConfig { NoteTitle = "   " };

            Assert.That(config.EffectiveNoteTitle, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }

        [Test]
        public void EffectiveNoteTitle_Set_IsTrimmedSetting()
        {
            var config = new PropertyMappingConfig { NoteTitle = "  Notiz SW  " };

            Assert.That(config.EffectiveNoteTitle, Is.EqualTo("Notiz SW"));
        }

        [Test]
        public void WithDefaultsOverrides_OlderFileWithoutNoteTitle_GetsDefaultNoteTitle()
        {
            var merged = PropertyMappingConfig.WithDefaults(new PropertyMappingConfig { IpnProperty = "PartNo" });

            Assert.That(merged.NoteTitle, Is.EqualTo(PropertyMappingConfig.DefaultNoteTitle));
        }
    }
}
