using System;
using System.Collections.Generic;
using System.Linq;
using SwInventreeAddin.InvenTree;

namespace SwInventreeAddin.Bom
{
    public static class BomDiffEngine
    {

        internal static bool SameRevision(string left, string right) =>
            string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

        private static bool SameIpn(string left, string right) =>
            string.Equals(left.Trim(), right.Trim(), StringComparison.OrdinalIgnoreCase);

        public static IReadOnlyList<BomDiffLine> Diff(
            IEnumerable<SwBomLine> swLines,
            IEnumerable<InventreeBomLine> itLines,
            IDictionary<string, IReadOnlyList<InventreePart>> ipnLookup,
            IReadOnlyDictionary<int, string> serverIpnByPk)
        {
            var result = new List<BomDiffLine>();
            var itByPk = new Dictionary<int, InventreeBomLine>();
            foreach (var it in itLines) itByPk[it.SubPartPk] = it;

            foreach (var sw in swLines)
            {
                int key;

                if (sw.SubPartPk > 0)
                {
                    key = sw.SubPartPk;
                }
                else if (!string.IsNullOrWhiteSpace(sw.Ipn))
                {
                    if (!ipnLookup.TryGetValue(sw.Ipn, out var parts) || parts.Count == 0)
                    {
                        result.Add(new BomDiffLine
                        {
                            State = BomDiffState.IpnNotFound,
                            SwLine = sw,
                            DisplayIpn = sw.Ipn
                        });
                        continue;
                    }
                    if (parts.Count > 1)
                    {
                        var revisionMatches = parts
                            .Where(p => !sw.RevisionUnreadable && SameRevision(sw.Revision, p.Revision))
                            .ToList();
                        if (revisionMatches.Count != 1)
                        {
                            result.Add(new BomDiffLine
                            {
                                State = BomDiffState.Ambiguous,
                                SwLine = sw,
                                DisplayIpn = sw.Ipn
                            });
                            continue;
                        }
                        key = revisionMatches[0].Pk;
                    }
                    else
                    {
                        key = parts[0].Pk;
                    }
                }
                else
                {
                    result.Add(new BomDiffLine
                    {
                        State = BomDiffState.NoIpn,
                        SwLine = sw,
                        DisplayIpn = string.Empty
                    });
                    continue;
                }

                bool hasItLine = itByPk.TryGetValue(key, out var itLine);
                string? serverIpn = null;
                if (itLine != null)
                    serverIpn = itLine.SubPartIpn;
                else if (sw.SubPartPk > 0 && serverIpnByPk.TryGetValue(key, out var lookupIpn))
                    serverIpn = lookupIpn;

                // A stamped InvenTree Part PK is the row identity. When that
                // part's server IPN disagrees with the SolidWorks IPN, the row
                // must stop before quantity parsing or push eligibility.
                if (sw.SubPartPk > 0 && serverIpn != null && !SameIpn(sw.Ipn, serverIpn))
                {
                    if (hasItLine) itByPk.Remove(key);
                    result.Add(new BomDiffLine
                    {
                        State = BomDiffState.IpnMismatch,
                        SwLine = sw,
                        ItLine = itLine,
                        SubPartPk = key,
                        DisplayIpn = itLine != null && !string.IsNullOrEmpty(itLine.SubPartIpn)
                            ? itLine.SubPartIpn : sw.Ipn,
                        ResolvedPartIpn = serverIpn,
                    });
                    continue;
                }

                // A quantity cell that failed to parse must never reach a push —
                // not as Match, not as Conflict, and not as New. Consume any
                // matching InvenTree line so the row shows both sides.
                if (sw.UnparsedQuantity != null)
                {
                    if (hasItLine) itByPk.Remove(key);
                    result.Add(new BomDiffLine
                    {
                        State = BomDiffState.Ambiguous,
                        SwLine = sw,
                        ItLine = itLine,
                        SubPartPk = key,
                        DisplayIpn = itLine != null && !string.IsNullOrEmpty(itLine.SubPartIpn)
                            ? itLine.SubPartIpn : sw.Ipn,
                    });
                    continue;
                }

                if (hasItLine && itLine != null)
                {
                    itByPk.Remove(key);
                    bool match = sw.Quantity == itLine.Quantity
                              && sw.Reference == itLine.Reference
                              && sw.Note == itLine.Note;
                    result.Add(new BomDiffLine
                    {
                        State = match ? BomDiffState.Match : BomDiffState.Conflict,
                        SwLine = sw,
                        ItLine = itLine,
                        SubPartPk = key,
                        DisplayIpn = string.IsNullOrEmpty(itLine.SubPartIpn) ? sw.Ipn : itLine.SubPartIpn,
                    });
                }
                else
                {
                    result.Add(new BomDiffLine
                    {
                        State = BomDiffState.New,
                        SwLine = sw,
                        SubPartPk = key,
                        DisplayIpn = sw.Ipn
                    });
                }
            }

            foreach (var remaining in itByPk.Values)
                result.Add(new BomDiffLine
                {
                    State = BomDiffState.InvenTreeOnly,
                    ItLine = remaining,
                    SubPartPk = remaining.SubPartPk,
                    DisplayIpn = remaining.SubPartIpn,
                });

            return result;
        }
    }
}
