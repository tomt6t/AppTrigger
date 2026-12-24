using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AppTrigger
{
    public class MainForm : Form
    {
        private AppConfig _config;
        private ProcessWatcher _watcher;
        private TriggerRule _selectedRule;
        private bool _suppressUiEvents;
        private bool _allowClose;

        // Tray
        private NotifyIcon _trayIcon;
        private ToolStripMenuItem _trayToggleItem;
        private Icon _iconActive;
        private Icon _iconPaused;

        // Left panel
        private ListView _rulesList;
        private Button _btnAddRule;
        private Button _btnDeleteRule;
        private CheckBox _chkMonitoring;

        // Right panel (rule editor)
        private Panel _editorPanel;
        private Label _lblEmptyHint;
        private CheckBox _chkRuleEnabled;
        private TextBox _txtRuleName;
        private TextBox _txtTriggerExe;
        private Button _btnBrowseTrigger;
        private Button _btnPickRunning;
        private ComboBox _cmbDisplayStart;
        private ComboBox _cmbDisplayExit;
        private NumericUpDown _numDisplayWait;
        private Button _btnRefreshProfiles;
        private Button _btnTestDisplayStart;
        private Button _btnTestDisplayExit;
        private Label _lblDisplayStatus;
        private List<DisplayProfileInfo> _displayProfiles = new List<DisplayProfileInfo>();
        private ListView _companionsList;

        private const string ProfileChoiceNone = "__NONE__";
        private const string ProfileChoiceRestore = "__RESTORE__";

        private class ProfileComboItem
        {
            public string Value;
            public string Label;
            public override string ToString() { return Label; }
        }
        private Button _btnAddCompanion;
        private Button _btnEditCompanion;
        private Button _btnRemoveCompanion;
        private Button _btnTestRule;

        // Bottom settings & log
        private CheckBox _chkAutostart;
        private CheckBox _chkStartMinimized;
        private NumericUpDown _numPollSeconds;
        private TextBox _logBox;
        private Label _statusLabel;

        public MainForm(bool startMinimizedArg)
        {
            _config = ConfigStore.Load();
            _watcher = new ProcessWatcher(_config);
            _watcher.LogMessage += OnWatcherLog;

            _iconActive = IconFactory.CreateAppIcon(true);
            _iconPaused = IconFactory.CreateAppIcon(false);

            InitializeUi();
            InitializeTray();
            RefreshDisplayProfiles(false);
            LoadRulesIntoList(null);
            UpdateMonitoringUiState();

            _watcher.Start();
            AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] AppTrigger spuštěn (interval kontroly " + (_config.PollIntervalMs / 1000.0).ToString("0.#") + " s).");
            AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] Konfigurace: " + ConfigStore.ConfigPath);

            if (startMinimizedArg || _config.StartMinimized)
            {
                WindowState = FormWindowState.Minimized;
                ShowInTaskbar = false;
                Load += (s, e) => BeginInvoke(new Action(Hide));
            }
        }

        private void InitializeUi()
        {
            Text = "AppTrigger — Automatické spouštění aplikací";
            Size = new Size(960, 700);
            MinimumSize = new Size(820, 610);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(245, 246, 248);
            Icon = _iconActive;

            // Header bar
            var headerPanel = new Panel
            {
                Dock = DockStyle.Top,
                Height = 56,
                BackColor = Color.White,
                Padding = new Padding(16, 10, 16, 10)
            };
            headerPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 230, 234)))
                {
                    e.Graphics.DrawLine(pen, 0, headerPanel.Height - 1, headerPanel.Width, headerPanel.Height - 1);
                }
            };

            var headerLayout = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 3,
                RowCount = 1,
                BackColor = Color.Transparent
            };
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            headerLayout.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            var titleLabel = new Label
            {
                Text = "AppTrigger",
                Font = new Font("Segoe UI", 13f, FontStyle.Bold),
                ForeColor = Color.FromArgb(24, 28, 34),
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 0, 12, 0)
            };

            var subtitleLabel = new Label
            {
                Text = "Spustí vybrané aplikace při detekci trigger procesu",
                Font = new Font("Segoe UI", 9f),
                ForeColor = Color.FromArgb(95, 105, 118),
                AutoSize = true,
                Anchor = AnchorStyles.Left
            };

            _chkMonitoring = new CheckBox
            {
                Text = "Sledování aktivní",
                Appearance = Appearance.Button,
                TextAlign = ContentAlignment.MiddleCenter,
                Size = new Size(156, 32),
                Anchor = AnchorStyles.Right,
                FlatStyle = FlatStyle.Flat,
                Checked = _config.MonitoringEnabled
            };
            _chkMonitoring.FlatAppearance.BorderSize = 1;
            _chkMonitoring.CheckedChanged += (s, e) =>
            {
                if (_suppressUiEvents) return;
                _config.MonitoringEnabled = _chkMonitoring.Checked;
                SaveAndSync();
                UpdateMonitoringUiState();
                AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] Sledování " + (_config.MonitoringEnabled ? "obnoveno." : "pozastaveno."));
            };

            headerLayout.Controls.Add(titleLabel, 0, 0);
            headerLayout.Controls.Add(subtitleLabel, 1, 0);
            headerLayout.Controls.Add(_chkMonitoring, 2, 0);
            headerPanel.Controls.Add(headerLayout);

            // Bottom panel (settings + log + status)
            var bottomPanel = new Panel
            {
                Dock = DockStyle.Bottom,
                Height = 152,
                BackColor = Color.White,
                Padding = new Padding(14, 8, 14, 10)
            };
            bottomPanel.Paint += (s, e) =>
            {
                using (var pen = new Pen(Color.FromArgb(226, 230, 234)))
                {
                    e.Graphics.DrawLine(pen, 0, 0, bottomPanel.Width, 0);
                }
            };

            var settingsBar = new FlowLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 32,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false
            };

            _chkAutostart = new CheckBox
            {
                Text = "Spouštět s Windows",
                AutoSize = true,
                Margin = new Padding(0, 5, 16, 0),
                Checked = AutostartHelper.IsEnabled()
            };
            _chkAutostart.CheckedChanged += (s, e) =>
            {
                if (_suppressUiEvents) return;
                try
                {
                    AutostartHelper.SetEnabled(_chkAutostart.Checked);
                    AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] Automatický start s Windows: " + (_chkAutostart.Checked ? "zapnut." : "vypnut."));
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Nepodařilo se změnit nastavení spuštění s Windows: " + ex.Message, "Chyba", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            };

            _chkStartMinimized = new CheckBox
            {
                Text = "Spustit skryté v tray",
                AutoSize = true,
                Margin = new Padding(0, 5, 20, 0),
                Checked = _config.StartMinimized
            };
            _chkStartMinimized.CheckedChanged += (s, e) =>
            {
                if (_suppressUiEvents) return;
                _config.StartMinimized = _chkStartMinimized.Checked;
                SaveAndSync();
            };

            var lblInterval = new Label
            {
                Text = "Interval kontroly (s):",
                AutoSize = true,
                Margin = new Padding(0, 7, 6, 0)
            };

            _numPollSeconds = new NumericUpDown
            {
                Width = 60,
                DecimalPlaces = 1,
                Increment = 0.5m,
                Minimum = 0.5m,
                Maximum = 30.0m,
                Margin = new Padding(0, 3, 18, 0),
                Value = (decimal)Math.Max(0.5, Math.Min(30.0, _config.PollIntervalMs / 1000.0))
            };
            _numPollSeconds.ValueChanged += (s, e) =>
            {
                if (_suppressUiEvents) return;
                _config.PollIntervalMs = (int)Math.Round(_numPollSeconds.Value * 1000m);
                SaveAndSync();
                UpdateMonitoringUiState();
            };

            _statusLabel = new Label
            {
                Text = "",
                AutoSize = true,
                ForeColor = Color.FromArgb(95, 105, 118),
                Margin = new Padding(0, 7, 0, 0)
            };

            settingsBar.Controls.AddRange(new Control[]
            {
                _chkAutostart, _chkStartMinimized, lblInterval, _numPollSeconds, _statusLabel
            });

            _logBox = new TextBox
            {
                Dock = DockStyle.Fill,
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 8.5f),
                BackColor = Color.FromArgb(248, 249, 251),
                ForeColor = Color.FromArgb(50, 56, 66)
            };

            bottomPanel.Controls.Add(_logBox);
            bottomPanel.Controls.Add(settingsBar);

            // Main content area
            var bodyPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Padding = new Padding(14)
            };

            // Left column: Rules list
            var leftPanel = new Panel
            {
                Dock = DockStyle.Left,
                Width = 285,
                Padding = new Padding(0, 0, 12, 0)
            };

            var lblRules = new Label
            {
                Text = "Pravidla (Trigger → Aplikace)",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                Dock = DockStyle.Top,
                Height = 26,
                TextAlign = ContentAlignment.BottomLeft,
                Padding = new Padding(2, 0, 0, 4)
            };

            var leftBtnBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 40,
                ColumnCount = 2,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 0)
            };
            leftBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
            leftBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));

            _btnAddRule = new Button
            {
                Text = "+ Nové pravidlo",
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 3, 0),
                FlatStyle = FlatStyle.System
            };
            _btnAddRule.Click += BtnAddRule_Click;

            _btnDeleteRule = new Button
            {
                Text = "Smazat",
                Dock = DockStyle.Fill,
                Margin = new Padding(3, 0, 0, 0),
                FlatStyle = FlatStyle.System
            };
            _btnDeleteRule.Click += BtnDeleteRule_Click;

            leftBtnBar.Controls.Add(_btnAddRule, 0, 0);
            leftBtnBar.Controls.Add(_btnDeleteRule, 1, 0);

            _rulesList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false,
                CheckBoxes = true,
                BackColor = Color.White
            };
            _rulesList.Columns.Add("Pravidlo", 140);
            _rulesList.Columns.Add("Trigger", 120);
            _rulesList.SelectedIndexChanged += RulesList_SelectedIndexChanged;
            _rulesList.ItemChecked += RulesList_ItemChecked;

            leftPanel.Controls.Add(_rulesList);
            leftPanel.Controls.Add(leftBtnBar);
            leftPanel.Controls.Add(lblRules);

            // Right column: Rule editor
            var rightHost = new Panel
            {
                Dock = DockStyle.Fill,
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Padding = new Padding(16)
            };

            _lblEmptyHint = new Label
            {
                Text = "Klikněte na „+ Nové pravidlo“ vlevo a vyberte aplikaci,\nkterá má spustit další programy (např. eurotrucks2.exe nebo Le Mans Ultimate.exe).",
                ForeColor = Color.FromArgb(110, 118, 129),
                TextAlign = ContentAlignment.MiddleCenter,
                Dock = DockStyle.Fill
            };

            _editorPanel = new Panel
            {
                Dock = DockStyle.Fill,
                Visible = false
            };

            // Top section inside editor: Name + Enabled + Trigger exe + DisplayMagician
            var editorTop = new TableLayoutPanel
            {
                Dock = DockStyle.Top,
                Height = 270,
                ColumnCount = 3,
                RowCount = 6
            };
            editorTop.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            editorTop.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editorTop.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editorTop.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 0: label name
            editorTop.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 1: textbox name + enabled
            editorTop.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 2: label trigger
            editorTop.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 3: textbox trigger + browse + running
            editorTop.RowStyles.Add(new RowStyle(SizeType.AutoSize)); // 4: DisplayMagician group box
            editorTop.RowStyles.Add(new RowStyle(SizeType.Percent, 100f)); // 5: label companions

            var lblName = new Label
            {
                Text = "Název pravidla:",
                AutoSize = true,
                Margin = new Padding(0, 0, 0, 3)
            };
            editorTop.SetColumnSpan(lblName, 3);

            _txtRuleName = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 0, 10, 8)
            };
            _txtRuleName.TextChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                _selectedRule.Name = _txtRuleName.Text;
                SaveAndSync();
                RefreshSelectedRuleRow();
            };

            _chkRuleEnabled = new CheckBox
            {
                Text = "Aktivní",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 2, 0, 8)
            };
            editorTop.SetColumnSpan(_chkRuleEnabled, 2);
            _chkRuleEnabled.CheckedChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                _selectedRule.Enabled = _chkRuleEnabled.Checked;
                SaveAndSync();
                RefreshSelectedRuleRow();
            };

            var lblTrigger = new Label
            {
                Text = "Trigger aplikace (proces .exe, při jehož spuštění se akce provede):",
                AutoSize = true,
                Margin = new Padding(0, 4, 0, 3)
            };
            editorTop.SetColumnSpan(lblTrigger, 3);

            _txtTriggerExe = new TextBox
            {
                Dock = DockStyle.Fill,
                Margin = new Padding(0, 1, 6, 8)
            };
            _txtTriggerExe.TextChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                _selectedRule.TriggerProcess = _txtTriggerExe.Text.Trim();
                SaveAndSync();
                RefreshSelectedRuleRow();
            };

            _btnBrowseTrigger = new Button
            {
                Text = "Procházet…",
                Size = new Size(92, 27),
                Margin = new Padding(0, 0, 6, 8),
                FlatStyle = FlatStyle.System
            };
            _btnBrowseTrigger.Click += BtnBrowseTrigger_Click;

            _btnPickRunning = new Button
            {
                Text = "Běžící…",
                Size = new Size(88, 27),
                Margin = new Padding(0, 0, 0, 8),
                FlatStyle = FlatStyle.System
            };
            _btnPickRunning.Click += BtnPickRunning_Click;

            // DisplayMagician / NVIDIA Surround group
            var grpDisplay = new GroupBox
            {
                Text = "Displej / DisplayMagician (NVIDIA Surround)",
                Dock = DockStyle.Fill,
                Height = 114,
                Margin = new Padding(0, 4, 0, 6),
                Padding = new Padding(10, 6, 10, 6)
            };
            editorTop.SetColumnSpan(grpDisplay, 3);

            var dmGrid = new TableLayoutPanel
            {
                Dock = DockStyle.Fill,
                ColumnCount = 4,
                RowCount = 3
            };
            dmGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            dmGrid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            dmGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            dmGrid.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            dmGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            dmGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            dmGrid.RowStyles.Add(new RowStyle(SizeType.AutoSize));

            var lblDmStart = new Label
            {
                Text = "Při startu:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 8, 4)
            };
            _cmbDisplayStart = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 1, 6, 4)
            };
            _cmbDisplayStart.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                var item = _cmbDisplayStart.SelectedItem as ProfileComboItem;
                _selectedRule.DisplayProfileOnStart = (item == null || item.Value == ProfileChoiceNone) ? "" : item.Value;
                SaveAndSync();
            };

            _btnRefreshProfiles = new Button
            {
                Text = "Obnovit",
                Size = new Size(72, 25),
                Margin = new Padding(0, 0, 4, 4),
                FlatStyle = FlatStyle.System
            };
            _btnRefreshProfiles.Click += (s, e) =>
            {
                RefreshDisplayProfiles(true);
                ApplyDisplaySelectionsToUi();
            };

            _btnTestDisplayStart = new Button
            {
                Text = "Test",
                Size = new Size(56, 25),
                Margin = new Padding(0, 0, 0, 4),
                FlatStyle = FlatStyle.System
            };
            _btnTestDisplayStart.Click += (s, e) =>
            {
                if (_selectedRule == null || string.IsNullOrWhiteSpace(_selectedRule.DisplayProfileOnStart))
                {
                    MessageBox.Show(this, "Vyberte prosím profil, který se má aktivovat při startu.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _watcher.SwitchDisplayProfileAsync(_selectedRule.DisplayProfileOnStart, "test startu");
            };

            var lblDmExit = new Label
            {
                Text = "Po ukončení:",
                AutoSize = true,
                Anchor = AnchorStyles.Left,
                Margin = new Padding(0, 4, 8, 4)
            };
            _cmbDisplayExit = new ComboBox
            {
                Dock = DockStyle.Fill,
                DropDownStyle = ComboBoxStyle.DropDownList,
                Margin = new Padding(0, 1, 6, 4)
            };
            _cmbDisplayExit.SelectedIndexChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                var item = _cmbDisplayExit.SelectedItem as ProfileComboItem;
                if (item == null || item.Value == ProfileChoiceNone)
                {
                    _selectedRule.DisplayProfileOnExit = "";
                    _selectedRule.RestorePreviousProfileOnExit = false;
                }
                else if (item.Value == ProfileChoiceRestore)
                {
                    _selectedRule.DisplayProfileOnExit = "";
                    _selectedRule.RestorePreviousProfileOnExit = true;
                }
                else
                {
                    _selectedRule.DisplayProfileOnExit = item.Value;
                    _selectedRule.RestorePreviousProfileOnExit = false;
                }
                SaveAndSync();
            };

            _btnTestDisplayExit = new Button
            {
                Text = "Test",
                Size = new Size(56, 25),
                Margin = new Padding(0, 0, 0, 4),
                FlatStyle = FlatStyle.System
            };
            _btnTestDisplayExit.Click += (s, e) =>
            {
                if (_selectedRule == null || string.IsNullOrWhiteSpace(_selectedRule.DisplayProfileOnExit))
                {
                    MessageBox.Show(this, "Vyberte prosím konkrétní profil po ukončení (např. Independent monitors).", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                _watcher.SwitchDisplayProfileAsync(_selectedRule.DisplayProfileOnExit, "test ukončení");
            };

            var dmWaitPanel = new FlowLayoutPanel
            {
                Dock = DockStyle.Fill,
                AutoSize = true,
                FlowDirection = FlowDirection.LeftToRight,
                WrapContents = false,
                Margin = new Padding(0, 2, 0, 0)
            };
            dmGrid.SetColumnSpan(dmWaitPanel, 4);

            var lblDmWait = new Label
            {
                Text = "Pauza po přepnutí před spuštěním aplikací (s):",
                AutoSize = true,
                Margin = new Padding(0, 4, 6, 0)
            };
            _numDisplayWait = new NumericUpDown
            {
                Width = 52,
                Minimum = 0,
                Maximum = 30,
                Margin = new Padding(0, 1, 14, 0)
            };
            _numDisplayWait.ValueChanged += (s, e) =>
            {
                if (_suppressUiEvents || _selectedRule == null) return;
                _selectedRule.WaitAfterDisplaySwitchSeconds = (int)_numDisplayWait.Value;
                SaveAndSync();
            };

            _lblDisplayStatus = new Label
            {
                Text = "",
                AutoSize = true,
                ForeColor = Color.FromArgb(95, 105, 118),
                Margin = new Padding(0, 4, 0, 0)
            };

            dmWaitPanel.Controls.Add(lblDmWait);
            dmWaitPanel.Controls.Add(_numDisplayWait);
            dmWaitPanel.Controls.Add(_lblDisplayStatus);

            dmGrid.Controls.Add(lblDmStart, 0, 0);
            dmGrid.Controls.Add(_cmbDisplayStart, 1, 0);
            dmGrid.Controls.Add(_btnRefreshProfiles, 2, 0);
            dmGrid.Controls.Add(_btnTestDisplayStart, 3, 0);
            dmGrid.Controls.Add(lblDmExit, 0, 1);
            dmGrid.Controls.Add(_cmbDisplayExit, 1, 1);
            dmGrid.SetColumnSpan(_cmbDisplayExit, 2);
            dmGrid.Controls.Add(_btnTestDisplayExit, 3, 1);
            dmGrid.Controls.Add(dmWaitPanel, 0, 2);

            grpDisplay.Controls.Add(dmGrid);

            var lblComp = new Label
            {
                Text = "Doprovodné aplikace (spustí se automaticky):",
                Font = new Font("Segoe UI", 9.5f, FontStyle.Bold),
                AutoSize = true,
                Anchor = AnchorStyles.Bottom | AnchorStyles.Left,
                Margin = new Padding(0, 4, 0, 5)
            };
            editorTop.SetColumnSpan(lblComp, 3);

            editorTop.Controls.Add(lblName, 0, 0);
            editorTop.Controls.Add(_txtRuleName, 0, 1);
            editorTop.Controls.Add(_chkRuleEnabled, 1, 1);
            editorTop.Controls.Add(lblTrigger, 0, 2);
            editorTop.Controls.Add(_txtTriggerExe, 0, 3);
            editorTop.Controls.Add(_btnBrowseTrigger, 1, 3);
            editorTop.Controls.Add(_btnPickRunning, 2, 3);
            editorTop.Controls.Add(grpDisplay, 0, 4);
            editorTop.Controls.Add(lblComp, 0, 5);

            // Bottom button bar inside editor (ALWAYS visible!)
            var editorBtnBar = new TableLayoutPanel
            {
                Dock = DockStyle.Bottom,
                Height = 42,
                ColumnCount = 5,
                RowCount = 1,
                Padding = new Padding(0, 8, 0, 0)
            };
            editorBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editorBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editorBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
            editorBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
            editorBtnBar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

            _btnAddCompanion = new Button
            {
                Text = "+ Přidat aplikaci",
                Size = new Size(130, 32),
                Margin = new Padding(0, 0, 6, 0),
                FlatStyle = FlatStyle.System
            };
            _btnAddCompanion.Click += BtnAddCompanion_Click;

            _btnEditCompanion = new Button
            {
                Text = "Upravit",
                Size = new Size(86, 32),
                Margin = new Padding(0, 0, 6, 0),
                FlatStyle = FlatStyle.System
            };
            _btnEditCompanion.Click += (s, e) => EditSelectedCompanion();

            _btnRemoveCompanion = new Button
            {
                Text = "Odebrat",
                Size = new Size(86, 32),
                Margin = new Padding(0, 0, 6, 0),
                FlatStyle = FlatStyle.System
            };
            _btnRemoveCompanion.Click += BtnRemoveCompanion_Click;

            _btnTestRule = new Button
            {
                Text = "Otestovat nyní",
                Size = new Size(118, 32),
                Margin = new Padding(0),
                FlatStyle = FlatStyle.System
            };
            _btnTestRule.Click += (s, e) =>
            {
                if (_selectedRule == null) return;
                _watcher.TriggerRuleManually(_selectedRule);
            };

            editorBtnBar.Controls.Add(_btnAddCompanion, 0, 0);
            editorBtnBar.Controls.Add(_btnEditCompanion, 1, 0);
            editorBtnBar.Controls.Add(_btnRemoveCompanion, 2, 0);
            editorBtnBar.Controls.Add(_btnTestRule, 4, 0);

            _companionsList = new ListView
            {
                Dock = DockStyle.Fill,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                HideSelection = false
            };
            _companionsList.Columns.Add("Aplikace", 150);
            _companionsList.Columns.Add("Zpoždění", 72);
            _companionsList.Columns.Add("Volby", 160);
            _companionsList.Columns.Add("Cesta", 220);
            _companionsList.DoubleClick += (s, e) => EditSelectedCompanion();

            // Add Fill control FIRST so WinForms docks Top & Bottom around it cleanly
            _editorPanel.Controls.Add(_companionsList);
            _editorPanel.Controls.Add(editorBtnBar);
            _editorPanel.Controls.Add(editorTop);

            rightHost.Controls.Add(_editorPanel);
            rightHost.Controls.Add(_lblEmptyHint);

            bodyPanel.Controls.Add(rightHost);
            bodyPanel.Controls.Add(leftPanel);

            Controls.Add(bodyPanel);
            Controls.Add(bottomPanel);
            Controls.Add(headerPanel);
        }

        private void InitializeTray()
        {
            var menu = new ContextMenuStrip();
            var openItem = new ToolStripMenuItem("Otevřít AppTrigger");
            openItem.Font = new Font(openItem.Font, FontStyle.Bold);
            openItem.Click += (s, e) => ShowMainWindow();

            _trayToggleItem = new ToolStripMenuItem("Pozastavit sledování");
            _trayToggleItem.Click += (s, e) =>
            {
                _config.MonitoringEnabled = !_config.MonitoringEnabled;
                SaveAndSync();
                _suppressUiEvents = true;
                _chkMonitoring.Checked = _config.MonitoringEnabled;
                _suppressUiEvents = false;
                UpdateMonitoringUiState();
            };

            var exitItem = new ToolStripMenuItem("Ukončit");
            exitItem.Click += (s, e) =>
            {
                _allowClose = true;
                Close();
            };

            menu.Items.Add(openItem);
            menu.Items.Add(_trayToggleItem);
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(exitItem);

            _trayIcon = new NotifyIcon
            {
                Icon = _iconActive,
                Text = "AppTrigger",
                ContextMenuStrip = menu,
                Visible = true
            };
            _trayIcon.DoubleClick += (s, e) => ShowMainWindow();
        }

        private void ShowMainWindow()
        {
            Show();
            ShowInTaskbar = true;
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (!_allowClose && e.CloseReason == CloseReason.UserClosing)
            {
                e.Cancel = true;
                Hide();
                ShowInTaskbar = false;
                return;
            }

            if (_watcher != null) _watcher.Dispose();
            if (_trayIcon != null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
            }
            if (_iconActive != null) _iconActive.Dispose();
            if (_iconPaused != null) _iconPaused.Dispose();
            base.OnFormClosing(e);
        }

        private void UpdateMonitoringUiState()
        {
            bool active = _config.MonitoringEnabled;
            _chkMonitoring.Text = active ? "● Sledování aktivní" : "○ Pozastaveno";
            _chkMonitoring.BackColor = active ? Color.FromArgb(228, 243, 255) : Color.FromArgb(240, 241, 243);
            _chkMonitoring.ForeColor = active ? Color.FromArgb(0, 95, 184) : Color.FromArgb(95, 105, 118);
            _chkMonitoring.FlatAppearance.BorderColor = active ? Color.FromArgb(0, 120, 212) : Color.FromArgb(195, 200, 208);

            if (_trayIcon != null)
            {
                _trayIcon.Icon = active ? _iconActive : _iconPaused;
                _trayIcon.Text = active ? "AppTrigger (aktivní)" : "AppTrigger (pozastaveno)";
            }
            if (_trayToggleItem != null)
            {
                _trayToggleItem.Text = active ? "Pozastavit sledování" : "Obnovit sledování";
            }
            Icon = active ? _iconActive : _iconPaused;

            string intervalText = (_config.PollIntervalMs / 1000.0).ToString("0.#") + " s";
            _statusLabel.Text = active ? ("Aktivní · kontrola každých " + intervalText) : "Pozastaveno";
        }

        private void LoadRulesIntoList(string selectId)
        {
            _suppressUiEvents = true;
            _rulesList.BeginUpdate();
            _rulesList.Items.Clear();

            ListViewItem toSelect = null;
            foreach (var r in _config.Rules)
            {
                var lvi = new ListViewItem(string.IsNullOrWhiteSpace(r.Name) ? "(bez názvu)" : r.Name);
                lvi.SubItems.Add(ProcessWatcher.NormalizeExeName(r.TriggerProcess));
                lvi.Checked = r.Enabled;
                lvi.Tag = r;
                _rulesList.Items.Add(lvi);
                if (selectId != null && r.Id == selectId) toSelect = lvi;
            }

            if (toSelect == null && _rulesList.Items.Count > 0) toSelect = _rulesList.Items[0];
            if (toSelect != null) toSelect.Selected = true;

            _rulesList.EndUpdate();
            _suppressUiEvents = false;

            ShowSelectedRule(toSelect != null ? toSelect.Tag as TriggerRule : null);
        }

        private void RefreshSelectedRuleRow()
        {
            if (_selectedRule == null) return;
            _suppressUiEvents = true;
            foreach (ListViewItem lvi in _rulesList.Items)
            {
                if (lvi.Tag == _selectedRule)
                {
                    lvi.Text = string.IsNullOrWhiteSpace(_selectedRule.Name) ? "(bez názvu)" : _selectedRule.Name;
                    lvi.SubItems[1].Text = ProcessWatcher.NormalizeExeName(_selectedRule.TriggerProcess);
                    lvi.Checked = _selectedRule.Enabled;
                    break;
                }
            }
            _suppressUiEvents = false;
        }

        private void ShowSelectedRule(TriggerRule rule)
        {
            _selectedRule = rule;
            _suppressUiEvents = true;

            if (rule == null)
            {
                _editorPanel.Visible = false;
                _lblEmptyHint.Visible = true;
                _btnDeleteRule.Enabled = false;
            }
            else
            {
                _lblEmptyHint.Visible = false;
                _editorPanel.Visible = true;
                _btnDeleteRule.Enabled = true;

                _txtRuleName.Text = rule.Name ?? "";
                _chkRuleEnabled.Checked = rule.Enabled;
                _txtTriggerExe.Text = rule.TriggerProcess ?? "";
                _numDisplayWait.Value = Math.Max(0, Math.Min(30, rule.WaitAfterDisplaySwitchSeconds));
                ApplyDisplaySelectionsToUi();
                PopulateCompanionsList();
            }

            _suppressUiEvents = false;
        }

        private void RefreshDisplayProfiles(bool logResult)
        {
            string consoleExe = DisplayMagicianHelper.FindConsoleExe(_config.DisplayMagicianConsolePath);
            _displayProfiles = string.IsNullOrEmpty(consoleExe)
                ? new List<DisplayProfileInfo>()
                : DisplayMagicianHelper.GetProfiles(consoleExe);

            bool prevSuppress = _suppressUiEvents;
            _suppressUiEvents = true;

            _cmbDisplayStart.Items.Clear();
            _cmbDisplayStart.Items.Add(new ProfileComboItem { Value = ProfileChoiceNone, Label = "(neměnit)" });

            _cmbDisplayExit.Items.Clear();
            _cmbDisplayExit.Items.Add(new ProfileComboItem { Value = ProfileChoiceNone, Label = "(neměnit)" });
            _cmbDisplayExit.Items.Add(new ProfileComboItem { Value = ProfileChoiceRestore, Label = "(vrátit předchozí profil)" });

            foreach (var p in _displayProfiles)
            {
                _cmbDisplayStart.Items.Add(new ProfileComboItem { Value = p.Name, Label = p.Name });
                _cmbDisplayExit.Items.Add(new ProfileComboItem { Value = p.Name, Label = p.Name });
            }

            if (string.IsNullOrEmpty(consoleExe))
            {
                _lblDisplayStatus.Text = "DisplayMagician nenalezen";
                _lblDisplayStatus.ForeColor = Color.FromArgb(165, 90, 40);
            }
            else
            {
                _lblDisplayStatus.Text = "Načteno profilů: " + _displayProfiles.Count;
                _lblDisplayStatus.ForeColor = Color.FromArgb(40, 120, 70);
            }

            _suppressUiEvents = prevSuppress;

            if (logResult)
            {
                AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] DisplayMagician: nalezeno profilů " + _displayProfiles.Count + (string.IsNullOrEmpty(consoleExe) ? " (DisplayMagicianConsole.exe nenalezen)" : ""));
            }
        }

        private void ApplyDisplaySelectionsToUi()
        {
            if (_selectedRule == null) return;
            bool prevSuppress = _suppressUiEvents;
            _suppressUiEvents = true;

            SelectComboByValue(_cmbDisplayStart, string.IsNullOrWhiteSpace(_selectedRule.DisplayProfileOnStart) ? ProfileChoiceNone : _selectedRule.DisplayProfileOnStart);

            if (!string.IsNullOrWhiteSpace(_selectedRule.DisplayProfileOnExit))
            {
                SelectComboByValue(_cmbDisplayExit, _selectedRule.DisplayProfileOnExit);
            }
            else if (_selectedRule.RestorePreviousProfileOnExit)
            {
                SelectComboByValue(_cmbDisplayExit, ProfileChoiceRestore);
            }
            else
            {
                SelectComboByValue(_cmbDisplayExit, ProfileChoiceNone);
            }

            _suppressUiEvents = prevSuppress;
        }

        private static void SelectComboByValue(ComboBox cmb, string value)
        {
            for (int i = 0; i < cmb.Items.Count; i++)
            {
                var item = cmb.Items[i] as ProfileComboItem;
                if (item != null && string.Equals(item.Value, value, StringComparison.OrdinalIgnoreCase))
                {
                    cmb.SelectedIndex = i;
                    return;
                }
            }
            if (cmb.Items.Count > 0) cmb.SelectedIndex = 0;
        }

        private void PopulateCompanionsList()
        {
            _companionsList.BeginUpdate();
            _companionsList.Items.Clear();

            if (_selectedRule != null && _selectedRule.Companions != null)
            {
                foreach (var c in _selectedRule.Companions)
                {
                    var lvi = new ListViewItem(c.DisplayName);
                    lvi.SubItems.Add(c.DelaySeconds > 0 ? (c.DelaySeconds + " s") : "Ihned");

                    string opts = "";
                    if (c.SkipIfRunning) opts += "Bez duplikátu";
                    if (c.StartMinimized) opts += (opts.Length > 0 ? ", " : "") + "Minimalizovaně";
                    if (c.CloseOnExit) opts += (opts.Length > 0 ? ", " : "") + "Zavřít s hrou";
                    lvi.SubItems.Add(opts);
                    lvi.SubItems.Add(c.Path ?? "");
                    lvi.Tag = c;
                    _companionsList.Items.Add(lvi);
                }
            }

            _companionsList.EndUpdate();
        }

        private void RulesList_SelectedIndexChanged(object sender, EventArgs e)
        {
            if (_suppressUiEvents) return;
            if (_rulesList.SelectedItems.Count > 0)
            {
                ShowSelectedRule(_rulesList.SelectedItems[0].Tag as TriggerRule);
            }
            else
            {
                ShowSelectedRule(null);
            }
        }

        private void RulesList_ItemChecked(object sender, ItemCheckedEventArgs e)
        {
            if (_suppressUiEvents) return;
            var rule = e.Item.Tag as TriggerRule;
            if (rule == null) return;
            rule.Enabled = e.Item.Checked;
            if (_selectedRule == rule)
            {
                _suppressUiEvents = true;
                _chkRuleEnabled.Checked = rule.Enabled;
                _suppressUiEvents = false;
            }
            SaveAndSync();
        }

        private void BtnAddRule_Click(object sender, EventArgs e)
        {
            var rule = new TriggerRule
            {
                Name = "Nové pravidlo",
                Enabled = true,
                TriggerProcess = ""
            };
            _config.Rules.Add(rule);
            SaveAndSync();
            LoadRulesIntoList(rule.Id);
            _txtRuleName.Focus();
            _txtRuleName.SelectAll();
        }

        private void BtnDeleteRule_Click(object sender, EventArgs e)
        {
            if (_selectedRule == null) return;
            var res = MessageBox.Show(
                this,
                "Opravdu chcete smazat pravidlo „" + _selectedRule.Name + "“?",
                "Smazat pravidlo",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question);
            if (res != DialogResult.Yes) return;

            _config.Rules.Remove(_selectedRule);
            SaveAndSync();
            LoadRulesIntoList(null);
        }

        private void BtnBrowseTrigger_Click(object sender, EventArgs e)
        {
            if (_selectedRule == null) return;
            using (var ofd = new OpenFileDialog())
            {
                ofd.Title = "Vyberte spouštěcí (trigger) aplikaci";
                ofd.Filter = "Spustitelné soubory (*.exe)|*.exe|Všechny soubory (*.*)|*.*";
                if (ofd.ShowDialog(this) == DialogResult.OK)
                {
                    string exeName = Path.GetFileName(ofd.FileName);
                    _selectedRule.TriggerDisplayPath = ofd.FileName;
                    _selectedRule.TriggerProcess = exeName;

                    _suppressUiEvents = true;
                    _txtTriggerExe.Text = exeName;
                    if (_txtRuleName.Text == "Nové pravidlo")
                    {
                        string autoName = Path.GetFileNameWithoutExtension(exeName);
                        _txtRuleName.Text = autoName;
                        _selectedRule.Name = autoName;
                    }
                    _suppressUiEvents = false;

                    SaveAndSync();
                    RefreshSelectedRuleRow();
                }
            }
        }

        private void BtnPickRunning_Click(object sender, EventArgs e)
        {
            if (_selectedRule == null) return;
            using (var picker = new ProcessPickerForm())
            {
                if (picker.ShowDialog(this) == DialogResult.OK && !string.IsNullOrEmpty(picker.SelectedExeName))
                {
                    _selectedRule.TriggerProcess = picker.SelectedExeName;
                    _selectedRule.TriggerDisplayPath = picker.SelectedFullPath ?? "";

                    _suppressUiEvents = true;
                    _txtTriggerExe.Text = picker.SelectedExeName;
                    if (_txtRuleName.Text == "Nové pravidlo")
                    {
                        string autoName = Path.GetFileNameWithoutExtension(picker.SelectedExeName);
                        _txtRuleName.Text = autoName;
                        _selectedRule.Name = autoName;
                    }
                    _suppressUiEvents = false;

                    SaveAndSync();
                    RefreshSelectedRuleRow();
                }
            }
        }

        private void BtnAddCompanion_Click(object sender, EventArgs e)
        {
            if (_selectedRule == null) return;
            using (var dlg = new CompanionEditForm(null))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
                {
                    _selectedRule.Companions.Add(dlg.Result);
                    SaveAndSync();
                    PopulateCompanionsList();
                }
            }
        }

        private void EditSelectedCompanion()
        {
            if (_selectedRule == null || _companionsList.SelectedItems.Count == 0) return;
            var current = _companionsList.SelectedItems[0].Tag as CompanionApp;
            if (current == null) return;

            int idx = _selectedRule.Companions.IndexOf(current);
            if (idx < 0) return;

            using (var dlg = new CompanionEditForm(current))
            {
                if (dlg.ShowDialog(this) == DialogResult.OK && dlg.Result != null)
                {
                    _selectedRule.Companions[idx] = dlg.Result;
                    SaveAndSync();
                    PopulateCompanionsList();
                }
            }
        }

        private void BtnRemoveCompanion_Click(object sender, EventArgs e)
        {
            if (_selectedRule == null || _companionsList.SelectedItems.Count == 0) return;
            var current = _companionsList.SelectedItems[0].Tag as CompanionApp;
            if (current == null) return;

            _selectedRule.Companions.Remove(current);
            SaveAndSync();
            PopulateCompanionsList();
        }

        private void SaveAndSync()
        {
            try
            {
                ConfigStore.Save(_config);
                _watcher.UpdateConfig(_config);
            }
            catch (Exception ex)
            {
                AppendLog("[" + DateTime.Now.ToString("HH:mm:ss") + "] Chyba ukládání konfigurace: " + ex.Message);
            }
        }

        private void OnWatcherLog(string line)
        {
            if (IsDisposed || !IsHandleCreated) return;
            try
            {
                BeginInvoke(new Action(() => AppendLog(line)));
            }
            catch { }
        }

        private void AppendLog(string line)
        {
            if (_logBox == null || _logBox.IsDisposed) return;
            if (_logBox.TextLength > 12000)
            {
                _logBox.Text = _logBox.Text.Substring(_logBox.TextLength - 6000);
            }
            _logBox.AppendText(line + Environment.NewLine);
        }
    }
}
