using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using AppRestarter.Models;

namespace AppRestarter
{
    public partial class AddRoutineForm : Form
    {
        public enum RoutineMode
        {
            Local,
            Remote
        }

        public Routine RoutineData { get; private set; }
        public RemoteRoutineReference RemoteRoutineData { get; private set; }
        public RoutineMode Mode { get; private set; }
        public bool DeleteRequested { get; private set; } = false;

        private readonly List<ApplicationDetails> _apps;
        private readonly List<PcInfo> _pcs;
        private readonly List<GroupDetails> _groups;
        private readonly int _webPort;
        private readonly List<RemoteAppReference> _remoteApps;
        private bool _isEditMode = false;
        private List<Routine> _remoteRoutines = new List<Routine>();
        private int _loadVersion = 0;
        private bool _suppressSelection = false;

        // For creating new routine
        public AddRoutineForm(
            List<ApplicationDetails> apps,
            List<PcInfo> pcs,
            List<GroupDetails> groups,
            int webPort = 8081,
            List<RemoteAppReference> remoteApps = null)
        {
            InitializeComponent();
            Theme.Apply(this);
            Theme.StyleDangerButton(btnDelete);

            _apps = apps ?? new List<ApplicationDetails>();
            _pcs = pcs ?? new List<PcInfo>();
            _groups = groups ?? new List<GroupDetails>();
            _webPort = webPort;
            _remoteApps = remoteApps ?? new List<RemoteAppReference>();

            Mode = RoutineMode.Local; // Default to local
            RoutineData = new Routine();
            RemoteRoutineData = null;

            _isEditMode = false;
            btnDelete.Visible = false;
            Text = "Add New Routine";

            InitializeForm();
        }

        // For editing existing local routine
        public AddRoutineForm(
            Routine existing,
            List<ApplicationDetails> apps,
            List<PcInfo> pcs,
            List<GroupDetails> groups,
            int webPort = 8081,
            List<RemoteAppReference> remoteApps = null)
        {
            InitializeComponent();
            Theme.Apply(this);
            Theme.StyleDangerButton(btnDelete);

            _apps = apps ?? new List<ApplicationDetails>();
            _pcs = pcs ?? new List<PcInfo>();
            _groups = groups ?? new List<GroupDetails>();
            _webPort = webPort;
            _remoteApps = remoteApps ?? new List<RemoteAppReference>();

            Mode = RoutineMode.Local;
            RoutineData = existing ?? new Routine();
            RemoteRoutineData = null;

            _isEditMode = true;
            btnDelete.Visible = true;
            Text = "Edit Local Routine";

            InitializeForm();

            txtName.Text = existing.Name;
            chkAutoStart.Checked = RoutineAutoStartManager.GetAutoStart(existing.Id);
            LoadSteps();
        }

        // For editing existing remote routine reference
        public AddRoutineForm(
            RemoteRoutineReference existingRemote,
            List<ApplicationDetails> apps,
            List<PcInfo> pcs,
            List<GroupDetails> groups,
            int webPort = 8081,
            List<RemoteAppReference> remoteApps = null)
        {
            InitializeComponent();
            Theme.Apply(this);
            Theme.StyleDangerButton(btnDelete);

            _apps = apps ?? new List<ApplicationDetails>();
            _pcs = pcs ?? new List<PcInfo>();
            _groups = groups ?? new List<GroupDetails>();
            _webPort = webPort;
            _remoteApps = remoteApps ?? new List<RemoteAppReference>();

            Mode = RoutineMode.Remote;
            RoutineData = null;
            RemoteRoutineData = existingRemote ?? new RemoteRoutineReference();

            _isEditMode = true;
            btnDelete.Visible = true;
            Text = "Edit Remote Routine Reference";

            InitializeForm();

            // Pre-fill remote routine info
            if (existingRemote != null)
            {
                var enabledPcs = _pcs.Where(p => p.Enabled).ToList();
                var pcIndex = enabledPcs.FindIndex(p => p.IP == existingRemote.RemoteHost);
                if (pcIndex >= 0 && cmbRemotePc.SelectedIndex != pcIndex)
                {
                    cmbRemotePc.SelectedIndex = pcIndex; // triggers loading its routines
                }
                else
                {
                    _ = LoadRemoteRoutinesAsync();
                }
            }
        }

        private void InitializeForm()
        {
            // Populate PC combo box
            cmbRemotePc.Items.Clear();
            foreach (var pc in _pcs.Where(p => p.Enabled))
            {
                cmbRemotePc.Items.Add($"{pc.Name} ({pc.IP})");
            }

            if (cmbRemotePc.Items.Count > 0)
                cmbRemotePc.SelectedIndex = 0;

            // Set initial radio button state
            if (Mode == RoutineMode.Local)
            {
                rdoLocal.Checked = true;
            }
            else
            {
                rdoRemote.Checked = true;
            }

            // If editing, lock the mode
            if (_isEditMode)
            {
                rdoLocal.Enabled = false;
                rdoRemote.Enabled = false;
            }

            UpdateUIForMode();
        }

