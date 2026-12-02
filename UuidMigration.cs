using AppRestarter.Models;

namespace AppRestarter
{
    /// <summary>
    /// One-time migration of raw IP references to UUID references. Pure logic (no files, no UI):
    /// the caller decides what to save.
    /// </summary>
    public static class UuidMigration
    {
        public sealed class Result
        {
            /// <summary>Something changed that requires saving applications.xml and remote-routines.xml.</summary>
            public bool AnyChange { get; set; }
            /// <summary>New RemoteAppReference entries were added (remote-apps.xml needs saving).</summary>
            public bool RemoteAppsAdded { get; set; }
        }

        /// <summary>
        /// - Gives every PC a UUID.
        /// - RemoteRoutineReference.RemoteHost (IP) -> PcId (creating a PC entry if unknown).
        /// - Apps that carry a ClientIP get a RemoteAppReference shadow entry. The app itself stays
        ///   in <paramref name="apps"/> as the TCP fallback until its remote id is resolved.
        /// </summary>
        public static Result Run(
            List<PcInfo> pcs,
            List<ApplicationDetails> apps,
            List<RemoteRoutineReference> remoteRoutines,
            List<RemoteAppReference> remoteApps)
        {
            var result = new Result();

            foreach (var pc in pcs.Where(p => string.IsNullOrWhiteSpace(p.Id)))
            {
                pc.Id = Guid.NewGuid().ToString();
                result.AnyChange = true;
            }

            foreach (var rr in remoteRoutines.Where(r => string.IsNullOrWhiteSpace(r.PcId)))
            {
                if (string.IsNullOrWhiteSpace(rr.RemoteHost)) continue;

                var pc = pcs.FirstOrDefault(p => string.Equals(p.IP, rr.RemoteHost, StringComparison.OrdinalIgnoreCase));
                if (pc == null)
                {
                    pc = new PcInfo { Id = Guid.NewGuid().ToString(), Name = rr.RemoteHost, IP = rr.RemoteHost, Enabled = true };
                    pcs.Add(pc);
                }
                rr.PcId = pc.Id;
                rr.CachedPcName = pc.Name;
                result.AnyChange = true;
            }

            foreach (var app in apps.Where(a => !string.IsNullOrWhiteSpace(a.ClientIP)).ToList())
            {
                var pc = pcs.FirstOrDefault(p => string.Equals(p.IP, app.ClientIP, StringComparison.OrdinalIgnoreCase));
                if (pc == null)
                {
                    pc = new PcInfo { Id = Guid.NewGuid().ToString(), Name = app.ClientIP, IP = app.ClientIP, Enabled = true };
                    pcs.Add(pc);
                }

                // Match on Name: ProcessName is empty for many apps and would collapse them into one entry.
                bool alreadyTracked = remoteApps.Any(r =>
                    r.PcId == pc.Id &&
                    string.Equals(r.CachedName, app.Name, StringComparison.OrdinalIgnoreCase));

                if (!alreadyTracked)
                {
                    remoteApps.Add(new RemoteAppReference
                    {
                        PcId = pc.Id,
                        CachedPcName = pc.Name,
                        RemoteAppId = null, // resolved later, when the remote PC is online
                        CachedName = app.Name,
                        CachedProcessName = app.ProcessName,
                        CachedRestartPath = app.RestartPath,
                        LastUpdated = DateTime.Now
                    });
                    result.RemoteAppsAdded = true;
                    result.AnyChange = true;
                }
            }

            return result;
        }
    }
}
