using System.Diagnostics;

namespace AppRestarter
{
    /// <summary>
    /// Local start / restart of a configured application. Shared by the UI and routines
    /// so the behaviour can be tested without a Form.
    /// </summary>
    public static class AppLauncher
    {
        /// <summary>Starts the app from its RestartPath. Returns null when there is no path to start.</summary>
        public static Process? Start(ApplicationDetails app)
        {
            if (app == null || string.IsNullOrWhiteSpace(app.RestartPath))
                return null;

            var startInfo = new ProcessStartInfo
            {
                FileName = app.RestartPath,
                WorkingDirectory = Path.GetDirectoryName(app.RestartPath),
                UseShellExecute = true,
            };

            if (app.StartMinimized)
                startInfo.WindowStyle = ProcessWindowStyle.Minimized;

            return Process.Start(startInfo);
        }

        /// <summary>Stops the app, waits <paramref name="restartDelayMs"/>, then starts it again.</summary>
        public static async Task<Process?> RestartAsync(
            ApplicationDetails app,
            Action<string>? log = null,
            int stopTimeoutMs = 8000,
            int restartDelayMs = 2000,
            CancellationToken cancellationToken = default)
        {
            await ProcessTerminator.StopAsync(app, log!, stopTimeoutMs);
            await Task.Delay(restartDelayMs, cancellationToken);
            return Start(app);
        }
    }
}
