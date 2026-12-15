using NUnit.Framework;
using SwInventreeAddin.Config;

namespace SwInventreeAddin.Tests
{
    [TestFixture]
    public class PropertyMappingConfigTests
    {
        [Test]
        public void WithDefaults_BomColumnLength_IsLength()
        {
            Assert.That(PropertyMappingConfig.WithDefaults().BomColumnLength, Is.EqualTo("Length"));
        }

        [Test]
        public void Normalized_BlankBomColumnLength_IsNull()
        {
            var config = new PropertyMappingConfig { BomColumnLength = "  " };
            Assert.That(config.Normalized().BomColumnLength, Is.Null);
        }
    }
}
