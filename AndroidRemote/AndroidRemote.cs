using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AndroidRemote
{
    internal static class Program
    {
        internal const string ActivateWindowMessageName = "AndroidRemote.ActivateMainWindow";
        private const string InstanceMutexName = @"Local\AndroidRemote.SingleInstance";
        internal static readonly int ActivateWindowMessageId =
            RegisterWindowMessage(ActivateWindowMessageName);

        [STAThread]
        private static void Main()
        {
            bool createdNew;
            using (var instanceLock = new Mutex(false, InstanceMutexName, out createdNew))
            {
                if (!createdNew)
                {
                    PostMessage(new IntPtr(-1), (uint)ActivateWindowMessageId,
                        IntPtr.Zero, IntPtr.Zero);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                string runtimePath = RuntimeManager.GetExistingRuntime();
                if (runtimePath == null)
                {
                    using (var splash = new SplashForm())
                    {
                        splash.Shown += async (sender, e) =>
                        {
                            try
                            {
                                var progress = new Progress<int>(splash.SetProgress);
                                runtimePath = await Task.Run(() => RuntimeManager.Extract(progress));
                                splash.DialogResult = DialogResult.OK;
                                splash.Close();
                            }
                            catch (Exception ex)
                            {
                                MessageBox.Show("无法准备 scrcpy 运行环境：\r\n" + ex.Message,
                                    "Android 远程控制", MessageBoxButtons.OK, MessageBoxIcon.Error);
                                splash.DialogResult = DialogResult.Cancel;
                                splash.Close();
                            }
                        };
                        if (splash.ShowDialog() != DialogResult.OK)
                            return;
                    }
                }

                try
                {
                    Application.Run(new MainForm(runtimePath));
                }
                catch (Exception ex)
                {
                    MessageBox.Show("程序界面初始化失败：\r\n" + ex,
                        "Android 远程控制", MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int RegisterWindowMessage(string message);

        [DllImport("user32.dll")]
        private static extern bool PostMessage(IntPtr hWnd, uint message,
            IntPtr wParam, IntPtr lParam);
    }

    internal static class Theme
    {
        public static readonly Color Background = Color.FromArgb(245, 245, 245);
        public static readonly Color Surface = Color.White;
        public static readonly Color SurfaceLight = Color.White;
        public static readonly Color Border = SystemColors.ControlDark;
        public static readonly Color Text = SystemColors.ControlText;
        public static readonly Color Muted = SystemColors.ControlDarkDark;
        public static readonly Color Accent = Color.FromArgb(0, 120, 215);
        public static readonly Color AccentDark = Color.FromArgb(0, 90, 158);
        public static readonly Color Green = Color.FromArgb(16, 124, 16);
        public static readonly Color Red = Color.FromArgb(192, 0, 0);
        public static readonly Font Regular = new Font("Microsoft YaHei UI", 9F);
        public static readonly Font Small = new Font("Microsoft YaHei UI", 8F);
        public static readonly Font Title = new Font("Microsoft YaHei UI", 18F, FontStyle.Bold);
        public static readonly Font CardTitle = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold);
    }

    internal static class RuntimeManager
    {
        private static readonly string[] Files =
        {
            "adb.exe", "AdbWinApi.dll", "AdbWinUsbApi.dll", "avcodec-61.dll",
            "avformat-61.dll", "avutil-59.dll", "libusb-1.0.dll", "scrcpy.exe",
            "scrcpy-server", "SDL2.dll", "swresample-5.dll"
        };

        public static string GetExistingRuntime()
        {
            string target = GetTargetDirectory();
            return IsComplete(target) ? target : null;
        }

        public static string Extract(IProgress<int> progress)
        {
            string target = GetTargetDirectory();
            if (IsComplete(target))
                return target;

            string root = Path.GetDirectoryName(target);
            Directory.CreateDirectory(root);
            string temporary = Path.Combine(root, ".extract-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temporary);
            var assembly = Assembly.GetExecutingAssembly();

            try
            {
                for (int i = 0; i < Files.Length; i++)
                {
                    string name = Files[i];
                    string destination = Path.Combine(temporary, name);
                    using (Stream source = assembly.GetManifestResourceStream(
                        "AndroidRemote.Resources." + name))
                    using (FileStream output = File.Create(destination))
                    {
                        if (source == null)
                            throw new InvalidOperationException("缺少内嵌资源：" + name);
                        source.CopyTo(output);
                    }
                    progress.Report((i + 1) * 100 / Files.Length);
                }

                File.WriteAllText(Path.Combine(temporary, ".complete"), "scrcpy 3.3.4", Encoding.UTF8);
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
                Directory.Move(temporary, target);
                return target;
            }
            catch
            {
                if (Directory.Exists(temporary))
                    Directory.Delete(temporary, true);
                throw;
            }
        }

        private static string GetTargetDirectory()
        {
            var assembly = Assembly.GetExecutingAssembly();
            string buildId;
            using (var reader = new StreamReader(assembly.GetManifestResourceStream(
                "AndroidRemote.Resources.runtime-id.txt"), Encoding.UTF8))
            {
                buildId = reader.ReadToEnd().Trim();
            }

            string root = Path.Combine(Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData), "AndroidRemote");
            return Path.Combine(root, "scrcpy-3.3.4-" + buildId);
        }

        private static bool IsComplete(string target)
        {
            string marker = Path.Combine(target, ".complete");
            return File.Exists(marker) &&
                Files.All(name => File.Exists(Path.Combine(target, name)));
        }
    }

    internal sealed class SplashForm : Form
    {
        private readonly Label messageLabel = new Label();

        public SplashForm()
        {
            Text = "Android 远程控制";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            ControlBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(460, 220);
            BackColor = SystemColors.Control;
            ShowInTaskbar = false;

            var logo = new PictureBox
            {
                Size = new Size(38, 38), Location = new Point(34, 34),
                SizeMode = PictureBoxSizeMode.Zoom, Image = EmbeddedImage.Logo
            };
            var title = new Label
            {
                Text = "Android 远程控制",
                Font = new Font("Microsoft YaHei UI", 17F, FontStyle.Bold),
                ForeColor = Theme.Text, AutoSize = true, Location = new Point(86, 36)
            };
            messageLabel.Text = "正在准备内置运行环境…";
            messageLabel.Font = Theme.Regular;
            messageLabel.ForeColor = Theme.Muted;
            messageLabel.AutoSize = true;
            messageLabel.Location = new Point(35, 100);
            var progressBar = new ProgressBar
            {
                Location = new Point(35, 144), Size = new Size(390, 5),
                Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 35
            };
            Controls.AddRange(new Control[] { logo, title, messageLabel, progressBar });
        }

        public void SetProgress(int value)
        {
            messageLabel.Text = "正在释放内置 scrcpy  " + value + "%";
        }
    }

    internal static class EmbeddedImage
    {
        private static Bitmap logo;
        private static Icon appIcon;
        private static Bitmap wxPayQr;
        private static Bitmap aliPayQr;
        private static bool wxPayQrLoaded;
        private static bool aliPayQrLoaded;

        private static Bitmap LoadBitmap(string resourceName, ref Bitmap cache, ref bool loaded)
        {
            if (loaded)
                return cache;
            loaded = true;
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(resourceName))
                {
                    if (stream != null)
                        cache = new Bitmap(Image.FromStream(stream));
                }
            }
            catch
            {
                cache = null;
            }
            return cache;
        }

        public static Bitmap WxPayQr
        {
            get { return LoadBitmap("AndroidRemote.Resources.wxpay.png", ref wxPayQr, ref wxPayQrLoaded); }
        }

        public static Bitmap AliPayQr
        {
            get { return LoadBitmap("AndroidRemote.Resources.alipay.png", ref aliPayQr, ref aliPayQrLoaded); }
        }

        public static Image Logo
        {
            get
            {
                if (logo == null)
                {
                    using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                        "AndroidRemote.Resources.icon.png"))
                        logo = new Bitmap(Image.FromStream(stream));
                }
                return logo;
            }
        }

        public static Icon AppIcon
        {
            get
            {
                if (appIcon == null)
                {
                    using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(
                        "AndroidRemote.Resources.app.ico"))
                        appIcon = new Icon(stream);
                }
                return appIcon;
            }
        }
    }

    internal sealed class DeviceInfo
    {
        public string Serial { get; private set; }
        public string Model { get; private set; }
        public string AndroidVersion { get; set; }
        public DateTime LastSeenUtc { get; set; }
        public bool IsOnline { get; set; }
        public bool IsWireless { get { return Serial.IndexOf(':') >= 0; } }

        public DeviceInfo(string serial, string model)
        {
            Serial = (serial ?? "").Trim();
            Model = string.IsNullOrWhiteSpace(model) ? "Android 设备" : model.Replace('_', ' ');
            LastSeenUtc = DateTime.UtcNow;
        }

        public void UpdateDetails(string model, string androidVersion)
        {
            if (!string.IsNullOrWhiteSpace(model))
                Model = model.Replace('_', ' ');
            if (!string.IsNullOrWhiteSpace(androidVersion) && androidVersion != "未知")
                AndroidVersion = androidVersion;
        }

        public string ConnectionDescription
        {
            get { return (IsWireless ? "无线" : "USB") + (IsOnline ? "" : "（离线）"); }
        }

        public override string ToString()
        {
            return Model + "  ·  " + Serial;
        }
    }

    internal sealed class AppSettings
    {
        public string Host = "";
        public int Port = 5555;
        public int MaxSize = 1280;
        public int BitRate = 4;
        public int Fps = 15;
        public string Codec = "h264";
        public bool PowerOn = true;
        public bool Audio;
        public bool StayAwake;
        public bool TurnScreenOff;
        public bool PreferText;
        public bool Record;
        public int RecordTimeLimit;
        public bool ShowTouches;
        public bool Fullscreen;
        public bool AlwaysOnTop;
        public bool PowerOffOnClose;
        public bool ClipboardSync = true;
        public string CustomArgs = "";
        public string DownloadPath = "";
        public string ApkExportPath = "";
        public List<DeviceInfo> DeviceHistory = new List<DeviceInfo>();

        public static AppSettings Load()
        {
            var settings = new AppSettings();
            var ini = new IniFile();
            settings.Host = ini.Read("Connection", "Host", settings.Host);
            settings.Port = ReadInt(ini, "Connection", "Port", settings.Port, 1, 65535);
            settings.MaxSize = ReadInt(ini, "Video", "MaxSize", settings.MaxSize, 0, 7680);
            settings.BitRate = ReadInt(ini, "Video", "BitRate", settings.BitRate, 1, 100);
            settings.Fps = ReadInt(ini, "Video", "Fps", settings.Fps, 15, 120);
            settings.Codec = ini.Read("Video", "Codec", settings.Codec);
            if (settings.Codec != "h264" && settings.Codec != "h265" && settings.Codec != "av1")
                settings.Codec = "h264";
            settings.PowerOn = ini.ReadBool("Behavior", "PowerOn", settings.PowerOn);
            settings.Audio = ini.ReadBool("Behavior", "Audio", settings.Audio);
            settings.StayAwake = ini.ReadBool("Behavior", "StayAwake", settings.StayAwake);
            settings.TurnScreenOff = ini.ReadBool("Behavior", "TurnScreenOff", settings.TurnScreenOff);
            settings.PreferText = ini.ReadBool("Behavior", "PreferText", settings.PreferText);
            settings.Record = ini.ReadBool("Behavior", "Record", settings.Record);
            settings.RecordTimeLimit = ReadInt(ini, "Behavior", "RecordTimeLimit", settings.RecordTimeLimit, 0, 86400);
            settings.ShowTouches = ini.ReadBool("Behavior", "ShowTouches", settings.ShowTouches);
            settings.Fullscreen = ini.ReadBool("Behavior", "Fullscreen", settings.Fullscreen);
            settings.AlwaysOnTop = ini.ReadBool("Behavior", "AlwaysOnTop", settings.AlwaysOnTop);
            settings.PowerOffOnClose = ini.ReadBool("Behavior", "PowerOffOnClose", settings.PowerOffOnClose);
            settings.ClipboardSync = ini.ReadBool("Behavior", "ClipboardSync", settings.ClipboardSync);
            settings.CustomArgs = ini.Read("Advanced", "CustomArgs", settings.CustomArgs);
            settings.DownloadPath = ini.Read("Files", "DownloadPath", settings.DownloadPath);
            settings.ApkExportPath = ini.Read("Apps", "ExportPath", settings.ApkExportPath);

            int historyCount = ReadInt(ini, "DeviceHistory", "Count", 0, 0, 100);
            for (int i = 0; i < historyCount; i++)
            {
                string serial = ini.Read("DeviceHistory", "Serial" + i, "").Trim();
                if (serial.Length == 0 || serial.Length > 255 ||
                    settings.DeviceHistory.Any(d => string.Equals(d.Serial, serial,
                        StringComparison.OrdinalIgnoreCase)))
                    continue;
                string model = ini.Read("DeviceHistory", "Model" + i, "Android 设备").Trim();
                string version = ini.Read("DeviceHistory", "Version" + i, "").Trim();
                DateTime lastSeen;
                if (!DateTime.TryParse(ini.Read("DeviceHistory", "LastSeen" + i, ""),
                    CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out lastSeen))
                    lastSeen = DateTime.UtcNow;
                settings.DeviceHistory.Add(new DeviceInfo(serial, model)
                {
                    AndroidVersion = version,
                    LastSeenUtc = lastSeen.ToUniversalTime()
                });
            }
            return settings;
        }

        private static int ReadInt(IniFile ini, string section, string key, int fallback, int min, int max)
        {
            int value;
            if (!int.TryParse(ini.Read(section, key, fallback.ToString()), out value))
                value = fallback;
            return Math.Max(min, Math.Min(max, value));
        }

        public void Save()
        {
            var ini = new IniFile();
            ini.Write("Connection", "Host", Host);
            ini.Write("Connection", "Port", Port.ToString());
            ini.Write("Video", "MaxSize", MaxSize.ToString());
            ini.Write("Video", "BitRate", BitRate.ToString());
            ini.Write("Video", "Fps", Fps.ToString());
            ini.Write("Video", "Codec", Codec);
            ini.Write("Behavior", "PowerOn", PowerOn.ToString());
            ini.Write("Behavior", "Audio", Audio.ToString());
            ini.Write("Behavior", "StayAwake", StayAwake.ToString());
            ini.Write("Behavior", "TurnScreenOff", TurnScreenOff.ToString());
            ini.Write("Behavior", "PreferText", PreferText.ToString());
            ini.Write("Behavior", "Record", Record.ToString());
            ini.Write("Behavior", "RecordTimeLimit", RecordTimeLimit.ToString());
            ini.Write("Behavior", "ShowTouches", ShowTouches.ToString());
            ini.Write("Behavior", "Fullscreen", Fullscreen.ToString());
            ini.Write("Behavior", "AlwaysOnTop", AlwaysOnTop.ToString());
            ini.Write("Behavior", "PowerOffOnClose", PowerOffOnClose.ToString());
            ini.Write("Behavior", "ClipboardSync", ClipboardSync.ToString());
            ini.Write("Advanced", "CustomArgs", CustomArgs);
            ini.Write("Files", "DownloadPath", DownloadPath);
            ini.Write("Apps", "ExportPath", ApkExportPath);

            List<DeviceInfo> history = DeviceHistory.Take(100).ToList();
            ini.Write("DeviceHistory", "Count", history.Count.ToString());
            for (int i = 0; i < history.Count; i++)
            {
                DeviceInfo device = history[i];
                ini.Write("DeviceHistory", "Serial" + i, device.Serial);
                ini.Write("DeviceHistory", "Model" + i, device.Model);
                ini.Write("DeviceHistory", "Version" + i, device.AndroidVersion ?? "");
                ini.Write("DeviceHistory", "LastSeen" + i,
                    device.LastSeenUtc.ToString("o", CultureInfo.InvariantCulture));
            }
        }
    }

    internal sealed class IniFile
    {
        private static readonly string PathName = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "AndroidRemote", "settings.ini");

        public string Read(string section, string key, string fallback)
        {
            StringBuilder value = new StringBuilder(1024);
            GetPrivateProfileString(section, key, fallback, value, value.Capacity, PathName);
            return value.ToString();
        }

        public bool ReadBool(string section, string key, bool fallback)
        {
            string value = Read(section, key, fallback.ToString());
            bool result;
            return bool.TryParse(value, out result) ? result : fallback;
        }

        public void Write(string section, string key, string value)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(PathName));
            WritePrivateProfileString(section, key, value, PathName);
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint GetPrivateProfileString(string section, string key,
            string defaultValue, StringBuilder result, int size, string fileName);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern uint WritePrivateProfileString(string section, string key,
            string value, string fileName);
    }

    internal sealed class CommandResult
    {
        public int ExitCode;
        public string Output;
    }
}
