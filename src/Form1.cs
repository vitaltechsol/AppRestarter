using Microsoft.VisualBasic.Logging;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;

namespace AppRestarter
{
    public partial class Form1 : Form
    {
        private enum ViewMode
        {
            Apps,
            Pcs,
            Routines
        }

        private ViewMode _currentView = ViewMode.Apps;

        private readonly List<ApplicationDetails> _apps = new();
        private List<GroupDetails> _groups = new();
        private readonly List<PcInfo> _pcs = new();
        private List<AppRestarter.Models.Routine> _routines = new List<AppRestarter.Models.Routine>();
        private List<AppRestarter.Models.RemoteRoutineReference> _remoteRoutines = new List<AppRestarter.Models.RemoteRoutineReference>();
        private List<AppRestarter.Models.RemoteAppReference> _remoteApps = new List<AppRestarter.Models.RemoteAppReference>();
        private AppSettings _settings;
        private WebServer _webServer;
        private RemoteCommandServer _commandServer;
        private int _timeout = 8000;
        private bool VerboseLogging { get; set; } = false;
        private readonly string exeDir = Path.GetDirectoryName(Application.ExecutablePath);

        // NEW: all app status logic moved out of Form1/AppView into this manager
        private AppStatusManager _statusManager;

        private PcDiscoveryService _discoveryService;

        private AutoUpdater _autoUpdater;

        public Form1()
        {
            InitializeComponent();
            this.FormClosing += MainForm_FormClosing;

            ApplyDarkTheme();
            MakeNavButtonsCircular();
            _settings = new AppSettings(); // Initialize with defaults
            LoadSettingsFromXml();

            // Initialize font system with loaded settings
            FontManager.BaseFontSize = _settings.BaseFontSize;

            LoadApplicationsFromXml();
            LoadPcsFromXml();
            LoadRoutines();
            LoadRemoteRoutines();
            LoadRemoteApps();
            MigrateToUuidReferences();
            MigrateRoutineAppReferences();

            _autoUpdater = new AutoUpdater(
                "https://api.github.com/repos/vitaltechsol/AppRestarter/releases/latest",
                "AppRestarter",
                "AppRestarter.exe",
                Application.ProductVersion,
                new string[] { "applications.xml" });

            // NEW: centralized app status logic (UI polling + TCP STATUS/STATUSBATCH responses)
            _statusManager = new AppStatusManager(
                uiInvoker: this,
                log: AddToLog,
                isAppsViewActive: () => _currentView == ViewMode.Apps,
                getAppsSnapshot: () => _apps.ToList(),
                getAppPort: () => _settings.AppPort,
                getTimeoutMs: () => _timeout,
                onRemotePcOnline: ip => Task.Run(() => TryResolveRemoteAppsForPc(ip))
            );

            // Make group “cards” fluid width
            AppFlowLayoutPanel.Resize += AppFlowLayoutPanel_Resize;

            _discoveryService = new PcDiscoveryService();
            _discoveryService.StartListening();
            Task.Run(() => FirewallHelper.EnsureFirewallRules(
                _settings.AppPort, _settings.WebPort, PcDiscoveryService.DiscoveryPort, AddToLog));

            StartServer();
            StartWebServer();
            ShowAppsView();
            Task.Run(AutoStartApps);
            Task.Run(AutoStartRoutines);

            // Refresh remote app caches at startup for any PCs that are already online.
            // (The _wasOffline callback only fires for offline→online transitions after launch.)
            Task.Run(() =>
            {
                foreach (var pc in _pcs.Where(p => !string.IsNullOrWhiteSpace(p.IP)))
                    TryResolveRemoteAppsForPc(pc.IP);
            });
        }

        private async void Form1_Load(object sender, EventArgs e)
        {
            if (_settings.CheckForUpdatesOnStart)
            {
                try
                {
                    await _autoUpdater.CheckForUpdatesAsync(manualCheck: false);
                }
                catch { }
            }
        }