        private void rdoLocal_CheckedChanged(object sender, EventArgs e)
        {
            if (rdoLocal.Checked)
            {
                Mode = RoutineMode.Local;
                UpdateUIForMode();
            }
        }

        private void rdoRemote_CheckedChanged(object sender, EventArgs e)
        {
            if (rdoRemote.Checked)
            {
                Mode = RoutineMode.Remote;
                UpdateUIForMode();
                if (_remoteRoutines.Count == 0)
                    _ = LoadRemoteRoutinesAsync();
            }
        }

        private void UpdateUIForMode()
        {
            if (Mode == RoutineMode.Local)
            {
                // Show local routine controls
                lblName.Visible = true;
                txtName.Visible = true;
                chkAutoStart.Visible = true;
                groupSteps.Visible = true;

                // Hide remote routine controls
                lblRemotePc.Visible = false;
                cmbRemotePc.Visible = false;
                lstRemoteRoutines.Visible = false;
                lblRemoteInfo.Visible = false;
            }
            else
            {
                // Hide local routine controls
                lblName.Visible = false;
                txtName.Visible = false;
                chkAutoStart.Visible = false;
                groupSteps.Visible = false;

                // Show remote routine controls
                lblRemotePc.Visible = true;
                cmbRemotePc.Visible = true;
                lstRemoteRoutines.Visible = true;
                lblRemoteInfo.Visible = true;
            }
        }

        private void LoadSteps()
        {
            lstSteps.Items.Clear();

            if (RoutineData.Steps != null && RoutineData.Steps.Any())
            {
                for (int i = 0; i < RoutineData.Steps.Count; i++)
                {
                    var step = RoutineData.Steps[i];
                    lstSteps.Items.Add($"Step {i + 1}: {FormatStep(step)}");
                }
            }
        }

        private string FormatStep(RoutineStep step)
        {
            if (step == null || step.Action == null)
                return "Empty step";

            var waitDesc = step.WaitConditions != null && step.WaitConditions.Any()
                ? $"{step.WaitConditions.Count} wait(s), then "
                : "";

            var target = step.Action.TargetType == TargetType.App
                ? AppTargets.DisplayName(step.Action.TargetId, _apps, _pcs, _remoteApps)
                : step.Action.TargetId;

            var actionDesc = step.Action.Type switch
            {
                ActionType.Start => $"Start {step.Action.TargetType} '{target}'",
                ActionType.Restart => $"Restart {step.Action.TargetType} '{target}'",
                ActionType.Stop => $"Stop {step.Action.TargetType} '{target}'",
                ActionType.KeyboardShortcut => $"Send keys '{step.Action.Keys}'",
                ActionType.ClickArea => !string.IsNullOrWhiteSpace(step.Description) 
                    ? step.Description 
                    : $"Click ({step.Action.ClickX}, {step.Action.ClickY})",
                ActionType.Minimize => $"Minimize {step.Action.TargetType} '{target}'",
                ActionType.RunScript => $"Run script '{System.IO.Path.GetFileName(step.Action.ScriptPath ?? "")}'",
                _ => "Unknown action"
            };

            return waitDesc + actionDesc;
        }

        private void btnAddStep_Click(object sender, EventArgs e)
        {
            using var dlg = new AddRoutineStepForm(null, _apps, _pcs, _groups, _remoteApps);
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                RoutineData.Steps.Add(dlg.StepData);
                LoadSteps();
            }
        }

