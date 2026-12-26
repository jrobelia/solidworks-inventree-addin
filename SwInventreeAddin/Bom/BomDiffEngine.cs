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

        // A stamped InvenTree Part PK is the row identity, so an IPN that disagrees with
        // that part's server IPN marks a wrong link (often a copied file).
        private static bool HasIpnMismatch(SwBomLine sw, string? serverIpn) =>
            sw.SubPartPk > 0 && serverIpn != null && !SameIpn(sw.Ipn, serverIpn);

        public static IReadOnlyList<BomDiffLine> Diff(
            IEnumerable<SwBomLine> swLines,
            IEnumerable<InventreeBomLine> itLines,
            IDictionary<string, IReadOnlyList<InventreePart>> ipnLookup,
            IReadOnlyDictionary<int, string> serverIpnByPk)
        {
            var result = new List<BomDiffLine>();
            var itLineList = itLines.ToList();
            var resolved = new List<BomDiffLine>();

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

                var line = new BomDiffLine { SwLine = sw, SubPartPk = key, DisplayIpn = sw.Ipn };
                result.Add(line);
                resolved.Add(line);
            }

            var paired = PairWithServerLines(resolved, itLineList);

            foreach (var line in resolved)
                Classify(line, itLineList, serverIpnByPk);

            foreach (var remaining in itLineList.Where(it => !paired.Contains(it)))
                result.Add(new BomDiffLine
                {
                    State = BomDiffState.InvenTreeOnly,
                    ItLine = remaining,
                    SubPartPk = remaining.SubPartPk,
                    DisplayIpn = remaining.SubPartIpn,
                });

            return result;
        }
        /// <summary>
        /// Sets each resolved row's <see cref="BomDiffLine.ItLine"/>. InvenTree allows
        /// several BOM lines for one sub-part (two lengths of one stock part), so rows
        /// pair within their sub-part: first with a line of the same quantity, then with
        /// a line of the same per-piece amount. When exactly one row and one InvenTree
        /// line are left for a sub-part, they pair too, so a changed count or length
        /// shows as Conflict. Anything else stays unpaired: the row reads New and the
        /// InvenTree lines read InvenTreeOnly — never a silent merge. A row whose IPN
        /// disagrees with the server (a copy that kept another part's PK) pairs only
        /// when every real row has a line, so it cannot take or hide a line they need.
        /// </summary>
        private static HashSet<InventreeBomLine> PairWithServerLines(
            List<BomDiffLine> resolved, List<InventreeBomLine> itLines)
        {
            var paired = new HashSet<InventreeBomLine>();
            foreach (var group in resolved.GroupBy(l => l.SubPartPk))
            {
                var open = itLines.Where(it => it.SubPartPk == group.Key).ToList();

                string? serverIpn = open.FirstOrDefault()?.SubPartIpn;
                var byMismatch = group.ToLookup(l => HasIpnMismatch(l.SwLine!, serverIpn));
                PairRows(byMismatch[false].ToList(), open, paired);
                if (byMismatch[false].All(l => l.ItLine != null))
                    PairRows(byMismatch[true].ToList(), open, paired);
            }
            return paired;
        }

        private static void PairRows(
            List<BomDiffLine> rows, List<InventreeBomLine> open, HashSet<InventreeBomLine> paired)
        {
            var readable = rows.Where(l => l.SwLine!.IsQuantityReadable).ToList();
            PairWhere(readable, open, paired, (wanted, it) => wanted.SameAs(it));
            PairWhere(readable, open, paired, (wanted, it) => wanted.SameAmount(it));

            var leftRows = rows.Where(l => l.ItLine == null).ToList();
            if (leftRows.Count == 1 && open.Count == 1)
            {
                leftRows[0].ItLine = open[0];
                paired.Add(open[0]);
                open.Clear();
            }
        }

        private static void PairWhere(
            List<BomDiffLine> rows, List<InventreeBomLine> open, HashSet<InventreeBomLine> paired,
            Func<BomQuantity, BomQuantity, bool> same)
        {
            foreach (var line in rows.Where(l => l.ItLine == null))
            {
                var wanted = BomQuantity.FromSw(line.SwLine!);
                var it = open.FirstOrDefault(i => same(wanted, wanted.ReadInventreeLine(i)));
                if (it == null) continue;
                line.ItLine = it;
                open.Remove(it);
                paired.Add(it);
            }
        }

        private static void Classify(
            BomDiffLine line, List<InventreeBomLine> itLines, IReadOnlyDictionary<int, string> serverIpnByPk)
        {
            var sw = line.SwLine!;
            var itLine = line.ItLine;
            int key = line.SubPartPk;

            // Every InvenTree line for one sub-part carries that part's IPN, so any of
            // them speaks for the server side even when this row stayed unpaired.
            string? serverIpn = (itLine ?? itLines.FirstOrDefault(it => it.SubPartPk == key))?.SubPartIpn;
            if (serverIpn == null && sw.SubPartPk > 0 && serverIpnByPk.TryGetValue(key, out var lookupIpn))
                serverIpn = lookupIpn;

            string pairedDisplayIpn = itLine != null && !string.IsNullOrEmpty(itLine.SubPartIpn)
                ? itLine.SubPartIpn : sw.Ipn;

            // A mismatched row must stop before quantity parsing or push eligibility.
            if (HasIpnMismatch(sw, serverIpn))
            {
                line.State = BomDiffState.IpnMismatch;
                line.DisplayIpn = pairedDisplayIpn;
                line.ResolvedPartIpn = serverIpn;
                return;
            }

            // A Qty or Length cell that failed to parse must never reach a push —
            // not as Match, not as Conflict, and not as New.
            if (!sw.IsQuantityReadable)
            {
                line.State = BomDiffState.Ambiguous;
                line.DisplayIpn = pairedDisplayIpn;
                return;
            }

            if (itLine != null)
            {
                var wanted = BomQuantity.FromSw(sw);
                bool match = wanted.SameAs(wanted.ReadInventreeLine(itLine))
                          && sw.Reference == itLine.Reference
                          && sw.Note == itLine.Note;
                line.State = match ? BomDiffState.Match : BomDiffState.Conflict;
                line.DisplayIpn = pairedDisplayIpn;
            }
            else
            {
                line.State = BomDiffState.New;
            }
        }
    }
}
