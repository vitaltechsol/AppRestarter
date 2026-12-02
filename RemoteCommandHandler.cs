using System.Runtime.Serialization;
using System.Text;
using System.Xml;

namespace AppRestarter
{
    public enum RemoteCommandResult
    {
        EmptyPayload,
        Unrecognized,
        /// <summary>Payload was a valid but empty (nil) message; nothing to do.</summary>
        Ignored,
        AppControl,
        /// <summary>AppControl without start/stop: a status probe.</summary>
        StatusProbe,
        PcRestart,
        PcShutdown,
        StatusBatch,
        RoutineAction,
    }

    /// <summary>
    /// Decodes a payload received on the app port and routes it to the right action.
    /// The actions themselves are callbacks, so this class has no UI dependency.
    /// </summary>
    public sealed class RemoteCommandHandler
    {
        private readonly Action<string> _log;

        public Func<bool> IsVerbose { get; set; } = () => false;

        /// <summary>(app, start, stop). Called with ClientIP cleared: this PC is the target.</summary>
        public Func<ApplicationDetails, bool, bool, Task> ControlApp { get; set; } = (_, _, _) => Task.CompletedTask;
        public Action<ApplicationDetails> RestartPc { get; set; } = _ => { };
        public Action<ApplicationDetails> ShutdownPc { get; set; } = _ => { };
        public Action<RemoteRoutineActionRequest> RunRoutineAction { get; set; } = _ => { };
        /// <summary>Writes the STATUSBATCH reply to the stream.</summary>
        public Action<Stream, AppStatusBatchRequest> HandleStatusBatch { get; set; } = (_, _) => { };

        public RemoteCommandHandler(Action<string>? log = null)
        {
            _log = log ?? (_ => { });
        }

        /// <param name="payload">Everything the client sent.</param>
        /// <param name="reply">Stream to answer on (only used for status batch requests).</param>
        public RemoteCommandResult Handle(byte[] payload, Stream reply)
        {
            if (payload == null || payload.Length == 0)
            {
                _log("Received empty payload from client.");
                return RemoteCommandResult.EmptyPayload;
            }

            string root;
            try
            {
                using var xr = XmlReader.Create(new MemoryStream(payload));
                xr.MoveToContent();
                root = xr.LocalName;
            }
            catch (XmlException ex)
            {
                LogUnrecognized(payload, ex.Message);
                return RemoteCommandResult.Unrecognized;
            }

            try
            {
                switch (root)
                {
                    case nameof(RemoteRoutineActionRequest):
                        var routine = Read<RemoteRoutineActionRequest>(payload);
                        if (routine == null) return RemoteCommandResult.Ignored;
                        if (IsVerbose())
                            _log($"Received TCP Routine Action Request: {routine.RoutineActionType} for app '{routine.AppName}'");
                        RunRoutineAction(routine);
                        return RemoteCommandResult.RoutineAction;

                    case nameof(AppStatusBatchRequest):
                        var batch = Read<AppStatusBatchRequest>(payload);
                        if (batch == null) return RemoteCommandResult.Ignored;
                        if (IsVerbose())
                            _log($"Received TCP Batch Status Request for {batch.Apps?.Count ?? 0} app(s).");
                        HandleStatusBatch(reply, batch);
                        return RemoteCommandResult.StatusBatch;

                    case nameof(ApplicationDetails):
                        var details = Read<ApplicationDetails>(payload);
                        // Used to be a `return` that ended the whole listener thread.
                        if (details == null) return RemoteCommandResult.Ignored;
                        return HandleApplicationDetails(details, reply);

                    default:
                        LogUnrecognized(payload, $"unexpected root element '{root}'");
                        return RemoteCommandResult.Unrecognized;
                }
            }
            catch (SerializationException ex)
            {
                LogUnrecognized(payload, ex.Message);
                return RemoteCommandResult.Unrecognized;
            }
        }

