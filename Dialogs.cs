using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace AppTrigger
{
    public class ProcessPickerForm : Form
    {
        private readonly TextBox _searchBox;
        private readonly ListView _listView;
        private readonly List<ProcessItem> _allItems = new List<ProcessItem>();

        public string SelectedExeName { get; private set; }
        public string SelectedFullPath { get; private set; }

        private class ProcessItem
        {
            public string ExeName;
            public string WindowTitle;
            public string FullPath;
        }

        public ProcessPickerForm()
        {
            Text = "Vybrat běžící aplikaci";
            Size = new Size(560, 440);
            StartPosition = FormStartPosition.CenterParent;
            MinimumSize = new Size(440, 320);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(245, 246, 248);

            var topLabel = new Label
            {
                Text = "Hledat proces:",
                AutoSize = true,
                Location = new Point(14, 14)
            };

            _searchBox = new TextBox
            {
                Location = new Point(112, 11),
                Width = 340,
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _searchBox.TextChanged += (s, e) => PopulateList();

            var btnRefresh = new Button
            {
                Text = "Obnovit",
                Location = new Point(460, 10),
                Size = new Size(76, 27),
                Anchor = AnchorStyles.Top | AnchorStyles.Right,
                FlatStyle = FlatStyle.System
            };
            btnRefresh.Click += (s, e) => LoadProcesses();

            _listView = new ListView
            {
                Location = new Point(14, 46),
                Size = new Size(522, 304),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                View = View.Details,
                FullRowSelect = true,
                MultiSelect = false,
                GridLines = false,
                HideSelection = false
            };
            _listView.Columns.Add("Proces (.exe)", 210);
            _listView.Columns.Add("Název okna", 290);
            _listView.DoubleClick += (s, e) => AcceptSelection();

            var btnOk = new Button
            {
                Text = "Vybrat",
                DialogResult = DialogResult.None,
                Location = new Point(362, 360),
                Size = new Size(84, 30),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                FlatStyle = FlatStyle.System
            };
            btnOk.Click += (s, e) => AcceptSelection();

            var btnCancel = new Button
            {
                Text = "Zrušit",
                DialogResult = DialogResult.Cancel,
                Location = new Point(452, 360),
                Size = new Size(84, 30),
                Anchor = AnchorStyles.Bottom | AnchorStyles.Right,
                FlatStyle = FlatStyle.System
            };

            Controls.AddRange(new Control[] { topLabel, _searchBox, btnRefresh, _listView, btnOk, btnCancel });
            AcceptButton = btnOk;
            CancelButton = btnCancel;

            LoadProcesses();
        }

        private void LoadProcesses()
        {
            _allItems.Clear();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var p in Process.GetProcesses())
            {
                try
                {
                    string exe = p.ProcessName + ".exe";
                    string title = "";
                    try { title = p.MainWindowTitle ?? ""; } catch { }
                    string fullPath = "";
                    try { fullPath = p.MainModule != null ? p.MainModule.FileName : ""; } catch { }

                    // Prefer entries that have a window title
                    if (seen.Contains(exe))
                    {
                        if (!string.IsNullOrEmpty(title))
                        {
                            var existing = _allItems.FirstOrDefault(x => x.ExeName.Equals(exe, StringComparison.OrdinalIgnoreCase));
                            if (existing != null && string.IsNullOrEmpty(existing.WindowTitle))
                            {
                                existing.WindowTitle = title;
                                if (string.IsNullOrEmpty(existing.FullPath)) existing.FullPath = fullPath;
                            }
                        }
                        continue;
                    }

                    seen.Add(exe);
                    _allItems.Add(new ProcessItem
                    {
                        ExeName = exe,
                        WindowTitle = title,
                        FullPath = fullPath
                    });
                }
                catch
                {
                    // Skip inaccessible system processes
                }
                finally
                {
                    p.Dispose();
                }
            }

            _allItems.Sort((a, b) =>
            {
                bool aHasTitle = !string.IsNullOrEmpty(a.WindowTitle);
                bool bHasTitle = !string.IsNullOrEmpty(b.WindowTitle);
                if (aHasTitle != bHasTitle) return bHasTitle.CompareTo(aHasTitle);
                return string.Compare(a.ExeName, b.ExeName, StringComparison.OrdinalIgnoreCase);
            });

            PopulateList();
        }

        private void PopulateList()
        {
            string filter = (_searchBox.Text ?? "").Trim();
            _listView.BeginUpdate();
            _listView.Items.Clear();
            foreach (var item in _allItems)
            {
                if (!string.IsNullOrEmpty(filter))
                {
                    bool match = item.ExeName.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0 ||
                                 item.WindowTitle.IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0;
                    if (!match) continue;
                }

                var lvi = new ListViewItem(item.ExeName);
                lvi.SubItems.Add(item.WindowTitle);
                lvi.Tag = item;
                _listView.Items.Add(lvi);
            }
            _listView.EndUpdate();
        }

        private void AcceptSelection()
        {
            if (_listView.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "Vyberte prosím proces ze seznamu.", "Info", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var item = _listView.SelectedItems[0].Tag as ProcessItem;
            if (item != null)
            {
                SelectedExeName = item.ExeName;
                SelectedFullPath = item.FullPath;
                DialogResult = DialogResult.OK;
                Close();
            }
        }
    }

    public class CompanionEditForm : Form
    {
        private readonly TextBox _pathBox;
        private readonly TextBox _argsBox;
        private readonly TextBox _workDirBox;
        private readonly NumericUpDown _delayUpDown;
        private readonly CheckBox _chkSkipRunning;
        private readonly CheckBox _chkCloseOnExit;
        private readonly CheckBox _chkStartMin;

        public CompanionApp Result { get; private set; }

        public CompanionEditForm(CompanionApp existing)
        {
            Text = existing == null ? "Přidat doprovodnou aplikaci" : "Upravit doprovodnou aplikaci";
            Size = new Size(540, 325);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.FromArgb(245, 246, 248);

            var data = existing ?? new CompanionApp();

            var lblPath = new Label { Text = "Cesta k aplikaci (.exe / .lnk / .bat):", Location = new Point(16, 14), AutoSize = true };
            _pathBox = new TextBox { Location = new Point(16, 36), Width = 408, Text = data.Path ?? "" };
            var btnBrowse = new Button { Text = "Procházet…", Location = new Point(430, 34), Size = new Size(84, 27), FlatStyle = FlatStyle.System };
            btnBrowse.Click += (s, e) =>
            {
                using (var ofd = new OpenFileDialog())
                {
                    ofd.Title = "Vyberte aplikaci ke spuštění";
                    ofd.Filter = "Aplikace a zástupci (*.exe;*.lnk;*.bat;*.cmd)|*.exe;*.lnk;*.bat;*.cmd|Všechny soubory (*.*)|*.*";
                    if (ofd.ShowDialog(this) == DialogResult.OK)
                    {
                        _pathBox.Text = ofd.FileName;
                        if (string.IsNullOrWhiteSpace(_workDirBox.Text))
                        {
                            try
                            {
                                _workDirBox.Text = Path.GetDirectoryName(ofd.FileName) ?? "";
                            }
                            catch { }
                        }
                    }
                }
            };

            var lblArgs = new Label { Text = "Argumenty (volitelné):", Location = new Point(16, 72), AutoSize = true };
            _argsBox = new TextBox { Location = new Point(16, 94), Width = 498, Text = data.Arguments ?? "" };

            var lblWorkDir = new Label { Text = "Pracovní složka (volitelná):", Location = new Point(16, 128), AutoSize = true };
            _workDirBox = new TextBox { Location = new Point(16, 150), Width = 408, Text = data.WorkingDirectory ?? "" };
            var btnDir = new Button { Text = "Složka…", Location = new Point(430, 148), Size = new Size(84, 27), FlatStyle = FlatStyle.System };
            btnDir.Click += (s, e) =>
            {
                using (var fbd = new FolderBrowserDialog())
                {
                    if (!string.IsNullOrWhiteSpace(_workDirBox.Text) && Directory.Exists(_workDirBox.Text))
                        fbd.SelectedPath = _workDirBox.Text;
                    if (fbd.ShowDialog(this) == DialogResult.OK)
                        _workDirBox.Text = fbd.SelectedPath;
                }
            };

            var lblDelay = new Label { Text = "Zpoždění spuštění (sekundy):", Location = new Point(16, 189), AutoSize = true };
            _delayUpDown = new NumericUpDown
            {
                Location = new Point(198, 186),
                Width = 72,
                Minimum = 0,
                Maximum = 300,
                Value = Math.Max(0, Math.Min(300, data.DelaySeconds))
            };

            _chkSkipRunning = new CheckBox
            {
                Text = "Nespouštět, pokud už běží",
                Location = new Point(16, 218),
                AutoSize = true,
                Checked = data.SkipIfRunning
            };

            _chkStartMin = new CheckBox
            {
                Text = "Spustit minimalizovaně",
                Location = new Point(225, 218),
                AutoSize = true,
                Checked = data.StartMinimized
            };

            _chkCloseOnExit = new CheckBox
            {
                Text = "Zavřít po ukončení trigger aplikace",
                Location = new Point(16, 245),
                AutoSize = true,
                Checked = data.CloseOnExit
            };

            var btnOk = new Button { Text = "Uložit", Location = new Point(340, 244), Size = new Size(84, 30), FlatStyle = FlatStyle.System };
            btnOk.Click += (s, e) =>
            {
                if (string.IsNullOrWhiteSpace(_pathBox.Text))
                {
                    MessageBox.Show(this, "Zadejte prosím cestu k aplikaci.", "Chybí cesta", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }

                Result = new CompanionApp
                {
                    Path = _pathBox.Text.Trim().Trim('"'),
                    Arguments = _argsBox.Text ?? "",
                    WorkingDirectory = _workDirBox.Text.Trim().Trim('"'),
                    DelaySeconds = (int)_delayUpDown.Value,
                    SkipIfRunning = _chkSkipRunning.Checked,
                    CloseOnExit = _chkCloseOnExit.Checked,
                    StartMinimized = _chkStartMin.Checked
                };
                DialogResult = DialogResult.OK;
                Close();
            };

            var btnCancel = new Button { Text = "Zrušit", DialogResult = DialogResult.Cancel, Location = new Point(430, 244), Size = new Size(84, 30), FlatStyle = FlatStyle.System };

            Controls.AddRange(new Control[]
            {
                lblPath, _pathBox, btnBrowse,
                lblArgs, _argsBox,
                lblWorkDir, _workDirBox, btnDir,
                lblDelay, _delayUpDown,
                _chkSkipRunning, _chkStartMin, _chkCloseOnExit,
                btnOk, btnCancel
            });

            AcceptButton = btnOk;
            CancelButton = btnCancel;
        }
    }
}
