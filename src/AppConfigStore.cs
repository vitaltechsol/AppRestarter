using System.Xml.Linq;

namespace AppRestarter
{
    /// <summary>Everything stored in applications.xml.</summary>
    public sealed class AppConfig
    {
        public AppSettings Settings { get; set; } = new AppSettings();
        /// <summary>True when the file had a &lt;Settings&gt; element.</summary>
        public bool HasSettings { get; set; }
        /// <summary>Null when the file has no valid main window size.</summary>
        public WindowPlacement? Window { get; set; }
        public List<GroupDetails> Groups { get; set; } = new();
        public List<ApplicationDetails> Apps { get; set; } = new();
        /// <summary>Null when the file has no &lt;Systems&gt; element (callers keep their current list).</summary>
        public List<PcInfo>? Pcs { get; set; }
    }

    /// <summary>
    /// Reads and writes applications.xml. Pure file/XML logic so it can be tested without the Form.
    /// </summary>
    public static class AppConfigStore
    {
        /// <summary>
        /// Loads the config. Returns null when the file does not exist or has no root element.
        /// Throws on malformed XML. If <paramref name="settingsTarget"/> is given, its values are
        /// updated in place (the app shares one AppSettings instance with the web server).
        /// </summary>
        public static AppConfig? Load(string path, AppSettings? settingsTarget = null)
        {
            if (!File.Exists(path)) return null;

            var root = XDocument.Load(path).Root;
            if (root == null) return null;

            var config = new AppConfig { Settings = settingsTarget ?? new AppSettings() };

            var settingsEl = root.Element("Settings");
            if (settingsEl != null)
            {
                config.HasSettings = true;
                var s = config.Settings;
                s.AppPort = int.TryParse(settingsEl.Element("AppPort")?.Value, out var appPort) ? appPort : 2024;
                s.WebPort = int.TryParse(settingsEl.Element("WebPort")?.Value, out var webPort) ? webPort : 8090;
                s.BaseFontSize = float.TryParse(settingsEl.Element("BaseFontSize")?.Value, out var font) ? font : 9.0f;
                s.AutoStartWithWindows = bool.TryParse(settingsEl.Element("AutoStartWithWindows")?.Value, out var asw) && asw;
                s.StartMinimized = bool.TryParse(settingsEl.Element("StartMinimized")?.Value, out var sm) && sm;
                s.CheckForUpdatesOnStart = !bool.TryParse(settingsEl.Element("CheckForUpdatesOnStart")?.Value, out var cu) || cu;

                // Keep the default schema when the element is missing (it used to be overwritten with null).
                var schema = settingsEl.Element("Schema")?.Value;
                if (!string.IsNullOrWhiteSpace(schema)) s.Schema = schema;

                if (int.TryParse(settingsEl.Element("MainFormWidth")?.Value, out var w) && w > 0 &&
                    int.TryParse(settingsEl.Element("MainFormHeight")?.Value, out var h) && h > 0)
                {
                    // Files from older versions have a size but no position.
                    // Positions can be negative: monitors to the left of or above the main one.
                    Point? location =
                        int.TryParse(settingsEl.Element("MainFormLeft")?.Value, out var left) &&
                        int.TryParse(settingsEl.Element("MainFormTop")?.Value, out var top)
                            ? new Point(left, top)
                            : null;
                    var maximized = bool.TryParse(settingsEl.Element("MainFormMaximized")?.Value, out var max) && max;

                    config.Window = new WindowPlacement(new Size(w, h), location, maximized);
                }
            }

            config.Groups = GroupManager.LoadGroupDetails(root);

            var appsEl = root.Element("Applications");
            if (appsEl != null)
            {
                foreach (var el in appsEl.Elements("Application"))
                    config.Apps.Add(ParseApp(el));
            }

            var systemsEl = root.Element("Systems");
            if (systemsEl != null)
            {
                config.Pcs = new List<PcInfo>();
                foreach (var pcEl in systemsEl.Elements("PC"))
                {
                    var id = pcEl.Element("Id")?.Value;
                    var name = pcEl.Element("Name")?.Value ?? "";
                    var ip = pcEl.Element("IP")?.Value ?? "";
                    var enabled = !bool.TryParse(pcEl.Element("Enabled")?.Value, out var en) || en;
                    if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(ip))
                    {
                        config.Pcs.Add(new PcInfo
                        {
                            Id = string.IsNullOrWhiteSpace(id) ? Guid.NewGuid().ToString() : id,
                            Name = name,
                            IP = ip,
                            Enabled = enabled
                        });
                    }
                }
            }

            return config;
        }