        private void MakeNavButtonsCircular()
        {
            void ApplyRegion(Button btn)
            {
                try
                {
                    var path = new System.Drawing.Drawing2D.GraphicsPath();
                    path.AddEllipse(0, 0, btn.Width, btn.Height);
                    btn.Region = new Region(path);
                }
                catch
                {
                }
            }

            void MakeCircular(Button btn)
            {
                if (btn == null) return;
                ApplyRegion(btn);
                // Re-apply if the button is resized (e.g. DPI scaling)
                btn.SizeChanged += (s, e) => ApplyRegion(btn);
            }

            MakeCircular(btnNavApps);
            MakeCircular(btnNavPcs);
            MakeCircular(btnNavRoutines);
            MakeCircular(btnNavSettings);
        }

        private string getXMLConfigPath()
        {
            return Path.Combine(exeDir, "applications.xml");
        }

        // When the right pane resizes, stretch group panels to 100% width
        private void AppFlowLayoutPanel_Resize(object sender, EventArgs e)
        {
            AdjustGroupPanelWidths();
        }

        // ------------------ THEME / NAV STYLE ------------------

        private void ApplyDarkTheme()
        {
            BackColor = Color.FromArgb(2, 6, 23);

            AppFlowLayoutPanel.BackColor = Color.FromArgb(15, 23, 42);
            AppFlowLayoutPanel.ForeColor = Color.FromArgb(229, 231, 235);

            txtLog.BackColor = Color.FromArgb(15, 23, 42);
            txtLog.ForeColor = Color.FromArgb(229, 231, 235);
            txtLog.BorderStyle = BorderStyle.FixedSingle;

            panelLeftNav.BackColor = Color.FromArgb(3, 7, 18);

            lblNavApps.ForeColor = Color.FromArgb(226, 232, 240);
            lblNavPcs.ForeColor = Color.FromArgb(226, 232, 240);
            lblNavRoutines.ForeColor = Color.FromArgb(226, 232, 240);
            lblNavSettings.ForeColor = Color.FromArgb(226, 232, 240);

            // Add btnNavRoutines if needed
            foreach (var btn in new[] { btnNavApps, btnNavPcs, btnNavRoutines, btnNavSettings })
            {
                btn.BackColor = Color.FromArgb(15, 23, 42);
                btn.FlatStyle = FlatStyle.Flat;
                btn.FlatAppearance.BorderSize = 0;
                btn.ForeColor = Color.FromArgb(226, 232, 240);
            }

            btnAddApp.BackColor = Color.FromArgb(2, 205, 215);
            btnAddApp.ForeColor = Color.FromArgb(15, 23, 42);
            btnAddApp.FlatStyle = FlatStyle.Flat;
            btnAddApp.FlatAppearance.BorderSize = 0;

            btnOpenWeb.BackColor = Color.FromArgb(31, 41, 55);
            btnOpenWeb.ForeColor = Color.FromArgb(226, 232, 240);
            btnOpenWeb.FlatStyle = FlatStyle.Flat;
            btnOpenWeb.FlatAppearance.BorderSize = 0;

            label1.ForeColor = Color.FromArgb(148, 163, 184);
        }

        private void HighlightNavButton(Button active)
        {
            var activeBg = Color.FromArgb(0, 172, 182);   // accent
            var inactiveBg = Color.FromArgb(15, 23, 42);  // dark
            var activeFg = Color.FromArgb(15, 23, 42);
            var inactiveFg = Color.FromArgb(226, 232, 240);

            foreach (var btn in new[] { btnNavApps, btnNavPcs, btnNavRoutines })
            {
                bool isActive = (btn == active);
                btn.BackColor = isActive ? activeBg : inactiveBg;
                btn.ForeColor = isActive ? activeFg : inactiveFg;
            }

            btnNavSettings.BackColor = inactiveBg;
            btnNavSettings.ForeColor = inactiveFg;
        }

        // ------------------ NAV / VIEW SWITCH ------------------

        private void btnNavApps_Click(object sender, EventArgs e)
        {
            ShowAppsView();
        }

        private void btnNavPcs_Click(object sender, EventArgs e)
        {
            ShowPcsView();
        }

