using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace AppTrigger
{
    public class AppConfig
    {
        public int PollIntervalMs { get; set; }
        public bool StartMinimized { get; set; }
        public bool MonitoringEnabled { get; set; }
        public string DisplayMagicianConsolePath { get; set; }
        public List<TriggerRule> Rules { get; set; }

        public AppConfig()
        {
            PollIntervalMs = 2000;
            StartMinimized = false;
            MonitoringEnabled = true;
            DisplayMagicianConsolePath = "";
            Rules = new List<TriggerRule>();
        }
    }

    public class TriggerRule
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public bool Enabled { get; set; }
        public string TriggerProcess { get; set; }
        public string TriggerDisplayPath { get; set; }
        public string DisplayProfileOnStart { get; set; }
        public string DisplayProfileOnExit { get; set; }
        public bool RestorePreviousProfileOnExit { get; set; }
        public int WaitAfterDisplaySwitchSeconds { get; set; }
        public List<CompanionApp> Companions { get; set; }

        public TriggerRule()
        {
            Id = Guid.NewGuid().ToString("N");
            Name = "Nové pravidlo";
            Enabled = true;
            TriggerProcess = "";
            TriggerDisplayPath = "";
            DisplayProfileOnStart = "";
            DisplayProfileOnExit = "";
            RestorePreviousProfileOnExit = false;
            WaitAfterDisplaySwitchSeconds = 0;
            Companions = new List<CompanionApp>();
        }
    }

    public class DisplayProfileInfo
    {
        public string Name { get; set; }
        public string Uuid { get; set; }

        public override string ToString()
        {
            return Name ?? Uuid ?? "";
        }
    }

    public static class DisplayMagicianHelper
    {
        public static string FindConsoleExe(string configuredPath)
        {
            if (!string.IsNullOrWhiteSpace(configuredPath) && File.Exists(configuredPath))
            {
                return configuredPath;
            }

            string[] candidates = new string[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "DisplayMagician", "DisplayMagicianConsole.exe"),
                @"D:\Program Files\DisplayMagician\DisplayMagicianConsole.exe",
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "DisplayMagician", "DisplayMagicianConsole.exe")
            };

            foreach (var c in candidates)
            {
                if (!string.IsNullOrEmpty(c) && File.Exists(c))
                {
                    return c;
                }
            }

            return null;
        }

        public static List<DisplayProfileInfo> GetProfiles(string consoleExe)
        {
            var list = new List<DisplayProfileInfo>();
            if (string.IsNullOrEmpty(consoleExe) || !File.Exists(consoleExe)) return list;

            string output;
            string error;
            if (!RunConsole(consoleExe, "AllProfiles -p", 10000, out output, out error))
            {
                return list;
            }

            if (string.IsNullOrWhiteSpace(output)) return list;

            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line) || line.Equals("NONE", StringComparison.OrdinalIgnoreCase)) continue;
                int sep = line.LastIndexOf('|');
                if (sep > 0 && sep < line.Length - 1)
                {
                    string name = line.Substring(0, sep).Trim();
                    string uuid = line.Substring(sep + 1).Trim();
                    list.Add(new DisplayProfileInfo { Name = name, Uuid = uuid });
                }
            }

            return list;
        }

        public static string GetCurrentProfile(string consoleExe)
        {
            if (string.IsNullOrEmpty(consoleExe) || !File.Exists(consoleExe)) return null;

            string output;
            string error;
            if (!RunConsole(consoleExe, "CurrentProfile -p", 10000, out output, out error))
            {
                return null;
            }

            if (string.IsNullOrWhiteSpace(output)) return null;
            var lines = output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in lines)
            {
                string line = raw.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                if (line.Equals("UNKNOWN", StringComparison.OrdinalIgnoreCase) ||
                    line.Equals("NONE", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }
                return line;
            }
            return null;
        }

        public static bool ChangeProfile(string consoleExe, string profileIdOrName, out string error)
        {
            error = null;
            if (string.IsNullOrEmpty(consoleExe) || !File.Exists(consoleExe))
            {
                error = "DisplayMagicianConsole.exe nebyl nalezen.";
                return false;
            }
            if (string.IsNullOrWhiteSpace(profileIdOrName))
            {
                error = "Není zadán žádný profil.";
                return false;
            }

            string output;
            string stdErr;
            string safeArg = profileIdOrName.Trim().Trim('"');
            bool ok = RunConsole(consoleExe, "ChangeProfile \"" + safeArg + "\"", 30000, out output, out stdErr);
            if (!ok)
            {
                error = !string.IsNullOrWhiteSpace(stdErr) ? stdErr.Trim() : (!string.IsNullOrWhiteSpace(output) ? output.Trim() : "Nepodařilo se přepnout profil.");
            }
            return ok;
        }

        private static bool RunConsole(string exe, string args, int timeoutMs, out string stdOut, out string stdErr)
        {
            stdOut = "";
            stdErr = "";
            try
            {
                var psi = new System.Diagnostics.ProcessStartInfo
                {
                    FileName = exe,
                    Arguments = args,
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardOutputEncoding = Encoding.UTF8,
                    StandardErrorEncoding = Encoding.UTF8
                };

                using (var p = System.Diagnostics.Process.Start(psi))
                {
                    if (p == null)
                    {
                        stdErr = "Nepodařilo se spustit DisplayMagicianConsole.";
                        return false;
                    }

                    var outTask = p.StandardOutput.ReadToEndAsync();
                    var errTask = p.StandardError.ReadToEndAsync();

                    if (!p.WaitForExit(timeoutMs))
                    {
                        try { p.Kill(); } catch { }
                        stdErr = "Časový limit při volání DisplayMagicianConsole vypršel.";
                        return false;
                    }

                    stdOut = outTask.Result ?? "";
                    stdErr = errTask.Result ?? "";
                    return p.ExitCode == 0;
                }
            }
            catch (Exception ex)
            {
                stdErr = ex.Message;
                return false;
            }
        }
    }

    public class CompanionApp
    {
        public string Path { get; set; }
        public string Arguments { get; set; }
        public string WorkingDirectory { get; set; }
        public int DelaySeconds { get; set; }
        public bool SkipIfRunning { get; set; }
        public bool CloseOnExit { get; set; }
        public bool StartMinimized { get; set; }

        public CompanionApp()
        {
            Path = "";
            Arguments = "";
            WorkingDirectory = "";
            DelaySeconds = 0;
            SkipIfRunning = true;
            CloseOnExit = false;
            StartMinimized = false;
        }

        public string DisplayName
        {
            get
            {
                if (string.IsNullOrWhiteSpace(Path)) return "(prázdné)";
                try
                {
                    return System.IO.Path.GetFileNameWithoutExtension(Path);
                }
                catch
                {
                    return Path;
                }
            }
        }
    }

    public static class ConfigStore
    {
        private static readonly object FileLock = new object();
        private static string _resolvedConfigPath;

        public static string ConfigPath
        {
            get
            {
                if (_resolvedConfigPath != null) return _resolvedConfigPath;

                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string portablePath = Path.Combine(baseDir, "config.json");

                if (IsDirectoryWritable(baseDir))
                {
                    _resolvedConfigPath = portablePath;
                }
                else
                {
                    string appDataDir = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                        "AppTrigger");
                    try
                    {
                        if (!Directory.Exists(appDataDir))
                        {
                            Directory.CreateDirectory(appDataDir);
                        }
                    }
                    catch { }
                    _resolvedConfigPath = Path.Combine(appDataDir, "config.json");
                }

                return _resolvedConfigPath;
            }
        }

        private static bool IsDirectoryWritable(string dirPath)
        {
            try
            {
                string testFile = Path.Combine(dirPath, ".apptrigger_write_test_" + Guid.NewGuid().ToString("N"));
                using (var fs = new FileStream(testFile, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    fs.WriteByte(0);
                }
                File.Delete(testFile);
                return true;
            }
            catch
            {
                return false;
            }
        }

        public static AppConfig Load()
        {
            lock (FileLock)
            {
                try
                {
                    if (!File.Exists(ConfigPath))
                    {
                        return new AppConfig();
                    }

                    string json = File.ReadAllText(ConfigPath, Encoding.UTF8);
                    var serializer = new JavaScriptSerializer();
                    var cfg = serializer.Deserialize<AppConfig>(json);
                    if (cfg == null) cfg = new AppConfig();
                    if (cfg.Rules == null) cfg.Rules = new List<TriggerRule>();
                    if (cfg.PollIntervalMs < 500) cfg.PollIntervalMs = 500;
                    if (cfg.PollIntervalMs > 30000) cfg.PollIntervalMs = 30000;

                    foreach (var r in cfg.Rules)
                    {
                        if (string.IsNullOrEmpty(r.Id)) r.Id = Guid.NewGuid().ToString("N");
                        if (r.Companions == null) r.Companions = new List<CompanionApp>();
                    }
                    return cfg;
                }
                catch
                {
                    return new AppConfig();
                }
            }
        }

        public static void Save(AppConfig config)
        {
            lock (FileLock)
            {
                var serializer = new JavaScriptSerializer();
                string raw = serializer.Serialize(config);
                string pretty = FormatJson(raw);
                string tmp = ConfigPath + ".tmp";
                File.WriteAllText(tmp, pretty, Encoding.UTF8);
                if (File.Exists(ConfigPath))
                {
                    File.Delete(ConfigPath);
                }
                File.Move(tmp, ConfigPath);
            }
        }

        private static string FormatJson(string json)
        {
            var sb = new StringBuilder(json.Length * 2);
            int indent = 0;
            bool inQuotes = false;
            bool escape = false;

            for (int i = 0; i < json.Length; i++)
            {
                char ch = json[i];
                if (escape)
                {
                    sb.Append(ch);
                    escape = false;
                    continue;
                }

                if (ch == '\\' && inQuotes)
                {
                    sb.Append(ch);
                    escape = true;
                    continue;
                }

                if (ch == '"')
                {
                    inQuotes = !inQuotes;
                    sb.Append(ch);
                    continue;
                }

                if (inQuotes)
                {
                    sb.Append(ch);
                    continue;
                }

                switch (ch)
                {
                    case '{':
                    case '[':
                        sb.Append(ch);
                        if (i + 1 < json.Length && (json[i + 1] == '}' || json[i + 1] == ']'))
                        {
                            sb.Append(json[++i]);
                        }
                        else
                        {
                            indent++;
                            sb.AppendLine();
                            sb.Append(' ', indent * 2);
                        }
                        break;
                    case '}':
                    case ']':
                        indent--;
                        sb.AppendLine();
                        sb.Append(' ', Math.Max(0, indent) * 2);
                        sb.Append(ch);
                        break;
                    case ',':
                        sb.Append(ch);
                        sb.AppendLine();
                        sb.Append(' ', Math.Max(0, indent) * 2);
                        break;
                    case ':':
                        sb.Append(": ");
                        break;
                    default:
                        sb.Append(ch);
                        break;
                }
            }
            return sb.ToString();
        }
    }

    public static class AutostartHelper
    {
        private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ValueName = "AppTrigger";

        public static bool IsEnabled()
        {
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, false))
                {
                    if (key == null) return false;
                    var val = key.GetValue(ValueName) as string;
                    return !string.IsNullOrEmpty(val);
                }
            }
            catch
            {
                return false;
            }
        }

        public static void SetEnabled(bool enabled)
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(RunKeyPath, true))
            {
                if (key == null) return;
                if (enabled)
                {
                    string exe = System.Windows.Forms.Application.ExecutablePath;
                    key.SetValue(ValueName, "\"" + exe + "\" --minimized");
                }
                else
                {
                    key.DeleteValue(ValueName, false);
                }
            }
        }
    }

    public static class IconFactory
    {
        public static Icon CreateAppIcon(bool active)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                g.Clear(Color.Transparent);

                Color bg = active ? Color.FromArgb(0, 120, 212) : Color.FromArgb(110, 118, 129);
                using (var brush = new SolidBrush(bg))
                {
                    g.FillEllipse(brush, 1, 1, 30, 30);
                }

                // Draw clean play/trigger bolt symbol
                Point[] bolt = new Point[]
                {
                    new Point(18, 5),
                    new Point(9, 17),
                    new Point(15, 17),
                    new Point(13, 27),
                    new Point(23, 14),
                    new Point(17, 14)
                };
                using (var white = new SolidBrush(Color.White))
                {
                    g.FillPolygon(white, bolt);
                }

                IntPtr hIcon = bmp.GetHicon();
                return (Icon)Icon.FromHandle(hIcon).Clone();
            }
        }
    }
}
