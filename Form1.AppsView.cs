using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Xml.Linq;
using static AppRestarter.AppStatusManager;

namespace AppRestarter
{
    public partial class Form1
    {

        private static string getSettingsXMLConfigPath()
        {
            string exePath = Application.ExecutablePath;
            string directory = System.IO.Path.GetDirectoryName(exePath);

            return System.IO.Path.Combine(directory, "Settings.xml");
        }

        private void LoadApplicationsFromXml()
        {
            try
            {
                string configPath = getXMLConfigPath();
                string settingsPath = getSettingsXMLConfigPath();

                if (!System.IO.File.Exists(configPath))
                {
                    AddToLog("Applications.xml not found. Will create new XML");
                    return;
                }

                var doc = XDocument.Load(configPath);
                var root = doc.Root;
                if (root == null)
                {
                    AddToLog("Applications.xml is empty or invalid.");
                    return;
                }

                _apps.Clear();

                var applicationsElement = root.Element("Applications");
                if (applicationsElement != null)
                {
                    foreach (XElement applicationElement in applicationsElement.Elements("Application"))
                    {
                        // Load groups - support both old single GroupName and new multiple Groups
                        var groupNames = new List<string>();

                        // Check for old single GroupName element (backward compatibility)
                        var oldGroupName = applicationElement.Element("GroupName")?.Value;
                        if (!string.IsNullOrWhiteSpace(oldGroupName))
                        {
                            groupNames.Add(oldGroupName);
                        }

                        // Check for new Groups element with multiple Group children
                        var groupsElement = applicationElement.Element("Groups");
                        if (groupsElement != null)
                        {
                            foreach (var groupEl in groupsElement.Elements("Group"))
                            {
                                var groupName = groupEl.Value;
                                if (!string.IsNullOrWhiteSpace(groupName) && 
                                    !groupNames.Contains(groupName, StringComparer.OrdinalIgnoreCase))
                                {
                                    groupNames.Add(groupName);
                                }
                            }
                        }

                        var rawId = applicationElement.Element("Id")?.Value;
                        ApplicationDetails app = new ApplicationDetails
                        {
                            Id = string.IsNullOrWhiteSpace(rawId) ? Guid.NewGuid().ToString() : rawId,
                            Name = applicationElement.Element("Name")?.Value ?? "",
                            ProcessName = applicationElement.Element("ProcessName")?.Value ?? "",
                            RestartPath = applicationElement.Element("RestartPath")?.Value,
                            // ClientIP kept for migration: MigrateRemoteApps() will move these to remote-apps.xml
                            ClientIP = applicationElement.Element("ClientIP")?.Value,
                            AutoStart = bool.TryParse(applicationElement.Element("AutoStart")?.Value, out var autoStart) && autoStart,
                            AutoStartDelayInSeconds = int.TryParse(applicationElement.Element("AutoStartDelayInSeconds")?.Value, out var delay) ? delay : 0,
                            NoWarn = bool.TryParse(applicationElement.Element("NoWarn")?.Value, out var noWarn) && noWarn,
                            StartMinimized = bool.TryParse(applicationElement.Element("StartMinimized")?.Value, out var startMinimized) && startMinimized,
                            GroupName = oldGroupName ?? "", // Keep for backward compatibility
                            GroupNames = groupNames,
                            Enabled = bool.TryParse(applicationElement.Element("Enabled")?.Value, out var enabled) ? enabled : true
                        };

                        _apps.Add(app);
                    }
                }

                _groups = GroupManager.LoadGroupDetails(root);

                if (System.IO.File.Exists(settingsPath))
                {
                    var settingsDoc = XDocument.Load(settingsPath);
                    var settingsRoot = settingsDoc.Root;
                    if (settingsRoot != null)
                    {
                        _settings.AppPort = int.TryParse(settingsRoot.Element("AppPort")?.Value, out var appPort) ? appPort : _settings.AppPort;
                        _settings.BaseFontSize = float.TryParse(settingsRoot.Element("BaseFontSize")?.Value, out var baseFontSize) ? baseFontSize : _settings.BaseFontSize;
                        _timeout = int.TryParse(settingsRoot.Element("TimeoutMs")?.Value, out var timeoutMs) ? timeoutMs : _timeout;
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading applications from XML: " + ex.Message);
            }
        }

        // ---------- CARD STYLE HELPERS (APPS) ----------

        private static readonly Color CardNormalBack = Color.FromArgb(31, 41, 55); // #1f2937
        private static readonly Color CardHoverBack = Color.FromArgb(51, 65, 85); // #334155

        private void StyleGroupPanel(Panel panel)
        {
            panel.BackColor = Color.FromArgb(15, 23, 42);
            panel.ForeColor = Color.FromArgb(229, 231, 235);
            panel.Padding = new Padding(5, 8, 5, 12);
            panel.Margin = new Padding(0, 8, 0, 4);      // no horizontal margin -> no horiz scroll
            panel.BorderStyle = BorderStyle.FixedSingle;

            int fullWidth = Math.Max(100, AppFlowLayoutPanel.ClientSize.Width - 4);
            panel.AutoSize = false;
            panel.AutoSizeMode = AutoSizeMode.GrowOnly;
            panel.MinimumSize = new Size(fullWidth, 0);
            panel.MaximumSize = new Size(fullWidth, int.MaxValue);
            panel.Width = fullWidth;
        }

        private void StyleAppCardPanel(Panel panel)
        {
            // Scale card size based on font size
            float fontScale = FontManager.BaseFontSize / 9.0f; // 9.0 is base size
            int scaledWidth = (int)(200 * Math.Max(1.0f, fontScale));
            int scaledHeight = (int)(42 * Math.Max(1.0f, fontScale));

            panel.BackColor = CardNormalBack;
            panel.ForeColor = Color.FromArgb(229, 231, 235);
            panel.Padding = new Padding(6, 3, 6, 3);
            panel.Margin = new Padding(6);
            panel.Width = scaledWidth;
            panel.Height = scaledHeight;
            panel.Cursor = Cursors.Hand;
            panel.BorderStyle = BorderStyle.FixedSingle;
        }

        private void AttachCardHover(Panel card, params Control[] children)
        {
            void HandleEnter(object _, EventArgs __)
            {
                card.BackColor = CardHoverBack;
            }

            void HandleLeave(object _, EventArgs __)
            {
                var pos = card.PointToClient(Cursor.Position);
                if (!card.ClientRectangle.Contains(pos))
                {
                    card.BackColor = CardNormalBack;
                }
            }

            var all = new List<Control> { card };
            all.AddRange(children);
            foreach (var c in all)
            {
                c.MouseEnter += HandleEnter;
                c.MouseLeave += HandleLeave;
            }
        }

        private string GetClientLabel(string clientIP)
        {
            if (string.IsNullOrWhiteSpace(clientIP))
                return "Local";

            var match = _pcs.FirstOrDefault(p => p.IP == clientIP);
            return match != null ? match.Name : clientIP;
        }

        /// <summary>
        /// Called from Form1.AppFlowLayoutPanel_Resize.
        /// We simply rebuild the view to keep widths fluid and avoid horizontal scroll.
        /// </summary>
        private void AdjustGroupPanelWidths()
        {
            if (_currentView == ViewMode.Apps)
            {
                UpdateAppList();
            }
        }

        // ---------- VIEW: APPS ----------

        private void ShowAppsView()
        {
            _currentView = ViewMode.Apps;
            btnAddApp.Text = "Add New App";
            HighlightNavButton(btnNavApps);

            UpdateAppList();

            // Status polling + UI updates are managed by AppStatusManager
            _statusManager.EnsureTimerStarted();
            _statusManager.Refresh();
        }

        private void UpdateAppList()
        {
            if (_currentView != ViewMode.Apps)
                return;

            AppFlowLayoutPanel.SuspendLayout();
            AppFlowLayoutPanel.Controls.Clear();
            AppFlowLayoutPanel.FlowDirection = FlowDirection.TopDown;
            AppFlowLayoutPanel.WrapContents = false;
            AppFlowLayoutPanel.AutoScroll = true;

            if (_apps.Count == 0)
            {
                var empty = new Label
                {
                    AutoSize = true,
                    ForeColor = Color.FromArgb(148, 163, 184),
                    Margin = new Padding(8),
                    Text = "No applications configured yet. Click 'Add New App' to get started."
                };
                AppFlowLayoutPanel.Controls.Add(empty);
            }
            else
            {
                RenderGroupsAndApps();
            }

            AppFlowLayoutPanel.ResumeLayout();

            // Immediately kick off a status refresh whenever the list is rebuilt
            _statusManager.Refresh();
        }

        private void RenderGroupsAndApps()
        {
            _statusManager.ClearIndicators();

            var ungroupedApps = _apps
                .Where(a => (a.GroupNames == null || !a.GroupNames.Any()) && 
                           string.IsNullOrWhiteSpace(a.GroupName))
                .ToList();

            var namedGroups = _groups
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var orderedGroupNames = new List<string>();
            if (ungroupedApps.Any())
                orderedGroupNames.Add("Ungrouped Apps");
            orderedGroupNames.AddRange(namedGroups.Select(g => g.Name));

            foreach (var groupName in orderedGroupNames)
            {
                List<ApplicationDetails> appsInGroup;
                string headerTitle;
                GroupDetails groupDetails = null;

                if (groupName == "Ungrouped Apps")
                {
                    appsInGroup = ungroupedApps;
                    headerTitle = "Ungrouped";
                    if (appsInGroup.Count == 0)
                        continue;
                }
                else
                {
                    appsInGroup = _apps
                        .Where(a => (a.GroupNames != null && 
                                   a.GroupNames.Contains(groupName, StringComparer.OrdinalIgnoreCase)) ||
                                   string.Equals(a.GroupName, groupName, StringComparison.OrdinalIgnoreCase))
                        .ToList();

                    headerTitle = groupName;
                    if (!appsInGroup.Any())
                        continue;

                    headerTitle = groupName;
                    groupDetails = namedGroups.FirstOrDefault(g => 
                        g.Name.Equals(groupName, StringComparison.OrdinalIgnoreCase));
                }

                var groupPanel = new Panel();
                StyleGroupPanel(groupPanel);
                int padLeft = groupPanel.Padding.Left;
                int padRight = groupPanel.Padding.Right;
                int padTop = groupPanel.Padding.Top;

                int innerWidth = groupPanel.ClientSize.Width - padLeft - padRight;
                if (innerWidth < 220) innerWidth = 220;

                // ---------- Header row (TOP) ----------
                var headerPanel = new Panel
                {
                    BackColor = Color.Transparent,
                    Location = new Point(padLeft, padTop),
                    Size = new Size(innerWidth, 30),
                };
                headerPanel.Location = new Point(-5, 0);
                var boldFont = FontManager.GetFont(1.0f, FontStyle.Bold);
                var regularFont = FontManager.GetFont(1.0f, FontStyle.Regular);

                var btnRestartGroup = new Button
                {
                    Text = $"Restart {headerTitle} Apps",
                    AutoSize = true,
                    Font = regularFont,
                    BackColor = Color.FromArgb(15, 89, 117), // Restart button Color
                    ForeColor = Color.FromArgb(250, 250, 250),
                    FlatStyle = FlatStyle.Flat,
                    MinimumSize = new Size(98, 23)
                };
                btnRestartGroup.FlatAppearance.BorderSize = 0;
                headerPanel.Controls.Add(btnRestartGroup);

                btnRestartGroup.Click += async (s, e) =>
                {
                    // Check DontWarn setting for the group
                    bool shouldWarn = groupDetails?.DontWarn != true;

                    if (shouldWarn)
                    {
                        var confirmMsg = groupName == "Ungrouped Apps"
                            ? $"Restart all {appsInGroup.Count} ungrouped app(s)?"
                            : $"Restart all {appsInGroup.Count} app(s) in group \"{groupName}\"?";
                        var dr = MessageBox.Show(confirmMsg, "Restart group",
                            MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                        if (dr != DialogResult.Yes) return;
                    }

                    foreach (var app in appsInGroup)
                    {
                        if (!app.Enabled) continue;

                        if (!string.IsNullOrEmpty(app.ClientIP))
                            await HandleRemoteClientAppClickAsync(app, start: true, stop: true, skipConfirm: true);
                        else
                            await HandleAppButtonClickAsync(app, start: true, stop: true, skipConfirm: true);
                    }
                };
                btnRestartGroup.MouseUp += (s, e) =>
                {
                    if (e.Button != MouseButtons.Right) return;
                    var menu = new ContextMenuStrip();

                    menu.Items.Add("Stop group").Click += async (ms, me) =>
                    {
                        // Check DontWarn setting for the group
                        bool shouldWarn = groupDetails?.DontWarn != true;

                        if (shouldWarn)
                        {
                            var confirmMsg = groupName == "Ungrouped Apps"
                                ? $"Stop all {appsInGroup.Count} ungrouped app(s)?"
                                : $"Stop all {appsInGroup.Count} app(s) in group \"{groupName}\"?";
                            var dr = MessageBox.Show(confirmMsg, "Stop group",
                                MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            if (dr != DialogResult.Yes) return;
                        }

                        foreach (var app in appsInGroup)
                        {
                            if (!app.Enabled) continue;

                            if (!string.IsNullOrEmpty(app.ClientIP))
                                await HandleRemoteClientAppClickAsync(app, start: false, stop: true, skipConfirm: true);
                            else
                                await HandleAppButtonClickAsync(app, start: false, stop: true, skipConfirm: true);
                        }
                    };

                    // Add Edit option for named groups (not for Ungrouped Apps)
                    if (groupName != "Ungrouped Apps" && groupDetails != null)
                    {
                        menu.Items.Add("Edit group").Click += (ms, me) =>
                        {
                            var editForm = new EditGroupForm(groupDetails, _groups);
                            if (editForm.ShowDialog() == DialogResult.OK)
                            {
                                var doc = XDocument.Load(getXMLConfigPath());
                                var root = doc.Root;
                                if (root != null)
                                {
                                    GroupManager.UpdateGroup(root, groupName, editForm.GroupDetails);
                                    doc.Save(getXMLConfigPath());
                                    LoadApplicationsFromXml();
                                    UpdateAppList();
                                }
                            }
                        };
                    }

                    menu.Show(Cursor.Position);
                };
                groupPanel.Controls.Add(headerPanel);
                // ---------- Inner flow for cards (MULTI-ROW) ----------

                var innerFlow = new FlowLayoutPanel
                {
                    FlowDirection = FlowDirection.LeftToRight,
                    WrapContents = true,
                    AutoScroll = false,
                    BackColor = Color.Transparent,
                    Margin = new Padding(0),
                    Padding = new Padding(0),
                    Location = new Point(padLeft, headerPanel.Bottom + 6),
                    Size = new Size(innerWidth, 10) // height updated after layout
                };

                // ---------- Apps (cards) row(s) ----------
                innerFlow.Size = new Size(innerWidth, 0);
                innerFlow.Location = new Point(padLeft, headerPanel.Bottom + 4);

                // foreach (var app in appsInGroup.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase))
                foreach (var app in appsInGroup)
                {
                    int index = _apps.IndexOf(app);
                    if (index < 0) continue;

                    if (groupName == "Ungrouped Apps")
                    {
                        // Skip if app has any groups assigned
                        if (!string.IsNullOrWhiteSpace(app.GroupName) || 
                            (app.GroupNames != null && app.GroupNames.Any()))
                            continue;
                    }
                    else
                    {
                        // Skip if app is not in this group
                        bool inGroup = (app.GroupNames != null && 
                                       app.GroupNames.Contains(groupName, StringComparer.OrdinalIgnoreCase)) ||
                                       string.Equals(app.GroupName, groupName, StringComparison.OrdinalIgnoreCase);
                        if (!inGroup)
                            continue;
                    }

                    var appCard = new Panel();
                    StyleAppCardPanel(appCard);

                    var clientLabel = GetClientLabel(app.ClientIP);
                    var metaText = !string.IsNullOrWhiteSpace(app.ProcessName)
                        ? $"{app.ProcessName} · {clientLabel}"
                        : clientLabel;

                    // Larger app name, smaller metadata
                    var nameFont = FontManager.GetFont(1.0f, FontStyle.Regular);  // Base size for app name
                    var metaFont = FontManager.GetFont(0.75f, FontStyle.Regular); // 25% smaller for PC/process info

                    // App Name Style - larger and prominent
                    var lblName = new Label
                    {
                        AutoSize = false,
                        Text = string.IsNullOrWhiteSpace(app.Name) ? "(no name)" : app.Name,
                        Font = nameFont,
                        ForeColor = app.Enabled ? Color.FromArgb(243, 244, 246) : Color.FromArgb(100, 116, 139),
                        Location = new Point(6, 4),
                        Size = new Size(appCard.Width - 30, nameFont.Height + 2),
                        AutoEllipsis = true
                    };

                    // PC/Process Name Style - smaller and subdued (at bottom)
                    var lblMeta2 = new Label
                    {
                        AutoSize = true,
                        Text = metaText,
                        Font = metaFont,
                        ForeColor = app.Enabled ? Color.FromArgb(148, 163, 184) : Color.FromArgb(71, 85, 105),
                        MaximumSize = new Size(appCard.Width - 30, 0),
                        AutoEllipsis = true
                    };

                    // Position meta label at bottom explicitly
                    lblMeta2.Location = new Point(8, appCard.Height - lblMeta2.PreferredHeight - 8);

                    // Status indicator (small colored dot) - scales with font
                    float dotScale = FontManager.BaseFontSize / 9.0f;
                    int dotSize = (int)(18 * Math.Max(1.0f, dotScale));
                    var statusLabel = new Label
                    {
                        AutoSize = false,
                        Text = "●",
                        Font = FontManager.GetFont(1.0f, FontStyle.Bold),
                        ForeColor = AppStatusManager.StatusGray,
                        Size = new Size(dotSize, dotSize),
                        TextAlign = ContentAlignment.MiddleCenter,
                        Location = new Point(appCard.Width - dotSize, (appCard.Height) - (dotSize) - 4)
                    };

                    // If we already know the last state of this app, keep that color when rebuilding the UI
                    if (_statusManager.TryGetLastState(app, out var lastStateForApp))
                    {
                        Color initialColor = AppStatusManager.StatusGray;
                        switch (lastStateForApp)
                        {
                            case AppRunVisualState.Running:
                                initialColor = AppStatusManager.StatusGreen;
                                break;
                            case AppRunVisualState.UnexpectedlyStopped:
                                initialColor = AppStatusManager.StatusRed;
                                break;
                            case AppRunVisualState.AutoStartPending:
                                initialColor = AppStatusManager.StatusOrange;
                                break;
                            case AppRunVisualState.Stopped:
                                initialColor = AppStatusManager.StatusGray;
                                break;
                        }
                        statusLabel.ForeColor = !app.Enabled ? AppStatusManager.StatusGray : initialColor;
                    }

                    appCard.Controls.Add(statusLabel);
                    appCard.Controls.Add(lblMeta2);
                    appCard.Controls.Add(lblName);

                    if (app.Enabled)
                    {
                        _statusManager.RegisterIndicator(app, statusLabel);
                    }

                    // Context menu for stop/edit
                    var ctxMenu = new ContextMenuStrip();


                    ctxMenu.Items.Add("Stop").Click += (ms, me) => StopApp(index);

                    ctxMenu.Items.Add(new ToolStripSeparator());
                    ctxMenu.Items.Add("Edit").Click += (ms, me) => EditApp(index);
                    // Move up to sort
                    ctxMenu.Items.Add("Move to first").Click += (ms, me) => MoveAppWithinGroup(app, appsInGroup, 0);
                    ctxMenu.Items.Add("Move up").Click += (ms, me) => MoveAppWithinGroup(app, appsInGroup, -1);
                    ctxMenu.Items.Add("Move down").Click += (ms, me) => MoveAppWithinGroup(app, appsInGroup, 1);
                    ctxMenu.Items.Add(new ToolStripSeparator());
                    string enableDisableText = app.Enabled ? "Disable" : "Enable";
                    ctxMenu.Items.Add(enableDisableText).Click += (ms, me) => ToggleAppEnabled(index);

                    appCard.ContextMenuStrip = ctxMenu;
                    lblName.ContextMenuStrip = ctxMenu;
                    lblMeta2.ContextMenuStrip = ctxMenu;
                    statusLabel.ContextMenuStrip = ctxMenu;

                    // Hover on full card (panel + labels + status)
                    if (app.Enabled)
                    {
                        AttachCardHover(appCard, lblName, lblMeta2, statusLabel);
                    }
                    else
                    {
                        appCard.BackColor = Color.FromArgb(15, 23, 42); // Dimmed background
                        appCard.Cursor = Cursors.Default;
                    }

                    // Left-click anywhere on the card => restart
                    void AttachClick(Control c)
                    {
                        c.Click += async (s, e) =>
                        {
                            if (!app.Enabled) return;

                            if (!string.IsNullOrEmpty(app.ClientIP))
                                await HandleRemoteClientAppClickAsync(app, start: true, stop: true, skipConfirm: false);
                            else
                                _ = HandleAppButtonClickAsync(app, start: true, stop: true, skipConfirm: false);
                        };
                    }

                    AttachClick(appCard);
                    AttachClick(lblName);
                    AttachClick(lblMeta2);
                    AttachClick(statusLabel);

                    innerFlow.Controls.Add(appCard);
                }

                innerFlow.PerformLayout();

                int maxBottom = 0;
                foreach (Control child in innerFlow.Controls)
                {
                    if (child.Bottom > maxBottom)
                        maxBottom = child.Bottom;
                }

                innerFlow.Height = maxBottom + 4;

                groupPanel.Controls.Add(innerFlow);

                int totalHeight =
                    groupPanel.Padding.Top +
                    headerPanel.Height +
                    6 +
                    innerFlow.Height +
                    groupPanel.Padding.Bottom;

                groupPanel.Height = totalHeight;

                AppFlowLayoutPanel.Controls.Add(groupPanel);
            }

            _statusManager.Refresh();
        }

        // MOVE (group-aware): moves relative to the neighbouring app in the same displayed group,
        // not the neighbouring entry in the global list (which may belong to another group).
        private void MoveAppWithinGroup(ApplicationDetails app, List<ApplicationDetails> groupApps, int direction)
        {
            try
            {
                var pos = groupApps.IndexOf(app);
                if (pos < 0) return;

                ApplicationDetails target;
                bool placeBefore;
                if (direction < 0)          // up
                {
                    if (pos == 0) return;
                    target = groupApps[pos - 1];
                    placeBefore = true;
                }
                else if (direction > 0)     // down
                {
                    if (pos == groupApps.Count - 1) return;
                    target = groupApps[pos + 1];
                    placeBefore = false;
                }
                else                        // first
                {
                    if (pos == 0) return;
                    target = groupApps[0];
                    placeBefore = true;
                }

                _apps.Remove(app);
                var targetIndex = _apps.IndexOf(target);
                _apps.Insert(placeBefore ? targetIndex : targetIndex + 1, app);

                SaveApplicationsToXml();
                UpdateAppList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error moving app: " + ex.Message);
            }
        }

        // ---------- APPS: EDIT / STOP / AUTO-START / GROUPS ----------

        private void ToggleAppEnabled(int index)
        {
            try
            {
                if (index < 0 || index >= _apps.Count)
                    return;

                _apps[index].Enabled = !_apps[index].Enabled;
                SaveApplicationsToXml();
                UpdateAppList();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error toggling app state: " + ex.Message);
            }
        }

        private void EditApp(int index)
        {
            var existing = _apps[index];
            using var editForm = new AddAppForm(
                existing,
                index,
                getGroups: () => _groups.Select(g => g.Name).ToList(),
                manageGroups: ManageGroups,
                pcs: new List<PcInfo>(_pcs)
            );
            if (editForm.ShowDialog() == DialogResult.OK)
            {
                if (editForm.DeleteRequested)
                    _apps.RemoveAt(index);
                else
                    _apps[index] = editForm.AppData;

                SaveApplicationsToXml();
                UpdateAppList();
            }
        }

        private void StopApp(int index)
        {
            var existing = _apps[index];
            if (!string.IsNullOrEmpty(existing.ClientIP))
                _ = HandleRemoteClientAppClickAsync(existing, start: false, stop: true, skipConfirm: false);
            else
                _ = HandleAppButtonClickAsync(existing, start: false, stop: true, skipConfirm: false);
        }

        private void AutoStartApps()
        {
            foreach (var app in _apps.Where(a => a.AutoStart && a.Enabled))
            {
                AddToLog($"Auto starting {app.Name} in {app.AutoStartDelayInSeconds} seconds");

                Task.Run(async () =>
                {
                    if (app.AutoStartDelayInSeconds > 0)
                        await Task.Delay(app.AutoStartDelayInSeconds * 1000);

                    if (!string.IsNullOrEmpty(app.ClientIP))
                    {
                        Debug.WriteLine($"AutoStart ClientIP {app.Name}");
                        await HandleRemoteClientAppClickAsync(app, start: true, stop: false, skipConfirm: true);
                    }
                    else
                        await HandleAppButtonClickAsync(app, start: true, stop: false, skipConfirm: true);
                });
            }
        }

        private void ManageGroups()
        {
            using var dlg = new GroupsForm(_groups);
            if (dlg.ShowDialog(this) != DialogResult.OK)
                return;

            var newGroupNames = dlg.Groups
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var oldGroupNames = _groups.Select(g => g.Name).ToList();
            var removed = Enumerable.Except(oldGroupNames, newGroupNames, StringComparer.OrdinalIgnoreCase).ToList();
            var added = Enumerable.Except(newGroupNames, oldGroupNames, StringComparer.OrdinalIgnoreCase).ToList();

            if (removed.Count == 1 && added.Count == 1)
            {
                string oldName = removed[0];
                string newName = added[0];
                foreach (var app in _apps)
                {
                    // Update old single GroupName for backward compatibility
                    if (!string.IsNullOrEmpty(app.GroupName) &&
                        app.GroupName.Equals(oldName, StringComparison.OrdinalIgnoreCase))
                    {
                        app.GroupName = newName;
                    }

                    // Update in GroupNames list
                    if (app.GroupNames != null)
                    {
                        for (int i = 0; i < app.GroupNames.Count; i++)
                        {
                            if (app.GroupNames[i].Equals(oldName, StringComparison.OrdinalIgnoreCase))
                            {
                                app.GroupNames[i] = newName;
                            }
                        }
                    }
                }

                // Update group details preserving DontWarn setting
                var existingGroup = _groups.FirstOrDefault(g => 
                    g.Name.Equals(oldName, StringComparison.OrdinalIgnoreCase));
                _groups.Remove(existingGroup);
                _groups.Add(new GroupDetails 
                { 
                    Name = newName, 
                    DontWarn = existingGroup?.DontWarn ?? false 
                });
            }
            else
            {
                // Handle additions and removals
                var valid = new HashSet<string>(newGroupNames, StringComparer.OrdinalIgnoreCase);
                foreach (var app in _apps)
                {
                    // Clean up old single GroupName
                    if (!string.IsNullOrEmpty(app.GroupName) && !valid.Contains(app.GroupName))
                        app.GroupName = null;

                    // Clean up GroupNames list
                    if (app.GroupNames != null)
                    {
                        app.GroupNames.RemoveAll(g => !valid.Contains(g));
                    }
                }

                // Update _groups to match new list, preserving existing DontWarn settings
                var newGroups = new List<GroupDetails>();
                foreach (var name in newGroupNames)
                {
                    var existing = _groups.FirstOrDefault(g => 
                        g.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
                    newGroups.Add(new GroupDetails 
                    { 
                        Name = name, 
                        DontWarn = existing?.DontWarn ?? false 
                    });
                }
                _groups = newGroups;
            }

            SaveApplicationsToXml();
            if (_currentView == ViewMode.Apps)
                UpdateAppList();
        }

        // ---------- APP (LOCAL) START/STOP LOGIC ----------

        private async Task HandleAppButtonClickAsync(ApplicationDetails app, bool start, bool stop, bool skipConfirm)
        {
            // Route remote apps to the remote handler
            if (!string.IsNullOrEmpty(app.ClientIP))
            {
                await HandleRemoteClientAppClickAsync(app, start, stop, skipConfirm);
                return;
            }

            DialogResult? confirmResult = null;
            string actionName = "restart";
            if (stop && !start)
            {
                actionName = "stop";
                _statusManager.MarkStopInitiatedByUs(app);
            }

            else if (!stop && start)
            {
                actionName = "start";
                _statusManager.MarkStartInitiatedByUs(app);
            }

            if (!skipConfirm && !app.NoWarn)
            {
                if (InvokeRequired)
                {
                    confirmResult = (DialogResult)await Task.Run(() =>
                        this.Invoke(new Func<DialogResult>(() =>
                            MessageBox.Show(
                                $"Are you sure you want to {actionName} {app.Name}\n from: {app.RestartPath}",
                                "Restart App",
                                MessageBoxButtons.YesNo))));
                }
                else
                {
                    confirmResult = MessageBox.Show(
                        $"Are you sure you want to {actionName} {app.Name}\n from: {app.RestartPath}",
                        "Restart App",
                        MessageBoxButtons.YesNo);
                }
            }

            bool proceed = skipConfirm || app.NoWarn || confirmResult == DialogResult.Yes;
            if (!proceed)
            {
                return;
            }

            int stopped = 0;
            if (stop)
            {
                stopped = await ProcessTerminator.StopAsync(app, AddToLog, timeoutMs: _timeout);
                _statusManager.MarkStopInitiatedByUs(app);
            }

            if (start && stopped > 0)
            {
                await Task.Delay(2000);
            }

            try
            {
                var isAppRunning = ProcessTerminator.IsRunning(app);

                if (stop && !start)
                {
                    AddToLog($"Stopped {stopped} instance(s).");
                    return;
                }

                if (!start && !stop)
                {
                    AddToLog($"No start/stop action for {app.Name} requested.");
                    return;
                }

                if (!start && isAppRunning)
                {
                    AddToLog($"{app.Name} is already running.");
                    return;
                }

                if (start && !string.IsNullOrWhiteSpace(app.RestartPath) && !isAppRunning)
                {
                    AddToLog($"Starting {app.Name}");
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = app.RestartPath,
                        WorkingDirectory = System.IO.Path.GetDirectoryName(app.RestartPath),
                        UseShellExecute = true,
                    };

                    if (app.StartMinimized)
                        startInfo.WindowStyle = ProcessWindowStyle.Minimized;

                    var process = Process.Start(startInfo);

                    if (app.StartMinimized)
                    {
                        _ = Task.Run(() =>
                        {
                            if (process != null)
                            {
                                process.WaitForInputIdle();
                                System.Threading.Thread.Sleep(2000);
                                if (process.MainWindowHandle != IntPtr.Zero &&
                                    WinApiHelper.IsWindowVisible(process.MainWindowHandle))
                                {
                                    WinApiHelper.ShowWindow(process.MainWindowHandle, WinApiHelper.SW_MINIMIZE);
                                }
                                AddToLog($"Started {app.Name} minimized.");
                            }
                        });
                    }
                    else
                    {
                        AddToLog($"Started {app.Name}");
                    }

                    Debug.WriteLine($"Started {app.Name}");
                    _statusManager.MarkStartInitiatedByUs(app);

                }
            }
            catch (Exception ex)
            {
                AddToLog($"Error starting {app.ProcessName} {ex.Message}");
                Debug.WriteLine($"Error starting {app.ProcessName} {ex.Message}");

                if (InvokeRequired)
                {
                    this.Invoke(new Action(() =>
                        MessageBox.Show($"Error starting {app.ProcessName} {ex.Message}")));
                }
                else
                {
                    MessageBox.Show($"Error starting {app.ProcessName} {ex.Message}");
                }
            }

            _statusManager.Refresh();
        }

        private async Task HandleRemoteClientAppClickAsync(ApplicationDetails applicationDetails, bool start, bool stop, bool skipConfirm)
        {
            try
            {
                DialogResult? confirmResult = null;
                string actionName = "restart";
                if (stop && !start)
                    actionName = "stop";
                else if (!stop && start)
                    actionName = "start";

                if (!skipConfirm && !applicationDetails.NoWarn)
                {
                    confirmResult = MessageBox.Show(
                        $"Are you sure you want to {actionName} {applicationDetails.Name}\nfrom: {applicationDetails.RestartPath}\nfrom IP: {applicationDetails.ClientIP}",
                        "Restart Remote App",
                        MessageBoxButtons.YesNo);
                }

                bool proceed = skipConfirm || applicationDetails.NoWarn || confirmResult == DialogResult.Yes;
                if (!proceed)
                {
                    return;
                }

                AddToLog($"Sending Remote App Request {applicationDetails.Name} on {applicationDetails.ClientIP} to {actionName}");

                if (start && !stop)
                    _statusManager.MarkStartInitiatedByUs(applicationDetails);
                else if (stop && !start)
                    _statusManager.MarkStopInitiatedByUs(applicationDetails);

                using var connectCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                using var client = new TcpClient();
                await client.ConnectAsync(applicationDetails.ClientIP, _settings.AppPort, connectCts.Token);
                client.SendTimeout = 6000;
                using var stream = client.GetStream();

                applicationDetails.StopRequested = stop;
                applicationDetails.StartRequested = start;
                var serializer = new DataContractSerializer(typeof(ApplicationDetails));
                serializer.WriteObject(stream, applicationDetails);
                stream.Flush();

                _statusManager.Refresh();
            }
            catch (Exception ex)
            {
                var msg = $"Error starting {applicationDetails.ProcessName} {ex.Message} \nIP: {applicationDetails.ClientIP}";
                MessageBox.Show(msg);
                AddToLog(msg);
                Debug.WriteLine(msg);
            }
        }

        // ---- Remote App load / save ----

        private void LoadRemoteApps()
        {
            try
            {
                var loaded = RemoteAppManager.LoadRemoteApps();
                _remoteApps.Clear();
                _remoteApps.AddRange(loaded);
                AddToLog($"Loaded {_remoteApps.Count} remote app(s).");

                // Recovery: if a RemoteAppReference has no resolved UUID yet, the remote PC
                // has not been contacted. Re-add it as an ApplicationDetails with ClientIP so the
                // app remains visible and controllable via the existing TCP path until it is fully
                // migrated (i.e. remote PC comes online and RemoteAppId is resolved).
                // This also recovers apps that were prematurely removed from applications.xml
                // before the remote-apps UI (Step 8) was available.
                foreach (var remoteApp in _remoteApps.Where(r => string.IsNullOrEmpty(r.RemoteAppId)))
                {
                    var pc = _pcs.FirstOrDefault(p => p.Id == remoteApp.PcId);
                    if (pc == null) continue;

                    bool alreadyPresent = _apps.Any(a =>
                        string.Equals(a.Name, remoteApp.CachedName, StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(a.ClientIP, pc.IP, StringComparison.OrdinalIgnoreCase));

                    if (!alreadyPresent)
                    {
                        _apps.Add(new ApplicationDetails
                        {
                            Id = remoteApp.Id,
                            Name = remoteApp.CachedName,
                            ProcessName = remoteApp.CachedProcessName ?? "",
                            RestartPath = remoteApp.CachedRestartPath,
                            ClientIP = pc.IP,
                            Enabled = true
                        });
                        AddToLog($"Recovered remote app '{remoteApp.CachedName}' on {pc.Name} into apps list (UUID pending).");
                    }
                }
            }
            catch (Exception ex)
            {
                AddToLog($"Error loading remote apps: {ex.Message}");
                _remoteApps.Clear();
            }
        }

        private void SaveRemoteApps()
        {
            try
            {
                RemoteAppManager.SaveRemoteApps(_remoteApps);
                AddToLog($"Saved {_remoteApps.Count} remote app(s).");
            }
            catch (Exception ex)
            {
                AddToLog($"Error saving remote apps: {ex.Message}");
            }
        }

        // Called on startup and whenever a remote PC comes back online.
        // Fetches /apps, resolves RemoteAppId UUIDs, and refreshes all cached name/path fields.
        internal void TryResolveRemoteAppsForPc(string ip)
        {
            if (string.IsNullOrWhiteSpace(ip)) return;

            var pc = _pcs.FirstOrDefault(p => string.Equals(p.IP, ip, StringComparison.OrdinalIgnoreCase));
            if (pc == null) return;

            var refs = _remoteApps.Where(r => r.PcId == pc.Id).ToList();
            if (refs.Count == 0) return;

            List<RemoteAppDto> liveApps;
            try
            {
                using var client = new System.Net.Http.HttpClient { Timeout = TimeSpan.FromSeconds(5) };
                var json = client.GetStringAsync($"http://{ip}:{_settings.WebPort}/apps").GetAwaiter().GetResult();
                liveApps = System.Text.Json.JsonSerializer.Deserialize<List<RemoteAppDto>>(
                    json, new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            }
            catch (Exception ex)
            {
                AddToLog($"Could not fetch apps from {ip} for cache update: {ex.Message}");
                return;
            }

            if (liveApps == null || liveApps.Count == 0) return;

            // Three indexes: UUID (survives renames) > name > restart path
            var byId   = liveApps.Where(a => !string.IsNullOrWhiteSpace(a.Id))
                                  .ToDictionary(a => a.Id, StringComparer.OrdinalIgnoreCase);
            var byName = liveApps.Where(a => !string.IsNullOrWhiteSpace(a.Name))
                                  .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                                  .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var byPath = liveApps.Where(a => !string.IsNullOrWhiteSpace(a.RestartPath))
                                  .GroupBy(a => a.RestartPath, StringComparer.OrdinalIgnoreCase)
                                  .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            bool anyChange = false;

            foreach (var r in refs)
            {
                RemoteAppDto match = null;
                if (!string.IsNullOrWhiteSpace(r.RemoteAppId) && byId.TryGetValue(r.RemoteAppId, out var m1))
                    match = m1;
                else if (!string.IsNullOrWhiteSpace(r.CachedName) && byName.TryGetValue(r.CachedName, out var m2))
                    match = m2;
                else if (!string.IsNullOrWhiteSpace(r.CachedRestartPath) && byPath.TryGetValue(r.CachedRestartPath, out var m3))
                    match = m3;

                if (match == null) continue;

                // Capture the _apps mirror by ClientIP + OLD name BEFORE overwriting CachedName
                var appEntry = _apps.FirstOrDefault(a =>
                    string.Equals(a.ClientIP, pc.IP, StringComparison.OrdinalIgnoreCase) &&
                    string.Equals(a.Name, r.CachedName, StringComparison.OrdinalIgnoreCase));

                // Resolve UUID if still pending
                if (string.IsNullOrWhiteSpace(r.RemoteAppId) && !string.IsNullOrWhiteSpace(match.Id))
                {
                    r.RemoteAppId = match.Id;
                    anyChange = true;
                }

                // Update cached fields if anything changed
                if (r.CachedName != match.Name ||
                    r.CachedProcessName != match.ProcessName ||
                    r.CachedRestartPath != match.RestartPath)
                {
                    string oldName = r.CachedName;

                    r.CachedName        = match.Name;
                    r.CachedProcessName = match.ProcessName;
                    r.CachedRestartPath = match.RestartPath;
                    r.LastUpdated       = DateTime.UtcNow;
                    anyChange = true;

                    if (appEntry != null)
                    {
                        appEntry.Name        = match.Name;
                        appEntry.ProcessName = match.ProcessName ?? string.Empty;
                        appEntry.RestartPath = match.RestartPath;
                    }

                    // Propagate the rename into any routine steps that reference the old name
                    if (!string.IsNullOrWhiteSpace(oldName) && oldName != match.Name)
                    {
                        bool routineChanged = false;
                        foreach (var routine in _routines)
                        {
                            foreach (var step in routine.Steps)
                            {
                                if (step.Action?.TargetType == Models.TargetType.App &&
                                    string.Equals(step.Action.TargetId, oldName, StringComparison.OrdinalIgnoreCase))
                                {
                                    step.Action.TargetId = match.Name;
                                    routineChanged = true;
                                }
                                foreach (var wc in step.WaitConditions)
                                {
                                    if (string.Equals(wc.AppId, oldName, StringComparison.OrdinalIgnoreCase))
                                    {
                                        wc.AppId = match.Name;
                                        routineChanged = true;
                                    }
                                }
                            }
                        }
                        if (routineChanged)
                            SaveRoutines();
                    }
                }
            }

            if (!anyChange) return;

            SaveRemoteApps();
            SaveApplicationsToXml();
            if (IsHandleCreated)
                BeginInvoke((Action)UpdateAppList);
        }


        // Minimal DTO for /apps JSON response (mirrors WebServer GET /apps shape)
        private class RemoteAppDto
        {
            public string Id          { get; set; }
            public string Name        { get; set; }
            public string ProcessName { get; set; }
            public string RestartPath { get; set; }
        }

        // ---- One-time migration: raw ClientIP / RemoteHost → UUID references ----

        /// <summary>
        /// Runs once on startup when legacy data is detected.
        /// - Assigns UUIDs to any PcInfo entries loaded without one and saves.
        /// - Migrates RemoteRoutineReference.RemoteHost (IP) → PcId (UUID).
        /// - Migrates ApplicationDetails entries with ClientIP set → RemoteAppReference in remote-apps.xml,
        ///   then strips them from _apps / applications.xml.
        /// </summary>
        private void MigrateToUuidReferences()
        {
            bool anyChange = false;

            // Backup applications.xml once before any migration changes are written.
            try
            {
                string xmlPath = getXMLConfigPath();
                string backupPath = System.IO.Path.ChangeExtension(xmlPath, null) + ".pre-migration-backup.xml";
                if (System.IO.File.Exists(xmlPath) && !System.IO.File.Exists(backupPath))
                {
                    System.IO.File.Copy(xmlPath, backupPath);
                    AddToLog($"Migration backup created: {System.IO.Path.GetFileName(backupPath)}");
                }
            }
            catch (Exception ex)
            {
                AddToLog($"Warning: could not create migration backup: {ex.Message}");
            }

            // 1. Ensure every PcInfo has a stable UUID
            if (_pcs.Any(p => string.IsNullOrWhiteSpace(p.Id)))
            {
                foreach (var pc in _pcs.Where(p => string.IsNullOrWhiteSpace(p.Id)))
                    pc.Id = Guid.NewGuid().ToString();
                anyChange = true;
            }

            // 2. Migrate RemoteRoutineReference.RemoteHost (IP) → PcId.
            foreach (var rr in _remoteRoutines.Where(r => string.IsNullOrWhiteSpace(r.PcId)))
            {
                if (string.IsNullOrWhiteSpace(rr.RemoteHost)) continue;

                var pc = _pcs.FirstOrDefault(p => string.Equals(p.IP, rr.RemoteHost, StringComparison.OrdinalIgnoreCase));
                if (pc == null)
                {
                    // Auto-create a PcInfo entry so the UUID reference is valid.
                    pc = new PcInfo { Id = Guid.NewGuid().ToString(), Name = rr.RemoteHost, IP = rr.RemoteHost, Enabled = true };
                    _pcs.Add(pc);
                }
                rr.PcId = pc.Id;
                rr.CachedPcName = pc.Name;
                anyChange = true;
            }

            // 3. Create RemoteAppReference shadow entries for apps with ClientIP.
            // The app is NOT removed from _apps here — it remains as the working fallback
            // via the existing TCP path until its RemoteAppId is resolved (remote PC comes
            // online). Once resolved, the app will be removed from _apps and shown in the
            // remote-apps section instead.
            var remoteAppsInXml = _apps.Where(a => !string.IsNullOrWhiteSpace(a.ClientIP)).ToList();
            if (remoteAppsInXml.Count > 0)
            {
                foreach (var app in remoteAppsInXml)
                {
                    var pc = _pcs.FirstOrDefault(p => string.Equals(p.IP, app.ClientIP, StringComparison.OrdinalIgnoreCase));
                    if (pc == null)
                    {
                        pc = new PcInfo { Id = Guid.NewGuid().ToString(), Name = app.ClientIP, IP = app.ClientIP, Enabled = true };
                        _pcs.Add(pc);
                    }

                    // Only add if not already tracked (avoid duplicates on repeated startups).
                    // Use Name for matching — ProcessName is empty for many apps and would
                    // cause all empty-ProcessName apps on the same PC to collapse into one entry.
                    bool alreadyTracked = _remoteApps.Any(r =>
                        r.PcId == pc.Id &&
                        string.Equals(r.CachedName, app.Name, StringComparison.OrdinalIgnoreCase));

                    if (!alreadyTracked)
                    {
                        _remoteApps.Add(new AppRestarter.Models.RemoteAppReference
                        {
                            PcId = pc.Id,
                            CachedPcName = pc.Name,
                            // RemoteAppId stays null until the remote PC is online and UUID is resolved.
                            RemoteAppId = null,
                            CachedName = app.Name,
                            CachedProcessName = app.ProcessName,
                            CachedRestartPath = app.RestartPath,
                            LastUpdated = DateTime.Now
                        });
                        anyChange = true;
                    }
                }

                if (anyChange) SaveRemoteApps();
            }

            if (anyChange)
            {
                SaveApplicationsToXml();
                SaveRemoteRoutines();
                AddToLog("UUID reference migration complete.");
            }
        }
    }
}