        private void btnNavRoutines_Click(object sender, EventArgs e)
        {
            ShowRoutinesView();
        }

        // ------------------ LOGGING ------------------

        private void AddToLog(string message)
        {
            string logLine = $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} - {message}{Environment.NewLine}";

            if (txtLog.InvokeRequired)
            {
                txtLog.Invoke(new Action(() => txtLog.Text = logLine + txtLog.Text));
            }
            else
            {
                txtLog.Text = logLine + txtLog.Text;
            }
        }

        // ------------------ WEB SERVER ------------------

        private void StartWebServer()
        {
            try
            {
                var indexPath = Path.Combine(exeDir, "index.html");
                _webServer = new WebServer(_apps, _pcs, _groups, _routines, _remoteRoutines, AddToLog, indexPath, _settings,
                     statusProvider: () =>
                     {
                         _statusManager.Refresh(force: true);
                         return _statusManager.BuildWebStatusSnapshot(_apps);
                     },
                     remoteApps: _remoteApps);
                _webServer.RestartRequested += (s, app) =>
                {
                    if (!string.IsNullOrEmpty(app.ClientIP))
                        _ = HandleRemoteClientAppClickAsync(app, start: true, stop: true, skipConfirm: true);
                    else
                        _ = HandleAppButtonClickAsync(app, start: true, stop: true, skipConfirm: true);
                };

                _webServer.StopRequested += (s, app) =>
                {
                    if (!string.IsNullOrEmpty(app.ClientIP))
                        _ = HandleRemoteClientAppClickAsync(app, start: false, stop: true, skipConfirm: true);
                    else
                        _ = HandleAppButtonClickAsync(app, start: false, stop: true, skipConfirm: true);
                };

                _webServer.Start(_settings.WebPort);
            }
            catch (Exception ex)
            {
                AddToLog($"Failed to start Web Server: {ex.Message}");
            }
        }

        private void btnOpenWeb_Click(object sender, EventArgs e)
        {
            _webServer?.OpenWebInterfaceInBrowser();
        }

        // ------------------ TCP SERVER ------------------
        private void StartServer()
        {
            try
            {
                var handler = new RemoteCommandHandler(AddToLog)
                {
                    IsVerbose = () => VerboseLogging,
                    ControlApp = (app, start, stop) => HandleAppButtonClickAsync(app, start, stop, skipConfirm: true),
                    RestartPc = HandleRemotePcRestart,
                    ShutdownPc = HandleRemotePcShutdown,
                    RunRoutineAction = HandleRemoteRoutineAction,
                    HandleStatusBatch = (stream, request) => _statusManager?.HandleAppStatusBatchReceived(stream, request),
                };

                _commandServer = new RemoteCommandServer(handler, AddToLog, () => _timeout);
                _commandServer.Start(_settings.AppPort);

                AddToLog($"App listener started on port: {_settings.AppPort}");
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error starting the server: " + ex.Message);
            }
        }

        // ------------------ SETTINGS / XML ------------------

        private void LoadSettingsFromXml()
        {
            try
            {
                var config = AppConfigStore.Load(getXMLConfigPath(), _settings);
                if (config == null)
                {
                    AddToLog("Applications.xml not found. New xml will be created");
                    return;
                }

                // Support restoring previous main form size
                if (config.MainFormWidth is int w && config.MainFormHeight is int h)
                    this.ClientSize = new Size(w, h);

                if (_settings.AutoStartWithWindows)
                    StartupHelper.AddOrUpdateAppStartup(AddToLog);
                else
                    StartupHelper.RemoveAppStartup(AddToLog);

                if (_settings.StartMinimized)
                {
                    this.WindowState = FormWindowState.Minimized;
                }
            }
            catch (Exception ex)
            {
                AddToLog("Error loading settings and applications from XML: " + ex.Message);
            }
        }

        private void SaveApplicationsToXml()
        {
            AppConfigStore.Save(getXMLConfigPath(), _settings,
                this.ClientSize.Width, this.ClientSize.Height, _groups, _apps, _pcs);
        }

