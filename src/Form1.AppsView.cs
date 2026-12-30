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

                var config = AppConfigStore.Load(configPath, new AppSettings());
                if (config == null)
                {
                    AddToLog(System.IO.File.Exists(configPath)
                        ? "Applications.xml is empty or invalid."
                        : "Applications.xml not found. Will create new XML");
                    return;
                }

                _apps.Clear();
                _apps.AddRange(config.Apps);
                _groups = config.Groups;

                AppConfigStore.ApplyLegacySettingsFile(getSettingsXMLConfigPath(), _settings, ref _timeout);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error loading applications from XML: " + ex.Message);
            }
        }

        // ---------- CARD STYLE HELPERS (APPS) ----------

        private void StyleGroupPanel(Panel panel)
        {
            panel.BackColor = Theme.Surface;
            panel.ForeColor = Theme.Text;
            panel.Padding = new Padding(5, 8, 5, 12);
            panel.Margin = new Padding(0, 8, 0, 4);      // no horizontal margin -> no horiz scroll
            panel.BorderStyle = BorderStyle.FixedSingle;

            panel.AutoSize = false;
            panel.AutoSizeMode = AutoSizeMode.GrowOnly;
        }

        // True while the groups are being fitted, because scroll bar changes raise Resize again.
        private bool _fittingGroups;

        private int GroupPanelWidth => Math.Max(100, AppFlowLayoutPanel.ClientSize.Width - 4);

        /// <summary>
        /// Makes a group as wide as the view, wraps its cards to that width and sets its height to fit.
        /// </summary>
        private void FitGroupPanel(Panel groupPanel)
        {
            var headerPanel = groupPanel.Controls[0];
            var innerFlow = groupPanel.Controls[1];

            groupPanel.SuspendLayout();

            int width = GroupPanelWidth;
            groupPanel.MinimumSize = Size.Empty; // so that neither limit blocks the other
            groupPanel.MaximumSize = new Size(width, int.MaxValue);
            groupPanel.MinimumSize = new Size(width, 0);
            groupPanel.Width = width;

            int innerWidth = Math.Max(220, groupPanel.ClientSize.Width - groupPanel.Padding.Horizontal);
            headerPanel.Width = innerWidth;
            innerFlow.Width = innerWidth;
            innerFlow.PerformLayout();

            int cardsBottom = innerFlow.Controls.Cast<Control>().Select(c => c.Bottom).DefaultIfEmpty(0).Max();
            innerFlow.Height = cardsBottom + 4;
            groupPanel.Height = groupPanel.Padding.Vertical + headerPanel.Height + 6 + innerFlow.Height;

            groupPanel.ResumeLayout();
        }

        private void StyleAppCardPanel(Panel panel)
        {
            // Scale card size based on font size
            float fontScale = FontManager.BaseFontSize / 9.0f; // 9.0 is base size
            int scaledWidth = (int)(200 * Math.Max(1.0f, fontScale));
            int scaledHeight = (int)(42 * Math.Max(1.0f, fontScale));

            panel.BackColor = Theme.SurfaceRaised;
            panel.ForeColor = Theme.Text;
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
                card.BackColor = Theme.SurfaceHover;
            }

            void HandleLeave(object _, EventArgs __)
            {
                var pos = card.PointToClient(Cursor.Position);
                if (!card.ClientRectangle.Contains(pos))
                {
                    card.BackColor = Theme.SurfaceRaised;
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
        /// This runs for every step of a window resize, so it only adjusts the existing groups.
        /// Rebuilding the list here makes resizing very slow.
        /// </summary>
        private void AdjustGroupPanelWidths()
        {
            if (_currentView != ViewMode.Apps || _fittingGroups)
                return;

            _fittingGroups = true;
            try
            {
                // Fitting the groups can show or hide the vertical scroll bar, which changes the width
                // again, so repeat until it settles. That takes two or three passes at most.
                for (int pass = 0; pass < 4; pass++)
                {
                    var outdated = AppFlowLayoutPanel.Controls.OfType<Panel>()
                        .Where(p => p.Width != GroupPanelWidth)
                        .ToList();
                    if (outdated.Count == 0 && !AppFlowLayoutPanel.HorizontalScroll.Visible)
                        break;

                    AppFlowLayoutPanel.SuspendLayout();
                    foreach (var groupPanel in outdated)
                        FitGroupPanel(groupPanel);
                    AppFlowLayoutPanel.ResumeLayout(false);
                    AppFlowLayoutPanel.PerformLayout();
                }
            }
            finally
            {
                _fittingGroups = false;
            }
        }

        /// <summary>
        /// Empties the view. Controls.Clear() alone does not dispose the old controls, so their window
        /// handles would pile up until the garbage collector gets to them.
        /// </summary>
        private void ClearView()
        {
            foreach (var control in AppFlowLayoutPanel.Controls.Cast<Control>().ToList())
                control.Dispose(); // also removes it from the panel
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

            RebuildAppList();

            // The groups are sized to the full width before the panel knows whether it needs a vertical
            // scroll bar. If one appeared (or went away), size them again for the width that is left;
            // otherwise they are too wide and a horizontal scroll bar shows up as well.
            AdjustGroupPanelWidths();

            // Immediately kick off a status refresh whenever the list is rebuilt
            _statusManager.Refresh();
        }

        private void RebuildAppList()
        {
            AppFlowLayoutPanel.SuspendLayout();
            ClearView();
            AppFlowLayoutPanel.FlowDirection = FlowDirection.TopDown;
            AppFlowLayoutPanel.WrapContents = false;
            AppFlowLayoutPanel.AutoScroll = true;

            if (_apps.Count == 0)
            {
                var empty = new Label
                {
                    AutoSize = true,
                    ForeColor = Theme.TextMuted,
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

                // ---------- Header row (TOP) ----------
                var headerPanel = new Panel
                {
                    BackColor = Color.Transparent,
                    Location = new Point(0, 0),
                };
                var boldFont = FontManager.GetFont(1.0f, FontStyle.Bold);
                var regularFont = FontManager.GetFont(1.0f, FontStyle.Regular);

                var btnRestartGroup = new Button
                {
                    Text = $"Restart {headerTitle} Apps",
                    AutoSize = true,
                    Font = regularFont,
                    BackColor = Theme.GroupAction, // Restart button Color
                    ForeColor = Theme.Text,
                    FlatStyle = FlatStyle.Flat,
                    MinimumSize = new Size(98, 23)
                };
                btnRestartGroup.FlatAppearance.BorderSize = 0;
                headerPanel.Controls.Add(btnRestartGroup);
                headerPanel.Height = Math.Max(30, btnRestartGroup.PreferredSize.Height);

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
                    var menu = Theme.CreateContextMenu();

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
                    Location = new Point(groupPanel.Padding.Left, headerPanel.Bottom + 4)
                };
                innerFlow.SuspendLayout();

                // ---------- Apps (cards) row(s) ----------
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
                        ForeColor = app.Enabled ? Theme.Text : Theme.TextDisabled,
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
                        ForeColor = app.Enabled ? Theme.TextMuted : Theme.TextFaint,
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
                        Location = new Point(appCard.Width - dotSize - 4, appCard.Height - dotSize - 4)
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
                    var ctxMenu = Theme.CreateContextMenu();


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
                        appCard.BackColor = Theme.Surface; // Dimmed background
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

                innerFlow.ResumeLayout(false);
                groupPanel.Controls.Add(innerFlow);
                FitGroupPanel(groupPanel);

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
                    var process = AppLauncher.Start(app);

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

                    // Routines reference apps by ID, so a rename needs no routine update.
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

        /// <summary>
        /// One-time migration: routines that reference apps by name (steps and wait conditions)
        /// are rewritten to reference app IDs so renames don't break them.
        /// </summary>
        private void MigrateRoutineAppReferences()
        {
            if (!AppTargets.MigrateRoutineReferences(_routines, _apps, _pcs, _remoteApps))
                return;

            try
            {
                var dir = AppDomain.CurrentDomain.BaseDirectory;
                var path = System.IO.Path.Combine(dir, "routines.xml");
                var backup = System.IO.Path.Combine(dir, "routines.pre-id-migration-backup.xml");
                if (System.IO.File.Exists(path) && !System.IO.File.Exists(backup))
                    System.IO.File.Copy(path, backup);
            }
            catch (Exception ex)
            {
                AddToLog($"Warning: could not back up routines before migration: {ex.Message}");
            }

            SaveRoutines();
            SaveApplicationsToXml(); // persist any app IDs generated on load
            AddToLog("Routine app references migrated to IDs.");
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

            var migration = UuidMigration.Run(_pcs, _apps, _remoteRoutines, _remoteApps);

            if (migration.RemoteAppsAdded) SaveRemoteApps();

            if (migration.AnyChange)
            {
                SaveApplicationsToXml();
                SaveRemoteRoutines();
                AddToLog("UUID reference migration complete.");
            }
        }
    }
}