        private void btnEditStep_Click(object sender, EventArgs e)
        {
            if (lstSteps.SelectedIndex < 0 || lstSteps.SelectedIndex >= RoutineData.Steps.Count)
            {
                MessageBox.Show("Please select a step to edit.", "Edit Step", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var index = lstSteps.SelectedIndex;
            using var dlg = new AddRoutineStepForm(RoutineData.Steps[index], _apps, _pcs, _groups, _remoteApps);
            if (dlg.ShowDialog() == DialogResult.OK)
            {
                RoutineData.Steps[index] = dlg.StepData;
                LoadSteps();
            }
        }

        private void btnRemoveStep_Click(object sender, EventArgs e)
        {
            if (lstSteps.SelectedIndex < 0 || lstSteps.SelectedIndex >= RoutineData.Steps.Count)
            {
                MessageBox.Show("Please select a step to remove.", "Remove Step", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var index = lstSteps.SelectedIndex;
            RoutineData.Steps.RemoveAt(index);
            LoadSteps();
        }

        private void btnMoveUp_Click(object sender, EventArgs e)
        {
            var index = lstSteps.SelectedIndex;
            if (index <= 0 || index >= RoutineData.Steps.Count)
                return;

            var temp = RoutineData.Steps[index - 1];
            RoutineData.Steps[index - 1] = RoutineData.Steps[index];
            RoutineData.Steps[index] = temp;

            LoadSteps();
            lstSteps.SelectedIndex = index - 1;
        }

        private void btnMoveDown_Click(object sender, EventArgs e)
        {
            var index = lstSteps.SelectedIndex;
            if (index < 0 || index >= RoutineData.Steps.Count - 1)
                return;

            var temp = RoutineData.Steps[index + 1];
            RoutineData.Steps[index + 1] = RoutineData.Steps[index];
            RoutineData.Steps[index] = temp;

            LoadSteps();
            lstSteps.SelectedIndex = index + 1;
        }

        private void btnSave_Click(object sender, EventArgs e)
        {
            if (Mode == RoutineMode.Local)
            {
                var name = txtName.Text?.Trim() ?? "";

                if (string.IsNullOrWhiteSpace(name))
                {
                    MessageBox.Show("Please enter a routine name.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    txtName.Focus();
                    return;
                }

                if (RoutineData.Steps == null || !RoutineData.Steps.Any())
                {
                    MessageBox.Show("Please add at least one step to the routine.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                RoutineData.Name = name;

                // Save auto-start preference locally
                RoutineAutoStartManager.SetAutoStart(RoutineData.Id, chkAutoStart.Checked);

                DialogResult = DialogResult.OK;
                Close();
            }
            else // Remote mode
            {
                if (RemoteRoutineData == null)
                {
                    MessageBox.Show("Please select a remote routine from the list.", "Validation", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void btnDelete_Click(object sender, EventArgs e)
        {
            var itemType = Mode == RoutineMode.Local ? "routine" : "remote routine reference";
            var result = MessageBox.Show(
                $"Are you sure you want to delete this {itemType}?",
                "Confirm Delete",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning);

            if (result == DialogResult.Yes)
            {
                DeleteRequested = true;
                DialogResult = DialogResult.OK;
                Close();
            }
        }

        private void cmbRemotePc_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (Mode == RoutineMode.Remote)
                _ = LoadRemoteRoutinesAsync();
        }

        private void lstRemoteRoutines_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressSelection) return;

            var index = lstRemoteRoutines.SelectedIndex;
            if (index < 0 || index >= _remoteRoutines.Count) return;

            var enabledPcs = _pcs.Where(p => p.Enabled).ToList();
            if (cmbRemotePc.SelectedIndex < 0 || cmbRemotePc.SelectedIndex >= enabledPcs.Count) return;

            var routine = _remoteRoutines[index];
            RemoteRoutineData = new RemoteRoutineReference
            {
                RemoteHost = enabledPcs[cmbRemotePc.SelectedIndex].IP,
                RemotePort = _webPort,
                RemoteRoutineId = routine.Id,
                CachedName = routine.Name,
                LastUpdated = DateTime.Now
            };
        }

        private async Task LoadRemoteRoutinesAsync()
        {
            var version = ++_loadVersion;
            var enabledPcs = _pcs.Where(p => p.Enabled).ToList();

            _suppressSelection = true;
            lstRemoteRoutines.Items.Clear();
            _remoteRoutines = new List<Routine>();
            _suppressSelection = false;

            if (cmbRemotePc.SelectedIndex < 0 || cmbRemotePc.SelectedIndex >= enabledPcs.Count)
            {
                lblRemoteInfo.Text = "Select a PC.";
                return;
            }

            var pc = enabledPcs[cmbRemotePc.SelectedIndex];
            var routinesUrl = $"http://{pc.IP}:{_webPort}/routines";
            lblRemoteInfo.Text = "Loading routines...";

            try
            {
                using var httpClient = new System.Net.Http.HttpClient();
                httpClient.Timeout = TimeSpan.FromSeconds(10);
                var response = await httpClient.GetAsync(routinesUrl);

                if (!response.IsSuccessStatusCode)
                    throw new Exception($"Failed to fetch routines: {response.StatusCode}");

                var json = await response.Content.ReadAsStringAsync();
                var routines = System.Text.Json.JsonSerializer.Deserialize<List<Routine>>(json) ?? new List<Routine>();

                // A newer request superseded this one (PC changed while loading)
                if (version != _loadVersion || IsDisposed) return;

                _remoteRoutines = routines;
                _suppressSelection = true;
                foreach (var routine in routines)
                    lstRemoteRoutines.Items.Add($"{routine.Name} ({routine.Steps?.Count ?? 0} steps)");

                // Restore selection for an existing reference to this PC
                if (RemoteRoutineData != null && RemoteRoutineData.RemoteHost == pc.IP)
                {
                    var idx = routines.FindIndex(r => r.Id == RemoteRoutineData.RemoteRoutineId);
                    if (idx >= 0) lstRemoteRoutines.SelectedIndex = idx;
                }
                _suppressSelection = false;

                lblRemoteInfo.Text = routines.Count == 0 ? "No routines found on this PC." : "";
            }
            catch (Exception ex)
            {
                _suppressSelection = false;
                if (version != _loadVersion || IsDisposed) return;
                lblRemoteInfo.Text = $"Failed to load: {ex.Message}";
            }
        }
    }
}