        private void LoadPcsFromXml()
        {
            try
            {
                var config = AppConfigStore.Load(getXMLConfigPath());
                if (config?.Pcs == null) return;

                _pcs.Clear();
                _pcs.AddRange(config.Pcs);
            }
            catch (Exception ex)
            {
                AddToLog("Error loading PCs from XML: " + ex.Message);
            }
        }

        // ------------------ TOP BUTTONS ------------------

        private void btnAddApp_Click(object sender, EventArgs e)
        {
            if (_currentView == ViewMode.Apps)
            {
                using var addForm = new AddAppForm(
                    existing: null,
                    index: -1,
                    getGroups: () => _groups.Select(g => g.Name).ToList(),
                    manageGroups: ManageGroups,
                    pcs: new List<PcInfo>(_pcs),
                    webPort: _settings.WebPort
                );
                if (addForm.ShowDialog() == DialogResult.OK)
                {
                    _apps.Add(addForm.AppData);
                    SaveApplicationsToXml();
                    UpdateAppList();
                }
            }
            else if (_currentView == ViewMode.Pcs)
            {
                using var addPcForm = new AddPcForm();
                if (addPcForm.ShowDialog(this) == DialogResult.OK)
                {
                    _pcs.Add(addPcForm.PcData);
                    SaveApplicationsToXml();
                    RenderPcButtons();
                }
            }
            else if (_currentView == ViewMode.Routines)
            {
                using var addRoutineForm = new AddRoutineForm(_apps, _pcs, _groups, _settings.WebPort, _remoteApps);
                if (addRoutineForm.ShowDialog(this) == DialogResult.OK)
                {
                    if (addRoutineForm.Mode == AddRoutineForm.RoutineMode.Local)
                    {
                        _routines.Add(addRoutineForm.RoutineData);
                        SaveRoutines();
                    }
                    else // Remote
                    {
                        _remoteRoutines.Add(addRoutineForm.RemoteRoutineData);
                        SaveRemoteRoutines();
                    }
                    RenderRoutines();
                }
            }
        }

        private void btnSettings_Click(object sender, EventArgs e)
        {
            using var dlg = new SettingsForm(_settings);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            var oldAppPort = _settings.AppPort;
            var oldWebPort = _settings.WebPort;
            var oldFontSize = _settings.BaseFontSize;

            _settings = dlg.Updated;

            SaveApplicationsToXml();

            if (_settings.AutoStartWithWindows)
                StartupHelper.AddOrUpdateAppStartup(AddToLog);
            else
                StartupHelper.RemoveAppStartup(AddToLog);

            if (oldAppPort != _settings.AppPort)
            {
                try { _commandServer?.Stop(); } catch { }
                StartServer();
                AddToLog($"App listener restarted on port: {_settings.AppPort}");
            }

            if (oldWebPort != _settings.WebPort)
            {
                try { _webServer?.Stop(); } catch { }
                StartWebServer();
                AddToLog($"Web server restarted on port: {_settings.WebPort}");
            }

            // Apply new font size if changed
            if (Math.Abs(oldFontSize - _settings.BaseFontSize) > 0.01f)
            {
                FontManager.BaseFontSize = _settings.BaseFontSize;

                // Refresh the current view to apply new fonts to dynamically created controls
                if (_currentView == ViewMode.Apps)
                    UpdateAppList();
                else
                    RenderPcButtons();

                AddToLog($"Font size updated to: {_settings.BaseFontSize}");
            }

            bool cliMin = Environment.GetCommandLineArgs()
                .Any(a => string.Equals(a, "--minimized", StringComparison.OrdinalIgnoreCase));
        }

        // ------------------ LIFECYCLE ------------------

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            try
            {
                SaveApplicationsToXml();
                SaveRoutines();

                // NEW: stop centralized status polling timer
                _statusManager?.Dispose();
                _discoveryService?.Dispose();

                _commandServer?.Stop();
                _webServer?.Stop();
            }
            catch
            {
            }
        }
    }
}
