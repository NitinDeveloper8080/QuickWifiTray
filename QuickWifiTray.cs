using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace QuickWifiTray
{
    static class Program
    {
        private const string AppName = "QuickWifiTray";
        private static Mutex _mutex;

        [STAThread]
        static void Main(string[] args)
        {
            bool createdNew;
            _mutex = new Mutex(true, "Global\\QuickWifiTray_SingleInstance_Mutex", out createdNew);
            if (!createdNew)
            {
                return;
            }

            bool launchedAtStartup = false;
            if (args != null)
            {
                foreach (string a in args)
                {
                    if (string.Equals(a, "--startup", StringComparison.OrdinalIgnoreCase))
                        launchedAtStartup = true;
                }
            }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new TrayAppContext(launchedAtStartup));
        }
    }

    internal sealed class AppConfig
    {
        public List<string> Favorites = new List<string>();
        public string PrimaryFavorite = "";
        public bool AutoSwitchOnWake = false;
        public bool ShowNotifications = true;
        public bool Paused = false;

        private static string ConfigDir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "QuickWifiTray"); }
        }

        private static string ConfigPath
        {
            get { return Path.Combine(ConfigDir, "config.ini"); }
        }

        public static AppConfig Load()
        {
            var cfg = new AppConfig();
            try
            {
                if (!File.Exists(ConfigPath))
                    return cfg;

                foreach (string rawLine in File.ReadAllLines(ConfigPath, Encoding.UTF8))
                {
                    string line = rawLine.Trim();
                    if (string.IsNullOrEmpty(line) || line.StartsWith("#"))
                        continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;

                    string key = line.Substring(0, eq).Trim();
                    string val = line.Substring(eq + 1).Trim();

                    if (key == "Primary")
                        cfg.PrimaryFavorite = val;
                    else if (key == "AutoSwitchOnWake")
                        cfg.AutoSwitchOnWake = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "ShowNotifications")
                        cfg.ShowNotifications = !val.Equals("false", StringComparison.OrdinalIgnoreCase);
                    else if (key == "Paused")
                        cfg.Paused = val.Equals("true", StringComparison.OrdinalIgnoreCase);
                    else if (key == "Favorite" && !string.IsNullOrEmpty(val))
                    {
                        if (!cfg.Favorites.Contains(val))
                            cfg.Favorites.Add(val);
                    }
                }

                if (string.IsNullOrEmpty(cfg.PrimaryFavorite) && cfg.Favorites.Count > 0)
                    cfg.PrimaryFavorite = cfg.Favorites[0];
            }
            catch { }
            return cfg;
        }

        public void Save()
        {
            try
            {
                if (!Directory.Exists(ConfigDir))
                    Directory.CreateDirectory(ConfigDir);

                var sb = new StringBuilder();
                sb.AppendLine("# QuickWifiTray Configuration");
                sb.AppendLine("Primary=" + (PrimaryFavorite ?? ""));
                sb.AppendLine("AutoSwitchOnWake=" + (AutoSwitchOnWake ? "true" : "false"));
                sb.AppendLine("ShowNotifications=" + (ShowNotifications ? "true" : "false"));
                sb.AppendLine("Paused=" + (Paused ? "true" : "false"));
                foreach (string fav in Favorites)
                {
                    if (!string.IsNullOrWhiteSpace(fav))
                        sb.AppendLine("Favorite=" + fav.Trim());
                }
                File.WriteAllText(ConfigPath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }
    }

    internal static class WifiHelper
    {
        public static string RunNetsh(string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var psi = new ProcessStartInfo
                {
                    FileName = "netsh.exe",
                    Arguments = args,
                    UseShellExecute = false,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    CreateNoWindow = true
                };
                using (var proc = Process.Start(psi))
                {
                    string output = proc.StandardOutput.ReadToEnd();
                    proc.WaitForExit(timeoutMs);
                    exitCode = proc.HasExited ? proc.ExitCode : -1;
                    return output ?? "";
                }
            }
            catch
            {
                return "";
            }
        }

        public static string RunNetsh(string args, int timeoutMs = 6000)
        {
            int unused;
            return RunNetsh(args, timeoutMs, out unused);
        }

        public static void GetCurrentConnection(out string ssid, out string state)
        {
            ssid = "";
            state = "disconnected";
            string output = RunNetsh("wlan show interfaces");
            string currentSsid = "";
            string currentState = "disconnected";

            foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string line = rawLine.Trim();
                if (line.StartsWith("Name", StringComparison.OrdinalIgnoreCase))
                {
                    if (currentState == "connected" && !string.IsNullOrEmpty(currentSsid))
                        break;
                    currentSsid = "";
                    currentState = "disconnected";
                }
                else if (line.StartsWith("State", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = line.IndexOf(':');
                    if (idx > 0) currentState = line.Substring(idx + 1).Trim().ToLowerInvariant();
                }
                else if (line.StartsWith("SSID", StringComparison.OrdinalIgnoreCase) &&
                         !line.StartsWith("SSIDs", StringComparison.OrdinalIgnoreCase))
                {
                    int idx = line.IndexOf(':');
                    if (idx > 0) currentSsid = line.Substring(idx + 1).Trim();
                }
            }

            if (currentState == "connected" && !string.IsNullOrEmpty(currentSsid))
            {
                ssid = currentSsid;
                state = currentState;
            }
        }

        public static List<string> GetSavedProfiles()
        {
            var list = new List<string>();
            string output = RunNetsh("wlan show profiles");
            var regex = new Regex(@"^\s*(?:All User Profile|User Profile)\s*:\s*(.+)$", RegexOptions.IgnoreCase);
            foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = regex.Match(rawLine);
                if (m.Success)
                {
                    string name = m.Groups[1].Value.Trim();
                    if (!string.IsNullOrEmpty(name) && !list.Contains(name))
                        list.Add(name);
                }
            }
            return list;
        }

        public static bool IsNetworkVisible(string targetSsid)
        {
            if (string.IsNullOrWhiteSpace(targetSsid)) return false;
            string output = RunNetsh("wlan show networks");
            var regex = new Regex(@"^\s*SSID\s+\d+\s*:\s*(.+)$", RegexOptions.IgnoreCase);
            foreach (string rawLine in output.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var m = regex.Match(rawLine);
                if (m.Success)
                {
                    string ssid = m.Groups[1].Value.Trim();
                    if (ssid.Equals(targetSsid, StringComparison.OrdinalIgnoreCase))
                        return true;
                }
            }
            return false;
        }

        public static string GetWifiIPv4()
        {
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 &&
                        ni.OperationalStatus == OperationalStatus.Up)
                    {
                        foreach (UnicastIPAddressInformation ip in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ip.Address.AddressFamily == AddressFamily.InterNetwork)
                                return ip.Address.ToString();
                        }
                    }
                }
            }
            catch { }
            return "";
        }

        public static bool DisconnectAndConnect(string profileName, out string message)
        {
            RunNetsh("wlan disconnect", 3000);
            Thread.Sleep(250);

            string safeName = profileName.Replace("\"", "");
            int exitCode;
            string res = RunNetsh("wlan connect name=\"" + safeName + "\"", 6000, out exitCode);
            message = res.Trim();

            return exitCode == 0 ||
                   res.IndexOf("completed successfully", StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }

    internal sealed class TrayAppContext : ApplicationContext
    {
        [DllImport("kernel32.dll")]
        private static extern bool SetProcessWorkingSetSize(IntPtr proc, int min, int max);

        [DllImport("user32.dll", CharSet = CharSet.Auto)]
        private static extern bool DestroyIcon(IntPtr handle);

        private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunValueName = "QuickWifiTray";

        private readonly NotifyIcon _trayIcon;
        private readonly ContextMenuStrip _menu;
        private readonly System.Windows.Forms.Timer _refreshTimer;
        private readonly SynchronizationContext _uiContext;
        private readonly Font _boldFont;

        private AppConfig _config;
        private volatile bool _isSwitching = false;
        private string _lastSsid = "";
        private string _lastState = "";
        private Icon _currentIcon;
        private ManageForm _manageForm;

        public TrayAppContext(bool launchedAtStartup = false)
        {
            _uiContext = SynchronizationContext.Current ?? new WindowsFormsSynchronizationContext();
            _config = AppConfig.Load();

            // On Windows restart / startup, always resume from any previous Pause
            if (launchedAtStartup && _config.Paused)
            {
                _config.Paused = false;
                _config.Save();
            }

            _menu = new ContextMenuStrip();
            _boldFont = new Font(_menu.Font, FontStyle.Bold);
            _menu.Opening += (s, e) => RebuildMenu();

            _trayIcon = new NotifyIcon
            {
                Visible = true,
                ContextMenuStrip = _menu,
                Text = "QuickWifiTray"
            };
            _trayIcon.MouseClick += TrayIcon_MouseClick;

            _refreshTimer = new System.Windows.Forms.Timer { Interval = 10000 };
            _refreshTimer.Tick += (s, e) => RefreshStatusAsync();

            SystemEvents.PowerModeChanged += SystemEvents_PowerModeChanged;

            if (_config.Paused)
            {
                UpdateIconState("paused", "");
            }
            else
            {
                _refreshTimer.Start();
                RefreshStatusAsync();

                if (launchedAtStartup && !string.IsNullOrEmpty(_config.PrimaryFavorite))
                {
                    ThreadPool.QueueUserWorkItem(_ =>
                    {
                        Thread.Sleep(3000); // Wait briefly for Wi-Fi adapter after sign-in
                        if (_config.Paused) return;
                        string ssid, state;
                        WifiHelper.GetCurrentConnection(out ssid, out state);
                        if (!ssid.Equals(_config.PrimaryFavorite, StringComparison.OrdinalIgnoreCase) &&
                            WifiHelper.IsNetworkVisible(_config.PrimaryFavorite))
                        {
                            SwitchToNetwork(_config.PrimaryFavorite, false);
                        }
                    });
                }
            }
            TrimMemory();
        }

        private void TrimMemory()
        {
            try
            {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, false);
                SetProcessWorkingSetSize(Process.GetCurrentProcess().Handle, -1, -1);
            }
            catch { }
        }

        private void SystemEvents_PowerModeChanged(object sender, PowerModeChangedEventArgs e)
        {
            if (_config.Paused) return;
            if (e.Mode == PowerModes.Resume && _config.AutoSwitchOnWake && !string.IsNullOrEmpty(_config.PrimaryFavorite))
            {
                ThreadPool.QueueUserWorkItem(_ =>
                {
                    Thread.Sleep(2500); // Wait briefly for Wi-Fi adapter to wake
                    string ssid, state;
                    WifiHelper.GetCurrentConnection(out ssid, out state);
                    if (!ssid.Equals(_config.PrimaryFavorite, StringComparison.OrdinalIgnoreCase))
                    {
                        if (WifiHelper.IsNetworkVisible(_config.PrimaryFavorite))
                        {
                            SwitchToNetwork(_config.PrimaryFavorite, false);
                        }
                    }
                });
            }
        }

        private void TrayIcon_MouseClick(object sender, MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left)
            {
                if (_config.Paused)
                {
                    _trayIcon.ShowBalloonTip(1800, "QuickWifiTray (Paused)",
                        "Right-click the tray icon and choose Start / Resume to enable switching.",
                        ToolTipIcon.Info);
                    return;
                }
                if (string.IsNullOrEmpty(_config.PrimaryFavorite))
                {
                    OpenManageDialog();
                }
                else
                {
                    SwitchToNetwork(_config.PrimaryFavorite, true);
                }
            }
        }

        private void SwitchToNetwork(string profileName, bool userInitiated)
        {
            if (_isSwitching || string.IsNullOrWhiteSpace(profileName))
                return;

            if (_config.Paused)
            {
                _config.Paused = false;
                _config.Save();
                _refreshTimer.Start();
            }

            _isSwitching = true;
            _uiContext.Post(_ => UpdateIconState("switching", profileName), null);

            ThreadPool.QueueUserWorkItem(_ =>
            {
                try
                {
                    string cmdMsg;
                    bool issued = WifiHelper.DisconnectAndConnect(profileName, out cmdMsg);

                    if (!issued)
                    {
                        _uiContext.Post(__ =>
                        {
                            if (_config.ShowNotifications || userInitiated)
                                _trayIcon.ShowBalloonTip(2500, "QuickWifiTray",
                                    "Could not connect to \"" + profileName + "\".\n" + (string.IsNullOrEmpty(cmdMsg) ? "Network not found or profile missing." : cmdMsg),
                                    ToolTipIcon.Warning);
                        }, null);
                    }
                    else
                    {
                        // Wait up to ~4.5s for IP assignment
                        string connectedSsid = "";
                        string state = "";
                        string ip = "";
                        for (int i = 0; i < 9; i++)
                        {
                            Thread.Sleep(500);
                            WifiHelper.GetCurrentConnection(out connectedSsid, out state);
                            if (state == "connected" && connectedSsid.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                            {
                                ip = WifiHelper.GetWifiIPv4();
                                if (!string.IsNullOrEmpty(ip))
                                    break;
                            }
                        }

                        _uiContext.Post(__ =>
                        {
                            if (state == "connected" && connectedSsid.Equals(profileName, StringComparison.OrdinalIgnoreCase))
                            {
                                if (_config.ShowNotifications)
                                {
                                    string ipText = string.IsNullOrEmpty(ip) ? "Connected" : ("IP: " + ip);
                                    _trayIcon.ShowBalloonTip(2000, "Connected to " + connectedSsid, ipText, ToolTipIcon.Info);
                                }
                            }
                            else
                            {
                                _trayIcon.ShowBalloonTip(2500, "QuickWifiTray",
                                    "\"" + profileName + "\" is not in range or failed to connect.",
                                    ToolTipIcon.Warning);
                            }
                        }, null);
                    }
                }
                finally
                {
                    _isSwitching = false;
                    RefreshStatusAsync();
                    TrimMemory();
                }
            });
        }

        private void RefreshStatusAsync()
        {
            if (_isSwitching || _config.Paused) return;

            ThreadPool.QueueUserWorkItem(_ =>
            {
                string ssid, state;
                WifiHelper.GetCurrentConnection(out ssid, out state);
                string ip = (state == "connected") ? WifiHelper.GetWifiIPv4() : "";

                _uiContext.Post(__ =>
                {
                    _lastSsid = ssid;
                    _lastState = state;
                    UpdateIconState(state, ssid, ip);
                }, null);
            });
        }

        private void UpdateIconState(string state, string ssid, string ip = "")
        {
            Color color;
            string tooltip;

            bool isPaused = (state == "paused" || _config.Paused);
            if (isPaused)
            {
                color = Color.FromArgb(148, 163, 184); // Muted Slate
                tooltip = "QuickWifiTray (Paused)\nRight-click -> Start / Resume";
            }
            else if (state == "switching")
            {
                color = Color.FromArgb(245, 158, 11); // Amber
                tooltip = "Switching to " + ssid + "...";
            }
            else if (state == "connected" && !string.IsNullOrEmpty(ssid))
            {
                bool isFav = _config.Favorites.Exists(f => f.Equals(ssid, StringComparison.OrdinalIgnoreCase));
                color = isFav ? Color.FromArgb(34, 197, 94) : Color.FromArgb(59, 130, 246); // Green for fav, Blue for other
                tooltip = ssid + (string.IsNullOrEmpty(ip) ? "" : " (" + ip + ")");
                if (!string.IsNullOrEmpty(_config.PrimaryFavorite) && !isFav)
                    tooltip += "\nClick to switch -> " + _config.PrimaryFavorite;
            }
            else
            {
                color = Color.FromArgb(156, 163, 175); // Gray
                tooltip = "Wi-Fi Disconnected";
                if (!string.IsNullOrEmpty(_config.PrimaryFavorite))
                    tooltip += "\nClick -> " + _config.PrimaryFavorite;
            }

            if (tooltip.Length > 63)
                tooltip = tooltip.Substring(0, 60) + "...";

            _trayIcon.Text = tooltip;

            Icon newIcon = CreateWifiIcon(color, isPaused);
            Icon oldIcon = _currentIcon;
            _currentIcon = newIcon;
            _trayIcon.Icon = newIcon;
            if (oldIcon != null)
            {
                DestroyIcon(oldIcon.Handle);
                oldIcon.Dispose();
            }
        }

        private static Icon CreateWifiIcon(Color arcColor, bool isPaused = false)
        {
            using (var bmp = new Bitmap(32, 32))
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.Clear(Color.Transparent);

                // Modern Windows 11 squircle background with subtle gradient
                using (var path = CreateRoundedRect(new RectangleF(1, 1, 30, 30), 8f))
                using (var bgBrush = new LinearGradientBrush(
                    new Point(0, 0), new Point(32, 32),
                    Color.FromArgb(245, 24, 32, 48),
                    Color.FromArgb(245, 11, 15, 25)))
                {
                    g.FillPath(bgBrush, path);
                    using (var borderPen = new Pen(Color.FromArgb(90, 255, 255, 255), 1.2f))
                    {
                        g.DrawPath(borderPen, path);
                    }
                }

                // Crisp Wi-Fi arcs
                using (var pen = new Pen(arcColor, 2.5f))
                {
                    pen.StartCap = LineCap.Round;
                    pen.EndCap = LineCap.Round;
                    g.DrawArc(pen, 6.5f, 7.5f, 19f, 19f, 225, 90);
                    g.DrawArc(pen, 10.5f, 12.2f, 11f, 11f, 225, 90);
                }

                // Center dot
                using (var dotBrush = new SolidBrush(arcColor))
                {
                    g.FillEllipse(dotBrush, 14.0f, 20.5f, 4.0f, 4.0f);
                }

                if (isPaused)
                {
                    using (var pauseBrush = new SolidBrush(Color.FromArgb(245, 158, 11)))
                    {
                        g.FillRectangle(pauseBrush, 20.5f, 18.5f, 3.0f, 8.5f);
                        g.FillRectangle(pauseBrush, 25.0f, 18.5f, 3.0f, 8.5f);
                    }
                }
                else
                {
                    // Small lightning bolt accent in bottom-right corner for "Quick Switch"
                    var bolt = new PointF[]
                    {
                        new PointF(24.5f, 17.5f),
                        new PointF(21.0f, 22.5f),
                        new PointF(23.5f, 22.5f),
                        new PointF(21.5f, 27.5f),
                        new PointF(26.5f, 21.5f),
                        new PointF(24.0f, 21.5f)
                    };
                    using (var boltBrush = new SolidBrush(Color.FromArgb(250, 204, 21)))
                    {
                        g.FillPolygon(boltBrush, bolt);
                    }
                }

                IntPtr hIcon = bmp.GetHicon();
                return Icon.FromHandle(hIcon);
            }
        }

        private static GraphicsPath CreateRoundedRect(RectangleF bounds, float radius)
        {
            float d = radius * 2f;
            var path = new GraphicsPath();
            path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
            path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
            path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
            path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }

        private void RebuildMenu()
        {
            while (_menu.Items.Count > 0)
            {
                var oldItem = _menu.Items[0];
                _menu.Items.RemoveAt(0);
                oldItem.Dispose();
            }

            string ip = (_lastState == "connected") ? WifiHelper.GetWifiIPv4() : "";
            if (_config.Paused)
            {
                var statusItem = new ToolStripMenuItem("Status: Paused (No Interruptions)") { Enabled = false };
                _menu.Items.Add(statusItem);
            }
            else if (_lastState == "connected" && !string.IsNullOrEmpty(_lastSsid))
            {
                string statusText = "Connected: " + _lastSsid + (string.IsNullOrEmpty(ip) ? "" : " [" + ip + "]  (Click to copy IP)");
                var statusItem = new ToolStripMenuItem(statusText);
                if (!string.IsNullOrEmpty(ip))
                {
                    string copyIp = ip;
                    statusItem.Click += (s, e) =>
                    {
                        try
                        {
                            Clipboard.SetText(copyIp);
                            _trayIcon.ShowBalloonTip(1500, "QuickWifiTray", "Copied IP: " + copyIp, ToolTipIcon.Info);
                        }
                        catch { }
                    };
                }
                else
                {
                    statusItem.Enabled = false;
                }
                _menu.Items.Add(statusItem);
            }
            else
            {
                var statusItem = new ToolStripMenuItem("Wi-Fi: Disconnected") { Enabled = false };
                _menu.Items.Add(statusItem);
            }
            _menu.Items.Add(new ToolStripSeparator());

            var pauseResumeItem = new ToolStripMenuItem(_config.Paused ? "▶ Start / Resume" : "⏸ Pause / Stop");
            if (_config.Paused)
                pauseResumeItem.Font = _boldFont;
            pauseResumeItem.Click += (s, e) =>
            {
                _config.Paused = !_config.Paused;
                _config.Save();
                if (_config.Paused)
                {
                    _refreshTimer.Stop();
                    UpdateIconState("paused", "");
                    TrimMemory();
                }
                else
                {
                    _refreshTimer.Start();
                    RefreshStatusAsync();
                }
            };
            _menu.Items.Add(pauseResumeItem);
            _menu.Items.Add(new ToolStripSeparator());

            if (_config.Favorites.Count == 0)
            {
                var addPrompt = new ToolStripMenuItem("Add Favourite Wi-Fi...");
                addPrompt.Font = _boldFont;
                addPrompt.Click += (s, e) => OpenManageDialog();
                _menu.Items.Add(addPrompt);
            }
            else
            {
                foreach (string fav in _config.Favorites)
                {
                    string target = fav;
                    bool isPrimary = target.Equals(_config.PrimaryFavorite, StringComparison.OrdinalIgnoreCase);
                    bool isCurrent = target.Equals(_lastSsid, StringComparison.OrdinalIgnoreCase) && _lastState == "connected";

                    string label = (isPrimary ? "★ " : "    ") + target;
                    var item = new ToolStripMenuItem(label) { Checked = isCurrent };
                    if (isPrimary)
                        item.Font = _boldFont;
                    item.Click += (s, e) => SwitchToNetwork(target, true);
                    _menu.Items.Add(item);
                }
            }

            _menu.Items.Add(new ToolStripSeparator());

            var manageItem = new ToolStripMenuItem("Manage Favourites...");
            manageItem.Click += (s, e) => OpenManageDialog();
            _menu.Items.Add(manageItem);

            var wakeItem = new ToolStripMenuItem("Auto-Switch on Wake (if in range)")
            {
                Checked = _config.AutoSwitchOnWake,
                CheckOnClick = true
            };
            wakeItem.Click += (s, e) =>
            {
                _config.AutoSwitchOnWake = wakeItem.Checked;
                _config.Save();
            };
            _menu.Items.Add(wakeItem);

            var notifyItem = new ToolStripMenuItem("Show Connect Notifications")
            {
                Checked = _config.ShowNotifications,
                CheckOnClick = true
            };
            notifyItem.Click += (s, e) =>
            {
                _config.ShowNotifications = notifyItem.Checked;
                _config.Save();
            };
            _menu.Items.Add(notifyItem);

            var startupItem = new ToolStripMenuItem("Start with Windows")
            {
                Checked = IsStartupEnabled(),
                CheckOnClick = true
            };
            startupItem.Click += (s, e) => SetStartup(startupItem.Checked);
            _menu.Items.Add(startupItem);

            _menu.Items.Add(new ToolStripSeparator());

            var exitItem = new ToolStripMenuItem("Exit");
            exitItem.Click += (s, e) =>
            {
                _trayIcon.Visible = false;
                Application.Exit();
            };
            _menu.Items.Add(exitItem);
        }

        private void OpenManageDialog()
        {
            if (_manageForm != null && !_manageForm.IsDisposed)
            {
                _manageForm.Activate();
                return;
            }

            _manageForm = new ManageForm(_config);
            _manageForm.FormClosed += (s, e) =>
            {
                _config.Save();
                RefreshStatusAsync();
                TrimMemory();
            };
            _manageForm.Show();
        }

        private static bool IsStartupEnabled()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, false))
                {
                    return key != null && key.GetValue(RunValueName) != null;
                }
            }
            catch { return false; }
        }

        private static void SetStartup(bool enable)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, true))
                {
                    if (key == null) return;
                    if (enable)
                        key.SetValue(RunValueName, "\"" + Application.ExecutablePath + "\" --startup");
                    else
                        key.DeleteValue(RunValueName, false);
                }
            }
            catch { }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.PowerModeChanged -= SystemEvents_PowerModeChanged;
                _refreshTimer.Stop();
                _refreshTimer.Dispose();
                _trayIcon.Dispose();
                _menu.Dispose();
                _boldFont.Dispose();
                if (_currentIcon != null)
                {
                    DestroyIcon(_currentIcon.Handle);
                    _currentIcon.Dispose();
                }
            }
            base.Dispose(disposing);
        }
    }

    internal sealed class ManageForm : Form
    {
        private readonly AppConfig _config;
        private readonly ListBox _favList;
        private readonly ComboBox _profileCombo;

        public ManageForm(AppConfig config)
        {
            _config = config;

            Text = "Manage Favourite Wi-Fi";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            Size = new Size(370, 330);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;

            var lblAdd = new Label
            {
                Text = "Select saved Wi-Fi profile or type SSID:",
                Location = new Point(14, 14),
                AutoSize = true
            };

            _profileCombo = new ComboBox
            {
                Location = new Point(14, 36),
                Size = new Size(245, 24),
                DropDownStyle = ComboBoxStyle.DropDown
            };
            _profileCombo.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.SuppressKeyPress = true;
                    AddFavorite();
                }
            };

            var btnAdd = new Button
            {
                Text = "Add",
                Location = new Point(268, 35),
                Size = new Size(74, 25)
            };
            btnAdd.Click += (s, e) => AddFavorite();

            var lblFav = new Label
            {
                Text = "Favourites (★ = 1-click tray default):",
                Location = new Point(14, 74),
                AutoSize = true
            };

            _favList = new ListBox
            {
                Location = new Point(14, 96),
                Size = new Size(328, 140)
            };
            _favList.DoubleClick += (s, e) => SetPrimary();

            var btnSetPrimary = new Button
            {
                Text = "Set ★ Primary",
                Location = new Point(14, 246),
                Size = new Size(105, 28)
            };
            btnSetPrimary.Click += (s, e) => SetPrimary();

            var btnRemove = new Button
            {
                Text = "Remove",
                Location = new Point(127, 246),
                Size = new Size(80, 28)
            };
            btnRemove.Click += (s, e) => RemoveSelected();

            var btnDone = new Button
            {
                Text = "Done",
                Location = new Point(262, 246),
                Size = new Size(80, 28),
                DialogResult = DialogResult.OK
            };
            btnDone.Click += (s, e) => Close();

            Controls.AddRange(new Control[]
            {
                lblAdd, _profileCombo, btnAdd,
                lblFav, _favList,
                btnSetPrimary, btnRemove, btnDone
            });

            AcceptButton = btnDone;

            LoadProfiles();
            RefreshFavList();
        }

        private void LoadProfiles()
        {
            _profileCombo.Items.Add("Loading profiles...");
            ThreadPool.QueueUserWorkItem(_ =>
            {
                List<string> profiles = WifiHelper.GetSavedProfiles();
                if (!IsDisposed)
                {
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            _profileCombo.Items.Clear();
                            foreach (string p in profiles)
                                _profileCombo.Items.Add(p);
                        }));
                    }
                    catch { }
                }
            });
        }

        private void RefreshFavList()
        {
            _favList.Items.Clear();
            foreach (string fav in _config.Favorites)
            {
                bool isPrimary = fav.Equals(_config.PrimaryFavorite, StringComparison.OrdinalIgnoreCase);
                _favList.Items.Add((isPrimary ? "★ " : "   ") + fav);
            }
        }

        private string GetSelectedFavoriteName()
        {
            int idx = _favList.SelectedIndex;
            if (idx < 0 || idx >= _config.Favorites.Count)
                return null;
            return _config.Favorites[idx];
        }

        private void AddFavorite()
        {
            string name = _profileCombo.Text.Trim();
            if (string.IsNullOrEmpty(name) || name == "Loading profiles...")
                return;

            if (!_config.Favorites.Exists(f => f.Equals(name, StringComparison.OrdinalIgnoreCase)))
                _config.Favorites.Add(name);

            if (string.IsNullOrEmpty(_config.PrimaryFavorite))
                _config.PrimaryFavorite = name;

            _config.Save();
            _profileCombo.Text = "";
            RefreshFavList();
        }

        private void SetPrimary()
        {
            string name = GetSelectedFavoriteName();
            if (string.IsNullOrEmpty(name)) return;

            _config.PrimaryFavorite = name;
            _config.Save();
            RefreshFavList();
        }

        private void RemoveSelected()
        {
            string name = GetSelectedFavoriteName();
            if (string.IsNullOrEmpty(name)) return;

            _config.Favorites.RemoveAll(f => f.Equals(name, StringComparison.OrdinalIgnoreCase));
            if (_config.PrimaryFavorite.Equals(name, StringComparison.OrdinalIgnoreCase))
                _config.PrimaryFavorite = _config.Favorites.Count > 0 ? _config.Favorites[0] : "";

            _config.Save();
            RefreshFavList();
        }
    }
}
