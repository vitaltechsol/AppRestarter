namespace AppRestarter
{
    partial class AddAppForm
    {
        private System.ComponentModel.IContainer components = null;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        #region Windows Form Designer generated code

        private void InitializeComponent()
        {
            System.ComponentModel.ComponentResourceManager resources = new System.ComponentModel.ComponentResourceManager(typeof(AddAppForm));
            lblName = new Label();
            txtName = new TextBox();
            lblProcess = new Label();
            txtProcess = new TextBox();
            lblPath = new Label();
            txtPath = new TextBox();
            btnBrowse = new Button();
            lblClientIP = new Label();
            cboClientPc = new ThemedComboBox();
            chkAutoStart = new CheckBox();
            numDelay = new NumericUpDown();
            btnSave = new Button();
            btnCancel = new Button();
            btnDelete = new Button();
            label1 = new Label();
            chkStartMinimized = new CheckBox();
            chkNoWarn = new CheckBox();
            lblGroup = new Label();
            chkListGroups = new ThemedCheckedListBox();
            btnManageGroups = new Button();
            ((System.ComponentModel.ISupportInitialize)numDelay).BeginInit();
            SuspendLayout();
            // 
            // lblName
            // 
            lblName.AutoSize = true;
            lblName.Location = new Point(16, 53);
            lblName.Name = "lblName";
            lblName.TabIndex = 2;
            lblName.Text = "Application Name:";
            // 
            // txtName
            // 
            txtName.Location = new Point(154, 50);
            txtName.Name = "txtName";
            txtName.Size = new Size(330, 23);
            txtName.TabIndex = 1;
            // 
            // lblProcess
            // 
            lblProcess.AutoSize = true;
            lblProcess.Location = new Point(16, 121);
            lblProcess.Name = "lblProcess";
            lblProcess.TabIndex = 4;
            lblProcess.Text = "or Process Name:";
            // 
            // txtProcess
            // 
            txtProcess.Location = new Point(154, 118);
            txtProcess.Name = "txtProcess";
            txtProcess.Size = new Size(330, 23);
            txtProcess.TabIndex = 4;
            // 
            // lblPath
            // 
            lblPath.AutoSize = true;
            lblPath.Location = new Point(16, 87);
            lblPath.Name = "lblPath";
            lblPath.TabIndex = 6;
            lblPath.Text = "Application Path:";
            // 
            // txtPath
            // 
            txtPath.Location = new Point(154, 84);
            txtPath.Name = "txtPath";
            txtPath.Size = new Size(236, 23);
            txtPath.TabIndex = 2;
            // 
            // btnBrowse
            // 
            btnBrowse.Location = new Point(398, 83);
            btnBrowse.Name = "btnBrowse";
            btnBrowse.Size = new Size(86, 25);
            btnBrowse.TabIndex = 3;
            btnBrowse.Text = "Select App";
            btnBrowse.Click += btnBrowse_Click;
            // 
            // lblClientIP
            // 
            lblClientIP.AutoSize = true;
            lblClientIP.Location = new Point(16, 19);
            lblClientIP.Name = "lblClientIP";
            lblClientIP.TabIndex = 9;
            lblClientIP.Text = "Select PC:";
            // 
            // cboClientPc
            // 
            cboClientPc.DropDownStyle = ComboBoxStyle.DropDownList;
            cboClientPc.Location = new Point(154, 16);
            cboClientPc.Name = "cboClientPc";
            cboClientPc.Size = new Size(330, 23);
            cboClientPc.TabIndex = 0;
            // 
            // chkAutoStart
            // 
            chkAutoStart.AutoSize = true;
            chkAutoStart.Location = new Point(154, 154);
            chkAutoStart.Name = "chkAutoStart";
            chkAutoStart.Size = new Size(152, 19);
            chkAutoStart.TabIndex = 5;
            chkAutoStart.Text = "Auto-start this app after";
            // 
            // numDelay
            // 
            numDelay.Location = new Point(348, 152);
            numDelay.Maximum = new decimal(new int[] { 300, 0, 0, 0 });
            numDelay.Name = "numDelay";
            numDelay.Size = new Size(56, 23);
            numDelay.TabIndex = 6;
            // 
            // btnSave
            // 
            btnSave.Location = new Point(296, 350);
            btnSave.Name = "btnSave";
            btnSave.Size = new Size(90, 30);
            btnSave.TabIndex = 11;
            btnSave.Text = "Save";
            btnSave.Click += btnSave_Click;
            // 
            // btnCancel
            // 
            btnCancel.DialogResult = DialogResult.Cancel;
            btnCancel.Location = new Point(394, 350);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new Size(90, 30);
            btnCancel.TabIndex = 12;
            btnCancel.Text = "Cancel";
            // 
            // btnDelete
            // 
            btnDelete.Location = new Point(16, 350);
            btnDelete.Name = "btnDelete";
            btnDelete.Size = new Size(90, 30);
            btnDelete.TabIndex = 13;
            btnDelete.Text = "Delete";
            btnDelete.Visible = false;
            btnDelete.Click += btnDelete_Click;
            // 
            // label1
            // 
            label1.AutoSize = true;
            label1.Location = new Point(410, 155);
            label1.Name = "label1";
            label1.Size = new Size(50, 15);
            label1.TabIndex = 15;
            label1.Text = "seconds";
            // 
            // chkStartMinimized
            // 
            chkStartMinimized.AutoSize = true;
            chkStartMinimized.Location = new Point(154, 182);
            chkStartMinimized.Name = "chkStartMinimized";
            chkStartMinimized.Size = new Size(139, 19);
            chkStartMinimized.TabIndex = 7;
            chkStartMinimized.Text = "Auto-start minimized";
            // 
            // chkNoWarn
            // 
            chkNoWarn.AutoSize = true;
            chkNoWarn.Location = new Point(154, 209);
            chkNoWarn.Name = "chkNoWarn";
            chkNoWarn.Size = new Size(169, 19);
            chkNoWarn.TabIndex = 8;
            chkNoWarn.Text = "Don't warn when restarting";
            // 
            // lblGroup
            // 
            lblGroup.AutoSize = true;
            lblGroup.Location = new Point(16, 240);
            lblGroup.Name = "lblGroup";
            lblGroup.Size = new Size(48, 15);
            lblGroup.TabIndex = 0;
            lblGroup.Text = "Groups:";
            lblGroup.TextAlign = ContentAlignment.MiddleRight;
            // 
            // chkListGroups
            // 
            chkListGroups.CheckOnClick = true;
            chkListGroups.Location = new Point(154, 240);
            chkListGroups.Name = "chkListGroups";
            chkListGroups.Size = new Size(236, 94);
            chkListGroups.TabIndex = 9;
            // 
            // btnManageGroups
            // 
            btnManageGroups.Location = new Point(398, 240);
            btnManageGroups.Name = "btnManageGroups";
            btnManageGroups.Size = new Size(86, 25);
            btnManageGroups.TabIndex = 10;
            btnManageGroups.Text = "Manage";
            btnManageGroups.UseVisualStyleBackColor = true;
            btnManageGroups.Click += btnManageGroups_Click;
            // 
            // AddAppForm
            // 
            AcceptButton = btnSave;
            CancelButton = btnCancel;
            ClientSize = new Size(500, 396);
            Controls.Add(btnManageGroups);
            Controls.Add(lblGroup);
            Controls.Add(chkListGroups);
            Controls.Add(chkNoWarn);
            Controls.Add(chkStartMinimized);
            Controls.Add(label1);
            Controls.Add(numDelay);
            Controls.Add(lblName);
            Controls.Add(txtName);
            Controls.Add(lblProcess);
            Controls.Add(txtProcess);
            Controls.Add(lblPath);
            Controls.Add(txtPath);
            Controls.Add(btnBrowse);
            Controls.Add(lblClientIP);
            Controls.Add(cboClientPc);
            Controls.Add(chkAutoStart);
            Controls.Add(btnSave);
            Controls.Add(btnCancel);
            Controls.Add(btnDelete);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            Icon = (Icon)resources.GetObject("$this.Icon");
            Name = "AddAppForm";
            Padding = new Padding(10, 0, 20, 0);
            StartPosition = FormStartPosition.CenterParent;
            Text = "Add New Application";
            ((System.ComponentModel.ISupportInitialize)numDelay).EndInit();
            ResumeLayout(false);
            PerformLayout();
        }

        private System.Windows.Forms.Label lblName;
        private System.Windows.Forms.TextBox txtName;
        private System.Windows.Forms.Label lblProcess;
        private System.Windows.Forms.TextBox txtProcess;
        private System.Windows.Forms.Label lblPath;
        private System.Windows.Forms.TextBox txtPath;
        private System.Windows.Forms.Button btnBrowse;
        private System.Windows.Forms.Label lblClientIP;
        private System.Windows.Forms.ComboBox cboClientPc;
        private System.Windows.Forms.CheckBox chkAutoStart;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Button btnDelete;
        private System.Windows.Forms.NumericUpDown numDelay;

        #endregion

        private Label label1;
        private CheckBox chkStartMinimized;
        private CheckBox chkNoWarn;
        private Label lblGroup;
        private CheckedListBox chkListGroups;
        private Button btnManageGroups;
    }
}