        private static ApplicationDetails ParseApp(XElement el)
        {
            // Old files have a single <GroupName>; newer ones a <Groups> list. Support both.
            var groupNames = new List<string>();
            var oldGroupName = el.Element("GroupName")?.Value;
            if (!string.IsNullOrWhiteSpace(oldGroupName))
                groupNames.Add(oldGroupName);

            var groupsEl = el.Element("Groups");
            if (groupsEl != null)
            {
                foreach (var g in groupsEl.Elements("Group"))
                {
                    var name = g.Value;
                    if (!string.IsNullOrWhiteSpace(name) && !groupNames.Contains(name, StringComparer.OrdinalIgnoreCase))
                        groupNames.Add(name);
                }
            }

            var rawId = el.Element("Id")?.Value;
            return new ApplicationDetails
            {
                Id = string.IsNullOrWhiteSpace(rawId) ? Guid.NewGuid().ToString() : rawId,
                Name = el.Element("Name")?.Value ?? "",
                ProcessName = el.Element("ProcessName")?.Value ?? "",
                RestartPath = el.Element("RestartPath")?.Value,
                ClientIP = el.Element("ClientIP")?.Value,
                AutoStart = bool.TryParse(el.Element("AutoStart")?.Value, out var autoStart) && autoStart,
                AutoStartDelayInSeconds = int.TryParse(el.Element("AutoStartDelayInSeconds")?.Value, out var delay) ? delay : 0,
                NoWarn = bool.TryParse(el.Element("NoWarn")?.Value, out var noWarn) && noWarn,
                StartMinimized = bool.TryParse(el.Element("StartMinimized")?.Value, out var sm) && sm,
                GroupName = oldGroupName ?? "",
                GroupNames = groupNames,
                Enabled = !bool.TryParse(el.Element("Enabled")?.Value, out var enabled) || enabled
            };
        }

        /// <summary>
        /// Optional legacy Settings.xml that can override AppPort, BaseFontSize and the stop timeout.
        /// </summary>
        public static void ApplyLegacySettingsFile(string path, AppSettings settings, ref int timeoutMs)
        {
            if (!File.Exists(path)) return;
            var root = XDocument.Load(path).Root;
            if (root == null) return;

            settings.AppPort = int.TryParse(root.Element("AppPort")?.Value, out var appPort) ? appPort : settings.AppPort;
            settings.BaseFontSize = float.TryParse(root.Element("BaseFontSize")?.Value, out var font) ? font : settings.BaseFontSize;
            timeoutMs = int.TryParse(root.Element("TimeoutMs")?.Value, out var t) ? t : timeoutMs;
        }

        /// <summary>
        /// Writes the config. The file is written to a temp file first and then moved over the
        /// original, so a crash mid-write cannot leave a half-written applications.xml.
        /// </summary>
        public static void Save(
            string path,
            AppSettings settings,
            WindowPlacement window,
            IEnumerable<GroupDetails> groups,
            IEnumerable<ApplicationDetails> apps,
            IEnumerable<PcInfo> pcs)
        {
            var doc = new XDocument(
                new XElement("Root",
                    new XElement("Settings",
                        new XElement("AppPort", settings.AppPort),
                        new XElement("WebPort", settings.WebPort),
                        new XElement("BaseFontSize", settings.BaseFontSize),
                        new XElement("AutoStartWithWindows", settings.AutoStartWithWindows),
                        new XElement("StartMinimized", settings.StartMinimized),
                        new XElement("CheckForUpdatesOnStart", settings.CheckForUpdatesOnStart),
                        new XElement("Schema", settings.Schema),
                        new XElement("MainFormWidth", window.ClientSize.Width),
                        new XElement("MainFormHeight", window.ClientSize.Height),
                        window.Location is Point location
                            ? new[] { new XElement("MainFormLeft", location.X), new XElement("MainFormTop", location.Y) }
                            : null,
                        new XElement("MainFormMaximized", window.Maximized)
                    ),
                    new XElement("Groups",
                        groups.Select(g =>
                        {
                            var groupElem = new XElement("Group", new XAttribute("Name", g.Name));
                            if (g.DontWarn)
                                groupElem.Add(new XAttribute("DontWarn", "true"));
                            return groupElem;
                        })
                    ),
                    new XElement("Applications", apps.Select(ToElement)),
                    new XElement("Systems",
                        pcs.Select(pc =>
                            new XElement("PC",
                                new XElement("Id", pc.Id),
                                new XElement("Name", pc.Name),
                                new XElement("IP", pc.IP),
                                new XElement("Enabled", pc.Enabled)
                            )
                        )
                    )
                )
            );

            var tmp = path + ".tmp";
            doc.Save(tmp);
            File.Move(tmp, path, overwrite: true);
        }

        private static XElement ToElement(ApplicationDetails app)
        {
            var x = new XElement("Application",
                new XElement("Id", app.Id),
                new XElement("Name", app.Name),
                new XElement("ProcessName", app.ProcessName),
                new XElement("RestartPath", app.RestartPath),
                // ClientIP is kept until the RemoteAppReference for this app has a resolved
                // RemoteAppId (remote PC UUID confirmed). After that the app is removed from
                // the app list entirely and lives only in remote-apps.xml.
                new XElement("ClientIP", app.ClientIP ?? ""),
                new XElement("AutoStart", app.AutoStart),
                new XElement("AutoStartDelayInSeconds", app.AutoStartDelayInSeconds),
                new XElement("NoWarn", app.NoWarn),
                new XElement("StartMinimized", app.StartMinimized),
                new XElement("Enabled", app.Enabled)
            );

            if (app.GroupNames != null && app.GroupNames.Any())
            {
                var groupsElement = new XElement("Groups");
                foreach (var groupName in app.GroupNames.Where(g => !string.IsNullOrWhiteSpace(g)))
                    groupsElement.Add(new XElement("Group", groupName));
                x.Add(groupsElement);
            }
            else if (!string.IsNullOrWhiteSpace(app.GroupName))
            {
                // Fallback to old single GroupName for backward compatibility
                x.Add(new XElement("GroupName", app.GroupName));
            }

            return x;
        }
    }
}
