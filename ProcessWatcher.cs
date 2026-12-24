using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AppTrigger
{
    public sealed class ProcessWatcher : IDisposable
    {
        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private static readonly IntPtr INVALID_HANDLE_VALUE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)]
        private struct PROCESSENTRY32
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool Process32First(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Auto)]
        private static extern bool Process32Next(IntPtr hSnapshot, ref PROCESSENTRY32 lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        private readonly object _sync = new object();
        private System.Threading.Timer _timer;
        private AppConfig _config;
        private bool _initialized;
        private int _isTicking;

        // Track currently running trigger rule IDs
        private readonly HashSet<string> _activeRuleIds = new HashSet<string>(StringComparer.Ordinal);
        // Track spawned PIDs per ruleId for optional CloseOnExit
        private readonly Dictionary<string, List<int>> _spawnedPids = new Dictionary<string, List<int>>(StringComparer.Ordinal);
        // Track previous DisplayMagician profile per ruleId for automatic restore on exit
        private readonly Dictionary<string, string> _previousProfiles = new Dictionary<string, string>(StringComparer.Ordinal);

        public event Action<string> LogMessage;

        public ProcessWatcher(AppConfig config)
        {
            _config = config;
        }

        public void UpdateConfig(AppConfig config)
        {
            lock (_sync)
            {
                _config = config;
                if (_timer != null)
                {
                    int interval = Math.Max(500, Math.Min(30000, _config.PollIntervalMs));
                    _timer.Change(interval, interval);
                }
            }
        }

        public void Start()
        {
            lock (_sync)
            {
                if (_timer != null) return;
                // Baseline snapshot so already-running games don't immediately double-fire on startup
                var running = GetRunningProcessNames();
                _activeRuleIds.Clear();
                if (_config != null && _config.Rules != null)
                {
                    foreach (var rule in _config.Rules)
                    {
                        string key = NormalizeExeName(rule.TriggerProcess);
                        if (!string.IsNullOrEmpty(key) && running.Contains(key))
                        {
                            _activeRuleIds.Add(rule.Id);
                        }
                    }
                }
                _initialized = true;

                int interval = Math.Max(500, Math.Min(30000, _config.PollIntervalMs));
                _timer = new System.Threading.Timer(OnTick, null, interval, interval);
            }
        }

        public void Stop()
        {
            lock (_sync)
            {
                if (_timer != null)
                {
                    _timer.Dispose();
                    _timer = null;
                }
            }
        }

        public void Dispose()
        {
            Stop();
        }

        private void OnTick(object state)
        {
            if (Interlocked.CompareExchange(ref _isTicking, 1, 0) != 0)
            {
                return;
            }

            try
            {
                AppConfig cfg;
                lock (_sync)
                {
                    cfg = _config;
                    if (cfg == null || !cfg.MonitoringEnabled || !_initialized) return;
                }

                HashSet<string> running = GetRunningProcessNames();
                List<TriggerRule> rulesCopy;
                lock (_sync)
                {
                    rulesCopy = new List<TriggerRule>(cfg.Rules);
                }

                foreach (var rule in rulesCopy)
                {
                    string triggerName = NormalizeExeName(rule.TriggerProcess);
                    if (string.IsNullOrEmpty(triggerName)) continue;

                    bool isRunningNow = running.Contains(triggerName);
                    bool wasRunning;
                    lock (_sync)
                    {
                        wasRunning = _activeRuleIds.Contains(rule.Id);
                    }

                    if (isRunningNow && !wasRunning)
                    {
                        lock (_sync)
                        {
                            _activeRuleIds.Add(rule.Id);
                        }
                        if (rule.Enabled)
                        {
                            Log("Detekován start: " + triggerName + " → pravidlo „" + rule.Name + "“");
                            HandleRuleStart(rule, running, cfg.DisplayMagicianConsolePath);
                        }
                    }
                    else if (!isRunningNow && wasRunning)
                    {
                        List<int> pidsToClose = null;
                        string previousProfile = null;
                        lock (_sync)
                        {
                            _activeRuleIds.Remove(rule.Id);
                            if (_spawnedPids.TryGetValue(rule.Id, out pidsToClose))
                            {
                                _spawnedPids.Remove(rule.Id);
                            }
                            if (_previousProfiles.TryGetValue(rule.Id, out previousProfile))
                            {
                                _previousProfiles.Remove(rule.Id);
                            }
                        }

                        if (rule.Enabled)
                        {
                            Log("Ukončeno: " + triggerName + " („" + rule.Name + "“)");
                            if (pidsToClose != null && pidsToClose.Count > 0)
                            {
                                CloseSpawnedProcesses(pidsToClose, rule.Name);
                            }

                            HandleRuleExitDisplayProfile(rule, previousProfile, cfg.DisplayMagicianConsolePath);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Log("Chyba sledování: " + ex.Message);
            }
            finally
            {
                Interlocked.Exchange(ref _isTicking, 0);
            }
        }

        public void TriggerRuleManually(TriggerRule rule)
        {
            if (rule == null) return;
            var running = GetRunningProcessNames();
            string dmPath;
            lock (_sync)
            {
                dmPath = _config != null ? _config.DisplayMagicianConsolePath : null;
            }
            Log("Ruční test pravidla: „" + rule.Name + "“");
            HandleRuleStart(rule, running, dmPath);
        }

        public void SwitchDisplayProfileAsync(string profileIdOrName, string label)
        {
            string dmPath;
            lock (_sync)
            {
                dmPath = _config != null ? _config.DisplayMagicianConsolePath : null;
            }

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string consoleExe = DisplayMagicianHelper.FindConsoleExe(dmPath);
                if (string.IsNullOrEmpty(consoleExe))
                {
                    Log("DisplayMagicianConsole.exe nebyl nalezen.");
                    return;
                }

                string err;
                if (DisplayMagicianHelper.ChangeProfile(consoleExe, profileIdOrName, out err))
                {
                    Log("DisplayMagician profil přepnut (" + label + "): " + profileIdOrName);
                }
                else
                {
                    Log("Chyba přepnutí DisplayMagician profilu (" + label + "): " + err);
                }
            });
        }

        private void HandleRuleStart(TriggerRule rule, HashSet<string> initialRunningSnapshot, string dmConfiguredPath)
        {
            if (!string.IsNullOrWhiteSpace(rule.DisplayProfileOnStart))
            {
                string targetProfile = rule.DisplayProfileOnStart.Trim();
                int waitAfter = Math.Max(0, rule.WaitAfterDisplaySwitchSeconds);
                bool capturePrev = rule.RestorePreviousProfileOnExit && string.IsNullOrWhiteSpace(rule.DisplayProfileOnExit);
                string ruleId = rule.Id;

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    string consoleExe = DisplayMagicianHelper.FindConsoleExe(dmConfiguredPath);
                    if (string.IsNullOrEmpty(consoleExe))
                    {
                        Log("DisplayMagicianConsole.exe nebyl nalezen — přeskakuji přepnutí displeje.");
                    }
                    else
                    {
                        if (capturePrev)
                        {
                            string current = DisplayMagicianHelper.GetCurrentProfile(consoleExe);
                            if (!string.IsNullOrEmpty(current))
                            {
                                lock (_sync)
                                {
                                    _previousProfiles[ruleId] = current;
                                }
                                Log("Uložen předchozí profil pro návrat: " + current);
                            }
                        }

                        string err;
                        if (DisplayMagicianHelper.ChangeProfile(consoleExe, targetProfile, out err))
                        {
                            Log("DisplayMagician profil aktivován: " + targetProfile);
                        }
                        else
                        {
                            Log("Chyba DisplayMagician (" + targetProfile + "): " + err);
                        }

                        if (waitAfter > 0)
                        {
                            Thread.Sleep(waitAfter * 1000);
                        }
                    }

                    LaunchRuleCompanions(rule, GetRunningProcessNames());
                });
            }
            else
            {
                LaunchRuleCompanions(rule, initialRunningSnapshot);
            }
        }

        private void HandleRuleExitDisplayProfile(TriggerRule rule, string previousProfile, string dmConfiguredPath)
        {
            string target = null;
            string reason = null;

            if (!string.IsNullOrWhiteSpace(rule.DisplayProfileOnExit))
            {
                target = rule.DisplayProfileOnExit.Trim();
                reason = "po ukončení";
            }
            else if (rule.RestorePreviousProfileOnExit && !string.IsNullOrWhiteSpace(previousProfile))
            {
                target = previousProfile.Trim();
                reason = "návrat po ukončení";
            }

            if (string.IsNullOrEmpty(target)) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string consoleExe = DisplayMagicianHelper.FindConsoleExe(dmConfiguredPath);
                if (string.IsNullOrEmpty(consoleExe))
                {
                    Log("DisplayMagicianConsole.exe nebyl nalezen — nelze obnovit profil displeje.");
                    return;
                }

                string err;
                if (DisplayMagicianHelper.ChangeProfile(consoleExe, target, out err))
                {
                    Log("DisplayMagician profil přepnut (" + reason + "): " + target);
                }
                else
                {
                    Log("Chyba přepnutí DisplayMagician profilu (" + reason + "): " + err);
                }
            });
        }

        private void LaunchRuleCompanions(TriggerRule rule, HashSet<string> initialRunningSnapshot)
        {
            if (rule.Companions == null || rule.Companions.Count == 0)
            {
                Log("Pravidlo „" + rule.Name + "“ nemá žádné doprovodné aplikace.");
                return;
            }

            foreach (var app in rule.Companions)
            {
                if (app == null || string.IsNullOrWhiteSpace(app.Path)) continue;

                var companionCopy = app;
                int delay = Math.Max(0, companionCopy.DelaySeconds);

                ThreadPool.QueueUserWorkItem(_ =>
                {
                    try
                    {
                        if (delay > 0)
                        {
                            Thread.Sleep(delay * 1000);
                        }

                        if (companionCopy.SkipIfRunning)
                        {
                            string exeName = NormalizeExeName(companionCopy.Path);
                            if (!string.IsNullOrEmpty(exeName))
                            {
                                var currentRunning = delay > 0 ? GetRunningProcessNames() : initialRunningSnapshot;
                                if (currentRunning.Contains(exeName))
                                {
                                    Log("Přeskočeno (již běží): " + companionCopy.DisplayName);
                                    return;
                                }
                            }
                        }

                        var psi = new ProcessStartInfo();
                        psi.FileName = companionCopy.Path.Trim();
                        psi.Arguments = companionCopy.Arguments ?? "";
                        psi.UseShellExecute = true;

                        if (!string.IsNullOrWhiteSpace(companionCopy.WorkingDirectory))
                        {
                            psi.WorkingDirectory = companionCopy.WorkingDirectory.Trim();
                        }
                        else if (File.Exists(psi.FileName))
                        {
                            string dir = Path.GetDirectoryName(psi.FileName);
                            if (!string.IsNullOrEmpty(dir)) psi.WorkingDirectory = dir;
                        }

                        if (companionCopy.StartMinimized)
                        {
                            psi.WindowStyle = ProcessWindowStyle.Minimized;
                        }

                        Process proc = Process.Start(psi);
                        Log("Spuštěno: " + companionCopy.DisplayName + (delay > 0 ? " (po " + delay + " s)" : ""));

                        if (companionCopy.CloseOnExit && proc != null)
                        {
                            try
                            {
                                int pid = proc.Id;
                                lock (_sync)
                                {
                                    List<int> list;
                                    if (!_spawnedPids.TryGetValue(rule.Id, out list))
                                    {
                                        list = new List<int>();
                                        _spawnedPids[rule.Id] = list;
                                    }
                                    list.Add(pid);
                                }
                            }
                            catch
                            {
                                // Shell-executed launchers may not expose a trackable PID
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        Log("Nelze spustit " + companionCopy.DisplayName + ": " + ex.Message);
                    }
                });
            }
        }

        private void CloseSpawnedProcesses(List<int> pids, string ruleName)
        {
            foreach (int pid in pids)
            {
                try
                {
                    using (var p = Process.GetProcessById(pid))
                    {
                        if (!p.HasExited)
                        {
                            string name = p.ProcessName;
                            if (!p.CloseMainWindow())
                            {
                                p.Kill();
                            }
                            else if (!p.WaitForExit(2500))
                            {
                                p.Kill();
                            }
                            Log("Zavřeno po ukončení „" + ruleName + "“: " + name);
                        }
                    }
                }
                catch
                {
                    // Process already exited
                }
            }
        }

        public static HashSet<string> GetRunningProcessNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            IntPtr snapshot = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
            if (snapshot == INVALID_HANDLE_VALUE)
            {
                return set;
            }

            try
            {
                var entry = new PROCESSENTRY32();
                entry.dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32));

                if (Process32First(snapshot, ref entry))
                {
                    do
                    {
                        if (!string.IsNullOrEmpty(entry.szExeFile))
                        {
                            set.Add(entry.szExeFile);
                        }
                    }
                    while (Process32Next(snapshot, ref entry));
                }
            }
            finally
            {
                CloseHandle(snapshot);
            }

            return set;
        }

        public static string NormalizeExeName(string input)
        {
            if (string.IsNullOrWhiteSpace(input)) return "";
            string s = input.Trim().Trim('"');
            try
            {
                // If user passed a path, extract just the file name
                if (s.IndexOf('\\') >= 0 || s.IndexOf('/') >= 0)
                {
                    s = Path.GetFileName(s);
                }
            }
            catch
            {
                // Keep raw value
            }

            if (string.IsNullOrEmpty(s)) return "";
            // Ensure .exe extension for matching CreateToolhelp32Snapshot szExeFile
            if (!s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            {
                // Only auto-append if there's no extension at all
                if (string.IsNullOrEmpty(Path.GetExtension(s)))
                {
                    s += ".exe";
                }
            }
            return s;
        }

        private void Log(string msg)
        {
            var handler = LogMessage;
            if (handler != null)
            {
                handler("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + msg);
            }
        }
    }
}
