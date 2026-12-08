// AmCAT launcher (prototype 0.1)
// A small tray app that sets up and runs AmCAT on Windows without Docker Desktop:
//   1. checks the PC and turns on WSL2 if needed (one administrator prompt, then a restart),
//   2. imports the "AmCAT engine" (a Debian Linux with Docker Engine) as WSL distro "AmCAT",
//   3. starts AmCAT inside it and opens http://localhost in the browser,
//   4. offers stop, backup, logs and a diagnostic report, all as buttons.
// Everything runs as the normal user except the one-time WSL step.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Text;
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
            using var mutex = new Mutex(true, "AmCAT.Launcher.SingleInstance", out bool first);
            if (!first)
            {
                // Another launcher runs already: ask it to show its window and quit.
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
        public static string InstallDir => AppDomain.CurrentDomain.BaseDirectory;
        public static string EngineTar => Path.Combine(InstallDir, "engine", "amcat-engine.tar.gz");
        public static string AppData => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AmCAT");
        public static string EngineDir => Path.Combine(AppData, "engine");
        public static string LogFile => Path.Combine(AppData, "launcher.log");
        public static string ShowRequestFile => Path.Combine(AppData, "show.request");
        public static string BackupRoot => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "AmCAT backups");
        public const string Distro = "AmCAT";
    }

    /// <summary>Runs wsl.exe and other commands, hidden, with UTF-8 output.</summary>
    static class Shell
    {
        public static string WslExe
        {
            get
            {
                // A 32-bit process would see SysWOW64; use Sysnative then.
                var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                var sysnative = Path.Combine(win, "Sysnative", "wsl.exe");
                if (File.Exists(sysnative)) return sysnative;
                return Path.Combine(win, "System32", "wsl.exe");
            }
        }

        public static int Run(string exe, string args, Action<string> onLine, int timeoutMs = -1, CancellationToken ct = default)
        {
            var psi = new ProcessStartInfo(exe, args)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
            };
            psi.EnvironmentVariables["WSL_UTF8"] = "1"; // wsl.exe prints UTF-16 otherwise
            using var p = new Process { StartInfo = psi };
            p.OutputDataReceived += (s, e) => { if (e.Data != null) onLine?.Invoke(Clean(e.Data)); };
            p.ErrorDataReceived += (s, e) => { if (e.Data != null) onLine?.Invoke(Clean(e.Data)); };
            try { p.Start(); }
            catch (Exception ex) { onLine?.Invoke("ERROR cannot run " + exe + ": " + ex.Message); return -1; }
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            var sw = Stopwatch.StartNew();
            while (!p.WaitForExit(250))
            {
                if (ct.IsCancellationRequested || (timeoutMs > 0 && sw.ElapsedMilliseconds > timeoutMs))
                {
                    try { p.Kill(); } catch { }
                    onLine?.Invoke(ct.IsCancellationRequested ? "(cancelled)" : "(timed out)");
                    return -2;
                }
            }
            p.WaitForExit();
            return p.ExitCode;
        }

        public static (int code, string output) Capture(string exe, string args, int timeoutMs = 60000)
        {
            var sb = new StringBuilder();
            int code = Run(exe, args, l => sb.AppendLine(l), timeoutMs);
            return (code, sb.ToString());
        }

        public static (int code, string output) Wsl(string args, int timeoutMs = 60000) => Capture(WslExe, args, timeoutMs);

        public static int Ctl(string args, Action<string> onLine, int timeoutMs = -1, CancellationToken ct = default)
            => Run(WslExe, $"-d {Paths.Distro} -u root -- /usr/local/bin/amcatctl {args}", onLine, timeoutMs, ct);

        static string Clean(string s) => s.Replace("\0", "").TrimEnd('\r');
    }

    enum State { Checking, NeedsWsl, NeedsRestart, Installing, Stopped, Starting, Running, Stopping, Error }

    class MainForm : Form
    {
        readonly bool startMinimized;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly Label title = new Label();
        readonly Label status = new Label();
        readonly Label hint = new Label();
        readonly ProgressBar progress = new ProgressBar();
        readonly Button openBtn = new Button(), startBtn = new Button(), stopBtn = new Button(), backupBtn = new Button(), moreBtn = new Button();
        readonly Button wslBtn = new Button(), restartBtn = new Button();
        readonly TextBox log = new TextBox();
        readonly ContextMenuStrip moreMenu = new ContextMenuStrip();
        readonly System.Windows.Forms.Timer showPoll = new System.Windows.Forms.Timer();
        Process keepAlive;
        State state = State.Checking;
        string url = "http://localhost";
        bool browserOpenedThisRun;
        bool quitting;
        Task busy = Task.CompletedTask;

        public MainForm(bool minimized)
        {
            startMinimized = minimized;
            Directory.CreateDirectory(Paths.AppData);
            BuildUi();
            Load += (s, e) => { if (startMinimized) BeginInvoke(new Action(Hide)); RunBusy(CheckAndStart); };
            showPoll.Interval = 700;
            showPoll.Tick += (s, e) =>
            {
                if (File.Exists(Paths.ShowRequestFile)) { try { File.Delete(Paths.ShowRequestFile); } catch { } ShowWindow(); }
            };
            showPoll.Start();
        }

        // ---------- UI ----------
        void BuildUi()
        {
            Text = "AmCAT";
            Icon = LoadIcon();
            Font = new Font("Segoe UI", 10f);
            ClientSize = new Size(720, 520);
            MinimumSize = new Size(600, 420);
            StartPosition = FormStartPosition.CenterScreen;

            title.Text = "AmCAT";
            title.Font = new Font("Segoe UI Semibold", 20f);
            title.AutoSize = true;
            title.Location = new Point(20, 14);

            status.Font = new Font("Segoe UI Semibold", 12f);
            status.AutoSize = false;
            status.Location = new Point(22, 62);
            status.Size = new Size(670, 26);
            status.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            hint.AutoSize = false;
            hint.Location = new Point(22, 90);
            hint.Size = new Size(670, 58);
            hint.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            hint.ForeColor = Color.FromArgb(70, 70, 70);

            progress.Location = new Point(22, 152);
            progress.Size = new Size(670, 8);
            progress.Style = ProgressBarStyle.Marquee;
            progress.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;

            int x = 22, y = 172;
            foreach (var (b, t) in new[] { (openBtn, "Open AmCAT"), (startBtn, "Start"), (stopBtn, "Stop"), (backupBtn, "Back up now"), (moreBtn, "More...") })
            {
                b.Text = t; b.Location = new Point(x, y); b.Size = new Size(t == "Open AmCAT" ? 140 : 120, 36);
                x += b.Width + 8;
                Controls.Add(b);
            }
            openBtn.Font = new Font("Segoe UI Semibold", 10f);
            openBtn.Click += (s, e) => OpenBrowser();
            startBtn.Click += (s, e) => RunBusy(CheckAndStart);
            stopBtn.Click += (s, e) => RunBusy(StopAmcat);
            backupBtn.Click += (s, e) => RunBusy(Backup);
            moreBtn.Click += (s, e) => moreMenu.Show(moreBtn, new Point(0, moreBtn.Height));

            moreMenu.Items.Add("Load test data (State of the Union speeches)", null, (s, e) => RunBusy(TestData));
            moreMenu.Items.Add("Show AmCAT logs", null, (s, e) => RunBusy(ShowLogs));
            moreMenu.Items.Add("Copy diagnostic report", null, (s, e) => RunBusy(CopyDiagnostics));
            moreMenu.Items.Add("Open backups folder", null, (s, e) => { Directory.CreateDirectory(Paths.BackupRoot); Process.Start("explorer.exe", Q(Paths.BackupRoot)); });
            moreMenu.Items.Add(new ToolStripSeparator());
            var autostart = new ToolStripMenuItem("Start AmCAT when I log in") { Checked = AutoStart, CheckOnClick = true };
            autostart.CheckedChanged += (s, e) => AutoStart = autostart.Checked;
            moreMenu.Items.Add(autostart);

            wslBtn.Text = "Turn on WSL (asks for an administrator)";
            wslBtn.Size = new Size(330, 36);
            wslBtn.Location = new Point(22, 172);
            wslBtn.Click += (s, e) => RunBusy(InstallWsl);
            restartBtn.Text = "Restart the PC now";
            restartBtn.Size = new Size(200, 36);
            restartBtn.Location = new Point(22, 172);
            restartBtn.Click += (s, e) => RestartPc();

            log.Multiline = true; log.ReadOnly = true; log.ScrollBars = ScrollBars.Vertical;
            log.Font = new Font("Consolas", 9f);
            log.BackColor = Color.White;
            log.Location = new Point(22, 222);
            log.Size = new Size(670, 280);
            log.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            Controls.AddRange(new Control[] { title, status, hint, progress, wslBtn, restartBtn, log });

            tray.Icon = Icon;
            tray.Text = "AmCAT";
            tray.Visible = true;
            var trayMenu = new ContextMenuStrip();
            trayMenu.Items.Add("Open AmCAT", null, (s, e) => OpenBrowser());
            trayMenu.Items.Add("Show window", null, (s, e) => ShowWindow());
            trayMenu.Items.Add("Start", null, (s, e) => RunBusy(CheckAndStart));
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
                        tray.ShowBalloonTip(4000, "AmCAT keeps running", "AmCAT is still running. Use the tray icon to open or stop it.", ToolTipIcon.Info);
                }
            };
            SetState(State.Checking, "Checking this PC...", "");
        }

        static Icon LoadIcon()
        {
            try
            {
                using var s = typeof(MainForm).Assembly.GetManifestResourceStream("amcat.ico");
                if (s != null) return new Icon(s);
            }
            catch { }
            return SystemIcons.Application;
        }

        void SetState(State s, string headline, string explain)
        {
            if (InvokeRequired) { BeginInvoke(new Action(() => SetState(s, headline, explain))); return; }
            state = s;
            status.Text = headline;
            hint.Text = explain;
            status.ForeColor = s switch
            {
                State.Running => Color.FromArgb(20, 120, 50),
                State.Error => Color.FromArgb(180, 30, 30),
                State.NeedsWsl or State.NeedsRestart => Color.FromArgb(170, 100, 0),
                _ => Color.FromArgb(30, 30, 30),
            };
            bool working = s is State.Checking or State.Installing or State.Starting or State.Stopping;
            progress.Visible = working;
            bool setupScreen = s is State.NeedsWsl or State.NeedsRestart;
            foreach (var b in new[] { openBtn, startBtn, stopBtn, backupBtn, moreBtn }) b.Visible = !setupScreen;
            wslBtn.Visible = s == State.NeedsWsl;
            restartBtn.Visible = s == State.NeedsRestart;
            openBtn.Enabled = s == State.Running;
            backupBtn.Enabled = s == State.Running;
            startBtn.Enabled = s is State.Stopped or State.Error;
            stopBtn.Enabled = s is State.Running or State.Starting or State.Error;
            var t = "AmCAT: " + headline;
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        void Log(string line)
        {
            try { File.AppendAllText(Paths.LogFile, DateTime.Now.ToString("HH:mm:ss ") + line + Environment.NewLine); } catch { }
            if (IsDisposed) return;
            if (InvokeRequired) { BeginInvoke(new Action(() => Log(line))); return; }
            if (log.TextLength > 200000) log.Text = log.Text.Substring(100000);
            log.AppendText(line + Environment.NewLine);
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

        // ---------- checks and setup ----------
        bool WslReady(out string why)
        {
            why = "";
            if (!File.Exists(Shell.WslExe)) { why = "wsl.exe is missing"; return false; }
            var (code, output) = Shell.Wsl("--status", 30000);
            Log("> wsl --status (exit " + code + ")");
            foreach (var l in output.Split('\n').Where(l => l.Trim().Length > 0).Take(8)) Log("  " + l.Trim());
            if (code == 0) return true;
            why = output.Trim();
            return false;
        }

        bool DistroExists()
        {
            var (code, output) = Shell.Wsl("--list --quiet", 30000);
            return code == 0 && output.Split('\n').Any(l => l.Trim().Equals(Paths.Distro, StringComparison.OrdinalIgnoreCase));
        }

        void CheckAndStart()
        {
            SetState(State.Checking, "Checking this PC...", "");
            Log("AmCAT launcher " + Application.ProductVersion + " on " + Environment.OSVersion.VersionString);

            // Memory and disk
            ulong ramMb = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / (1024 * 1024);
            var drive = new DriveInfo(Path.GetPathRoot(Paths.AppData));
            long freeGb = drive.AvailableFreeSpace / (1024L * 1024 * 1024);
            Log($"Memory: {ramMb / 1024.0:0.0} GB, free disk on {drive.Name}: {freeGb} GB");
            if (ramMb < 6 * 1024)
            {
                SetState(State.Error, "This PC has too little memory for AmCAT", $"AmCAT needs at least 8 GB of memory; this PC has {ramMb / 1024.0:0.0} GB. You can use the AmCAT server of your university instead.");
                return;
            }
            if (freeGb < 10)
            {
                SetState(State.Error, "Not enough free disk space", $"AmCAT needs about 10 GB free on {drive.Name}; there is {freeGb} GB. Free some space and click Start.");
                return;
            }

            // WSL
            if (!WslReady(out var why))
            {
                if (why.IndexOf("policy", StringComparison.OrdinalIgnoreCase) >= 0 || why.IndexOf("disabled by", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    SetState(State.Error, "Your organisation has blocked WSL", "AmCAT needs the Windows Subsystem for Linux (WSL2). Ask your IT department to allow it; use More... > Copy diagnostic report and send it to them.");
                    return;
                }
                SetState(State.NeedsWsl, "One-time step: turn on WSL",
                    "AmCAT runs inside the Windows Subsystem for Linux (WSL2). Turning it on needs an administrator once, and then a restart of the PC. After the restart AmCAT continues by itself.");
                ShowWindow();
                return;
            }

            // Engine
            if (!DistroExists())
            {
                if (!File.Exists(Paths.EngineTar))
                {
                    SetState(State.Error, "The AmCAT engine file is missing", "Reinstall AmCAT. Missing file: " + Paths.EngineTar);
                    return;
                }
                SetState(State.Installing, "Setting up the AmCAT engine (one time)...", "This takes about a minute.");
                Directory.CreateDirectory(Paths.EngineDir);
                var importOut = new StringBuilder();
                int code = Shell.Run(Shell.WslExe, $"--import {Paths.Distro} {Q(Paths.EngineDir)} {Q(Paths.EngineTar)} --version 2", l => { Log(l); importOut.AppendLine(l); }, 15 * 60 * 1000);
                var io = importOut.ToString();
                if (code != 0 && (io.Contains("HCS_E_HYPERV_NOT_INSTALLED") || io.Contains("Virtual Machine Platform") || io.Contains("restart") || io.Contains("reboot")))
                {
                    SetState(State.NeedsRestart, "Restart the PC to finish turning on WSL", "WSL is installed but Windows needs a restart before AmCAT can use it. If you already restarted, virtualisation may be switched off in the BIOS.");
                    ShowWindow();
                    return;
                }
                if (code != 0 || !DistroExists())
                {
                    var hintText = "The engine could not be set up (exit " + code + ").";
                    if (code != 0) hintText += " If the details mention virtualisation, switch it on in the BIOS. Use More... > Copy diagnostic report to ask for help.";
                    SetState(State.Error, "Setting up the AmCAT engine failed", hintText);
                    return;
                }
                Log("AmCAT engine installed in " + Paths.EngineDir);
            }

            StartAmcat();
        }

        void InstallWsl()
        {
            SetState(State.Installing, "Turning on WSL...", "Windows asks for an administrator. Click Yes, or ask someone with an administrator account to type their password.");
            Log("> wsl --install --no-distribution (as administrator)");
            try
            {
                var psi = new ProcessStartInfo(Shell.WslExe, "--install --no-distribution") { UseShellExecute = true, Verb = "runas" };
                using var p = Process.Start(psi);
                p.WaitForExit();
                Log("wsl --install finished with exit code " + p.ExitCode);
                if (p.ExitCode != 0)
                {
                    SetState(State.NeedsWsl, "Turning on WSL did not finish", "WSL reported code " + p.ExitCode + ". Try again, or ask your IT department to turn on 'Windows Subsystem for Linux' and 'Virtual Machine Platform'.");
                    return;
                }
            }
            catch (System.ComponentModel.Win32Exception)
            {
                SetState(State.NeedsWsl, "The administrator step was cancelled", "AmCAT cannot run without WSL. Click the button again when an administrator is available.");
                return;
            }
            // Windows needs a restart before WSL2 can run; continue after the restart.
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce");
                k.SetValue("AmCAT", Q(Application.ExecutablePath));
            }
            catch (Exception ex) { Log("Could not register restart continuation: " + ex.Message); }
            SetState(State.NeedsRestart, "Restart the PC to finish turning on WSL", "Save your work in other programs first. AmCAT opens again by itself after the restart and continues the setup.");
        }

        void RestartPc()
        {
            if (MessageBox.Show(this, "Restart the PC now? Save your work in other programs first.", "AmCAT", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            try
            {
                using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\RunOnce");
                k.SetValue("AmCAT", Q(Application.ExecutablePath));
            }
            catch (Exception ex) { Log("Could not register restart continuation: " + ex.Message); }
            Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 5 /c \"Restarting to finish turning on WSL for AmCAT\"") { UseShellExecute = false, CreateNoWindow = true });
        }

        int ChoosePort()
        {
            var listening = new HashSet<int>(IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Select(e => e.Port));
            foreach (var p in new[] { 80, 8080, 8081, 8180, 8280, 18080 })
                if (!listening.Contains(p)) return p;
            return 18081;
        }

        void EnsureKeepAlive()
        {
            // WSL stops a distro when no Windows process uses it; this hidden process keeps it running.
            if (keepAlive != null && !keepAlive.HasExited) return;
            var psi = new ProcessStartInfo(Shell.WslExe, $"-d {Paths.Distro} -u root -- sleep infinity") { UseShellExecute = false, CreateNoWindow = true };
            keepAlive = Process.Start(psi);
        }

        void StopKeepAlive()
        {
            try { if (keepAlive != null && !keepAlive.HasExited) keepAlive.Kill(); } catch { }
            keepAlive = null;
        }

        void StartAmcat()
        {
            SetState(State.Starting, "Starting AmCAT...", "The first start downloads AmCAT (about 1 GB) and can take several minutes. Later starts take about a minute.");
            EnsureKeepAlive();
            Thread.Sleep(1500);

            // If AmCAT is already up (e.g. launcher restarted), only reconnect.
            string alreadyUrl = null;
            Shell.Ctl("status", l => { if (l.StartsWith("RESULT url=")) alreadyUrl = l.Substring(11); });

            if (alreadyUrl == null)
            {
                int port = ChoosePort();
                ulong ramMb = new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / (1024 * 1024);
                string esMem = ramMb >= 16 * 1024 ? "2g" : "1g";
                Log($"Using port {port}, Elasticsearch memory {esMem}");
                Shell.Ctl($"configure AMCAT_PORT={port} ELASTIC_MEMORY={esMem}", Log, 60000);
            }

            string newUrl = alreadyUrl;
            string lastError = null;
            int code = alreadyUrl != null ? 0 : Shell.Ctl("start", l =>
            {
                Log(l);
                if (l.StartsWith("STATUS pulling")) SetState(State.Starting, "Downloading AmCAT...", "The first start downloads about 1 GB. This can take several minutes.");
                if (l.StartsWith("STATUS starting")) SetState(State.Starting, "Starting AmCAT...", "Waiting for the search engine and the AmCAT server to be ready.");
                if (l.StartsWith("RESULT url=")) newUrl = l.Substring(11);
                if (l.StartsWith("ERROR ")) lastError = l.Substring(6);
            });

            if (code == 0 && newUrl != null)
            {
                url = newUrl;
                SetState(State.Running, "AmCAT is running", "Open " + url + " in your browser, or click Open AmCAT. Only this PC can reach it. Closing this window keeps AmCAT running in the tray.");
                if (!browserOpenedThisRun) { browserOpenedThisRun = true; OpenBrowser(); }
                return;
            }
            string explain = lastError switch
            {
                string e when e.StartsWith("pull") => "AmCAT could not be downloaded. Check the internet connection (and VPN or proxy), then click Start.",
                string e when e.StartsWith("docker") => "The container engine inside AmCAT did not start. Click Start to try again; if it keeps failing, use More... > Copy diagnostic report.",
                string e when e.StartsWith("health") => "AmCAT started but did not answer. This often means too little free memory. Close other programs and click Start.",
                _ => "Click Start to try again. If it keeps failing, use More... > Copy diagnostic report and send it to the AmCAT team.",
            };
            SetState(State.Error, "AmCAT did not start", explain);
            ShowWindow();
        }

        void StopAmcat()
        {
            SetState(State.Stopping, "Stopping AmCAT...", "");
            if (DistroExists())
            {
                Shell.Ctl("stop", Log, 120000);
                StopKeepAlive();
                Shell.Run(Shell.WslExe, $"--terminate {Paths.Distro}", Log, 60000);
            }
            SetState(State.Stopped, "AmCAT is stopped", "Click Start to start it again. Your projects are kept.");
        }

        void Backup()
        {
            var dir = Path.Combine(Paths.BackupRoot, DateTime.Now.ToString("yyyy-MM-dd_HHmm"));
            Directory.CreateDirectory(dir);
            var prev = state;
            SetState(State.Starting, "Backing up all projects...", "Writing to " + dir);
            var (c, linuxPath) = Shell.Wsl($"-d {Paths.Distro} -u root -- wslpath -a {Q(dir.Replace("\\", "\\\\"))}", 30000);
            linuxPath = linuxPath.Trim();
            string result = null;
            int code = Shell.Ctl("backup " + Q(linuxPath), l => { Log(l); if (l.StartsWith("RESULT ")) result = l; });
            if (code == 0)
            {
                SetState(State.Running, "Backup finished", (result ?? "") + "  Folder: " + dir);
                Process.Start("explorer.exe", Q(dir));
            }
            else SetState(State.Running, "Backup failed", "See the details below. AmCAT is still running.");
        }

        void TestData()
        {
            Log("Loading test data (this takes a minute)...");
            int code = Shell.Ctl("testdata", Log);
            Log(code == 0 ? "Test data loaded: open AmCAT and look for the project 'state_of_the_union'." : "Loading test data failed.");
        }

        void ShowLogs()
        {
            ShowWindow();
            Log("----- AmCAT logs (last 200 lines) -----");
            Shell.Ctl("logs 200", Log, 60000);
        }

        void CopyDiagnostics()
        {
            var sb = new StringBuilder();
            sb.AppendLine("AmCAT diagnostic report " + DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            sb.AppendLine("Launcher " + Application.ProductVersion + " | " + Environment.OSVersion.VersionString + " | 64-bit OS: " + Environment.Is64BitOperatingSystem);
            sb.AppendLine("Memory MB: " + new Microsoft.VisualBasic.Devices.ComputerInfo().TotalPhysicalMemory / (1024 * 1024));
            sb.AppendLine("State: " + state + " | " + status.Text);
            sb.AppendLine("== wsl --version"); sb.AppendLine(Shell.Wsl("--version", 30000).output);
            sb.AppendLine("== wsl --status"); sb.AppendLine(Shell.Wsl("--status", 30000).output);
            sb.AppendLine("== wsl --list --verbose"); sb.AppendLine(Shell.Wsl("--list --verbose", 30000).output);
            if (DistroExists()) { sb.AppendLine("== engine"); Shell.Ctl("diag", l => sb.AppendLine(l), 120000); }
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
            get
            {
                using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                return k?.GetValue("AmCAT") != null;
            }
            set
            {
                using var k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
                if (value) k.SetValue("AmCAT", Q(Application.ExecutablePath) + " --minimized");
                else k.DeleteValue("AmCAT", false);
            }
        }

        void Quit()
        {
            quitting = true;
            tray.Visible = false;
            Hide();
            Task.Run(() =>
            {
                try { busy.Wait(5000); } catch { }
                try { if (DistroExists()) { Shell.Ctl("stop", Log, 120000); Shell.Run(Shell.WslExe, $"--terminate {Paths.Distro}", Log, 60000); } } catch { }
                StopKeepAlive();
            }).ContinueWith(_ => BeginInvoke(new Action(Application.Exit)));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { tray.Dispose(); showPoll.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
