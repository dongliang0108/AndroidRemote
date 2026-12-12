using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace AndroidRemote
{
    internal sealed partial class MainForm : Form
    {
        private Panel CreateDevicePage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            var startCard = MakeCard(page, "启动参数", "", 16, 16, 430, 410);
            startCard.Controls.Add(MakeCheckBox("亮屏启动", 20, 44, "powerOnCheck"));
            startCard.Controls.Add(MakeCheckBox("休眠启动", 230, 44, "stayAwakeCheck"));
            startCard.Controls.Add(MakeCheckBox("息屏启动", 20, 74, "screenOffCheck"));
            startCard.Controls.Add(MakeCheckBox("全屏启动", 230, 74, "fullscreenCheck"));
            startCard.Controls.Add(MakeCheckBox("置顶窗口", 20, 104, "topCheck"));
            startCard.Controls.Add(MakeCheckBox("转发音频", 230, 104, "audioCheck"));
            startCard.Controls.Add(MakeCheckBox("文字输入", 20, 134, "preferTextCheck"));
            startCard.Controls.Add(MakeCheckBox("启动时录屏", 230, 134, "recordCheck"));

            startCard.Controls.Add(FieldLabel("码率", 20, 180));
            var bitrateLocal = new NumericUpDown
            {
                Name = "bitrateBox", Minimum = 1, Maximum = 100,
                Font = SystemFonts.DialogFont, Location = new Point(20, 204),
                Size = new Size(120, 28)
            };
            startCard.Controls.Add(FieldLabel("分辨率", 160, 180));
            var sizeLocal = new ComboBox
            {
                Name = "sizeCombo", DropDownStyle = ComboBoxStyle.DropDownList,
                Font = SystemFonts.DialogFont, Location = new Point(160, 204),
                Size = new Size(120, 28)
            };
            sizeLocal.Items.AddRange(new object[]
            {
                "1920", "1280", "1024", "800", "640"
            });
            startCard.Controls.Add(FieldLabel("帧率", 300, 180));
            var fpsLocal = new NumericUpDown
            {
                Name = "fpsBox", Minimum = 15, Maximum = 120, Increment = 5,
                Font = SystemFonts.DialogFont, Location = new Point(300, 204),
                Size = new Size(110, 28)
            };
            startCard.Controls.Add(FieldLabel("限制录制时间", 20, 252));
            var recordLimitLocal = new NumericUpDown
            {
                Name = "recordLimitBox", Minimum = 0, Maximum = 86400,
                Font = SystemFonts.DialogFont, Location = new Point(130, 246),
                Size = new Size(92, 28)
            };
            startCard.Controls.Add(new Label
            {
                Text = "秒（0 表示不限制）", Font = SystemFonts.DialogFont,
                ForeColor = SystemColors.ControlDarkDark, AutoSize = true,
                Location = new Point(232, 252)
            });
            var openLocal = MakePrimaryButton("开启投屏", 386);
            openLocal.Name = "openButton";
            openLocal.Location = new Point(20, 302);
            openLocal.Click += async (sender, e) => await StartSelectedDeviceAsync();
            startCard.Controls.Add(new Label
            {
                Text = "亮屏启动会先唤醒手机；录屏文件自动保存到“视频\\AndroidRemote”。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(20, 356)
            });
            startCard.Controls.AddRange(new Control[]
            {
                bitrateLocal, sizeLocal, fpsLocal, recordLimitLocal, openLocal
            });

            var deviceCard = MakeCard(page, "设备信息", "", 462, 16, 470, 230);
            deviceCard.Controls.Add(new Label
            {
                Text = "设备列表（双击连接 · 含历史记录）", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(18, 34)
            });
            var deviceListLocal = new ListView
            {
                Name = "deviceList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(18, 56),
                Size = new Size(434, 92), BorderStyle = BorderStyle.FixedSingle
            };
            deviceListLocal.Columns.Add("设备型号", 130);
            deviceListLocal.Columns.Add("连接方式", 100);
            deviceListLocal.Columns.Add("设备地址", 204);
            deviceListLocal.SelectedIndexChanged += async (sender, e) => await LoadSelectedDeviceInfoAsync();
            deviceListLocal.DoubleClick += async (sender, e) => await ConnectListDeviceAsync();
            var refreshLocal = MakeSecondaryButton("刷新", 70);
            refreshLocal.Name = "refreshButton";
            refreshLocal.Location = new Point(376, 24);
            refreshLocal.Click += async (sender, e) => await RefreshDevicesAsync(true);
            var noteLocal = new Label
            {
                Name = "deviceNote", Text = "未检测到设备",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(18, 154)
            };
            deviceCard.Controls.Add(new Label
            {
                Text = "设备型号：", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(18, 178)
            });
            var modelLocal = new Label
            {
                Name = "deviceModelLabel", Text = "---", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(102, 178)
            };
            deviceCard.Controls.Add(new Label
            {
                Text = "Android 版本：", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(230, 178)
            });
            var versionLocal = new Label
            {
                Name = "androidVersionLabel", Text = "---", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(335, 178)
            };
            deviceCard.Controls.Add(new Label
            {
                Text = "是否开启投屏：", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(18, 204)
            });
            var mirrorLocal = new Label
            {
                Name = "mirrorStateLabel", Text = "否", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(120, 204)
            };
            deviceCard.Controls.AddRange(new Control[]
            {
                deviceListLocal, refreshLocal, noteLocal, modelLocal, versionLocal, mirrorLocal
            });

            var wirelessCard = MakeCard(page, "无线连接", "", 462, 258, 470, 180);
            wirelessCard.Controls.Add(new Label
            {
                Text = "网络端口：", Font = SystemFonts.DialogFont,
                AutoSize = true, Location = new Point(18, 40)
            });
            var portLocal = new NumericUpDown
            {
                Name = "portBox", Minimum = 1, Maximum = 65535, Value = 5555,
                Font = SystemFonts.DialogFont, Location = new Point(96, 34),
                Size = new Size(92, 28)
            };
            var tcpipLocal = MakeSecondaryButton("一键有线转无线", 136);
            tcpipLocal.Name = "tcpipButton";
            tcpipLocal.Location = new Point(18, 72);
            tcpipLocal.Click += async (sender, e) => await ConvertUsbToWirelessAsync();
            var disconnectLocal = MakeSecondaryButton("断开当前无线连接", 150);
            disconnectLocal.Name = "disconnectButton";
            disconnectLocal.Location = new Point(166, 72);
            disconnectLocal.Click += async (sender, e) => await DisconnectWirelessAsync();
            wirelessCard.Controls.Add(new Label
            {
                Text = "设备 IP：", Font = Theme.Regular,
                AutoSize = true, Location = new Point(18, 116)
            });
            var hostLocal = new TextBox
            {
                Name = "hostBox", Font = Theme.Regular,
                Location = new Point(18, 140), Size = new Size(270, 28)
            };
            hostLocal.KeyDown += (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                    connectButton.PerformClick();
            };
            var connectLocal = MakePrimaryButton("输入 IP 连接设备", 146);
            connectLocal.Name = "connectButton";
            connectLocal.Font = Theme.Regular;
            connectLocal.Location = new Point(304, 140);
            connectLocal.Size = new Size(146, 28);
            connectLocal.Click += async (sender, e) => await StartWirelessAsync();
            wirelessCard.Controls.AddRange(new Control[]
            {
                portLocal, tcpipLocal, disconnectLocal, hostLocal, connectLocal
            });

            var logCard = MakeCard(page, "实时日志", "", 16, 450, 916, 174);
            var logLocal = new TextBox
            {
                Name = "logBox", Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, WordWrap = false,
                Font = new Font("Consolas", 9F), BackColor = Color.FromArgb(24, 24, 24),
                ForeColor = Color.FromArgb(220, 220, 220), BorderStyle = BorderStyle.FixedSingle,
                Location = new Point(12, 30), Size = new Size(790, 128)
            };
            var logMenu = new ContextMenuStrip();
            var connectionInfoItem = new ToolStripMenuItem("查看设备连接信息");
            connectionInfoItem.Click += async (sender, e) =>
            {
                try
                {
                    AppendLog("正在读取设备连接信息…");
                    CommandResult result = await RunProcessAsync(adbPath, "devices -l", 10000, true);
                    AppendLog(result.Output);
                }
                catch (Exception ex)
                {
                    AppendLog("读取设备连接信息失败：" + ex.Message);
                }
            };
            var logClearItem = new ToolStripMenuItem("清空日志", null, (sender, e) => ClearLog());
            var logCopyItem = new ToolStripMenuItem("复制日志", null, (sender, e) =>
            {
                Clipboard.SetText(logBox.Text);
                SetStatus("日志已复制", StatusKind.Ready);
            });
            logMenu.Items.AddRange(new ToolStripItem[]
            {
                connectionInfoItem, logClearItem, logCopyItem
            });
            logLocal.ContextMenuStrip = logMenu;

            var clearLogLocal = MakeSecondaryButton("清空日志", 90);
            clearLogLocal.Location = new Point(812, 30);
            clearLogLocal.Click += (sender, e) => ClearLog();
            var copyLogLocal = MakeSecondaryButton("复制日志", 90);
            copyLogLocal.Location = new Point(812, 68);
            copyLogLocal.Click += (sender, e) =>
            {
                Clipboard.SetText(logBox.Text);
                SetStatus("日志已复制", StatusKind.Ready);
            };
            var folderLocal = MakeSecondaryButton("日志目录", 90);
            folderLocal.Location = new Point(812, 106);
            folderLocal.Click += (sender, e) =>
            {
                Directory.CreateDirectory(Path.GetDirectoryName(LogPath()));
                Process.Start("explorer.exe", Path.GetDirectoryName(LogPath()));
            };
            logCard.Controls.AddRange(new Control[]
            {
                logLocal, clearLogLocal, copyLogLocal, folderLocal
            });

            BindBehavior(startCard, recordLimitLocal);
            bitrateLocal.ValueChanged += (sender, e) => SaveVideoSettings();
            fpsLocal.ValueChanged += (sender, e) => SaveVideoSettings();
            sizeLocal.SelectedIndexChanged += (sender, e) => SaveVideoSettings();
            return page;
        }

        private Panel CreateSettingsPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            var customCard = MakeCard(page, "自定义启动参数", "", 16, 16, 916, 170);
            customCard.Controls.Add(new Label
            {
                Text = "可输入额外 scrcpy 参数，例如：--show-touches --power-off-on-close",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(20, 40)
            });
            var customLocal = new TextBox
            {
                Name = "customArgsBox", Multiline = true, ScrollBars = ScrollBars.Vertical,
                Font = new Font("Consolas", 9F), Location = new Point(20, 70),
                Size = new Size(700, 66)
            };
            var clearLocal = MakeSecondaryButton("清空", 75);
            clearLocal.Location = new Point(730, 70);
            clearLocal.Click += (sender, e) =>
            {
                customArgsBox.Clear();
                SaveCustomArgs();
            };
            var saveLocal = MakeSecondaryButton("保存", 75);
            saveLocal.Location = new Point(815, 70);
            saveLocal.Click += (sender, e) => SaveCustomArgs();
            var resetLocal = MakeSecondaryButton("恢复默认设置", 160);
            resetLocal.Location = new Point(730, 106);
            resetLocal.Click += (sender, e) => ResetSettings();
            customCard.Controls.AddRange(new Control[]
            {
                customLocal, clearLocal, saveLocal, resetLocal
            });

            var otherCard = MakeCard(page, "其他参数", "", 16, 202, 916, 170);
            var touchesLocal = MakeCheckBox("显示物理触摸点", 22, 42, "showTouchesCheck");
            var powerOffLocal = MakeCheckBox("退出投屏时关闭手机屏幕", 300, 42, "powerOffCheck");
            var clipboardLocal = MakeCheckBox("启用双向剪贴板同步", 22, 88, "clipboardCheck");
            var clipboardText = new Label
            {
                Name = "clipboardNote", Font = SystemFonts.DialogFont,
                ForeColor = SystemColors.ControlDarkDark, AutoSize = true,
                Location = new Point(300, 104), MaximumSize = new Size(560, 40)
            };
            otherCard.Controls.AddRange(new Control[]
            {
                touchesLocal, powerOffLocal, clipboardLocal, clipboardText
            });
            BindBehavior(otherCard, null);

            var shortcutCard = MakeCard(page, "快捷键说明", "", 16, 388, 916, 230);
            string[] left =
            {
                "全屏显示 (Alt+F)", "亮屏投屏 (Alt+O)", "息屏亮屏 (Alt+Shift+O)",
                "去除黑边 (Alt+W)", "下拉状态栏 (Alt+N)", "菜单键 (Alt+M)",
                "主页键 (Alt+H)", "返回键 (Alt+B)"
            };
            string[] right =
            {
                "旋转屏幕 (Alt+R)", "电源键 (Alt+P)", "音量增加 (Alt+↑)",
                "音量减少 (Alt+↓)", "多任务 (Alt+S)", "复制到电脑 (Alt+C)",
                "粘贴到手机 (Ctrl+V)", "黑屏右键：亮屏 / 左键滚轮：返回桌面"
            };
            shortcutCard.Controls.Add(KeyList(left, 22, 38));
            shortcutCard.Controls.Add(KeyList(right, 480, 38));

            var codecLabel = FieldLabel("视频编码", 560, 42);
            var codecLocal = new ComboBox
            {
                Name = "codecCombo", DropDownStyle = ComboBoxStyle.DropDownList,
                Font = SystemFonts.DialogFont, Location = new Point(560, 66),
                Size = new Size(240, 28)
            };
            codecLocal.Items.AddRange(new object[]
            {
                "H.264（兼容性最好）", "H.265（更高压缩率）", "AV1（新设备支持）"
            });
            otherCard.Controls.Add(codecLabel);
            otherCard.Controls.Add(codecLocal);
            codecLocal.SelectedIndexChanged += (sender, e) => SaveVideoSettings();
            return page;
        }

        private Panel CreateFilePage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            var pathCard = MakeCard(page, "远程目录", "", 16, 16, 916, 126);
            pathCard.Controls.Add(new Label
            {
                Name = "fileDeviceLabel", Text = "当前设备：未选择在线设备",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(18, 34)
            });
            pathCard.Controls.Add(FieldLabel("路径：", 18, 74));
            var remotePathLocal = new TextBox
            {
                Name = "remotePathBox", Font = SystemFonts.DialogFont,
                Location = new Point(66, 66), Size = new Size(548, 28)
            };
            remotePathLocal.KeyDown += async (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    await LoadRemoteDirectoryAsync(remotePathLocal.Text, true);
                }
            };
            var goLocal = MakeSecondaryButton("转到", 58);
            goLocal.Location = new Point(624, 65);
            goLocal.Size = new Size(58, 28);
            goLocal.Click += async (sender, e) =>
                await LoadRemoteDirectoryAsync(remotePathLocal.Text, true);
            var upLocal = MakeSecondaryButton("上一级", 76);
            upLocal.Location = new Point(692, 65);
            upLocal.Size = new Size(76, 28);
            upLocal.Click += async (sender, e) => await NavigateRemoteParentAsync();
            var fileRefreshLocal = MakeSecondaryButton("刷新", 64);
            fileRefreshLocal.Location = new Point(778, 65);
            fileRefreshLocal.Size = new Size(64, 28);
            fileRefreshLocal.Click += async (sender, e) =>
                await LoadRemoteDirectoryAsync(currentRemotePath, false);
            var rootLocal = MakeSecondaryButton("根目录", 64);
            rootLocal.Location = new Point(852, 65);
            rootLocal.Size = new Size(64, 28);
            rootLocal.Click += async (sender, e) =>
                await LoadRemoteDirectoryAsync("/sdcard", true);
            pathCard.Controls.AddRange(new Control[]
            {
                remotePathLocal, goLocal, upLocal, fileRefreshLocal, rootLocal
            });

            var actionCard = MakeCard(page, "文件操作", "", 16, 154, 916, 72);
            var uploadLocal = MakePrimaryButton("上传文件", 110);
            uploadLocal.Name = "fileUploadButton";
            uploadLocal.Location = new Point(18, 26);
            uploadLocal.Size = new Size(110, 30);
            uploadLocal.Click += async (sender, e) => await UploadFilesAsync();
            var uploadFolderLocal = MakeSecondaryButton("上传文件夹", 110);
            uploadFolderLocal.Name = "fileUploadFolderButton";
            uploadFolderLocal.Location = new Point(138, 26);
            uploadFolderLocal.Size = new Size(110, 30);
            uploadFolderLocal.Click += async (sender, e) => await UploadFolderAsync();
            var downloadLocal = MakePrimaryButton("下载选中", 110);
            downloadLocal.Name = "fileDownloadButton";
            downloadLocal.Location = new Point(258, 26);
            downloadLocal.Size = new Size(110, 30);
            downloadLocal.Click += async (sender, e) => await DownloadSelectedAsync();
            actionCard.Controls.Add(new Label
            {
                Text = "双击文件夹进入目录；下载文件或文件夹会保存到下方位置。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(386, 34)
            });
            actionCard.Controls.AddRange(new Control[]
            {
                uploadLocal, uploadFolderLocal, downloadLocal
            });

            var listCard = MakeCard(page, "Android 存储", "", 16, 238, 916, 292);
            var remoteListLocal = new ListView
            {
                Name = "remoteFileList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(12, 30),
                Size = new Size(892, 248), BorderStyle = BorderStyle.FixedSingle
            };
            remoteListLocal.Columns.Add("名称", 340);
            remoteListLocal.Columns.Add("类型", 80);
            remoteListLocal.Columns.Add("大小", 100);
            remoteListLocal.Columns.Add("修改时间", 160);
            remoteListLocal.Columns.Add("权限", 150);
            remoteListLocal.DoubleClick += async (sender, e) => await OpenSelectedRemoteAsync();
            remoteListLocal.SelectedIndexChanged += (sender, e) => UpdateFileButtons();
            var remoteMenu = new ContextMenuStrip();
            var openRemoteItem = new ToolStripMenuItem("打开文件夹", null,
                async (sender, e) => await OpenSelectedRemoteAsync());
            var downloadRemoteItem = new ToolStripMenuItem("下载选中", null,
                async (sender, e) => await DownloadSelectedAsync());
            var refreshRemoteItem = new ToolStripMenuItem("刷新目录", null,
                async (sender, e) => await LoadRemoteDirectoryAsync(currentRemotePath, false));
            remoteMenu.Items.AddRange(new ToolStripItem[]
            {
                openRemoteItem, downloadRemoteItem, refreshRemoteItem
            });
            remoteListLocal.ContextMenuStrip = remoteMenu;
            listCard.Controls.Add(remoteListLocal);

            var localCard = MakeCard(page, "下载位置与进度", "", 16, 542, 916, 86);
            localCard.Controls.Add(FieldLabel("下载到：", 18, 34));
            var downloadPathLocal = new TextBox
            {
                Name = "downloadPathBox", Font = SystemFonts.DialogFont,
                Location = new Point(82, 28), Size = new Size(510, 28)
            };
            var browseLocal = MakeSecondaryButton("浏览…", 90);
            browseLocal.Name = "downloadBrowseButton";
            browseLocal.Location = new Point(602, 27);
            browseLocal.Click += (sender, e) => BrowseDownloadDirectory();
            var openLocal = MakeSecondaryButton("打开目录", 110);
            openLocal.Name = "downloadOpenButton";
            openLocal.Location = new Point(702, 27);
            openLocal.Click += (sender, e) => OpenDownloadDirectory();
            var progressLocal = new ProgressBar
            {
                Name = "transferProgress", Location = new Point(18, 66),
                Size = new Size(600, 14), Style = ProgressBarStyle.Continuous
            };
            var fileStatusLocal = new Label
            {
                Name = "fileStatusLabel", Text = "请选择在线设备后浏览 Android 存储",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(630, 63), Size = new Size(268, 20)
            };
            localCard.Controls.AddRange(new Control[]
            {
                downloadPathLocal, browseLocal, openLocal, progressLocal, fileStatusLocal
            });
            return page;
        }

        private Panel CreateToolsPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            var mirrorCard = MakeCard(page, "多设备投屏", "", 16, 16, 916, 220);
            mirrorCard.Controls.Add(new Label
            {
                Name = "toolsDeviceLabel", Text = "当前设备：未选择设备",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(18, 34)
            });
            var mirrorList = new ListView
            {
                Name = "mirrorDeviceList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false, CheckBoxes = true,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(18, 58),
                Size = new Size(540, 140), BorderStyle = BorderStyle.FixedSingle
            };
            mirrorList.Columns.Add("设备型号", 150);
            mirrorList.Columns.Add("连接方式", 90);
            mirrorList.Columns.Add("设备地址", 190);
            mirrorList.Columns.Add("投屏状态", 110);
            mirrorList.SelectedIndexChanged += (sender, e) => UpdateToolButtons();
            mirrorList.ItemCheck += (sender, e) =>
            {
                if (IsHandleCreated)
                    BeginInvoke(new Action(UpdateToolButtons));
            };
            var multiMirror = MakePrimaryButton("投屏勾选设备", 132);
            multiMirror.Name = "multiMirrorButton";
            multiMirror.Location = new Point(580, 58);
            multiMirror.Size = new Size(132, 32);
            multiMirror.Click += async (sender, e) => await StartCheckedMirrorsAsync();
            var refreshMirrors = MakeSecondaryButton("刷新在线设备", 132);
            refreshMirrors.Name = "mirrorRefreshButton";
            refreshMirrors.Location = new Point(580, 100);
            refreshMirrors.Click += async (sender, e) =>
            {
                await RefreshDevicesAsync(true);
                RenderMirrorDevices();
            };
            var activateMirror = MakeSecondaryButton("显示窗口", 132);
            activateMirror.Name = "mirrorActivateButton";
            activateMirror.Location = new Point(580, 140);
            activateMirror.Click += (sender, e) => ActivateSelectedMirror();
            var stopMirror = MakeSecondaryButton("关闭选中窗口", 132);
            stopMirror.Name = "mirrorStopButton";
            stopMirror.Location = new Point(580, 178);
            stopMirror.Click += (sender, e) => StopSelectedMirror();
            mirrorCard.Controls.AddRange(new Control[]
            {
                mirrorList, multiMirror, refreshMirrors, activateMirror, stopMirror
            });

            var activeCard = MakeCard(page, "已打开的投屏窗口", "", 16, 248, 916, 112);
            var activeList = new ListView
            {
                Name = "activeMirrorList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(12, 28),
                Size = new Size(892, 70), BorderStyle = BorderStyle.FixedSingle
            };
            activeList.Columns.Add("设备", 220);
            activeList.Columns.Add("地址", 280);
            activeList.Columns.Add("状态", 150);
            activeList.Columns.Add("日志", 242);
            activeList.SelectedIndexChanged += (sender, e) => UpdateToolButtons();
            activeCard.Controls.Add(activeList);

            var lanCard = MakeCard(page, "局域网扫描", "", 16, 372, 540, 250);
            lanCard.Controls.Add(FieldLabel("网段：", 18, 36));
            var subnet = new TextBox
            {
                Name = "lanSubnetBox", Font = SystemFonts.DialogFont,
                Location = new Point(66, 30), Size = new Size(300, 28)
            };
            subnet.KeyDown += async (sender, e) =>
            {
                if (e.KeyCode == Keys.Enter)
                {
                    e.Handled = true;
                    e.SuppressKeyPress = true;
                    await ScanLanAsync();
                }
            };
            var scan = MakePrimaryButton("开始扫描", 110);
            scan.Name = "lanScanButton";
            scan.Location = new Point(378, 29);
            scan.Size = new Size(110, 30);
            scan.Click += async (sender, e) => await ScanLanAsync();
            var lanList = new ListView
            {
                Name = "lanResultList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(18, 68),
                Size = new Size(504, 132), BorderStyle = BorderStyle.FixedSingle
            };
            lanList.Columns.Add("设备地址", 240);
            lanList.Columns.Add("扫描结果", 264);
            lanList.SelectedIndexChanged += (sender, e) => UpdateToolButtons();
            lanList.DoubleClick += async (sender, e) => await ConnectLanSelectedAsync();
            var connectLan = MakeSecondaryButton("连接选中", 110);
            connectLan.Name = "lanConnectButton";
            connectLan.Location = new Point(18, 210);
            connectLan.Click += async (sender, e) => await ConnectLanSelectedAsync();
            var lanStatus = new Label
            {
                Name = "lanStatusLabel", Text = "扫描端口为启动页设置的无线调试端口，通常为 5555。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(140, 214), Size = new Size(382, 24)
            };
            lanCard.Controls.AddRange(new Control[]
            {
                subnet, scan, lanList, connectLan, lanStatus
            });

            var switchCard = MakeCard(page, "USB 与无线快速切换", "", 568, 372, 364, 250);
            switchCard.Controls.Add(new Label
            {
                Text = "根据“启动投屏”页当前选择的设备切换连接方式。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(18, 36), Size = new Size(328, 40)
            });
            var toWireless = MakePrimaryButton("USB 转为无线", 150);
            toWireless.Name = "wirelessSwitchButton";
            toWireless.Location = new Point(18, 88);
            toWireless.Click += async (sender, e) => await ConvertUsbToWirelessAsync();
            var toUsb = MakeSecondaryButton("恢复 USB 连接", 150);
            toUsb.Name = "usbSwitchButton";
            toUsb.Location = new Point(18, 132);
            toUsb.Click += async (sender, e) => await RestoreUsbAsync();
            switchCard.Controls.Add(new Label
            {
                Text = "恢复 USB 前请保持数据线连接；程序会发送 adb usb 命令并断开当前无线地址。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(18, 182), Size = new Size(328, 52)
            });
            switchCard.Controls.AddRange(new Control[] { toWireless, toUsb });
            return page;
        }

        private Panel CreateAppsPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };

            var pathCard = MakeCard(page, "APK 保存位置", "", 16, 16, 916, 126);
            pathCard.Controls.Add(new Label
            {
                Name = "appDeviceLabel", Text = "当前设备：未选择在线设备",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = true, Location = new Point(18, 34)
            });
            pathCard.Controls.Add(FieldLabel("导出到：", 18, 74));
            var exportPath = new TextBox
            {
                Name = "apkExportPathBox", Font = SystemFonts.DialogFont,
                Location = new Point(82, 66), Size = new Size(510, 28)
            };
            exportPath.Leave += (sender, e) =>
            {
                settings.ApkExportPath = exportPath.Text.Trim();
                settings.Save();
            };
            var browse = MakeSecondaryButton("浏览…", 90);
            browse.Name = "apkBrowseButton";
            browse.Location = new Point(602, 65);
            browse.Click += (sender, e) => BrowseApkDirectory();
            var open = MakeSecondaryButton("打开目录", 110);
            open.Name = "apkOpenButton";
            open.Location = new Point(702, 65);
            open.Click += (sender, e) => OpenApkDirectory();
            pathCard.Controls.AddRange(new Control[] { exportPath, browse, open });

            var actionCard = MakeCard(page, "应用操作", "", 16, 154, 916, 72);
            var refresh = MakeSecondaryButton("刷新应用", 104);
            refresh.Name = "appRefreshButton";
            refresh.Location = new Point(18, 26);
            refresh.Size = new Size(104, 30);
            refresh.Click += async (sender, e) => await LoadAppsAsync(true);
            var install = MakePrimaryButton("安装 APK", 104);
            install.Name = "appInstallButton";
            install.Location = new Point(132, 26);
            install.Size = new Size(104, 30);
            install.Click += async (sender, e) => await InstallApkAsync();
            var export = MakePrimaryButton("导出选中 APK", 132);
            export.Name = "appExportButton";
            export.Location = new Point(246, 26);
            export.Size = new Size(132, 30);
            export.Click += async (sender, e) => await ExportSelectedApkAsync();
            var thirdParty = new CheckBox
            {
                Name = "thirdPartyOnlyCheck", Text = "仅显示第三方应用", Checked = true,
                Font = SystemFonts.DialogFont, AutoSize = true, Location = new Point(402, 32)
            };
            thirdParty.CheckedChanged += async (sender, e) => await LoadAppsAsync(false);
            actionCard.Controls.AddRange(new Control[] { refresh, install, export, thirdParty });

            var listCard = MakeCard(page, "已安装应用", "", 16, 238, 916, 292);
            var apps = new ListView
            {
                Name = "appList", View = View.Details, FullRowSelect = true,
                MultiSelect = false, HideSelection = false,
                HeaderStyle = ColumnHeaderStyle.Nonclickable, GridLines = false,
                Font = SystemFonts.DialogFont, Location = new Point(12, 30),
                Size = new Size(892, 248), BorderStyle = BorderStyle.FixedSingle
            };
            apps.Columns.Add("应用包名", 520);
            apps.Columns.Add("类型", 150);
            apps.Columns.Add("说明", 222);
            apps.SelectedIndexChanged += (sender, e) => UpdateAppButtons();
            listCard.Controls.Add(apps);

            var statusCard = MakeCard(page, "操作状态", "", 16, 542, 916, 86);
            var progress = new ProgressBar
            {
                Name = "appProgress", Location = new Point(18, 34),
                Size = new Size(600, 18), Style = ProgressBarStyle.Continuous
            };
            var status = new Label
            {
                Name = "appStatusLabel", Text = "选择在线设备后刷新应用列表。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(630, 34), Size = new Size(268, 22)
            };
            statusCard.Controls.AddRange(new Control[] { progress, status });
            return page;
        }

        private Panel CreateHelpPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12) };
            var textBox = new TextBox
            {
                Dock = DockStyle.Fill, Multiline = true, ReadOnly = true,
                ScrollBars = ScrollBars.Vertical, WordWrap = true,
                BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White,
                ForeColor = SystemColors.ControlText, Font = new Font("Microsoft YaHei UI", 9F),
                Text =
                    "USB 连接\r\n" +
                    "1. 手机进入“设置 → 关于手机”，连续点击版本号 7 次。\r\n" +
                    "2. 打开“开发者选项 → USB 调试”，使用数据线连接电脑。\r\n" +
                    "3. 在手机弹窗中允许调试，然后点击“刷新设备”。\r\n\r\n" +
                    "多设备管理\r\n" +
                    "设备列表会显示所有已授权设备，并保留连接过的历史记录。离线历史设备会标注“离线”，在线设备自动置顶；双击无线历史设备会尝试重连。双击设备只连接并显示信息，不会直接投屏；点击“开启投屏”只投屏当前选中的在线设备。\r\n\r\n" +
                    "多设备同时投屏\r\n" +
                    "在“设备工具”中勾选多台在线设备，点击“投屏勾选设备”，每台设备会打开独立窗口。已打开窗口会显示在下方列表，可单独显示或关闭。\r\n\r\n" +
                    "局域网扫描与连接切换\r\n" +
                    "“设备工具”会扫描当前网段内指定 ADB 端口的设备，选中结果后点击“连接选中”。USB 转无线会自动获取手机 Wi-Fi 地址；恢复 USB 前请保持数据线连接。Android 11 无线调试若使用随机端口，请使用“输入 IP 连接设备”。\r\n\r\n" +
                    "应用管理\r\n" +
                    "“应用管理”可查看已安装应用、安装本地 APK，并导出选中应用的 APK。包含分包的应用会导出 base 与 split APK 到以包名命名的文件夹。\r\n\r\n" +
                    "窗口与外观\r\n" +
                    "点击窗口右上角关闭按钮或按 Alt+F4 会把程序隐藏到系统托盘，投屏不会中断。双击托盘图标，或在托盘菜单选择“打开主界面”即可恢复；选择“退出”才会关闭程序。\r\n\r\n" +
                    "一键有线转无线\r\n" +
                    "先用 USB 连接手机，点击“一键有线转无线”。程序会重启 ADB 无线模式、获取手机 Wi-Fi IP 并自动连接，随后显示设备信息。需要投屏时再点击“开启投屏”。\r\n\r\n" +
                    "无线连接（Android 11+）\r\n" +
                    "1. 手机与电脑连接同一 Wi-Fi，打开“开发者选项 → 无线调试”。\r\n" +
                    "2. 首次使用配对码时，可在终端执行：adb pair 手机IP:配对端口\r\n" +
                    "3. 本软件填写无线调试页面的 IP 与连接端口，点击“输入 IP 连接设备”。\r\n\r\n" +
                    "复制与粘贴\r\n" +
                    "Windows → Android：在 Windows 按 Ctrl+C，切换到 scrcpy 窗口后按 Ctrl+V。\r\n" +
                    "Android → Windows：在手机界面复制文字，内容会自动同步，在 Windows 按 Ctrl+V。\r\n" +
                    "Android 9 及更早设备会自动使用兼容粘贴模式，避免系统剪贴板权限导致投屏退出。\r\n\r\n" +
                    "录屏\r\n" +
                    "勾选“启动时录屏”后，每次投屏会自动生成 MP4 文件，保存到“视频\\AndroidRemote”。限制录制时间为 0 表示不限制。\r\n\r\n" +
                    "文件管理\r\n" +
                    "在“文件管理”标签页中浏览 Android 的 /sdcard 目录。双击文件夹进入，点击“上一级”返回；支持一次上传多个文件、上传整个文件夹，以及下载选中的文件或文件夹。下载位置可修改并自动保存，传输时会显示实时进度。\r\n\r\n" +
                    "自定义参数\r\n" +
                    "在“其他参数设置”中输入额外 scrcpy 参数并保存。参数会追加到本次启动命令中，请勿输入与界面设置重复的选项。"
            };
            page.Controls.Add(textBox);
            return page;
        }

        // ============================================================
        //  赞助链接（TODO：请将下面每一项的 URL 替换为真实赞助地址）
        //  只需修改本数组，界面按钮与提示会自动更新。
        // ============================================================
        private static readonly Tuple<string, string>[] SponsorLinks = new[]
        {
            Tuple.Create("前往赞助主页", "https://example.com/sponsor"),
            Tuple.Create("GitHub Sponsors", "https://github.com/sponsors/your-username"),
            Tuple.Create("爱发电", "https://ifdian.net/a/your-username"),
            Tuple.Create("反馈问题 / 求功能", "https://github.com/your-username/AndroidRemote/issues"),
        };

        private Panel CreateSponsorPage()
        {
            var page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, Padding = new Padding(12) };
            var card = MakeCard(page, "赞助作者", "", 16, 16, 916, 486);

            card.Controls.Add(new Label
            {
                Text = "如果这个工具帮到了你，欢迎赞助支持作者持续维护。",
                Font = new Font("Microsoft YaHei UI", 12F, FontStyle.Bold),
                ForeColor = Theme.Accent, AutoSize = true, Location = new Point(24, 40)
            });

            card.Controls.Add(new Label
            {
                Text =
                    "Android 远程控制（AndroidRemote）是一款免费、开源的 scrcpy 图形化前端，内嵌全部运行依赖。\r\n" +
                    "使用手机「微信 / 支付宝」扫描下方二维码，你的每一份支持都会用于后续功能开发与维护。",
                Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDarkDark,
                AutoSize = false, Location = new Point(24, 74), Size = new Size(868, 40)
            });

            AddQrCode(card, "微信支付", EmbeddedImage.WxPayQr, "wxpay.png", 40, 128);
            AddQrCode(card, "支付宝", EmbeddedImage.AliPayQr, "alipay.png", 258, 128);

            card.Controls.Add(new Label
            {
                Text = "更多支持方式", Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
                ForeColor = SystemColors.ControlText, AutoSize = true, Location = new Point(492, 128)
            });

            int y = 162;
            foreach (Tuple<string, string> link in SponsorLinks)
            {
                string url = link.Item2;
                var button = MakePrimaryButton(link.Item1, 200);
                button.Location = new Point(492, y);
                button.Click += (sender, e) => OpenUrl(url);
                card.Controls.Add(button);
                y += 46;
            }

            card.Controls.Add(new Label
            {
                Text = "提示：网页链接为占位地址，可在 MainForm.Pages.cs 的 SponsorLinks 中替换；\r\n" +
                    "二维码图片请替换源码目录下的 wxpay.png / alipay.png 后重新打包。",
                Font = SystemFonts.DialogFont, ForeColor = Theme.Red, AutoSize = true,
                Location = new Point(492, y + 8)
            });
            return page;
        }

        private static void AddQrCode(GroupBox card, string title, Image image,
            string fileName, int x, int y)
        {
            const int size = 200;
            if (image != null)
            {
                card.Controls.Add(new PictureBox
                {
                    Image = image, SizeMode = PictureBoxSizeMode.Zoom,
                    BorderStyle = BorderStyle.FixedSingle, BackColor = Color.White,
                    Location = new Point(x, y), Size = new Size(size, size)
                });
            }
            else
            {
                card.Controls.Add(new Label
                {
                    Text = "未找到 " + fileName + "\r\n请将其放到源码目录后重新打包",
                    Font = SystemFonts.DialogFont, ForeColor = SystemColors.ControlDark,
                    TextAlign = ContentAlignment.MiddleCenter, BorderStyle = BorderStyle.FixedSingle,
                    Location = new Point(x, y), Size = new Size(size, size)
                });
            }
            card.Controls.Add(new Label
            {
                Text = title, Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold),
                ForeColor = SystemColors.ControlText, TextAlign = ContentAlignment.MiddleCenter,
                AutoSize = false, Location = new Point(x, y + size + 6), Size = new Size(size, 24)
            });
        }

        private void BindBehavior(Control parent, NumericUpDown recordLimit)
        {
            string[] names =
            {
                "powerOnCheck", "stayAwakeCheck", "screenOffCheck", "fullscreenCheck",
                "topCheck", "audioCheck", "preferTextCheck", "recordCheck",
                "showTouchesCheck", "powerOffCheck", "clipboardCheck"
            };
            foreach (string name in names)
            {
                Control found = FindControl(parent, name);
                if (found is CheckBox)
                    ((CheckBox)found).CheckedChanged += (sender, e) => SaveBehaviorSettings();
            }
            if (recordLimit != null)
                recordLimit.ValueChanged += (sender, e) => SaveBehaviorSettings();
        }

        private static GroupBox MakeCard(Panel parent, string title, string subtitle,
            int x, int y, int width, int height)
        {
            var card = new GroupBox
            {
                Text = title, Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold),
                ForeColor = SystemColors.ControlText, BackColor = Color.White,
                Location = new Point(x, y), Size = new Size(width, height)
            };
            if (!string.IsNullOrEmpty(subtitle))
            {
                card.Controls.Add(new Label
                {
                    Text = subtitle, Font = SystemFonts.DialogFont,
                    ForeColor = SystemColors.ControlDarkDark, AutoSize = true,
                    Location = new Point(20, 42)
                });
            }
            parent.Controls.Add(card);
            return card;
        }

        private static Label FieldLabel(string text, int x, int y)
        {
            return new Label
            {
                Text = text, Font = SystemFonts.DialogFont,
                ForeColor = SystemColors.ControlText, AutoSize = true,
                Location = new Point(x, y)
            };
        }

        private static Panel KeyList(string[] lines, int x, int y)
        {
            var panel = new Panel { Location = new Point(x, y), Size = new Size(410, 180) };
            for (int i = 0; i < lines.Length; i++)
            {
                panel.Controls.Add(new Label
                {
                    Text = lines[i], Font = SystemFonts.DialogFont,
                    ForeColor = SystemColors.ControlText, AutoSize = true,
                    Location = new Point(0, i * 23),
                    BackColor = i % 2 == 0 ? Color.FromArgb(245, 245, 245) : Color.White,
                    Padding = new Padding(6, 3, 6, 3)
                });
            }
            return panel;
        }
    }
}
