// AmCAT launcher (prototype 0.4): one launcher, five routes.
//  - Simple route (default): AmCAT runs directly on Windows; no WSL, no administrator.
//  - Linux route (WSL): AmCAT runs in containers inside its own WSL2 Linux ("AmCAT engine");
//    needs WSL once (administrator + restart). Needed later for the PostgreSQL version of AmCAT.
//  - Docker Desktop / Rancher Desktop / Podman Desktop routes: the official AmCAT containers in an app the user already has.
// The route is chosen under More... and remembered in %LOCALAPPDATA%\AmCAT\route.txt.
// Runs AmCAT directly on Windows, without WSL, Docker or administrator rights:
//   Elasticsearch (bundled Java)  ->  AmCAT server (bundled Python)  ->  web server (Caddy) on http://localhost
// All three listen on 127.0.0.1 only. The launcher sits in the tray and offers start, stop, open,
// backup (project export), test data, logs and a diagnostic report, all as buttons.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32;

namespace AmCAT.Launcher
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Directory.CreateDirectory(Paths.AppData);
            using var mutex = new Mutex(true, "AmCAT.Launcher.SingleInstance", out bool first);
            if (!first)
            {
                try { File.WriteAllText(Paths.ShowRequestFile, DateTime.Now.ToString("o")); } catch { }
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(args.Contains("--minimized")));
        }
    }

    static class Paths
    {
        public static string InstallDir => AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\');
        public static string ElasticHome => Path.Combine(InstallDir, "runtime", "elasticsearch");
        public static string Python => Path.Combine(InstallDir, "runtime", "python", "python.exe");
        public static string Caddy => Path.Combine(InstallDir, "runtime", "caddy", "caddy.exe");
        public static string AppDir => Path.Combine(InstallDir, "app");
        public static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmCAT");
        public static string DataDir => Path.Combine(AppData, "data");
        public static string LogDir => Path.Combine(AppData, "logs");
        public static string LogFile => Path.Combine(LogDir, "launcher.log");
        public static string ShowRequestFile => Path.Combine(AppData, "show.request");
        public static string EngineTar => Path.Combine(InstallDir, "engine", "amcat-engine.tar.gz");
        public static string WslEngineDir => Path.Combine(AppData, "wsl-engine");
        public static string DockerDir => Path.Combine(AppData, "docker");
        public static string RouteFile => Path.Combine(AppData, "route.txt");
        public const string Distro = "AmCAT";
        public static string BackupRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AmCAT backups");
    }

    /// <summary>Windows job object: every process in it ends when the launcher ends, even after a crash.</summary>
    static class Job
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateJobObject(IntPtr a, string name);
        [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int infoClass, ref JOBOBJECT_EXTENDED_LIMIT_INFORMATION info, uint len);
        [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_BASIC_LIMIT_INFORMATION
        {
            public long PerProcessUserTimeLimit, PerJobUserTimeLimit; public uint LimitFlags;
            public UIntPtr MinimumWorkingSetSize, MaximumWorkingSetSize; public uint ActiveProcessLimit;
            public UIntPtr Affinity; public uint PriorityClass, SchedulingClass;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct IO_COUNTERS { public ulong a, b, c, d, e, f; }
        [StructLayout(LayoutKind.Sequential)]
        struct JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        {
            public JOBOBJECT_BASIC_LIMIT_INFORMATION BasicLimitInformation; public IO_COUNTERS IoInfo;
            public UIntPtr ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
        }

        static readonly IntPtr handle = Create();
        static IntPtr Create()
        {
            var h = CreateJobObject(IntPtr.Zero, null);
            var info = new JOBOBJECT_EXTENDED_LIMIT_INFORMATION();
            info.BasicLimitInformation.LimitFlags = 0x2000; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE
            SetInformationJobObject(h, 9, ref info, (uint)Marshal.SizeOf(typeof(JOBOBJECT_EXTENDED_LIMIT_INFORMATION)));
            return h;
        }
        public static void Add(Process p) { try { AssignProcessToJobObject(handle, p.Handle); } catch { } }
    }

    /// <summary>Runs wsl.exe hidden, with UTF-8 output.</summary>
    static class Shell
    {
        public static string WslExe
        {
            get
            {
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var sysnative = Path.Combine(win, "Sysnative", "wsl.exe");
                return File.Exists(sysnative) ? sysnative : Path.Combine(win, "System32", "wsl.exe");
            }
        }

        public static int Run(string exe, string args, Action<string> onLine, int timeoutMs = -1)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            psi.EnvironmentVariables["WSL_UTF8"] = "1";
            using var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) onLine?.Invoke(e.Data.Replace("\0", "").TrimEnd('\r')); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) onLine?.Invoke(e.Data.Replace("\0", "").TrimEnd('\r')); };
            try { p.Start(); } catch (Exception ex) { onLine?.Invoke("ERROR cannot run " + exe + ": " + ex.Message); return -1; }
            p.BeginOutputReadLine(); p.BeginErrorReadLine();
            var sw = Stopwatch.StartNew();
            while (!p.WaitForExit(250))
                if (timeoutMs > 0 && sw.ElapsedMilliseconds > timeoutMs) { try { p.Kill(); } catch { } onLine?.Invoke("(timed out)"); return -2; }
            p.WaitForExit();
            return p.ExitCode;
        }

        public static (int code, string output) Wsl(string args, int timeoutMs = 60000)
        {
            var sb = new StringBuilder();
            int code = Run(WslExe, args, l => sb.AppendLine(l), timeoutMs);
            return (code, sb.ToString());
        }

        public static int Ctl(string args, Action<string> onLine, int timeoutMs = -1)
            => Run(WslExe, $"-d {Paths.Distro} -u root -- /usr/local/bin/amcatctl {args}", onLine, timeoutMs);
    }

    /// <summary>One background program (Elasticsearch, AmCAT server or web server) with its own log file.</summary>
    class Service
    {
        public readonly string Name;
        Process proc;
        StreamWriter logWriter;
        readonly Queue<string> tail = new Queue<string>();
        public Action<string> OnLine;

        public Service(string name) { Name = name; }
        public bool Running => proc != null && !proc.HasExited;
        public int? ExitCode => proc != null && proc.HasExited ? proc.ExitCode : (int?)null;
        public string LogPath => Path.Combine(Paths.LogDir, Name + ".log");

        public void Start(string exe, string args, string workDir, IDictionary<string, string> env)
        {
            Stop();
            Directory.CreateDirectory(Paths.LogDir);
            logWriter = new StreamWriter(new FileStream(LogPath, FileMode.Create, FileAccess.Write, FileShare.ReadWrite), Encoding.UTF8) { AutoFlush = true };
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = workDir,
                RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
            };
            foreach (var kv in env)
            {
                if (string.IsNullOrEmpty(kv.Value)) psi.EnvironmentVariables.Remove(kv.Key); else psi.EnvironmentVariables[kv.Key] = kv.Value;
            }
            proc = new Process { StartInfo = psi, EnableRaisingEvents = true };
            proc.OutputDataReceived += (s, e) => Line(e.Data);
            proc.ErrorDataReceived += (s, e) => Line(e.Data);
            proc.Start();
            Job.Add(proc);
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();
        }

        void Line(string l)
        {
            if (l == null) return;
            try { logWriter?.WriteLine(l); } catch { }
            lock (tail) { tail.Enqueue(l); while (tail.Count > 300) tail.Dequeue(); }
            OnLine?.Invoke(l);
        }

        public string[] Tail(int n) { lock (tail) return tail.Skip(Math.Max(0, tail.Count - n)).ToArray(); }

        public void Stop()
        {
            if (proc != null && !proc.HasExited)
            {
                // Kill the whole process tree (elasticsearch.bat starts java as a child).
                try
                {
                    using var k = Process.Start(new ProcessStartInfo("taskkill.exe", $"/PID {proc.Id} /T /F") { UseShellExecute = false, CreateNoWindow = true });
                    k.WaitForExit(15000);
                }
                catch { }
                try { if (!proc.HasExited) proc.Kill(); } catch { }
            }
            proc = null;
            try { logWriter?.Dispose(); } catch { }
            logWriter = null;
        }
    }

    enum State { Checking, NeedsDocker, NeedsWsl, NeedsRestart, Installing, Stopped, Starting, Running, Stopping, Error }

    class MainForm : Form
    {
        readonly bool startMinimized;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Label title = new Label(), status = new Label(), hint = new Label();
        readonly ProgressBar progress = new ProgressBar();
        readonly Button openBtn = new Button(), startBtn = new Button(), stopBtn = new Button(), backupBtn = new Button(), moreBtn = new Button();
        readonly Button wslBtn = new Button(), restartBtn = new Button(), dockerBtn = new Button();
        readonly Dictionary<string, ToolStripMenuItem> routeItems = new Dictionary<string, ToolStripMenuItem>();
        readonly TextBox log = new TextBox();
        Process keepAlive;
        readonly ContextMenuStrip moreMenu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer showPoll = new System.Windows.Forms.Timer(), watch = new System.Windows.Forms.Timer();
        readonly Service elastic = new Service("elasticsearch"), api = new Service("amcat-server"), web = new Service("web");
        static readonly HttpClient http = new HttpClient(new HttpClientHandler { UseProxy = false, AutomaticDecompression = DecompressionMethods.None }) { Timeout = TimeSpan.FromSeconds(5) };
        State state = State.Checking;
        int webPort, apiPort, esPort;
        string url = "http://localhost";
        bool browserOpenedThisRun, quitting;
        Task busy = Task.CompletedTask;

        public MainForm(bool minimized)
        {
            startMinimized = minimized;
            Directory.CreateDirectory(Paths.LogDir);
            BuildUi();
            elastic.OnLine = l => { if (l.Contains("ERROR") || l.Contains("WARN") && !l.Contains("deprecation")) Log("[search] " + Short(l)); };
            api.OnLine = l => { if (!l.Contains("GET /api") && !l.Contains("elastic_transport")) Log("[server] " + Short(l)); };
            web.OnLine = l => { if (l.Contains("\"error\"")) Log("[web] " + Short(l)); };
            Load += (s, e) => { if (startMinimized) BeginInvoke(new Action(Hide)); RunBusy(StartAmcat); };
            showPoll.Interval = 700;
            showPoll.Tick += (s, e) =>
            {
                if (File.Exists(Paths.ShowRequestFile)) { try { File.Delete(Paths.ShowRequestFile); } catch { } ShowWindow(); }
            };
            showPoll.Start();
            // Notice when a part of AmCAT stops by itself while it should be running.
            watch.Interval = 5000;
            watch.Tick += (s, e) =>
            {
                if (state != State.Running || !busy.IsCompleted || Route == "wsl") return;
                var dead = new[] { elastic, api, web }.FirstOrDefault(x => !x.Running);
                if (dead != null)
                {
                    Log($"{dead.Name} stopped unexpectedly (exit code {dead.ExitCode}). Last lines:");
                    foreach (var l in dead.Tail(15)) Log("  " + Short(l));
                    SetState(State.Error, "AmCAT stopped unexpectedly", "Click Start to start it again. If it keeps happening, use More... > Copy diagnostic report.");
                    tray.ShowBalloonTip(5000, "AmCAT stopped", "A part of AmCAT stopped unexpectedly. Open the AmCAT window for details.", ToolTipIcon.Warning);
                }
            };
            watch.Start();
        }

        static string Short(string l) => l.Length > 400 ? l.Substring(0, 400) + "..." : l;

        // ---------- UI ----------
        void BuildUi()
        {
            Text = "AmCAT";
            Icon = LoadIcon();
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size(720, 520);
            MinimumSize = new Size(600, 420);
            StartPosition = FormStartPosition.CenterScreen;

            title.Text = "AmCAT"; title.Font = new Font("Segoe UI Semibold", 20f); title.AutoSize = true; title.Location = new Point(20, 14);
            status.Font = new Font("Segoe UI Semibold", 12f); status.Location = new Point(22, 62); status.Size = new Size(670, 26);
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            hint.Location = new Point(22, 90); hint.Size = new Size(670, 58); hint.ForeColor = Color.FromArgb(70, 70, 70);
            hint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            progress.Location = new Point(22, 152); progress.Size = new Size(670, 8); progress.Style = ProgressBarStyle.Marquee;
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            int x = 22;
            foreach (var (b, t) in new[] { (openBtn, "Open AmCAT"), (startBtn, "Start"), (stopBtn, "Stop"), (backupBtn, "Back up now"), (moreBtn, "More...") })
            {
                b.Text = t; b.Location = new Point(x, 172); b.Size = new Size(t == "Open AmCAT" ? 140 : 120, 36);
                x += b.Width + 8; Controls.Add(b);
            }
            openBtn.Font = new Font("Segoe UI Semibold", 10f);
            openBtn.Click += (s, e) => OpenBrowser();
            startBtn.Click += (s, e) => RunBusy(StartAmcat);
            stopBtn.Click += (s, e) => RunBusy(StopAmcat);
            backupBtn.Click += (s, e) => RunBusy(Backup);
            moreBtn.Click += (s, e) => moreMenu.Show(moreBtn, new Point(0, moreBtn.Height));

            moreMenu.Items.Add("Load test data (State of the Union speeches)", null, (s, e) => RunBusy(TestData));
            moreMenu.Items.Add("Copy diagnostic report", null, (s, e) => RunBusy(CopyDiagnostics));
            moreMenu.Items.Add("Open log folder", null, (s, e) => Process.Start("explorer.exe", Q(Paths.LogDir)));
            moreMenu.Items.Add("Open backups folder", null, (s, e) => { Directory.CreateDirectory(Paths.BackupRoot); Process.Start("explorer.exe", Q(Paths.BackupRoot)); });
            moreMenu.Items.Add(new ToolStripSeparator());
            var routeMenu = new ToolStripMenuItem("Change how AmCAT runs");
            foreach (var (key, label) in new[] { ("simple", "Simple: directly on Windows (no WSL, no Docker)"), ("wsl", "Linux engine (WSL, Docker Engine inside)"), ("docker", "Docker Desktop (already installed)"), ("rancher", "Rancher Desktop (already installed, free)"), ("podman", "Podman Desktop (already installed, free)") })
            {
                var item = new ToolStripMenuItem(label) { Checked = Route == key };
                item.Click += (s, e) => SwitchRoute(key);
                routeItems[key] = item;
                routeMenu.DropDownItems.Add(item);
            }
            moreMenu.Items.Add(routeMenu);
            var autostart = new ToolStripMenuItem("Start AmCAT when I log in") { Checked = AutoStart, CheckOnClick = true };
            autostart.CheckedChanged += (s, e) => AutoStart = autostart.Checked;
            moreMenu.Items.Add(autostart);

            log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical; log.WordWrap = false;
            log.Font = new Font("Consolas", 9f); log.BackColor = Color.White;
            log.Location = new Point(22, 222); log.Size = new Size(670, 280);
            log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            wslBtn.Text = "Turn on WSL (asks for an administrator)"; wslBtn.Size = new Size(330, 36); wslBtn.Location = new Point(22, 172);
            wslBtn.Click += (s, e) => RunBusy(InstallWsl);
            restartBtn.Text = "Restart the PC now"; restartBtn.Size = new Size(200, 36); restartBtn.Location = new Point(22, 172);
            restartBtn.Click += (s, e) => RestartPc();
            dockerBtn.Text = "Download Docker Desktop"; dockerBtn.Size = new Size(230, 36); dockerBtn.Location = new Point(22 + 140 + 8 + 120 + 8 + 120 + 8, 172);
            dockerBtn.Click += (s, e) => { try { Process.Start(new ProcessStartInfo(AppDownload(Route)) { UseShellExecute = true }); } catch { } };
            Controls.AddRange(new Control[] { title, status, hint, progress, wslBtn, restartBtn, dockerBtn, log });

            tray.Icon = Icon; tray.Text = "AmCAT"; tray.Visible = true;
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open AmCAT", null, (s, e) => OpenBrowser());
            trayMenu.Items.Add("Show window", null, (s, e) => ShowWindow());
            trayMenu.Items.Add("Start", null, (s, e) => RunBusy(StartAmcat));
            trayMenu.Items.Add("Stop", null, (s, e) => RunBusy(StopAmcat));
            trayMenu.Items.Add("Back up now", null, (s, e) => RunBusy(Backup));
            trayMenu.Items.Add(new ToolStripSeparator());
            trayMenu.Items.Add("Quit (stops AmCAT)", null, (s, e) => Quit());
            tray.ContextMenuStrip = trayMenu;
            tray.DoubleClick += (s, e) => ShowWindow();

            FormClosing += (s, e) =>
            {
                if (!quitting && e.CloseReason == CloseReason.UserClosing)
                {
                    e.Cancel = true; Hide();
                    if (state == State.Running)
                        tray.ShowBalloonTip(4000, "AmCAT keeps running", "AmCAT is still running. Use the tray icon to open it, or Quit to stop it.", ToolTipIcon.Info);
                }
            };
            FormClosed += (s, e) => StopAll();
            SetState(State.Checking, "Checking this PC...", "");
        }

        static Icon LoadIcon()
        {
            try { using var s = typeof(MainForm).Assembly.GetManifestResourceStream("amcat.ico"); if (s != null) return new Icon(s); } catch { }
            return SystemIcons.Application;
        }

        void SetState(State s, string headline, string explain)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetState(s, headline, explain))); return; }
            state = s; status.Text = headline; hint.Text = explain;
            status.ForeColor = s == State.Running ? Color.FromArgb(20, 120, 50) : s == State.Error ? Color.FromArgb(180, 30, 30) : Color.FromArgb(30, 30, 30);
            progress.Visible = s is State.Checking or State.Starting or State.Stopping or State.Installing;
            bool setup = s is State.NeedsWsl or State.NeedsRestart;
            foreach (var b in new[] { openBtn, startBtn, stopBtn, backupBtn }) b.Visible = !setup;
            wslBtn.Visible = s == State.NeedsWsl; restartBtn.Visible = s == State.NeedsRestart;
            dockerBtn.Visible = s == State.NeedsDocker; dockerBtn.Text = "Download " + AppName(Route);
            if (s == State.NeedsDocker) startBtn.Enabled = true;
            startBtn.Enabled = s is State.Stopped or State.Error;
            title.Text = Route == "wsl" ? "AmCAT  (Linux engine)" : IsAppRoute(Route) ? "AmCAT  (" + AppName(Route) + ")" : "AmCAT";
            openBtn.Enabled = backupBtn.Enabled = s == State.Running;
            startBtn.Enabled = s is State.Stopped or State.Error or State.NeedsDocker;
            stopBtn.Enabled = s is State.Running or State.Starting or State.Error;
            var t = "AmCAT: " + headline;
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        void Log(string line)
        {
            try { File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine); } catch { }
            if (IsDisposed || !IsHandleCreated) return;
            if (InvokeRequired) { BeginInvoke(new Action(() => Log(line))); return; }
            if (log.TextLength > 200000) log.Text = log.Text.Substring(100000);
            log.AppendText(DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine);
        }

        void ShowWindow()
        {
            if (InvokeRequired) { BeginInvoke(new Action(ShowWindow)); return; }
            Show(); WindowState = FormWindowState.Normal; Activate();
        }

        void RunBusy(Action work)
        {
            if (!busy.IsCompleted) { Log("Please wait, AmCAT is still busy with the previous step."); return; }
            busy = Task.Run(() =>
            {
                try { work(); }
                catch (Exception ex) { Log("ERROR " + ex); SetState(State.Error, "Something went wrong", ex.Message); }
            });
        }

        static string Q(string s) => "\"" + s + "\"";
        static string Fwd(string p) => p.Replace('\\', '/');
        static ulong RamMb => new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / (1024 * 1024);

        static int FreePort(params int[] candidates)
        {
            var busyPorts = new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port));
            foreach (var p in candidates) if (!busyPorts.Contains(p)) return p;
            for (int p = candidates.Last() + 1; p < 65000; p++) if (!busyPorts.Contains(p)) return p;
            return 0;
        }

        bool Get(string u, out string body)
        {
            body = null;
            try
            {
                var r = http.GetAsync(u).Result;
                body = r.Content.ReadAsStringAsync().Result;
                return r.IsSuccessStatusCode;
            }
            catch { return false; }
        }

        bool WaitFor(string what, Func<bool> ok, Service svc, int seconds)
        {
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < seconds)
            {
                if (ok()) return true;
                if (!svc.Running)
                {
                    Log($"{svc.Name} stopped while starting (exit code {svc.ExitCode}). Last lines:");
                    foreach (var l in svc.Tail(20)) Log("  " + Short(l));
                    return false;
                }
                Thread.Sleep(1000);
            }
            Log($"{what} did not become ready within {seconds} seconds. Last lines of {svc.Name}:");
            foreach (var l in svc.Tail(20)) Log("  " + Short(l));
            return false;
        }

        Dictionary<string, string> ApiEnv() => new Dictionary<string, string>
        {
            ["amcat4_elastic_host"] = $"http://127.0.0.1:{esPort}",
            ["amcat4_host"] = url,
            ["amcat4_auth"] = "no_auth",
            ["FORWARDED_ALLOW_IPS"] = "*",
            ["PYTHONUNBUFFERED"] = "1",
            ["PYTHONIOENCODING"] = "utf-8",
        };

        // ---------- start / stop ----------
        static string Route
        {
            get { try { var r = File.ReadAllText(Paths.RouteFile).Trim().ToLowerInvariant(); return r == "wsl" || IsAppRoute(r) ? r : "simple"; } catch { return "simple"; } }
            set { File.WriteAllText(Paths.RouteFile, value); }
        }

        void StartAmcat()
        {
            if (Route == "wsl") StartWslRoute(); else if (IsAppRoute(Route)) StartAppRoute(); else StartNative();
        }

        void SwitchRoute(string to)
        {
            if (to == Route) return;
            string what = to == "wsl" ? "the Linux engine (WSL)" : IsAppRoute(to) ? AppName(to) : "the simple route (directly on Windows)";
            string extra = to == "wsl" ? "If WSL is not on yet, Windows asks for an administrator once and then for a restart.\n\n"
                : to == "rancher" || to == "podman" ? AppName(to) + " must be installed (free and open source).\n\n"
                : to == "docker" ? "Docker Desktop must be installed. Its licence is free for personal use, education and small organisations, but large organisations and government bodies need a paid subscription.\n\n" : "";
            var msg = $"Run AmCAT with {what}?\n\n{extra}Projects are not moved automatically: click Back up now first, then import the backup files in AmCAT after the switch.";
            if (MessageBox.Show(this, msg, "AmCAT", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            RunBusy(() =>
            {
                StopEverything();
                Route = to;
                Invoke(new Action(() => { foreach (var kv in routeItems) kv.Value.Checked = kv.Key == to; }));
                Log("Route switched to: " + what);
                browserOpenedThisRun = false;
                StartAmcat();
            });
        }

        void StopEverything()
        {
            StopAll();
            if (IsAppRoute(Route) && EngineUp() && File.Exists(Path.Combine(Paths.DockerDir, ".env"))) Compose("stop", Log, 180000);
            if (keepAlive != null || Route == "wsl")
            {
                try { if (WslInstalled() && DistroExists()) { Shell.Ctl("stop", Log, 120000); Shell.Run(Shell.WslExe, $"--terminate {Paths.Distro}", Log, 60000); } } catch { }
                try { if (keepAlive != null && !keepAlive.HasExited) keepAlive.Kill(); } catch { }
                keepAlive = null;
            }
        }

        // ---------- Linux route (WSL) ----------
        bool WslInstalled() => File.Exists(Shell.WslExe) && Shell.Wsl("--status", 30000).code == 0;

        bool DistroExists()
        {
            var (code, output) = Shell.Wsl("--list --quiet", 30000);
            return code == 0 && output.Split('\n').Any(l => l.Trim().Equals(Paths.Distro, StringComparison.OrdinalIgnoreCase));
        }

        void StartWslRoute()
        {
            SetState(State.Checking, "Checking WSL...", "");
            Log("Route: Linux engine (WSL)");
            var (scode, sout) = File.Exists(Shell.WslExe) ? Shell.Wsl("--status", 30000) : (-1, "wsl.exe missing");
            if (scode != 0)
            {
                foreach (var l in sout.Split('\n').Where(l => l.Trim().Length > 0).Take(5)) Log("  " + l.Trim());
                if (sout.IndexOf("policy", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SetState(State.Error, "Your organisation has blocked WSL", "Ask your IT department to allow WSL, or switch back to the simple route under More...");
                    return;
                }
                SetState(State.NeedsWsl, "One-time step: turn on WSL", "The Linux engine runs inside the Windows Subsystem for Linux (WSL2). Turning it on needs an administrator once, then a restart. Or switch back to the simple route under More...");
                ShowWindow();
                return;
            }
            if (!DistroExists())
            {
                if (!File.Exists(Paths.EngineTar)) { SetState(State.Error, "The Linux engine file is missing", "Reinstall AmCAT. Missing: " + Paths.EngineTar); return; }
                SetState(State.Installing, "Setting up the Linux engine (one time)...", "This takes about a minute.");
                Directory.CreateDirectory(Paths.WslEngineDir);
                var io = new StringBuilder();
                int code = Shell.Run(Shell.WslExe, $"--import {Paths.Distro} {Q(Paths.WslEngineDir)} {Q(Paths.EngineTar)} --version 2", l => { Log(l); io.AppendLine(l); }, 15 * 60 * 1000);
                if (code != 0 || !DistroExists())
                {
                    var t = io.ToString();
                    if (t.Contains("HCS_E_HYPERV_NOT_INSTALLED") || t.Contains("Virtual Machine Platform") || t.IndexOf("restart", StringComparison.OrdinalIgnoreCase) >= 0 || t.IndexOf("reboot", StringComparison.OrdinalIgnoreCase) >= 0)
                    { SetState(State.NeedsRestart, "Restart the PC to finish turning on WSL", "WSL is installed but Windows needs a restart first."); ShowWindow(); return; }
                    SetState(State.Error, "Setting up the Linux engine failed", "See the details below, or switch back to the simple route under More...");
                    return;
                }
            }

            SetState(State.Starting, "Starting AmCAT in the Linux engine...", "The first start downloads AmCAT (about 1 GB) and can take several minutes.");
            if (keepAlive == null || keepAlive.HasExited)
                keepAlive = Process.Start(new ProcessStartInfo(Shell.WslExe, $"-d {Paths.Distro} -u root -- sleep infinity") { UseShellExecute = false, CreateNoWindow = true });
            if (keepAlive != null) Job.Add(keepAlive);
            Thread.Sleep(1500);
            string already = null;
            Shell.Ctl("status", l => { if (l.StartsWith("RESULT url=")) already = l.Substring(11); });
            if (already == null)
            {
                int port = FreePort(80, 8080, 8081, 8180);
                Shell.Ctl($"configure AMCAT_PORT={port} ELASTIC_MEMORY={(RamMb >= 16 * 1024 ? "2g" : "1g")}", Log, 60000);
            }
            string newUrl = already, lastError = null;
            int rc = already != null ? 0 : Shell.Ctl("start", l =>
            {
                Log(l);
                if (l.StartsWith("STATUS pulling")) SetState(State.Starting, "Downloading AmCAT...", "The first start downloads about 1 GB. This can take several minutes.");
                if (l.StartsWith("STATUS starting")) SetState(State.Starting, "Starting AmCAT...", "Waiting for the search engine and the AmCAT server.");
                if (l.StartsWith("RESULT url=")) newUrl = l.Substring(11);
                if (l.StartsWith("ERROR ")) lastError = l.Substring(6);
            });
            if (rc == 0 && newUrl != null)
            {
                url = newUrl;
                SetState(State.Running, "AmCAT is running (Linux engine)", $"Open {url} in your browser, or click Open AmCAT. Only this PC can reach it.");
                if (!browserOpenedThisRun) { browserOpenedThisRun = true; OpenBrowser(); }
                return;
            }
            SetState(State.Error, "AmCAT did not start in the Linux engine",
                lastError != null && lastError.StartsWith("pull") ? "AmCAT could not be downloaded. Check the internet connection, then click Start." : "Click Start to try again, or switch to the simple route under More...");
            ShowWindow();
        }

        void InstallWsl()
        {
            SetState(State.Installing, "Turning on WSL...", "Windows asks for an administrator. Click Yes, or ask someone with an administrator account to type their password.");
            try
            {
                using var p = Process.Start(new ProcessStartInfo(Shell.WslExe, "--install --no-distribution") { UseShellExecute = true, Verb = "runas" });
                p.WaitForExit();
                Log("wsl --install finished with exit code " + p.ExitCode);
                if (p.ExitCode != 0) { SetState(State.NeedsWsl, "Turning on WSL did not finish", "WSL reported code " + p.ExitCode + ". Try again, ask IT, or switch back to the simple route under More..."); return; }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                SetState(State.NeedsWsl, "The administrator step was cancelled", "Click the button again when an administrator is available, or switch back to the simple route under More...");
                return;
            }
            SetState(State.NeedsRestart, "Restart the PC to finish turning on WSL", "Save your work in other programs first. AmCAT opens again by itself after the restart and continues.");
        }

        void RestartPc()
        {
            if (MessageBox.Show(this, "Restart the PC now? Save your work in other programs first.", "AmCAT", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try { using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce"); k.SetValue("AmCAT", Q(Application.ExecutablePath)); } catch { }
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5 /c \"Restarting to finish turning on WSL for AmCAT\"") { UseShellExecute = false, CreateNoWindow = true });
        }

        // ---------- container-app routes: Docker Desktop, Rancher Desktop, Podman Desktop ----------
        static bool IsAppRoute(string r) => r == "docker" || r == "rancher" || r == "podman";
        static string AppName(string r) => r == "rancher" ? "Rancher Desktop" : r == "podman" ? "Podman Desktop" : "Docker Desktop";
        static string AppDownload(string r) => r == "rancher" ? "https://rancherdesktop.io/"
            : r == "podman" ? "https://podman-desktop.io/downloads/windows" : "https://docs.docker.com/desktop/setup/install/windows-install/";
        static string PF => Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
        static string LAD => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

        static string FirstFile(IEnumerable<string> cands) => cands.FirstOrDefault(c => { try { return File.Exists(c); } catch { return false; } });
        static IEnumerable<string> OnPath(string exe)
        {
            foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';'))
                if (dir.Trim().Length > 0) yield return Path.Combine(dir.Trim(), exe);
        }

        // The command line tool of the chosen app: docker.exe (Docker Desktop, Rancher Desktop with dockerd) or podman.exe.
        static string CliExe
        {
            get
            {
                var r = Route;
                if (r == "podman")
                    return FirstFile(new[] { Path.Combine(PF, "RedHat", "Podman", "podman.exe"), Path.Combine(LAD, "Programs", "Podman", "podman.exe") }.Concat(OnPath("podman.exe")));
                var own = r == "rancher"
                    ? new[] { Path.Combine(LAD, "Programs", "Rancher Desktop", "resources", "resources", "win32", "bin", "docker.exe"), Path.Combine(PF, "Rancher Desktop", "resources", "resources", "win32", "bin", "docker.exe") }
                    : new[] { Path.Combine(PF, "Docker", "Docker", "resources", "bin", "docker.exe"), Path.Combine(LAD, "Programs", "DockerDesktop", "resources", "bin", "docker.exe") };
                return FirstFile(own.Concat(OnPath("docker.exe")));
            }
        }

        static bool AppInstalled(string r) => r == "podman" ? CliExe != null
            : r == "rancher" ? FirstFile(RancherApp) != null : CliExe != null;

        static string[] RancherApp => new[] { Path.Combine(LAD, "Programs", "Rancher Desktop", "Rancher Desktop.exe"), Path.Combine(PF, "Rancher Desktop", "Rancher Desktop.exe") };
        static string[] DockerApp => new[] { Path.Combine(PF, "Docker", "Docker", "Docker Desktop.exe"), Path.Combine(LAD, "Programs", "DockerDesktop", "Docker Desktop.exe") };

        static int Cli(string args, Action<string> onLine, int timeoutMs = -1) => Shell.Run(CliExe, args, onLine, timeoutMs);

        static int Compose(string cmd, Action<string> onLine, int timeoutMs = -1) =>
            Cli($"compose -p amcat -f {Q(Path.Combine(Paths.DockerDir, "docker-compose.yml"))} --env-file {Q(Path.Combine(Paths.DockerDir, ".env"))} {cmd}", onLine, timeoutMs);

        static bool EngineUp() => CliExe != null && Cli("info", null, 30000) == 0;

        // Starts the app's engine if it is not running yet. Returns false if it does not come up.
        bool BringEngineUp(string r, string app)
        {
            if (EngineUp()) return true;
            SetState(State.Starting, $"Starting {app}...", "This can take a minute or two.");
            if (r == "podman")
            {
                bool hasMachine = false;
                Cli("machine list --format {{.Name}}", l => { if (l.Trim().Length > 0) hasMachine = true; }, 60000);
                if (!hasMachine)
                {
                    SetState(State.Starting, "Preparing Podman (first time)...", "Podman downloads its small Linux system once. This can take several minutes.");
                    if (Cli("machine init", Log) != 0) { Log("podman machine init failed."); return false; }
                }
                Cli("machine start", Log, 300000);
            }
            else
            {
                var exe = FirstFile(r == "rancher" ? RancherApp : DockerApp);
                if (exe != null) { try { Process.Start(new ProcessStartInfo(exe) { UseShellExecute = true }); } catch (Exception ex) { Log($"Could not start {app}: " + ex.Message); } }
            }
            var sw = Stopwatch.StartNew();
            while (sw.Elapsed.TotalSeconds < 300) { if (EngineUp()) return true; Thread.Sleep(3000); }
            return false;
        }

        void StartAppRoute()
        {
            string r = Route, app = AppName(r);
            SetState(State.Checking, $"Checking {app}...", "");
            Log("Route: " + app);
            if (!AppInstalled(r))
            {
                string lic = r == "docker"
                    ? " Its licence is free for personal use, education and small organisations; large organisations and government bodies need a paid subscription."
                    : " It is free and open source.";
                SetState(State.NeedsDocker, $"{app} is not installed",
                    $"Install {app} from its website, start it once, then click Start.{lic} Or switch to the simple route under More...");
                ShowWindow();
                return;
            }
            if (r == "rancher" && CliExe == null)
            {
                SetState(State.Error, "Rancher Desktop has no docker command",
                    "In Rancher Desktop open Preferences > Container Engine and choose 'dockerd (moby)', then click Start here.");
                ShowWindow(); return;
            }
            if (!BringEngineUp(r, app))
            {
                Cli("version", Log, 20000);
                SetState(State.Error, $"{app} is not working",
                    $"{app} is installed but its container engine does not answer. Open {app} and check that it runs; restart the PC if it hangs. " +
                    (r == "rancher" ? "In Preferences > Container Engine choose 'dockerd (moby)'. " : "") + "Or switch to the simple route under More...");
                ShowWindow();
                return;
            }
            Log(app + " is running.");
            if (Compose("version", Log, 60000) != 0)
            {
                SetState(State.Error, $"{app} has no compose support",
                    r == "podman" ? "In Podman Desktop open Settings > Resources (or Extensions) and set up Compose, then click Start here."
                                  : "Update " + app + " to a recent version, then click Start here.");
                ShowWindow(); return;
            }

            Directory.CreateDirectory(Paths.DockerDir);
            File.Copy(Path.Combine(Paths.AppDir, "docker-compose.yml"), Path.Combine(Paths.DockerDir, "docker-compose.yml"), true);
            var envFile = Path.Combine(Paths.DockerDir, ".env");
            string already = null;
            Compose("ps -q", l => { if (l.Trim().Length > 0) already = "yes"; }, 30000);
            // Podman runs containers without root inside its machine, where ports below 1024 are often not allowed.
            int port = r == "podman" ? FreePort(8080, 8081, 8180, 8280) : FreePort(80, 8080, 8081, 8180);
            if (already != null && File.Exists(envFile))
            {
                var m = Regex.Match(File.ReadAllText(envFile), @"AMCAT_PORT=(\d+)");
                if (m.Success) port = int.Parse(m.Groups[1].Value);
            }
            url = port == 80 ? "http://localhost" : $"http://localhost:{port}";
            File.WriteAllText(envFile,
                "# Written by the AmCAT launcher.\r\nAMCAT4_VERSION=4.2.11\r\nELASTIC_VERSION=8.18.4\r\n" +
                $"AMCAT_PORT={port}\r\nAMCAT4_URL={url}\r\nELASTIC_MEMORY={(RamMb >= 16 * 1024 ? "2g" : "1g")}\r\namcat4_auth=no_auth\r\n");

            // Elasticsearch needs vm.max_map_count=262144 in the app's Linux VM (best effort).
            if (r == "podman") Cli("machine ssh sudo sysctl -w vm.max_map_count=262144", Log, 120000);
            else Cli("run --rm --privileged docker.io/library/busybox:1.36 sysctl -w vm.max_map_count=262144", Log, 120000);

            SetState(State.Starting, "Downloading AmCAT...", "The first start downloads about 1 GB. This can take several minutes.");
            if (Compose("pull", Log) != 0)
            { SetState(State.Error, "AmCAT could not be downloaded", "Check the internet connection (and VPN or proxy), then click Start."); return; }
            SetState(State.Starting, $"Starting AmCAT in {app}...", "Waiting for the search engine and the AmCAT server.");
            if (Compose("up -d --remove-orphans", Log) != 0)
            { Compose("ps -a", Log, 30000); SetState(State.Error, "AmCAT's containers did not start", $"See the details below. If containers stay at 'created', {app} itself is broken: restart it or the PC."); ShowWindow(); return; }
            var t = Stopwatch.StartNew();
            while (t.Elapsed.TotalMinutes < 6)
            {
                if (Get($"{url}/api/config", out _))
                {
                    SetState(State.Running, $"AmCAT is running ({app})", $"Open {url} in your browser, or click Open AmCAT. Only this PC can reach it.");
                    Log("AmCAT is running at " + url);
                    if (!browserOpenedThisRun) { browserOpenedThisRun = true; OpenBrowser(); }
                    return;
                }
                Thread.Sleep(3000);
            }
            Compose("ps -a", Log, 30000); Compose("logs --tail 30", Log, 60000);
            SetState(State.Error, "AmCAT did not answer", $"The containers run but AmCAT did not answer within 6 minutes. This often means too little memory for {app}. See the details below.");
            ShowWindow();
        }

        // ---------- simple route (native) ----------
        void StartNative()
        {
            SetState(State.Checking, "Checking this PC...", "");
            Log("Route: simple (no WSL)");
            Log("AmCAT launcher " + Application.ProductVersion + " | " + Environment.OSVersion.VersionString + " | installed in " + Paths.InstallDir);
            foreach (var f in new[] { Paths.Python, Paths.Caddy, Path.Combine(Paths.ElasticHome, "bin", "elasticsearch.bat") })
                if (!File.Exists(f)) { SetState(State.Error, "AmCAT is not installed completely", "Reinstall AmCAT. Missing: " + f); return; }

            ulong ram = RamMb;
            var drive = new DriveInfo(Path.GetPathRoot(Paths.AppData));
            long freeGb = drive.AvailableFreeSpace / (1024L * 1024 * 1024);
            Log($"Memory {ram / 1024.0:0.0} GB, free disk on {drive.Name} {freeGb} GB");
            if (ram < 4 * 1024) { SetState(State.Error, "This PC has too little memory for AmCAT", $"AmCAT needs at least 4 GB of memory, better 8 GB; this PC has {ram / 1024.0:0.0} GB."); return; }
            if (freeGb < 3) { SetState(State.Error, "Not enough free disk space", $"AmCAT needs a few GB free on {drive.Name}; there is {freeGb} GB. Free some space and click Start."); return; }

            StopAll();
            webPort = FreePort(80, 8080, 8081, 8180);
            apiPort = FreePort(5000, 5001, 5100, 5200);
            esPort = FreePort(9200, 9201, 9202, 9210);
            url = webPort == 80 ? "http://localhost" : $"http://localhost:{webPort}";
            string heap = ram >= 16 * 1024 ? "2g" : "1g";
            Log($"Ports: web {webPort}, server {apiPort}, search {esPort}; search memory {heap}");

            // 1. Elasticsearch
            SetState(State.Starting, "Starting the search engine...", "This takes about half a minute; the very first start a bit longer.");
            string esData = Path.Combine(Paths.DataDir, "elasticsearch"), esSnap = Path.Combine(Paths.DataDir, "snapshots"), esTmp = Path.Combine(Paths.DataDir, "tmp");
            foreach (var d in new[] { esData, esSnap, esTmp }) Directory.CreateDirectory(d);
            var esArgs = string.Join(" ", new[]
            {
                "path.data=" + esData, "path.logs=" + Path.Combine(Paths.LogDir, "elasticsearch-internal"), "path.repo=" + esSnap,
                "http.host=127.0.0.1", "http.port=" + esPort, "transport.host=127.0.0.1", "transport.port=" + FreePort(9300, 9301, 9302),
                "discovery.type=single-node", "xpack.security.enabled=false", "xpack.ml.enabled=false",
                "cluster.routing.allocation.disk.threshold_enabled=false", "ingest.geoip.downloader.enabled=false",
            }.Select(a => "-E " + Q(a)));
            elastic.Start("cmd.exe", "/d /c \"" + Q(Path.Combine(Paths.ElasticHome, "bin", "elasticsearch.bat")) + " " + esArgs + "\"", Paths.ElasticHome,
                new Dictionary<string, string> { ["ES_JAVA_OPTS"] = $"-Xms{heap} -Xmx{heap}", ["ES_TMPDIR"] = esTmp, ["ES_JAVA_HOME"] = "", ["JAVA_HOME"] = "" });
            if (!WaitFor("The search engine", () => Get($"http://127.0.0.1:{esPort}/_cluster/health", out var b) && !b.Contains("\"red\""), elastic, 240))
            {
                Fail("The search engine did not start", "This is often caused by too little free memory or by antivirus software. See the details below.");
                return;
            }
            Log("Search engine ready.");

            // 2. AmCAT server
            SetState(State.Starting, "Starting the AmCAT server...", "");
            api.Start(Paths.Python, Q(Path.Combine(Paths.AppDir, "run_amcat.py")) + " " + apiPort, Paths.DataDir, ApiEnv());

            // 3. Web server
            web.Start(Paths.Caddy, "run --config " + Q(Path.Combine(Paths.AppDir, "Caddyfile")) + " --adapter caddyfile", Paths.DataDir,
                new Dictionary<string, string>
                {
                    ["AMCAT_PORT"] = webPort.ToString(), ["AMCAT_API_PORT"] = apiPort.ToString(), ["AMCAT_UI_DIR"] = Fwd(Path.Combine(Paths.AppDir, "ui")),
                    ["XDG_DATA_HOME"] = Path.Combine(Paths.DataDir, "web"), ["XDG_CONFIG_HOME"] = Path.Combine(Paths.DataDir, "web"),
                });
            if (!WaitFor("The AmCAT server", () => Get($"{url}/api/config", out _), api, 180) || !web.Running)
            {
                Fail("The AmCAT server did not start", "See the details below. Use More... > Copy diagnostic report to ask for help.");
                return;
            }

            SetState(State.Running, "AmCAT is running", $"Open {url} in your browser, or click Open AmCAT. Only this PC can reach it. Closing this window keeps AmCAT running in the tray; use Quit in the tray menu to stop it.");
            Log("AmCAT is running at " + url);
            if (!browserOpenedThisRun) { browserOpenedThisRun = true; OpenBrowser(); }
        }

        void Fail(string headline, string explain)
        {
            StopAll();
            SetState(State.Error, headline, explain);
            ShowWindow();
        }

        void StopAll() { web.Stop(); api.Stop(); elastic.Stop(); }

        void StopAmcat()
        {
            SetState(State.Stopping, "Stopping AmCAT...", "");
            StopEverything();
            Log("AmCAT stopped.");
            SetState(State.Stopped, "AmCAT is stopped", "Click Start to start it again. Your projects are kept.");
        }

        // ---------- tools ----------
        void Backup()
        {
            var dir = Path.Combine(Paths.BackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HHmm"));
            Directory.CreateDirectory(dir);
            SetState(State.Running, "Backing up all projects...", "Writing to " + dir);
            if (!Get($"{url}/api/index?show_all=true", out var list)) { SetState(State.Running, "Backup failed", "AmCAT did not list its projects. Is it running?"); return; }
            var ids = Regex.Matches(list, "\"id\"\\s*:\\s*\"([^\"]+)\"").Cast<Match>().Select(m => m.Groups[1].Value).Distinct().ToList();
            int ok = 0;
            using var client = new HttpClient(new HttpClientHandler { UseProxy = false }) { Timeout = TimeSpan.FromMinutes(30) };
            foreach (var ix in ids)
            {
                Log("Exporting project " + ix + "...");
                try
                {
                    var bytes = client.GetByteArrayAsync($"{url}/api/index/{Uri.EscapeDataString(ix)}/download").Result;
                    File.WriteAllBytes(Path.Combine(dir, ix + ".ndjson.gz"), bytes);
                    ok++;
                }
                catch (Exception ex) { Log("Could not export " + ix + ": " + ex.GetBaseException().Message); }
            }
            SetState(State.Running, "Backup finished", $"{ok} of {ids.Count} projects saved in {dir}. AmCAT can import these files again.");
            Log($"Backup: {ok} of {ids.Count} projects saved in {dir}");
            Process.Start("explorer.exe", Q(dir));
        }

        void TestData()
        {
            if (state != State.Running) { Log("Start AmCAT first."); return; }
            Log("Loading test data (State of the Union speeches)...");
            if (IsAppRoute(Route))
            {
                int c = Cli("exec amcat4 amcat4 create-test-index", Log);
                Log(c == 0 ? "Test data loaded: open AmCAT and look for 'State of the Union Speeches'." : "Loading test data failed.");
                return;
            }
            if (Route == "wsl")
            {
                int c = Shell.Ctl("testdata", Log);
                Log(c == 0 ? "Test data loaded: open AmCAT and look for 'State of the Union Speeches'." : "Loading test data failed.");
                return;
            }
            var psi = new ProcessStartInfo(Paths.Python, "-m amcat4 create-test-index")
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Paths.DataDir,
                RedirectStandardOutput = true, RedirectStandardError = true,
            };
            foreach (var kv in ApiEnv()) psi.EnvironmentVariables[kv.Key] = kv.Value;
            using var p = Process.Start(psi);
            var err = p.StandardError.ReadToEndAsync(); var outp = p.StandardOutput.ReadToEndAsync();
            p.WaitForExit();
            if (p.ExitCode == 0) Log("Test data loaded: open AmCAT and look for the project 'State of the Union Speeches'.");
            else { Log("Loading test data failed:"); foreach (var l in (outp.Result + err.Result).Split('\n').Reverse().Take(15).Reverse()) Log("  " + l.TrimEnd()); }
        }

        void CopyDiagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("AmCAT diagnostic report " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("Route: " + Route);
            if (IsAppRoute(Route) && CliExe != null)
            {
                sb.AppendLine("== " + Path.GetFileName(CliExe) + " version"); Cli("version", l => sb.AppendLine(l), 30000);
                sb.AppendLine("== containers"); Compose("ps -a", l => sb.AppendLine(l), 30000);
                sb.AppendLine("== logs"); Compose("logs --no-color --tail 60", l => sb.AppendLine(l), 60000);
            }
            if (Route == "wsl")
            {
                sb.AppendLine("== wsl --version"); sb.AppendLine(Shell.Wsl("--version", 30000).output);
                sb.AppendLine("== wsl --status"); sb.AppendLine(Shell.Wsl("--status", 30000).output);
                if (DistroExists()) { sb.AppendLine("== engine"); Shell.Ctl("diag", l => sb.AppendLine(l), 120000); }
            }
            sb.AppendLine("Launcher " + Application.ProductVersion + " | " + Environment.OSVersion.VersionString + " | memory MB " + RamMb);
            sb.AppendLine($"State: {state} | {status.Text} | url {url} | ports web {webPort} server {apiPort} search {esPort}");
            sb.AppendLine("Listening ports: " + string.Join(",", IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port).Distinct().OrderBy(p => p).Take(60)));
            foreach (var s in new[] { elastic, api, web })
            {
                sb.AppendLine($"== {s.Name} (running: {s.Running}, exit: {s.ExitCode})");
                foreach (var l in s.Tail(40)) sb.AppendLine(Short(l));
            }
            sb.AppendLine("== launcher log (last 60 lines)");
            try { foreach (var l in File.ReadAllLines(Paths.LogFile).Reverse().Take(60).Reverse()) sb.AppendLine(l); } catch { }
            var text = sb.ToString();
            Invoke(new Action(() => Clipboard.SetText(text)));
            Log("Diagnostic report copied to the clipboard. Paste it into an email to the AmCAT team.");
        }

        void OpenBrowser()
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { Log("Could not open the browser: " + ex.Message); }
        }

        static bool AutoStart
        {
            get { using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"); return k?.GetValue("AmCAT") != null; }
            set
            {
                using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (value) k.SetValue("AmCAT", Q(Application.ExecutablePath) + " --minimized"); else k.DeleteValue("AmCAT", false);
            }
        }

        void Quit()
        {
            quitting = true; tray.Visible = false; Hide();
            Task.Run(() => { try { busy.Wait(3000); } catch { } StopEverything(); })
                .ContinueWith(_ => BeginInvoke(new Action(Application.Exit)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tray.Dispose(); showPoll.Dispose(); watch.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
