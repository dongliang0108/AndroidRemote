using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AndroidRemote
{
    internal sealed partial class MainForm : Form
    {
        private readonly string runtimePath;
        private readonly string adbPath;
        private readonly string scrcpyPath;
        private readonly AppSettings settings;
        private readonly List<DeviceInfo> devices = new List<DeviceInfo>();
        private readonly Timer refreshTimer = new Timer();
        private readonly TabControl mainTabs;
        private readonly Panel devicePage;
        private readonly Panel settingsPage;
        private readonly Panel filePage;
        private readonly Panel toolsPage;
        private readonly Panel appsPage;
        private readonly Panel helpPage;
        private readonly Panel sponsorPage;
        private readonly ListView deviceList;
        private readonly NotifyIcon trayIcon;
        private readonly TextBox hostBox;
        private readonly NumericUpDown portBox;
        private readonly Button openButton;
        private readonly Button connectButton;
        private readonly Button refreshButton;
        private readonly Button tcpipButton;
        private readonly Button disconnectButton;
        private readonly ToolStripStatusLabel statusLabel;
        private readonly Label deviceNote;
        private readonly Label deviceModelLabel;
        private readonly Label androidVersionLabel;
        private readonly Label mirrorStateLabel;
        private readonly Label clipboardNote;
        private readonly CheckBox powerOnCheck;
        private readonly CheckBox stayAwakeCheck;
        private readonly CheckBox screenOffCheck;
        private readonly CheckBox fullscreenCheck;
        private readonly CheckBox topCheck;
        private readonly CheckBox audioCheck;
        private readonly CheckBox preferTextCheck;
        private readonly CheckBox recordCheck;
        private readonly CheckBox showTouchesCheck;
        private readonly CheckBox powerOffCheck;
        private readonly CheckBox clipboardCheck;
        private readonly NumericUpDown bitrateBox;
        private readonly NumericUpDown fpsBox;
        private readonly NumericUpDown recordLimitBox;
        private readonly ComboBox sizeCombo;
        private readonly ComboBox codecCombo;
        private readonly TextBox customArgsBox;
        private readonly TextBox logBox;
        private readonly TextBox remotePathBox;
        private readonly TextBox downloadPathBox;
        private readonly ListView remoteFileList;
        private readonly Label fileDeviceLabel;
        private readonly Label fileStatusLabel;
        private readonly ProgressBar transferProgress;
        private readonly Button fileUploadButton;
        private readonly Button fileUploadFolderButton;
        private readonly Button fileDownloadButton;
        private readonly Button downloadBrowseButton;
        private readonly Button downloadOpenButton;
        private readonly ListView mirrorDeviceList;
        private readonly ListView activeMirrorList;
        private readonly ListView lanResultList;
        private readonly ListView appList;
        private readonly Label toolsDeviceLabel;
        private readonly Label lanStatusLabel;
        private readonly Label appDeviceLabel;
        private readonly Label appStatusLabel;
        private readonly TextBox lanSubnetBox;
        private readonly TextBox apkExportPathBox;
        private readonly CheckBox thirdPartyOnlyCheck;
        private readonly ProgressBar appProgress;
        private readonly Button multiMirrorButton;
        private readonly Button mirrorRefreshButton;
        private readonly Button mirrorActivateButton;
        private readonly Button mirrorStopButton;
        private readonly Button lanScanButton;
        private readonly Button lanConnectButton;
        private readonly Button wirelessSwitchButton;
        private readonly Button usbSwitchButton;
        private readonly Button appRefreshButton;
        private readonly Button appInstallButton;
        private readonly Button appExportButton;
        private readonly Button apkBrowseButton;
        private readonly Button apkOpenButton;
        private string infoSerial;
        private bool infoLoading;
        private bool busy;
        private bool refreshing;
        private bool loadingSettings;
        private bool closing;
        private bool exitRequested;
        private bool trayHintShown;

        public MainForm(string runtimeDirectory)
        {
            runtimePath = runtimeDirectory;
            adbPath = Path.Combine(runtimePath, "adb.exe");
            scrcpyPath = Path.Combine(runtimePath, "scrcpy.exe");
            settings = AppSettings.Load();

            Text = "Android 远程控制";
            Size = new Size(1000, 740);
            MinimumSize = new Size(1000, 740);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = SystemColors.Control;
            ForeColor = SystemColors.ControlText;
            Font = new Font("Microsoft YaHei UI", 9F);
            AutoScaleMode = AutoScaleMode.Font;
            Icon = EmbeddedImage.AppIcon;
            KeyPreview = true;
            trayIcon = BuildTrayIcon();

            var menuStrip = BuildMenuStrip();
            mainTabs = new TabControl
            {
                Dock = DockStyle.Fill,
                Alignment = TabAlignment.Top,
                Appearance = TabAppearance.Normal,
                SizeMode = TabSizeMode.Normal
            };
            devicePage = CreateDevicePage();
            settingsPage = CreateSettingsPage();
            filePage = CreateFilePage();
            toolsPage = CreateToolsPage();
            appsPage = CreateAppsPage();
            helpPage = CreateHelpPage();
            sponsorPage = CreateSponsorPage();
            mainTabs.TabPages.Add(new TabPage("启动投屏") { BackColor = Color.White });
            mainTabs.TabPages[0].Controls.Add(devicePage);
            mainTabs.TabPages.Add(new TabPage("其他参数设置") { BackColor = Color.White });
            mainTabs.TabPages[1].Controls.Add(settingsPage);
            mainTabs.TabPages.Add(new TabPage("文件管理") { BackColor = Color.White });
            mainTabs.TabPages[2].Controls.Add(filePage);
            mainTabs.TabPages.Add(new TabPage("设备工具") { BackColor = Color.White });
            mainTabs.TabPages[3].Controls.Add(toolsPage);
            mainTabs.TabPages.Add(new TabPage("应用管理") { BackColor = Color.White });
            mainTabs.TabPages[4].Controls.Add(appsPage);
            mainTabs.TabPages.Add(new TabPage("使用帮助") { BackColor = Color.White });
            mainTabs.TabPages[5].Controls.Add(helpPage);
            mainTabs.TabPages.Add(new TabPage("赞助作者") { BackColor = Color.White });
            mainTabs.TabPages[6].Controls.Add(sponsorPage);

            deviceList = (ListView)FindControl(devicePage, "deviceList");
            hostBox = (TextBox)FindControl(devicePage, "hostBox");
            portBox = (NumericUpDown)FindControl(devicePage, "portBox");
            openButton = (Button)FindControl(devicePage, "openButton");
            connectButton = (Button)FindControl(devicePage, "connectButton");
            refreshButton = (Button)FindControl(devicePage, "refreshButton");
            tcpipButton = (Button)FindControl(devicePage, "tcpipButton");
            disconnectButton = (Button)FindControl(devicePage, "disconnectButton");
            deviceNote = (Label)FindControl(devicePage, "deviceNote");
            deviceModelLabel = (Label)FindControl(devicePage, "deviceModelLabel");
            androidVersionLabel = (Label)FindControl(devicePage, "androidVersionLabel");
            mirrorStateLabel = (Label)FindControl(devicePage, "mirrorStateLabel");
            powerOnCheck = (CheckBox)FindControl(devicePage, "powerOnCheck");
            stayAwakeCheck = (CheckBox)FindControl(devicePage, "stayAwakeCheck");
            screenOffCheck = (CheckBox)FindControl(devicePage, "screenOffCheck");
            fullscreenCheck = (CheckBox)FindControl(devicePage, "fullscreenCheck");
            topCheck = (CheckBox)FindControl(devicePage, "topCheck");
            audioCheck = (CheckBox)FindControl(devicePage, "audioCheck");
            preferTextCheck = (CheckBox)FindControl(devicePage, "preferTextCheck");
            recordCheck = (CheckBox)FindControl(devicePage, "recordCheck");
            bitrateBox = (NumericUpDown)FindControl(devicePage, "bitrateBox");
            fpsBox = (NumericUpDown)FindControl(devicePage, "fpsBox");
            recordLimitBox = (NumericUpDown)FindControl(devicePage, "recordLimitBox");
            sizeCombo = (ComboBox)FindControl(devicePage, "sizeCombo");
            codecCombo = (ComboBox)FindControl(settingsPage, "codecCombo");
            customArgsBox = (TextBox)FindControl(settingsPage, "customArgsBox");
            showTouchesCheck = (CheckBox)FindControl(settingsPage, "showTouchesCheck");
            powerOffCheck = (CheckBox)FindControl(settingsPage, "powerOffCheck");
            clipboardCheck = (CheckBox)FindControl(settingsPage, "clipboardCheck");
            clipboardNote = (Label)FindControl(settingsPage, "clipboardNote");
            logBox = (TextBox)FindControl(devicePage, "logBox");
            remotePathBox = (TextBox)FindControl(filePage, "remotePathBox");
            downloadPathBox = (TextBox)FindControl(filePage, "downloadPathBox");
            remoteFileList = (ListView)FindControl(filePage, "remoteFileList");
            fileDeviceLabel = (Label)FindControl(filePage, "fileDeviceLabel");
            fileStatusLabel = (Label)FindControl(filePage, "fileStatusLabel");
            transferProgress = (ProgressBar)FindControl(filePage, "transferProgress");
            fileUploadButton = (Button)FindControl(filePage, "fileUploadButton");
            fileUploadFolderButton = (Button)FindControl(filePage, "fileUploadFolderButton");
            fileDownloadButton = (Button)FindControl(filePage, "fileDownloadButton");
            downloadBrowseButton = (Button)FindControl(filePage, "downloadBrowseButton");
            downloadOpenButton = (Button)FindControl(filePage, "downloadOpenButton");
            mirrorDeviceList = (ListView)FindControl(toolsPage, "mirrorDeviceList");
            activeMirrorList = (ListView)FindControl(toolsPage, "activeMirrorList");
            lanResultList = (ListView)FindControl(toolsPage, "lanResultList");
            appList = (ListView)FindControl(appsPage, "appList");
            toolsDeviceLabel = (Label)FindControl(toolsPage, "toolsDeviceLabel");
            lanStatusLabel = (Label)FindControl(toolsPage, "lanStatusLabel");
            appDeviceLabel = (Label)FindControl(appsPage, "appDeviceLabel");
            appStatusLabel = (Label)FindControl(appsPage, "appStatusLabel");
            lanSubnetBox = (TextBox)FindControl(toolsPage, "lanSubnetBox");
            apkExportPathBox = (TextBox)FindControl(appsPage, "apkExportPathBox");
            thirdPartyOnlyCheck = (CheckBox)FindControl(appsPage, "thirdPartyOnlyCheck");
            appProgress = (ProgressBar)FindControl(appsPage, "appProgress");
            multiMirrorButton = (Button)FindControl(toolsPage, "multiMirrorButton");
            mirrorRefreshButton = (Button)FindControl(toolsPage, "mirrorRefreshButton");
            mirrorActivateButton = (Button)FindControl(toolsPage, "mirrorActivateButton");
            mirrorStopButton = (Button)FindControl(toolsPage, "mirrorStopButton");
            lanScanButton = (Button)FindControl(toolsPage, "lanScanButton");
            lanConnectButton = (Button)FindControl(toolsPage, "lanConnectButton");
            wirelessSwitchButton = (Button)FindControl(toolsPage, "wirelessSwitchButton");
            usbSwitchButton = (Button)FindControl(toolsPage, "usbSwitchButton");
            appRefreshButton = (Button)FindControl(appsPage, "appRefreshButton");
            appInstallButton = (Button)FindControl(appsPage, "appInstallButton");
            appExportButton = (Button)FindControl(appsPage, "appExportButton");
            apkBrowseButton = (Button)FindControl(appsPage, "apkBrowseButton");
            apkOpenButton = (Button)FindControl(appsPage, "apkOpenButton");
            openButton.Enabled = false;
            tcpipButton.Enabled = false;
            disconnectButton.Enabled = false;

            var statusStrip = new StatusStrip
            {
                Dock = DockStyle.Bottom, BackColor = SystemColors.Control,
                ForeColor = SystemColors.ControlText, SizingGrip = true
            };
            statusLabel = new ToolStripStatusLabel("正在检测设备…")
            {
                AutoSize = true, ForeColor = SystemColors.ControlDarkDark
            };
            var statusSpace = new ToolStripStatusLabel { Spring = true };
            var versionStatus = new ToolStripStatusLabel("scrcpy 3.3.4")
            {
                ForeColor = SystemColors.ControlDarkDark
            };
            statusStrip.Items.AddRange(new ToolStripItem[]
            {
                statusLabel, statusSpace, versionStatus
            });

            Controls.Add(mainTabs);
            Controls.Add(statusStrip);
            Controls.Add(menuStrip);
            MainMenuStrip = menuStrip;
            hostBox.Text = settings.Host;
            portBox.Value = settings.Port;
            LoadSettingsToUi();
            downloadPathBox.Text = string.IsNullOrWhiteSpace(settings.DownloadPath)
                ? DefaultDownloadDirectory() : settings.DownloadPath;
            remotePathBox.Text = currentRemotePath;
            lanSubnetBox.Text = GetLocalSubnet();
            apkExportPathBox.Text = string.IsNullOrWhiteSpace(settings.ApkExportPath)
                ? DefaultApkExportDirectory() : settings.ApkExportPath;
            UpdateFileManagerSelection();
            UpdateClipboardNote();
            AppendLog("程序已启动，内置 scrcpy 3.3.4 运行环境就绪。");
            LoadDeviceHistory();

            refreshTimer.Interval = 4000;
            refreshTimer.Tick += async (sender, e) =>
            {
                if (!busy && !closing)
                    await RefreshDevicesAsync(false);
            };
            refreshTimer.Start();
            mainTabs.SelectedIndexChanged += FeatureTabSelectedAsync;
            Shown += async (sender, e) => await RefreshDevicesAsync(true);
            KeyDown += MainForm_KeyDown;
            FormClosing += MainForm_FormClosing;
            FormClosed += (sender, e) =>
            {
                trayIcon.Visible = false;
                trayIcon.Dispose();
            };
        }

        private MenuStrip BuildMenuStrip()
        {
            var menuStrip = new MenuStrip();
            var fileMenu = new ToolStripMenuItem("文件(&F)");
            var exitItem = new ToolStripMenuItem("退出(&X)");
            exitItem.Click += (sender, e) => ExitApplication();
            fileMenu.DropDownItems.Add(exitItem);

            var deviceMenu = new ToolStripMenuItem("设备(&D)");
            var refreshItem = new ToolStripMenuItem("刷新设备(&R)", null,
                async (sender, e) => await RefreshDevicesAsync(true));
            refreshItem.ShortcutKeys = Keys.F5;
            var openItem = new ToolStripMenuItem("开启投屏(&O)", null,
                async (sender, e) => await StartSelectedDeviceAsync());
            var connectItem = new ToolStripMenuItem("无线连接(&W)", null,
                async (sender, e) => await StartWirelessAsync());
            var toolsItem = new ToolStripMenuItem("设备工具(&T)", null,
                (sender, e) => mainTabs.SelectedIndex = 3);
            var appsItem = new ToolStripMenuItem("应用管理(&A)", null,
                (sender, e) => mainTabs.SelectedIndex = 4);
            deviceMenu.DropDownItems.AddRange(new ToolStripItem[]
            {
                refreshItem, openItem, connectItem, toolsItem, appsItem
            });

            var helpMenu = new ToolStripMenuItem("帮助(&H)");
            var helpItem = new ToolStripMenuItem("软件使用说明(&U)", null,
                (sender, e) => mainTabs.SelectedIndex = 5);
            var aboutItem = new ToolStripMenuItem("关于和更新(&A)", null,
                (sender, e) => ShowAbout());
            var sponsorItem = new ToolStripMenuItem("赞助作者(&S)", null,
                (sender, e) => mainTabs.SelectedIndex = 6);
            helpMenu.DropDownItems.AddRange(new ToolStripItem[] { helpItem, aboutItem, sponsorItem });
            menuStrip.Items.AddRange(new ToolStripItem[]
            {
                fileMenu, deviceMenu, helpMenu
            });
            return menuStrip;
        }

        private NotifyIcon BuildTrayIcon()
        {
            var menu = new ContextMenuStrip();
            var openItem = new ToolStripMenuItem("打开主界面(&O)", null,
                (sender, e) => ShowMainWindow());
            var exitItem = new ToolStripMenuItem("退出(&X)", null,
                (sender, e) => ExitApplication());
            menu.Items.AddRange(new ToolStripItem[] { openItem, exitItem });

            var icon = new NotifyIcon
            {
                Icon = Icon,
                Text = "Android 远程控制",
                Visible = true,
                ContextMenuStrip = menu
            };
            icon.DoubleClick += (sender, e) => ShowMainWindow();
            return icon;
        }

        private void ShowMainWindow()
        {
            Show();
            WindowState = FormWindowState.Normal;
            Activate();
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Program.ActivateWindowMessageId)
            {
                ShowMainWindow();
                return;
            }
            base.WndProc(ref m);
        }

        private void ExitApplication()
        {
            exitRequested = true;
            Close();
        }

        private void ShowAbout()
        {
            MessageBox.Show(this,
                "Android 远程控制 1.0\r\n\r\n" +
                "基于 scrcpy 3.3.4 的 Windows 图形界面。\r\n" +
                "支持多设备投屏、局域网扫描、USB / 无线切换、录屏、设备信息、双向剪贴板、Android 文件传输和 APK 管理。\r\n\r\n" +
                "scrcpy 官方项目：\r\nhttps://github.com/Genymobile/scrcpy\r\n\r\n" +
                "本程序已内嵌全部运行依赖。",
                "关于和更新", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private async void MainForm_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.F5)
            {
                e.Handled = true;
                await RefreshDevicesAsync(true);
            }
        }

        private static Control FindControl(Control root, string name)
        {
            if (root.Name == name)
                return root;
            foreach (Control child in root.Controls)
            {
                Control found = FindControl(child, name);
                if (found != null)
                    return found;
            }
            return null;
        }

        private void LoadSettingsToUi()
        {
            loadingSettings = true;
            try
            {
                sizeCombo.SelectedIndex = SettingIndex(settings.MaxSize, 1920, 1280, 1024, 800, 640);
                bitrateBox.Value = settings.BitRate;
                fpsBox.Value = settings.Fps;
                codecCombo.SelectedIndex = SettingIndex(settings.Codec, "h264", "h265", "av1");
                powerOnCheck.Checked = settings.PowerOn;
                audioCheck.Checked = settings.Audio;
                stayAwakeCheck.Checked = settings.StayAwake;
                screenOffCheck.Checked = settings.TurnScreenOff;
                preferTextCheck.Checked = settings.PreferText;
                recordCheck.Checked = settings.Record;
                recordLimitBox.Value = settings.RecordTimeLimit;
                recordLimitBox.Enabled = settings.Record;
                fullscreenCheck.Checked = settings.Fullscreen;
                topCheck.Checked = settings.AlwaysOnTop;
                showTouchesCheck.Checked = settings.ShowTouches;
                powerOffCheck.Checked = settings.PowerOffOnClose;
                clipboardCheck.Checked = settings.ClipboardSync;
                customArgsBox.Text = settings.CustomArgs;
            }
            finally
            {
                loadingSettings = false;
            }
        }

        private static int SettingIndex<T>(T value, params T[] values)
        {
            int index = Array.IndexOf(values, value);
            return index < 0 ? 0 : index;
        }

        private void SaveVideoSettings()
        {
            if (loadingSettings || sizeCombo.SelectedIndex < 0 || codecCombo.SelectedIndex < 0)
                return;
            int[] sizes = { 1920, 1280, 1024, 800, 640 };
            string[] codecs = { "h264", "h265", "av1" };
            settings.MaxSize = sizes[sizeCombo.SelectedIndex];
            settings.BitRate = (int)bitrateBox.Value;
            settings.Fps = (int)fpsBox.Value;
            settings.Codec = codecs[codecCombo.SelectedIndex];
            settings.Save();
        }

        private void SaveBehaviorSettings()
        {
            if (loadingSettings)
                return;
            settings.PowerOn = powerOnCheck.Checked;
            settings.Audio = audioCheck.Checked;
            settings.StayAwake = stayAwakeCheck.Checked;
            settings.TurnScreenOff = screenOffCheck.Checked;
            settings.PreferText = preferTextCheck.Checked;
            settings.Record = recordCheck.Checked;
            settings.RecordTimeLimit = (int)recordLimitBox.Value;
            recordLimitBox.Enabled = settings.Record;
            settings.Fullscreen = fullscreenCheck.Checked;
            settings.AlwaysOnTop = topCheck.Checked;
            settings.ShowTouches = showTouchesCheck.Checked;
            settings.PowerOffOnClose = powerOffCheck.Checked;
            settings.ClipboardSync = clipboardCheck.Checked;
            settings.Save();
            UpdateClipboardNote();
        }

        private void SaveCustomArgs()
        {
            settings.CustomArgs = customArgsBox.Text.Trim();
            settings.Save();
            AppendLog("自定义启动参数已保存。");
            SetStatus("自定义参数已保存", StatusKind.Ready);
        }

        private void ResetSettings()
        {
            settings.MaxSize = 1280;
            settings.BitRate = 4;
            settings.Fps = 15;
            settings.Codec = "h264";
            settings.PowerOn = true;
            settings.Audio = false;
            settings.StayAwake = false;
            settings.TurnScreenOff = false;
            settings.PreferText = false;
            settings.Record = false;
            settings.RecordTimeLimit = 0;
            settings.Fullscreen = false;
            settings.AlwaysOnTop = false;
            settings.ShowTouches = false;
            settings.PowerOffOnClose = false;
            settings.ClipboardSync = true;
            settings.CustomArgs = "";
            LoadSettingsToUi();
            settings.Save();
            UpdateClipboardNote();
            SetStatus("已恢复默认设置", StatusKind.Ready);
        }

        private void UpdateClipboardNote()
        {
            clipboardNote.Text = settings.ClipboardSync
                ? "已启用：Android 复制后自动同步到 Windows；在投屏窗口按 Ctrl+V 粘贴 Windows 内容。"
                : "已关闭：勾选后，下次投屏将启用 Windows 与 Android 双向剪贴板同步。";
        }

        private void AppendLog(string message)
        {
            if (logBox == null || string.IsNullOrEmpty(message))
                return;
            string text = "[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message;
            if (logBox.InvokeRequired)
            {
                try { logBox.BeginInvoke(new Action(() => logBox.AppendText(text + "\r\n"))); }
                catch (InvalidOperationException) { }
                return;
            }
            logBox.AppendText(text + "\r\n");
        }

        private void ClearLog()
        {
            logBox.Clear();
            AppendLog("日志已清空。");
        }

        private static Button MakePrimaryButton(string text, int width)
        {
            var button = new Button
            {
                Text = text, Size = new Size(width, 34), FlatStyle = FlatStyle.Flat,
                BackColor = Theme.Accent, ForeColor = Color.White,
                Font = SystemFonts.DialogFont, Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false
            };
            button.FlatAppearance.BorderSize = 0;
            button.FlatAppearance.MouseOverBackColor = Color.FromArgb(96, 165, 250);
            return button;
        }

        private static Button MakeSecondaryButton(string text, int width)
        {
            return new Button
            {
                Text = text, Size = new Size(width, 30), FlatStyle = FlatStyle.Standard,
                BackColor = SystemColors.Control, ForeColor = SystemColors.ControlText,
                Font = SystemFonts.DialogFont, Cursor = Cursors.Hand,
                UseVisualStyleBackColor = true
            };
        }

        private static CheckBox MakeCheckBox(string text, int x, int y, string name)
        {
            return new CheckBox
            {
                Name = name, Text = text, Font = SystemFonts.DialogFont,
                ForeColor = SystemColors.ControlText, AutoSize = true,
                Location = new Point(x, y), Cursor = Cursors.Hand,
                UseVisualStyleBackColor = true
            };
        }

        private void MainForm_FormClosing(object sender, FormClosingEventArgs e)
        {
            if (!exitRequested)
            {
                e.Cancel = true;
                closing = false;
                Hide();
                if (!trayHintShown)
                {
                    trayHintShown = true;
                    trayIcon.BalloonTipTitle = "Android 远程控制";
                    trayIcon.BalloonTipText = "程序仍在后台运行，双击托盘图标可打开主界面。";
                    trayIcon.BalloonTipIcon = ToolTipIcon.Info;
                    trayIcon.ShowBalloonTip(3000);
                }
                return;
            }

            closing = true;
            refreshTimer.Stop();
            if (busy || appsLoading || fileLoading || fileTransferring || lanScanning)
            {
                MessageBox.Show(this, "正在执行设备操作，请稍候再退出。", "Android 远程控制",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                e.Cancel = true;
                exitRequested = false;
                closing = false;
                refreshTimer.Start();
                return;
            }
            if (HasActiveMirrors())
            {
                var answer = MessageBox.Show(this,
                    "远程界面仍在运行。退出控制面板不会中断投屏，确定退出吗？",
                    "Android 远程控制", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
                if (answer != DialogResult.Yes)
                {
                    e.Cancel = true;
                    exitRequested = false;
                    closing = false;
                    refreshTimer.Start();
                }
            }
        }
    }
}