        private RemoteCommandResult HandleApplicationDetails(ApplicationDetails details, Stream reply)
        {
            if (IsVerbose())
                _log($"Received TCP Message: Action={details.ActionType}, Name={details.Name}");

            switch (details.ActionType)
            {
                case RemoteActionType.AppControl:
                    if (details.StartRequested || details.StopRequested)
                    {
                        // When a command arrives over TCP this PC IS the target. Keeping ClientIP set would
                        // make the control handler forward it again, looping between PCs.
                        details.ClientIP = null;
                        _ = ControlApp(details, details.StartRequested, details.StopRequested);
                        return RemoteCommandResult.AppControl;
                    }
                    if (IsVerbose())
                        _log($"Status probe received for {details.Name} (no start/stop).");
                    return RemoteCommandResult.StatusProbe;

                case RemoteActionType.PcRestart:
                    RestartPc(details);
                    return RemoteCommandResult.PcRestart;

                case RemoteActionType.PcShutdown:
                    ShutdownPc(details);
                    return RemoteCommandResult.PcShutdown;

                case RemoteActionType.AppStatusBatch:
                    // Older/alternate protocol: the batch travels inside an ApplicationDetails payload.
                    if (details.StatusBatchApps != null && details.StatusBatchApps.Count > 0)
                    {
                        HandleStatusBatch(reply, new AppStatusBatchRequest
                        {
                            ActionType = RemoteActionType.AppStatusBatch,
                            Apps = details.StatusBatchApps
                        });
                        return RemoteCommandResult.StatusBatch;
                    }
                    return RemoteCommandResult.Ignored;

                default:
                    return RemoteCommandResult.Ignored;
            }
        }

        private static T? Read<T>(byte[] payload) where T : class
        {
            using var ms = new MemoryStream(payload);
            return (T?)new DataContractSerializer(typeof(T)).ReadObject(ms);
        }

        private void LogUnrecognized(byte[] payload, string reason)
        {
            var raw = Encoding.UTF8.GetString(payload);
            _log("Serialization error: " + reason);
            _log("Raw payload (first 1000 chars): " + (raw.Length > 1000 ? raw.Substring(0, 1000) + "..." : raw));
        }

        // ----------------- helpers shared with the PC / routine-action handlers -----------------

        public static bool IsAppRestarterSelf(ApplicationDetails app)
        {
            if (app == null) return false;

            bool nameHas = !string.IsNullOrWhiteSpace(app.Name) &&
                           app.Name.IndexOf("AppRestarter", StringComparison.OrdinalIgnoreCase) >= 0;
            bool procHas = !string.IsNullOrWhiteSpace(app.ProcessName) &&
                           app.ProcessName.IndexOf("AppRestarter", StringComparison.OrdinalIgnoreCase) >= 0;
            return nameHas || procHas;
        }

        /// <summary>Apps to stop before this PC restarts/shuts down: its own apps, never AppRestarter itself.</summary>
        public static List<ApplicationDetails> SelectAppsForPcPower(IEnumerable<ApplicationDetails> apps, string? targetIp)
            => apps.Where(app =>
                    !IsAppRestarterSelf(app) &&
                    (string.IsNullOrWhiteSpace(app.ClientIP) ||
                     string.Equals(app.ClientIP, targetIp, StringComparison.OrdinalIgnoreCase)))
                .ToList();

        /// <summary>
        /// Finds the app on THIS PC a remote routine action refers to (by name, then process, then path).
        /// Remote mirror entries are skipped: acting on one would forward the action to another PC.
        /// Falls back to an app built from the request itself.
        /// </summary>
        public static ApplicationDetails ResolveRoutineActionApp(
            RemoteRoutineActionRequest request, IEnumerable<ApplicationDetails> apps, out bool foundInConfig)
        {
            var local = apps.Where(a => string.IsNullOrWhiteSpace(a.ClientIP)).ToList();

            var app =
                local.FirstOrDefault(a => !string.IsNullOrWhiteSpace(request.AppName) &&
                                          string.Equals(a.Name, request.AppName, StringComparison.OrdinalIgnoreCase))
                ?? local.FirstOrDefault(a => !string.IsNullOrWhiteSpace(request.ProcessName) &&
                                             string.Equals(a.ProcessName, request.ProcessName, StringComparison.OrdinalIgnoreCase))
                ?? local.FirstOrDefault(a => !string.IsNullOrWhiteSpace(request.RestartPath) &&
                                             string.Equals(a.RestartPath, request.RestartPath, StringComparison.OrdinalIgnoreCase));

            foundInConfig = app != null;
            return app ?? new ApplicationDetails
            {
                Name = string.IsNullOrWhiteSpace(request.AppName) ? (request.ProcessName ?? "RemoteRoutineApp") : request.AppName,
                ProcessName = request.ProcessName,
                RestartPath = request.RestartPath,
                StartMinimized = request.StartMinimized
            };
        }
    }
}
