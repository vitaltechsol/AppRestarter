using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using AppRestarter.Models;

namespace AppRestarter
{
    /// <summary>Combo box item: stores the plain name, displays "Name (PC)".</summary>
    internal sealed class TargetItem
    {
        public string Name { get; }
        private readonly string _display;
        public TargetItem(string name, string display) { Name = name; _display = display; }
        public override string ToString() => _display;
    }

    /// <summary>Shared app list (local apps + remote app references, with PC names) for routine forms.</summary>
    internal static class AppTargets
    {
        // Legacy _apps mirrors of remote apps (ClientIP set and backed by a remote reference)
        // are skipped to avoid duplicates.
        public static List<TargetItem> Build(
            IEnumerable<ApplicationDetails> apps,
            IEnumerable<PcInfo> pcs,
            IEnumerable<RemoteAppReference> remoteApps)
        {
            var pcList = pcs.ToList();
            var refs = remoteApps.ToList();
            var items = new List<TargetItem>();

            foreach (var app in apps)
            {
                if (string.IsNullOrWhiteSpace(app.ClientIP))
                {
                    items.Add(new TargetItem(app.Name, $"{app.Name} (This PC)"));
                    continue;
                }

                var pc = pcList.FirstOrDefault(p => string.Equals(p.IP?.Trim(), app.ClientIP.Trim(), StringComparison.OrdinalIgnoreCase));
                bool isReference = refs.Any(r =>
                    string.Equals(r.CachedName, app.Name, StringComparison.OrdinalIgnoreCase) &&
                    (r.Id == app.Id || (pc != null && r.PcId == pc.Id)));
                if (!isReference)
                    items.Add(new TargetItem(app.Name, $"{app.Name} ({pc?.Name ?? app.ClientIP})"));
            }

            foreach (var r in refs)
            {
                if (string.IsNullOrWhiteSpace(r.CachedName)) continue;
                var pcName = pcList.FirstOrDefault(p => p.Id == r.PcId)?.Name ?? r.CachedPcName ?? "Unknown PC";
                items.Add(new TargetItem(r.CachedName, $"{r.CachedName} ({pcName})"));
            }

            return items
                .GroupBy(i => i.ToString(), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(i => i.ToString(), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        /// <summary>Widens the dropdown list so the full text is visible.</summary>
        public static void FitDropDownWidth(ComboBox combo)
        {
            var maxWidth = combo.Width;
            foreach (var item in combo.Items)
                maxWidth = Math.Max(maxWidth, TextRenderer.MeasureText(item.ToString(), combo.Font).Width + SystemInformation.VerticalScrollBarWidth + 8);
            combo.DropDownWidth = maxWidth;
        }
    }
}
