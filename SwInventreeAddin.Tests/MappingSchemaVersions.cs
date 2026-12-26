using System.Globalization;
using SwInventreeAddin.Config;

namespace SwInventreeAddin.Tests
{
    /// <summary>
    /// Schema versions relative to <see cref="PropertyMappingConfig.CurrentSchemaVersion"/>,
    /// so a schema bump does not have to touch every test that needs a newer file.
    /// </summary>
    internal static class MappingSchemaVersions
    {
        /// <summary>One version past the add-in's; classifies as NewerSchema.</summary>
        public static readonly string Newer =
            (int.Parse(PropertyMappingConfig.CurrentSchemaVersion, CultureInfo.InvariantCulture) + 1)
                .ToString(CultureInfo.InvariantCulture);
    }
}
