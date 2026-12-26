using System;
using System.Collections.Generic;
using System.Linq;
using SolidWorks.Interop.sldworks;
using SolidWorks.Interop.swconst;
using SwInventreeAddin.Bom;
using SwInventreeAddin.Config;
using SwInventreeAddin.Logging;

namespace SwInventreeAddin.SolidWorks
{
    public class SwAssemblyBomService : IAssemblyBomService
    {
        private readonly ISldWorks _swApp;
        private readonly IAddinLogger _logger;

        public SwAssemblyBomService(ISldWorks swApp, IAddinLogger? logger = null)
        {
            _swApp = swApp;
            _logger = logger ?? new NullAddinLogger();
        }

        public bool HasBomTable(string keyword) =>
            FindBomTableAnnotation(keyword) != null;

        public string GetBomTableName(string keyword)
        {
            var feature = FindBomFeature(keyword);
            return feature?.Name ?? keyword;
        }

        public IReadOnlyList<SwBomLine> GetBomLines(string keyword, PropertyMappingConfig mapping)
        {
            var bomTable = FindBomTableAnnotation(keyword)
                ?? throw new InvalidOperationException(
                    $"No BOM table containing '{keyword}' found in the active assembly.");

            // The COM object that implements IBomTableAnnotation also implements ITableAnnotation,
            // which exposes RowCount, ColumnCount, and Text2.
            var table = (ITableAnnotation)bomTable;

            int rowCount = table.RowCount;
            if (rowCount < 2) return new List<SwBomLine>();

            int colIpn = FindColumn(table, mapping.BomColumnIpn);
            int colQty = FindColumn(table, mapping.BomColumnQty);
            int colReference = FindColumn(table, mapping.BomColumnReference);
            int colNote = FindColumn(table, mapping.BomColumnNote);
            int colLength = FindColumn(table, mapping.BomColumnLength);
            string? lengthUnit = colLength >= 0 ? ActiveDocumentLengthUnit() : null;

            var lines = new List<SwBomLine>();
            for (int row = 1; row < rowCount; row++)
            {
                var line = new SwBomLine
                {
                    Ipn = (colIpn >= 0 ? table.Text2[row, colIpn, false] ?? "" : "").Trim(),
                    Reference = (colReference >= 0 ? table.Text2[row, colReference, false] ?? "" : "").Trim(),
                    Note = (colNote >= 0 ? table.Text2[row, colNote, false] ?? "" : "").Trim(),
                };

                if (colQty >= 0)
                    line.ReadQuantityCells(
                        table.Text2[row, colQty, false] ?? "",
                        colLength >= 0 ? table.Text2[row, colLength, false] : null,
                        lengthUnit);

                bool revisionExpected = !string.IsNullOrEmpty(mapping.RevisionProperty);
                try
                {
                    // GetComponents2 is configuration-addressed and can return no components
                    // for the displayed row on top-level BOMs; the row-level lookup matches
                    // the table row BOM Compare is already reading.
                    var components = (object[])bomTable.GetComponents(row);
                    if (components?.Length > 0 && components[0] is IComponent2 comp)
                    {
                        var model = comp.GetModelDoc2() as IModelDoc2;
                        if (model != null)
                        {
                            if (!string.IsNullOrEmpty(mapping.PkProperty))
                            {
                                var resolved = ReadComponentProperty(model, comp.ReferencedConfiguration, mapping.PkProperty!);
                                if (int.TryParse(resolved, out var pk) && pk > 0)
                                    line.SubPartPk = pk;
                            }
                            if (!string.IsNullOrEmpty(mapping.RevisionProperty))
                            {
                                line.Revision = ReadComponentProperty(
                                    model, comp.ReferencedConfiguration, mapping.RevisionProperty!).Trim();
                            }
                        }
                        else
                        {
                            line.RevisionUnreadable = revisionExpected;
                        }
                    }
                    else
                    {
                        line.RevisionUnreadable = revisionExpected;
                    }
                }
                catch (Exception ex)
                {
                    line.RevisionUnreadable = revisionExpected;
                    _logger.LogError("GetBomLines: COM error reading component properties.", ex);
                }

                lines.Add(line);
            }
            return lines;
        }

