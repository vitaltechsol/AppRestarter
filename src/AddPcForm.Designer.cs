namespace AppRestarter
{
    partial class AddPcForm
    {
        private System.ComponentModel.IContainer components = null;
        private System.Windows.Forms.Label lblTitle;
        private System.Windows.Forms.Label lblName;
        private System.Windows.Forms.Label lblIp;
        private System.Windows.Forms.TextBox txtName;
        private System.Windows.Forms.TextBox txtIp;
        private System.Windows.Forms.Button btnSave;
        private System.Windows.Forms.Button btnCancel;
        private System.Windows.Forms.Label lblDiscoveryStatus;
        private System.Windows.Forms.ListBox listDiscovered;
        private System.Windows.Forms.Button btnRescan;
        private System.Windows.Forms.Panel pnlDiscoverySeparator;
        private System.Windows.Forms.Label lblManualHint;

        protected override void Dispose(bool disposing)
        {
            if (disposing && (components != null)) components.Dispose();
            base.Dispose(disposing);
        }

        private void InitializeComponent()
        {
            lblTitle = new Label();
            lblName = new Label();
            lblIp = new Label();
            txtName = new TextBox();
            txtIp = new TextBox();
            btnSave = new Button();
            btnCancel = new Button();
            pnlDiscoverySeparator = new Panel();
            lblDiscoveryStatus = new Label();
            btnRescan = new Button();
            listDiscovered = new ListBox();
            lblManualHint = new Label();
            SuspendLayout();
            // 
            // lblTitle
            // 
            lblTitle.AutoSize = true;
            lblTitle.Location = new Point(16, 14);
            lblTitle.Name = "lblTitle";
            lblTitle.Size = new Size(161, 20);
            lblTitle.TabIndex = 0;
            lblTitle.Text = "Add Remote PC";
            // 
            // lblDiscoveryStatus
            // 
            lblDiscoveryStatus.AutoSize = true;
            lblDiscoveryStatus.Location = new Point(16, 50);
            lblDiscoveryStatus.Name = "lblDiscoveryStatus";
            lblDiscoveryStatus.Size = new Size(200, 15);
            lblDiscoveryStatus.TabIndex = 10;
            lblDiscoveryStatus.Text = "Scanning for PCs on network...";
            // 
            // btnRescan
            // 
            btnRescan.Location = new Point(278, 44);
            btnRescan.Name = "btnRescan";
            btnRescan.Size = new Size(90, 27);
            btnRescan.TabIndex = 11;
            btnRescan.Text = "Rescan";
            btnRescan.UseVisualStyleBackColor = true;
            btnRescan.Click += btnRescan_Click;
            // 
            // listDiscovered
            // 
            listDiscovered.FormattingEnabled = true;
            listDiscovered.Location = new Point(16, 78);
            listDiscovered.Name = "listDiscovered";
            listDiscovered.Size = new Size(352, 94);
            listDiscovered.TabIndex = 12;
            listDiscovered.SelectedIndexChanged += listDiscovered_SelectedIndexChanged;
            // 
            // pnlDiscoverySeparator
            // 
            pnlDiscoverySeparator.Location = new Point(16, 184);
            pnlDiscoverySeparator.Name = "pnlDiscoverySeparator";
            pnlDiscoverySeparator.Size = new Size(352, 1);
            pnlDiscoverySeparator.TabIndex = 13;
            // 
            // lblManualHint
            // 
            lblManualHint.AutoSize = false;
            lblManualHint.Location = new Point(16, 190);
            lblManualHint.Name = "lblManualHint";
            lblManualHint.Size = new Size(352, 20);
            lblManualHint.TabIndex = 14;
            lblManualHint.Text = "\u2014 or enter manually \u2014";
            lblManualHint.TextAlign = ContentAlignment.MiddleCenter;
            // 
            // lblName
            // 
            lblName.AutoSize = true;
            lblName.Location = new Point(16, 216);
            lblName.Name = "lblName";
            lblName.TabIndex = 1;
            lblName.Text = "PC Name";
            // 
            // txtName
            // 
            txtName.Location = new Point(16, 236);
            txtName.Name = "txtName";
            txtName.Size = new Size(352, 23);
            txtName.TabIndex = 0;
            // 
            // lblIp
            // 
            lblIp.AutoSize = true;
            lblIp.Location = new Point(16, 270);
            lblIp.Name = "lblIp";
            lblIp.TabIndex = 2;
            lblIp.Text = "PC IP (e.g. 192.168.1.10)";
            // 
            // txtIp
            // 
            txtIp.Location = new Point(16, 290);
            txtIp.Name = "txtIp";
            txtIp.Size = new Size(352, 23);
            txtIp.TabIndex = 1;
            // 
            // btnSave
            // 
            btnSave.Location = new Point(180, 330);
            btnSave.Name = "btnSave";
            btnSave.Size = new Size(90, 30);
            btnSave.TabIndex = 2;
            btnSave.Text = "Save";
            btnSave.UseVisualStyleBackColor = true;
            btnSave.Click += btnSave_Click;
            // 
            // btnCancel
            // 
            btnCancel.Location = new Point(278, 330);
            btnCancel.Name = "btnCancel";
            btnCancel.Size = new Size(90, 30);
            btnCancel.TabIndex = 3;
            btnCancel.Text = "Cancel";
            btnCancel.UseVisualStyleBackColor = true;
            btnCancel.Click += btnCancel_Click;
            // 
            // AddPcForm
            // 
            AcceptButton = btnSave;
            AutoScaleDimensions = new SizeF(7F, 15F);
            AutoScaleMode = AutoScaleMode.Font;
            CancelButton = btnCancel;
            ClientSize = new Size(384, 376);
            Controls.Add(btnCancel);
            Controls.Add(btnSave);
            Controls.Add(txtIp);
            Controls.Add(lblIp);
            Controls.Add(txtName);
            Controls.Add(lblName);
            Controls.Add(lblManualHint);
            Controls.Add(pnlDiscoverySeparator);
            Controls.Add(listDiscovered);
            Controls.Add(btnRescan);
            Controls.Add(lblDiscoveryStatus);
            Controls.Add(lblTitle);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            Name = "AddPcForm";
            StartPosition = FormStartPosition.CenterParent;
            Text = "Add / Edit PC";
            ResumeLayout(false);
            PerformLayout();
        }
    }
}
