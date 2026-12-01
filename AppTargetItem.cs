using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using AppRestarter.Models;

namespace AppRestarter
{
    /// <summary>Combo box item: stores the value to persist (app ID, or PC/group name), displays "Name (PC)".</summary>
    internal sealed class TargetItem
    {
        public string Value { get; }
        private readonly string _display;
        public TargetItem(string value, string display) { Value = value; _display = display; }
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
                    items.Add(new TargetItem(app.Id, $"{app.Name} (This PC)"));
                    continue;
                }

                var pc = pcList.FirstOrDefault(p => string.Equals(p.IP?.Trim(), app.ClientIP.Trim(), StringComparison.OrdinalIgnoreCase));
                bool isReference = refs.Any(r =>
                    string.Equals(r.CachedName, app.Name, StringComparison.OrdinalIgnoreCase) &&
                    (r.Id == app.Id || (pc != null && r.PcId == pc.Id)));
                if (!isReference)
                    items.Add(new TargetItem(app.Id, $"{app.Name} ({pc?.Name ?? app.ClientIP})")); // ID, not name: names repeat across PCs
            }

            foreach (var r in refs)
            {
                if (string.IsNullOrWhiteSpace(r.CachedName)) continue;
                var pcName = pcList.FirstOrDefault(p => p.Id == r.PcId)?.Name ?? r.CachedPcName ?? "Unknown PC";
                items.Add(new TargetItem(r.Id, $"{r.CachedName} ({pcName})"));
            }

            return items
                .GroupBy(i => i.ToString(), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.First())
                .OrderBy(i => i.ToString(), StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        private static RemoteAppReference FindRef(ApplicationDetails mirror, IEnumerable<PcInfo> pcs, IEnumerable<RemoteAppReference> refs)
        {
            var pc = pcs.FirstOrDefault(p => string.Equals(p.IP?.Trim(), mirror.ClientIP?.Trim(), StringComparison.OrdinalIgnoreCase));
            return refs.FirstOrDefault(r =>
                string.Equals(r.CachedName, mirror.Name, StringComparison.OrdinalIgnoreCase) &&
                (r.Id == mirror.Id || (pc != null && r.PcId == pc.Id)));
        }

        /// <summary>
        /// Resolves a stored app reference to the app to act on. Accepts an ApplicationDetails.Id,
        /// a RemoteAppReference.Id, or (legacy, not yet migrated) an app name. Returns null if not found.
        /// </summary>
        public static ApplicationDetails Resolve(
            string key,
            IEnumerable<ApplicationDetails> apps,
            IEnumerable<PcInfo> pcs,
            IEnumerable<RemoteAppReference> remoteApps)
        {
            if (string.IsNullOrWhiteSpace(key)) return null;
            var appList = apps.ToList();
            var refs = remoteApps?.ToList() ?? new List<RemoteAppReference>();
            var pcList = pcs?.ToList() ?? new List<PcInfo>();

            var byId = appList.FirstOrDefault(a => a.Id == key);
            if (byId != null) return byId;

            var r = refs.FirstOrDefault(x => x.Id == key);
            if (r != null)
            {
                var pc = pcList.FirstOrDefault(p => p.Id == r.PcId);
                var mirror = appList.FirstOrDefault(a =>
                    !string.IsNullOrWhiteSpace(a.ClientIP) &&
                    string.Equals(a.Name, r.CachedName, StringComparison.OrdinalIgnoreCase) &&
                    (pc == null || string.Equals(a.ClientIP.Trim(), pc.IP?.Trim(), StringComparison.OrdinalIgnoreCase)));
                if (mirror != null) return mirror;
                if (pc == null) return null;
                return new ApplicationDetails
                {
                    Id = r.Id,
                    Name = r.CachedName,
                    ProcessName = r.CachedProcessName ?? string.Empty,
                    RestartPath = r.CachedRestartPath,
                    ClientIP = pc.IP
                };
            }

            // Legacy: name
            return appList.FirstOrDefault(a => a.Name == key);
        }

        /// <summary>Display name for a stored app reference (falls back to the raw value).</summary>
        public static string DisplayName(
            string key,
            IEnumerable<ApplicationDetails> apps,
            IEnumerable<PcInfo> pcs,
            IEnumerable<RemoteAppReference> remoteApps)
        {
            var refs = remoteApps?.ToList() ?? new List<RemoteAppReference>();
            var r = refs.FirstOrDefault(x => x.Id == key);
            if (r != null && !string.IsNullOrWhiteSpace(r.CachedName)) return r.CachedName;
            return Resolve(key, apps, pcs, refs)?.Name ?? key;
        }

        /// <summary>
        /// One-time migration: routine steps / wait conditions that reference an app by name are
        /// rewritten to reference its ID (RemoteAppReference.Id for remote apps, else ApplicationDetails.Id).
        /// Returns true if anything changed.
        /// </summary>
        public static bool MigrateRoutineReferences(
            IEnumerable<Routine> routines,
            IEnumerable<ApplicationDetails> apps,
            IEnumerable<PcInfo> pcs,
            IEnumerable<RemoteAppReference> remoteApps)
        {
            var appList = apps.ToList();
            var pcList = pcs.ToList();
            var refs = remoteApps.ToList();
            bool changed = false;

            string ToId(string key)
            {
                if (string.IsNullOrWhiteSpace(key)) return key;
                if (appList.Any(a => a.Id == key) || refs.Any(r => r.Id == key)) return key; // already an ID

                var app = appList.FirstOrDefault(a => a.Name == key);
                if (app != null)
                    return string.IsNullOrWhiteSpace(app.ClientIP)
                        ? app.Id
                        : (FindRef(app, pcList, refs)?.Id ?? app.Id);

                var rr = refs.FirstOrDefault(r => string.Equals(r.CachedName, key, StringComparison.OrdinalIgnoreCase));
                return rr?.Id ?? key; // unknown app: leave as-is
            }

            foreach (var routine in routines)
            {
                if (routine.Steps == null) continue;
                foreach (var step in routine.Steps)
                {
                    if (step.Action != null && step.Action.TargetType == TargetType.App)
                    {
                        var id = ToId(step.Action.TargetId);
                        if (id != step.Action.TargetId) { step.Action.TargetId = id; changed = true; }
                    }
                    if (step.WaitConditions == null) continue;
                    foreach (var wc in step.WaitConditions.Where(w => w.Type == WaitType.AppRunning))
                    {
                        var id = ToId(wc.AppId);
                        if (id != wc.AppId) { wc.AppId = id; changed = true; }
                    }
                }
            }
            return changed;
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