        // The table cells (IPN, Qty, Length) already show the row's configuration
        // values, so the properties read here follow the same rule SolidWorks uses:
        // the configuration's own value when it has one, else the file's.
        private static string ReadComponentProperty(IModelDoc2 model, string? configuration, string name)
        {
            var extension = model.Extension;
            if (extension == null) return string.Empty;
            if (!string.IsNullOrEmpty(configuration)
                && extension.CustomPropertyManager[configuration] is ICustomPropertyManager configMgr)
            {
                configMgr.Get4(name, false, out _, out var configValue);
                if (!string.IsNullOrWhiteSpace(configValue))
                    return configValue;
            }
            if (!(extension.CustomPropertyManager[""] is ICustomPropertyManager fileMgr))
                return string.Empty;
            fileMgr.Get4(name, false, out _, out var fileValue);
            return fileValue ?? string.Empty;
        }

        // LENGTH cells show a number in the document's length unit with no unit mark.
        // Naming that unit lets InvenTree convert it to the stock part's units instead
        // of reading the number in whatever unit the part happens to use. Feet-inches
        // cells carry their own marks, so they get none.
        private string? ActiveDocumentLengthUnit()
        {
            try
            {
                var doc = _swApp.IActiveDoc2 as IModelDoc2;
                var extension = doc?.Extension;
                if (extension == null) return null;
                var unit = (swLengthUnit_e)extension.GetUserPreferenceInteger(
                    (int)swUserPreferenceIntegerValue_e.swUnitsLinear,
                    (int)swUserPreferenceOption_e.swDetailingNoOptionSpecified);
                switch (unit)
                {
                    case swLengthUnit_e.swMM: return "mm";
                    case swLengthUnit_e.swCM: return "cm";
                    case swLengthUnit_e.swMETER: return "m";
                    case swLengthUnit_e.swINCHES: return "inch";
                    case swLengthUnit_e.swFEET: return "ft";
                    case swLengthUnit_e.swMICRON: return "um";
                    case swLengthUnit_e.swNANOMETER: return "nm";
                    case swLengthUnit_e.swMIL: return "thou"; // InvenTree cannot convert "mil" to a length
                    default: return null;
                }
            }
            catch (Exception ex)
            {
                _logger.LogError("GetBomLines: COM error reading the document length unit.", ex);
                return null;
            }
        }

        private IFeature? FindBomFeature(string keyword)
        {
            var doc = _swApp.IActiveDoc2 as IModelDoc2;
            if (doc == null) return null;
            var features = (object[])doc.FeatureManager.GetFeatures(false);
            if (features == null) return null;

            foreach (var featureObj in features)
            {
                if (!(featureObj is IFeature feature)) continue;
                if (feature.GetTypeName2() != "BomFeat") continue;
                if (feature.Name.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) < 0) continue;
                return feature;
            }
            return null;
        }

        private IBomTableAnnotation? FindBomTableAnnotation(string keyword)
        {
            var feature = FindBomFeature(keyword);
            var bomFeature = feature?.GetSpecificFeature2() as IBomFeature;
            var annotations = (object[]?)bomFeature?.GetTableAnnotations();
            if (annotations?.Length > 0)
                return annotations[0] as IBomTableAnnotation;
            return null;
        }

        private static int FindColumn(ITableAnnotation table, string? aliasCsv)
        {
            if (string.IsNullOrEmpty(aliasCsv)) return -1;
            var aliases = aliasCsv!.Split(',').Select(a => a.Trim()).Where(a => a.Length > 0).ToArray();
            int colCount = table.ColumnCount;
            for (int col = 0; col < colCount; col++)
            {
                var header = (table.Text2[0, col, false] ?? "").Trim();
                foreach (var alias in aliases)
                    if (string.Equals(header, alias, StringComparison.OrdinalIgnoreCase))
                        return col;
            }
            return -1;
        }
    }
}
