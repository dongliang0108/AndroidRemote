using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace AndroidRemote
{
    internal sealed partial class MainForm : Form
    {
        private const int TransferTimeoutMs = 30 * 60 * 1000;
        private readonly List<RemoteFileEntry> remoteFiles = new List<RemoteFileEntry>();
        private string currentRemotePath = "/sdcard";
        private string fileSerial;
        private bool fileDirectoryLoaded;
        private bool fileLoading;
        private bool fileTransferring;
        private readonly Dictionary<string, MirrorSession> mirrorSessions =
            new Dictionary<string, MirrorSession>(StringComparer.OrdinalIgnoreCase);
        private readonly object mirrorSync = new object();
        private string appsSerial;
        private bool appsLoading;
        private bool lanScanning;

        private sealed class MirrorSession
        {
            public string Serial;
            public string Model;
            public Process Process;
            public StreamWriter Log;
            public string LogPath;
            public DateTime StartedUtc;
        }

        private sealed class RemoteFileEntry
        {
            public string Name;
            public string FullPath;
            public bool IsDirectory;
            public bool IsLink;
            public long Size;
            public string SizeText;
            public string Modified;
            public string Permissions;

            public string TypeText
            {
                get { return IsDirectory ? "文件夹" : IsLink ? "链接" : "文件"; }
            }
        }

        private DeviceInfo GetSelectedDevice()
        {
            if (deviceList.SelectedItems.Count == 0)
                return null;
            return deviceList.SelectedItems[0].Tag as DeviceInfo;
        }

        private void SelectDevice(string serial)
        {
            foreach (ListViewItem item in deviceList.Items)
            {
                DeviceInfo device = item.Tag as DeviceInfo;
                if (device != null && device.Serial == serial)
                {
                    item.Selected = true;
                    item.Focused = true;
                    deviceList.EnsureVisible(item.Index);
                    return;
                }
            }
        }

        private void LoadDeviceHistory()
        {
            devices.Clear();
            devices.AddRange(settings.DeviceHistory.Select(d => new DeviceInfo(d.Serial, d.Model)
            {
                AndroidVersion = d.AndroidVersion,
                LastSeenUtc = d.LastSeenUtc,
                IsOnline = false
            }).OrderByDescending(d => d.LastSeenUtc));

            string preferred = null;
            if (!string.IsNullOrWhiteSpace(settings.Host))
            {
                try
                {
                    string host;
                    int port;
                    ParseEndpoint(settings.Host, settings.Port, out host, out port);
                    preferred = FormatSerial(host, port);
                }
                catch { }
            }
            RenderDeviceList(preferred);
            deviceNote.Text = devices.Count == 0
                ? "暂无设备记录，连接成功后会自动保存"
                : "已加载 " + devices.Count + " 台历史设备，正在检测在线状态";
            AppendLog(devices.Count == 0
                ? "暂无设备历史记录。"
                : "已加载 " + devices.Count + " 台设备历史记录。");
            UpdateButtonStates();
        }

        private async Task RefreshDevicesAsync(bool showScanning, string preferredSerial = null)
        {
            if (busy || refreshing)
                return;
            refreshing = true;
            if (showScanning)
            {
                SetStatus("正在检测设备", StatusKind.Busy);
                AppendLog("正在扫描 ADB 设备…");
            }
            refreshButton.Enabled = false;
            try
            {
                CommandResult result = await RunProcessAsync(adbPath, "devices -l", 12000);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));

                var found = new List<DeviceInfo>();
                foreach (string line in result.Output.Split(
                    new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    Match deviceMatch = Regex.Match(line.Trim(),
                        @"^(\S+)\s+(device|offline|unauthorized|no permissions)(?:\s+(.*))?$",
                        RegexOptions.IgnoreCase);
                    if (!deviceMatch.Success ||
                        !string.Equals(deviceMatch.Groups[2].Value, "device",
                            StringComparison.OrdinalIgnoreCase))
                        continue;
                    string model = "";
                    foreach (string part in deviceMatch.Groups[3].Value.Split(
                        new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        if (part.StartsWith("model:", StringComparison.OrdinalIgnoreCase))
                            model = part.Substring(6).Trim();
                    }
                    found.Add(new DeviceInfo(deviceMatch.Groups[1].Value, model)
                    {
                        IsOnline = true
                    });
                }

                DeviceInfo current = GetSelectedDevice();
                string selected = current == null ? null : current.Serial;
                if (!string.IsNullOrEmpty(preferredSerial))
                    selected = preferredSerial;
                MergeDeviceHistory(found);
                RenderDeviceList(selected);

                int offlineCount = devices.Count - found.Count;
                if (found.Count == 0)
                    deviceNote.Text = devices.Count == 0
                        ? "未检测到设备，请检查数据线与 USB 调试授权"
                        : "暂无在线设备，已保留 " + devices.Count + " 台历史记录";
                else
                    deviceNote.Text = "在线 " + found.Count + " 台" +
                        (offlineCount > 0 ? " · 离线历史 " + offlineCount + " 台" : "");
                if (showScanning)
                    AppendLog(found.Count == 0
                        ? "未检测到已授权的 Android 设备。"
                        : "检测到 " + found.Count + " 台在线设备。");
                await LoadSelectedDeviceInfoAsync();
                if (!busy)
                {
                    if (HasActiveMirrors())
                        SetStatus(GetActiveMirrorCount() + " 个远程窗口运行中", StatusKind.Busy);
                    else
                        SetStatus(found.Count == 0 ? "等待设备连接" : "已就绪",
                            found.Count == 0 ? StatusKind.Neutral : StatusKind.Ready);
                }
            }
            catch (Exception ex)
            {
                deviceNote.Text = "设备检测失败，已保留历史记录：" + ex.Message;
                AppendLog("设备检测失败：" + ex.Message);
                SetStatus("设备检测失败", StatusKind.Error);
            }
            finally
            {
                refreshing = false;
                UpdateButtonStates();
            }
        }

        private void MergeDeviceHistory(List<DeviceInfo> found)
        {
            var merged = new List<DeviceInfo>();
            bool changed = false;
            foreach (DeviceInfo online in found)
            {
                DeviceInfo previous = devices.FirstOrDefault(d =>
                    string.Equals(d.Serial, online.Serial, StringComparison.OrdinalIgnoreCase));
                DeviceInfo record = settings.DeviceHistory.FirstOrDefault(d =>
                    string.Equals(d.Serial, online.Serial, StringComparison.OrdinalIgnoreCase));
                if (record == null)
                {
                    record = online;
                    settings.DeviceHistory.Add(record);
                    changed = true;
                }
                else
                {
                    string oldModel = record.Model;
                    if (online.Model != "Android 设备")
                        record.UpdateDetails(online.Model, null);
                    if (record.Model != oldModel)
                        changed = true;
                }
                if (previous == null || !previous.IsOnline)
                {
                    record.LastSeenUtc = DateTime.UtcNow;
                    changed = true;
                }
                record.IsOnline = true;
                merged.Add(record);
            }

            foreach (DeviceInfo record in settings.DeviceHistory)
            {
                if (merged.Any(d => string.Equals(d.Serial, record.Serial,
                    StringComparison.OrdinalIgnoreCase)))
                    continue;
                record.IsOnline = false;
                merged.Add(record);
            }

            merged = merged.OrderByDescending(d => d.IsOnline)
                .ThenByDescending(d => d.LastSeenUtc).ToList();
            if (merged.Count > 100)
            {
                merged = merged.Take(100).ToList();
                changed = true;
            }
            settings.DeviceHistory = merged;
            devices.Clear();
            devices.AddRange(merged);
            if (changed)
                settings.Save();
        }

        private void RenderDeviceList(string selectedSerial)
        {
            deviceList.Items.Clear();
            foreach (DeviceInfo device in devices)
            {
                var item = new ListViewItem(device.Model);
                item.SubItems.Add(device.ConnectionDescription);
                item.SubItems.Add(device.Serial);
                item.Tag = device;
                if (!device.IsOnline)
                    item.ForeColor = SystemColors.GrayText;
                deviceList.Items.Add(item);
            }
            if (!string.IsNullOrEmpty(selectedSerial))
                SelectDevice(selectedSerial);
            if (GetSelectedDevice() == null && deviceList.Items.Count > 0)
                deviceList.Items[0].Selected = true;
            UpdateButtonStates();
        }

        private async Task LoadSelectedDeviceInfoAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            UpdateButtonStates();
            if (selected == null)
            {
                infoSerial = null;
                deviceModelLabel.Text = "---";
                androidVersionLabel.Text = "---";
                UpdateMirrorState();
                return;
            }

            deviceModelLabel.Text = selected.Model;
            androidVersionLabel.Text = string.IsNullOrEmpty(selected.AndroidVersion)
                ? "---" : selected.AndroidVersion;
            if (!selected.IsOnline)
            {
                infoSerial = null;
                UpdateMirrorState();
                return;
            }
            if (infoSerial == selected.Serial && !string.IsNullOrEmpty(selected.AndroidVersion))
            {
                UpdateMirrorState();
                return;
            }
            if (infoLoading)
                return;

            infoLoading = true;
            try
            {
                CommandResult result = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(selected.Serial) +
                    " shell getprop ro.build.version.release", 8000);
                string oldVersion = selected.AndroidVersion;
                string version = result.ExitCode == 0 ? CleanOutput(result.Output) : "";
                if (!string.IsNullOrEmpty(version))
                    selected.UpdateDetails(null, version);
                if (string.IsNullOrEmpty(selected.AndroidVersion))
                    selected.AndroidVersion = "未知";
                if (oldVersion != selected.AndroidVersion && selected.AndroidVersion != "未知")
                    settings.Save();
                if (ReferenceEquals(GetSelectedDevice(), selected))
                {
                    androidVersionLabel.Text = selected.AndroidVersion;
                    infoSerial = selected.Serial;
                }
                AppendLog("设备信息：" + selected.Model + "，Android " + selected.AndroidVersion);
            }
            catch (Exception ex)
            {
                androidVersionLabel.Text = "未知";
                AppendLog("读取 Android 版本失败：" + ex.Message);
            }
            finally
            {
                infoLoading = false;
                UpdateMirrorState();
            }
        }

        private void UpdateMirrorState()
        {
            DeviceInfo selected = GetSelectedDevice();
            bool active = selected != null && GetMirrorSession(selected.Serial) != null;
            mirrorStateLabel.Text = active ? "是" : "否";
            RenderActiveMirrors();
        }

        private async Task StartCheckedMirrorsAsync()
        {
            var selected = new List<DeviceInfo>();
            foreach (ListViewItem item in mirrorDeviceList.CheckedItems)
            {
                DeviceInfo device = item.Tag as DeviceInfo;
                if (device != null && device.IsOnline)
                    selected.Add(device);
            }
            if (selected.Count == 0)
            {
                MessageBox.Show(this, "请先勾选至少一台在线设备。", "多设备投屏",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            int opened = 0;
            try
            {
                foreach (DeviceInfo device in selected)
                {
                    try
                    {
                        if (GetMirrorSession(device.Serial) != null)
                            ActivateMirror(device.Serial);
                        else
                        {
                            await StartMirrorSessionAsync(device.Serial);
                            opened++;
                        }
                    }
                    catch (Exception ex)
                    {
                        AppendLog("投屏失败 " + device.Serial + "：" + ex.Message);
                    }
                }
                RenderMirrorDevices();
                RenderActiveMirrors();
                SetStatus(opened > 0
                    ? "已打开 " + opened + " 个远程窗口"
                    : "勾选设备的远程窗口已经打开", opened > 0 ? StatusKind.Ready : StatusKind.Busy);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private void RenderMirrorDevices()
        {
            if (mirrorDeviceList == null)
                return;
            var checkedSerials = new HashSet<string>(
                mirrorDeviceList.CheckedItems.Cast<ListViewItem>()
                    .Select(i => i.Tag as DeviceInfo)
                    .Where(d => d != null).Select(d => d.Serial),
                StringComparer.OrdinalIgnoreCase);
            DeviceInfo selectedDevice = mirrorDeviceList.SelectedItems.Count == 0
                ? null : mirrorDeviceList.SelectedItems[0].Tag as DeviceInfo;
            string selectedSerial = selectedDevice == null ? null : selectedDevice.Serial;
            mirrorDeviceList.BeginUpdate();
            try
            {
                mirrorDeviceList.Items.Clear();
                foreach (DeviceInfo device in devices.Where(d => d.IsOnline)
                    .OrderByDescending(d => d.IsWireless).ThenBy(d => d.Model))
                {
                    var item = new ListViewItem(device.Model);
                    item.SubItems.Add(device.ConnectionDescription);
                    item.SubItems.Add(device.Serial);
                    item.SubItems.Add(GetMirrorSession(device.Serial) != null ? "已打开" : "未打开");
                    item.Tag = device;
                    item.Checked = checkedSerials.Contains(device.Serial);
                    mirrorDeviceList.Items.Add(item);
                    if (string.Equals(device.Serial, selectedSerial, StringComparison.OrdinalIgnoreCase))
                        item.Selected = true;
                }
            }
            finally
            {
                mirrorDeviceList.EndUpdate();
            }
            UpdateToolButtons();
        }

        private void RenderActiveMirrors()
        {
            if (activeMirrorList == null)
                return;
            string selected = activeMirrorList.SelectedItems.Count == 0
                ? null : activeMirrorList.SelectedItems[0].Tag as string;
            activeMirrorList.BeginUpdate();
            try
            {
                activeMirrorList.Items.Clear();
                foreach (MirrorSession session in GetMirrorSessions())
                {
                    var item = new ListViewItem(session.Model);
                    item.SubItems.Add(session.Serial);
                    item.SubItems.Add("运行中");
                    item.SubItems.Add(Path.GetFileName(session.LogPath));
                    item.Tag = session.Serial;
                    activeMirrorList.Items.Add(item);
                    if (session.Serial == selected)
                        item.Selected = true;
                }
            }
            finally
            {
                activeMirrorList.EndUpdate();
            }
            UpdateToolButtons();
        }

        private MirrorSession GetMirrorSession(string serial)
        {
            if (string.IsNullOrEmpty(serial))
                return null;
            lock (mirrorSync)
            {
                MirrorSession session;
                if (!mirrorSessions.TryGetValue(serial, out session))
                    return null;
                try
                {
                    if (session.Process != null && !session.Process.HasExited)
                        return session;
                }
                catch { }
                mirrorSessions.Remove(serial);
                return null;
            }
        }

        private List<MirrorSession> GetMirrorSessions()
        {
            lock (mirrorSync)
            {
                return mirrorSessions.Values.Where(s => s.Process != null && !s.Process.HasExited)
                    .OrderBy(s => s.Model).ToList();
            }
        }

        private int GetActiveMirrorCount()
        {
            return GetMirrorSessions().Count;
        }

        private bool HasActiveMirrors()
        {
            return GetActiveMirrorCount() > 0;
        }

        private string GetSelectedMirrorSerial()
        {
            if (activeMirrorList.SelectedItems.Count > 0)
                return activeMirrorList.SelectedItems[0].Tag as string;
            DeviceInfo selected = GetSelectedDevice();
            return selected == null ? null : selected.Serial;
        }

        private void ActivateSelectedMirror()
        {
            string serial = GetSelectedMirrorSerial();
            if (GetMirrorSession(serial) == null)
            {
                MessageBox.Show(this, "请选择一个已打开的投屏窗口。", "显示窗口",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            ActivateMirror(serial);
        }

        private void StopSelectedMirror()
        {
            string serial = GetSelectedMirrorSerial();
            if (GetMirrorSession(serial) == null)
            {
                MessageBox.Show(this, "请选择一个已打开的投屏窗口。", "关闭窗口",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            StopMirror(serial);
        }

        private void ActivateMirror(string serial)
        {
            MirrorSession session = GetMirrorSession(serial);
            if (session == null)
                return;
            try
            {
                session.Process.Refresh();
                IntPtr handle = session.Process.MainWindowHandle;
                if (handle != IntPtr.Zero)
                {
                    ShowWindow(handle, 9);
                    SetForegroundWindow(handle);
                }
            }
            catch { }
        }

        private void StopMirror(string serial)
        {
            MirrorSession session = GetMirrorSession(serial);
            if (session == null)
                return;
            try
            {
                if (!session.Process.CloseMainWindow())
                    session.Process.Kill();
                AppendLog("正在关闭远程窗口：" + serial);
            }
            catch (Exception ex)
            {
                AppendLog("关闭远程窗口失败：" + ex.Message);
            }
        }

        private async Task StartSelectedDeviceAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null)
            {
                MessageBox.Show(this, "请先连接并选择一台 Android 设备。", "Android 远程控制",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (!selected.IsOnline)
            {
                MessageBox.Show(this, selected.IsWireless
                    ? "该设备当前离线，请双击列表中的设备尝试重新连接。"
                    : "该 USB 设备当前离线，请重新连接数据线并允许 USB 调试。",
                    "开启投屏", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            await LaunchScrcpyAsync(selected.Serial);
        }

        private async Task ConnectListDeviceAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null)
                return;

            string serial = selected.Serial;
            if (!selected.IsWireless)
            {
                if (!selected.IsOnline)
                {
                    MessageBox.Show(this, "该 USB 设备当前离线，请重新连接数据线后刷新设备。",
                        "连接设备", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
                await LoadSelectedDeviceInfoAsync();
                SetStatus("设备已选择", StatusKind.Ready);
                return;
            }

            SetBusy(true);
            SetStatus("正在连接 " + serial, StatusKind.Busy);
            AppendLog("正在连接列表中的设备：" + serial);
            try
            {
                CommandResult connect = await RunProcessAsync(adbPath,
                    "connect " + QuoteArgument(serial), 12000, true);
                if (connect.ExitCode != 0)
                    throw new InvalidOperationException("ADB 连接失败：\r\n" + CleanOutput(connect.Output));

                CommandResult state = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(serial) + " get-state", 8000);
                if (state.ExitCode != 0 || state.Output.Trim() != "device")
                    throw new InvalidOperationException("设备未就绪，请检查无线调试连接。");

                AppendLog("设备连接成功：" + serial);
                SetBusy(false);
                await RefreshDevicesAsync(true, serial);
                SetStatus("设备已连接", StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus("连接失败", StatusKind.Error);
                AppendLog("连接列表设备失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "连接设备",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task StartWirelessAsync()
        {
            string host;
            int port;
            try
            {
                ParseEndpoint(hostBox.Text, (int)portBox.Value, out host, out port);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, ex.Message, "地址格式错误",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                hostBox.Focus();
                return;
            }

            hostBox.Text = host;
            portBox.Value = port;
            settings.Host = host;
            settings.Port = port;
            settings.Save();
            SetBusy(true);
            SetStatus("正在连接 " + host, StatusKind.Busy);
            AppendLog("正在连接 " + FormatSerial(host, port) + "…");
            try
            {
                string serial = FormatSerial(host, port);
                CommandResult connect = await RunProcessAsync(adbPath,
                    "connect " + QuoteArgument(serial), 12000, true);
                if (connect.ExitCode != 0)
                    throw new InvalidOperationException("ADB 连接失败：\r\n" + CleanOutput(connect.Output));

                CommandResult state = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(serial) + " get-state", 8000);
                if (state.ExitCode != 0 || state.Output.Trim() != "device")
                    throw new InvalidOperationException(
                        "手机未就绪。请确认 IP、连接端口正确，且已在手机上允许无线调试。\r\n\r\n" +
                        CleanOutput(connect.Output));
                AppendLog("无线连接成功：" + serial);
                SetBusy(false);
                await RefreshDevicesAsync(true, serial);
                SetStatus("设备已连接", StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus("连接失败", StatusKind.Error);
                AppendLog("无线连接失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "无法连接设备",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task ConvertUsbToWirelessAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null || !selected.IsOnline || selected.IsWireless)
            {
                MessageBox.Show(this, "请先通过 USB 数据线选择一台在线且已授权的设备。",
                    "一键有线转无线", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            SetStatus("正在切换无线调试", StatusKind.Busy);
            AppendLog("正在将 USB 设备切换为无线调试：" + selected.Serial);
            try
            {
                int port = (int)portBox.Value;
                CommandResult tcpip = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(selected.Serial) + " tcpip " + port, 12000, true);
                if (tcpip.ExitCode != 0)
                    throw new InvalidOperationException("开启无线调试失败：\r\n" + CleanOutput(tcpip.Output));

                string ip = await GetDeviceWifiIpAsync(selected.Serial);
                if (string.IsNullOrEmpty(ip))
                    throw new InvalidOperationException(
                        "无线调试已开启，但无法自动获取手机 Wi-Fi IP。请手动输入手机 IP 后连接。");
                string serial = FormatSerial(ip, port);
                hostBox.Text = ip;
                settings.Host = ip;
                settings.Port = port;
                settings.Save();
                AppendLog("手机无线地址：" + serial);

                CommandResult connect = await RunProcessAsync(adbPath,
                    "connect " + QuoteArgument(serial), 12000, true);
                CommandResult state = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(serial) + " get-state", 8000);
                if (connect.ExitCode != 0 || state.ExitCode != 0 || state.Output.Trim() != "device")
                    throw new InvalidOperationException("无线模式已开启，但自动连接失败。\r\n" +
                        CleanOutput(connect.Output));
                AppendLog("有线转无线成功。");
                SetBusy(false);
                await RefreshDevicesAsync(true, serial);
                SetStatus("无线连接已就绪", StatusKind.Ready);
            }
            catch (Exception ex)
            {
                SetStatus("无线切换失败", StatusKind.Error);
                AppendLog("有线转无线失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "一键有线转无线",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task<string> GetDeviceWifiIpAsync(string serial)
        {
            CommandResult result = await RunProcessAsync(adbPath,
                "-s " + QuoteArgument(serial) + " shell ip -f inet addr show wlan0", 8000, true);
            Match match = Regex.Match(result.Output ?? "", @"inet\s+(\d+\.\d+\.\d+\.\d+)",
                RegexOptions.IgnoreCase);
            if (match.Success)
                return match.Groups[1].Value;

            result = await RunProcessAsync(adbPath,
                "-s " + QuoteArgument(serial) + " shell ip route", 8000, true);
            match = Regex.Match(result.Output ?? "", @"src\s+(\d+\.\d+\.\d+\.\d+)",
                RegexOptions.IgnoreCase);
            return match.Success ? match.Groups[1].Value : null;
        }

        private async Task DisconnectWirelessAsync()
        {
            string serial = null;
            DeviceInfo selected = GetSelectedDevice();
            if (selected != null && selected.Serial.Contains(":"))
                serial = selected.Serial;
            if (serial == null && !string.IsNullOrWhiteSpace(hostBox.Text))
            {
                try
                {
                    string host;
                    int port;
                    ParseEndpoint(hostBox.Text, (int)portBox.Value, out host, out port);
                    serial = FormatSerial(host, port);
                }
                catch { }
            }
            if (serial == null)
            {
                DeviceInfo network = devices.FirstOrDefault(d => d.IsOnline && d.IsWireless);
                if (network != null)
                    serial = network.Serial;
            }
            if (serial == null)
            {
                MessageBox.Show(this, "当前没有可断开的无线连接。", "断开无线连接",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            SetBusy(true);
            SetStatus("正在断开无线连接", StatusKind.Busy);
            AppendLog("正在断开 " + serial + "…");
            try
            {
                CommandResult result = await RunProcessAsync(adbPath,
                    "disconnect " + QuoteArgument(serial), 10000, true);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));
                AppendLog("无线连接已断开：" + serial);
                SetStatus("无线连接已断开", StatusKind.Neutral);
            }
            catch (Exception ex)
            {
                AppendLog("断开无线连接失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "断开无线连接",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
            await RefreshDevicesAsync(true);
        }

        private static void ParseEndpoint(string input, int defaultPort, out string host, out int port)
        {
            string value = (input ?? "").Trim();
            if (value.StartsWith("adb connect ", StringComparison.OrdinalIgnoreCase))
                value = value.Substring(11).Trim();
            if (value.Length == 0)
                throw new ArgumentException("请输入手机的 IP 地址，例如 192.168.1.20。");

            port = defaultPort;
            host = value;
            if (value.StartsWith("["))
            {
                int end = value.IndexOf(']');
                if (end < 0)
                    throw new ArgumentException("IPv6 地址格式不正确。");
                host = value.Substring(1, end - 1);
                if (end + 1 < value.Length)
                {
                    if (value[end + 1] != ':' || !int.TryParse(value.Substring(end + 2), out port))
                        throw new ArgumentException("端口格式不正确。");
                }
            }
            else
            {
                int colon = value.LastIndexOf(':');
                if (colon > 0 && value.IndexOf(':') == colon)
                {
                    host = value.Substring(0, colon);
                    if (!int.TryParse(value.Substring(colon + 1), out port))
                        throw new ArgumentException("端口格式不正确。");
                }
            }
            if (Uri.CheckHostName(host) == UriHostNameType.Unknown)
                throw new ArgumentException("请输入有效的 IP 地址或主机名。");
            if (port < 1 || port > 65535)
                throw new ArgumentException("端口必须在 1 到 65535 之间。");
        }

        private static string FormatSerial(string host, int port)
        {
            return host.Contains(":") ? "[" + host + "]:" + port : host + ":" + port;
        }

        private async Task LaunchScrcpyAsync(string serial)
        {
            if (GetMirrorSession(serial) != null)
            {
                ActivateMirror(serial);
                SetStatus("远程界面运行中", StatusKind.Busy);
                return;
            }

            SetBusy(true);
            SetStatus("正在启动远程界面", StatusKind.Busy);
            try
            {
                await StartMirrorSessionAsync(serial);
            }
            catch (Exception ex)
            {
                AppendLog("启动失败：" + ex.Message);
                SetStatus("启动失败", StatusKind.Error);
                MessageBox.Show(this, "无法启动 scrcpy：\r\n" + ex.Message,
                    "Android 远程控制", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
        }

        private async Task StartMirrorSessionAsync(string serial)
        {
            if (GetMirrorSession(serial) != null)
            {
                ActivateMirror(serial);
                return;
            }
            if (settings.PowerOn)
            {
                AppendLog("正在唤醒手机屏幕…");
                try
                {
                    await RunProcessAsync(adbPath,
                        "-s " + QuoteArgument(serial) + " shell input keyevent KEYCODE_WAKEUP",
                        8000, true);
                }
                catch (Exception ex)
                {
                    AppendLog("唤醒手机失败，将继续尝试投屏：" + ex.Message);
                }
            }

            DeviceInfo device = devices.FirstOrDefault(d => d.Serial == serial);
            string model = device == null ? "Android 设备" : device.Model;
            string arguments = BuildArguments(serial);
            string logPath = GetMirrorLogPath(serial);
            Directory.CreateDirectory(Path.GetDirectoryName(logPath));
            var log = new StreamWriter(logPath, false, Encoding.UTF8) { AutoFlush = true };
            var startInfo = new ProcessStartInfo
            {
                FileName = scrcpyPath,
                Arguments = arguments,
                WorkingDirectory = runtimePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var process = new Process { StartInfo = startInfo, EnableRaisingEvents = true };
            var session = new MirrorSession
            {
                Serial = serial,
                Model = model,
                Process = process,
                Log = log,
                LogPath = logPath,
                StartedUtc = DateTime.UtcNow
            };
            TextWriter synchronizedLog = TextWriter.Synchronized(log);
            process.OutputDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    synchronizedLog.WriteLine(e.Data);
                    AppendLog(e.Data);
                }
            };
            process.ErrorDataReceived += (sender, e) =>
            {
                if (e.Data != null)
                {
                    synchronizedLog.WriteLine(e.Data);
                    AppendLog(e.Data);
                }
            };
            process.Exited += (sender, e) => MirrorExited(session);
            lock (mirrorSync)
                mirrorSessions[serial] = session;
            try
            {
                AppendLog("启动 scrcpy：" + arguments);
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                UpdateMirrorState();
                SetStatus("远程界面已启动：" + model, StatusKind.Ready);
                await Task.Delay(700);
                ActivateMirror(serial);
            }
            catch
            {
                lock (mirrorSync)
                    mirrorSessions.Remove(serial);
                log.Dispose();
                throw;
            }
        }

        private static string GetMirrorLogPath(string serial)
        {
            string directory = Path.GetDirectoryName(LogPath());
            string safe = Regex.Replace(serial, "[^a-zA-Z0-9_.-]+", "_");
            return Path.Combine(directory, "scrcpy-" + safe + "-" +
                DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".log");
        }

        private string BuildArguments(string serial)
        {
            DeviceInfo selectedDevice = devices.FirstOrDefault(d => d.Serial == serial);
            string windowTitle = "Android 远程控制 - " +
                (selectedDevice == null ? serial : selectedDevice.Model);
            var arguments = new List<string>
            {
                "-s", QuoteArgument(serial),
                "--window-title=" + QuoteArgument(windowTitle),
                "--max-size=" + settings.MaxSize,
                "--video-bit-rate=" + settings.BitRate + "M",
                "--max-fps=" + settings.Fps,
                "--video-codec=" + settings.Codec
            };
            if (!settings.Audio)
                arguments.Add("--no-audio");
            if (settings.StayAwake)
                arguments.Add("--stay-awake");
            if (settings.TurnScreenOff)
                arguments.Add("--turn-screen-off");
            if (settings.PreferText)
                arguments.Add("--prefer-text");
            if (settings.Record)
            {
                string recording = GetRecordingPath(serial);
                arguments.Add("--record=" + QuoteArgument(recording));
                AppendLog("录屏文件：" + recording);
                if (settings.RecordTimeLimit > 0)
                    arguments.Add("--time-limit=" + settings.RecordTimeLimit);
            }
            if (settings.ShowTouches)
                arguments.Add("--show-touches");
            if (settings.Fullscreen)
                arguments.Add("--fullscreen");
            if (settings.AlwaysOnTop)
                arguments.Add("--always-on-top");
            if (settings.PowerOffOnClose)
                arguments.Add("--power-off-on-close");
            if (!settings.ClipboardSync)
                arguments.Add("--no-clipboard-autosync");
            if (selectedDevice != null && IsLegacyAndroid(selectedDevice.AndroidVersion))
            {
                arguments.Add("--legacy-paste");
                AppendLog("已为 Android 9 及更早设备启用兼容粘贴模式。");
            }
            string customArgs = Regex.Replace(settings.CustomArgs ?? "", @"\s+", " ").Trim();
            if (customArgs.Length > 0)
                arguments.Add(customArgs);
            return string.Join(" ", arguments);
        }

        private static bool IsLegacyAndroid(string version)
        {
            int major;
            return int.TryParse((version ?? "").Split('.')[0], out major) && major <= 9;
        }

        private static string GetRecordingPath(string serial)
        {
            string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (string.IsNullOrEmpty(videos))
                videos = Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile), "Videos");
            string directory = Path.Combine(videos, "AndroidRemote");
            Directory.CreateDirectory(directory);
            string safe = Regex.Replace(serial ?? "device", "[^a-zA-Z0-9_.-]+", "_");
            return Path.Combine(directory,
                "android_" + safe + "_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".mp4");
        }

        private void MirrorExited(MirrorSession session)
        {
            int exitCode = 0;
            try { exitCode = session.Process.ExitCode; } catch { }
            lock (mirrorSync)
            {
                MirrorSession current;
                if (mirrorSessions.TryGetValue(session.Serial, out current) &&
                    ReferenceEquals(current, session))
                    mirrorSessions.Remove(session.Serial);
            }
            try { session.Log.Dispose(); } catch { }
            AppendLog("scrcpy 已退出（" + session.Serial + "），代码：" + exitCode);
            if (closing)
                return;
            try
            {
                BeginInvoke(new Action(() =>
                {
                    UpdateMirrorState();
                    RenderMirrorDevices();
                    if (exitCode == 2)
                        SetStatus("设备连接已断开", StatusKind.Error);
                    else if (exitCode == 0)
                        SetStatus(HasActiveMirrors()
                            ? GetActiveMirrorCount() + " 个远程窗口运行中"
                            : "远程界面已关闭", HasActiveMirrors() ? StatusKind.Busy : StatusKind.Neutral);
                    else
                    {
                        SetStatus("投屏启动失败", StatusKind.Error);
                        string audioHint = !settings.Audio ? "" :
                            "\r\n\r\n若手机系统低于 Android 11，请在启动参数中关闭音频转发。";
                        MessageBox.Show(this,
                            "scrcpy 已退出（代码 " + exitCode + "）。" + audioHint +
                            "\r\n\r\n详细日志：\r\n" + session.LogPath, "远程界面启动失败",
                            MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    }
                }));
            }
            catch (InvalidOperationException) { }
        }

        private async void FeatureTabSelectedAsync(object sender, EventArgs e)
        {
            if (fileTransferring || appsLoading || lanScanning)
                return;
            try
            {
                if (mainTabs.SelectedIndex == 2)
                {
                    await SyncFileManagerAsync();
                }
                else if (mainTabs.SelectedIndex == 3)
                {
                    RenderMirrorDevices();
                    RenderActiveMirrors();
                    UpdateToolButtons();
                }
                else if (mainTabs.SelectedIndex == 4)
                {
                    DeviceInfo selected = GetSelectedDevice();
                    if (selected == null || !selected.IsOnline || appsSerial != selected.Serial)
                        await LoadAppsAsync(false);
                    else
                        UpdateAppButtons();
                }
            }
            catch (Exception ex)
            {
                if (mainTabs.SelectedIndex == 2)
                    ShowFileError("打开文件管理", ex, false);
                else if (mainTabs.SelectedIndex == 4)
                    ShowAppError("打开应用管理", ex, false);
                else
                    AppendLog("打开设备工具失败：" + ex.Message);
            }
        }

        private async Task SyncFileManagerAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            UpdateFileManagerSelection();
            if (selected == null || !selected.IsOnline)
            {
                fileSerial = null;
                fileDirectoryLoaded = false;
                remoteFiles.Clear();
                remoteFileList.Items.Clear();
                transferProgress.Value = 0;
                fileStatusLabel.Text = "请先连接并选择在线设备";
                return;
            }
            if (fileSerial != selected.Serial || !fileDirectoryLoaded)
            {
                fileSerial = null;
                fileDirectoryLoaded = false;
                remoteFiles.Clear();
                remoteFileList.Items.Clear();
                await LoadRemoteDirectoryAsync(currentRemotePath, false);
            }
        }

        private async Task LoadRemoteDirectoryAsync(string requestedPath, bool manual)
        {
            if (fileLoading || fileTransferring)
                return;
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null || !selected.IsOnline)
            {
                fileStatusLabel.Text = "请先连接并选择在线设备";
                UpdateFileManagerSelection();
                return;
            }

            string path = NormalizeRemotePath(requestedPath);
            fileLoading = true;
            fileDirectoryLoaded = false;
            fileSerial = null;
            remoteFiles.Clear();
            remoteFileList.Items.Clear();
            remotePathBox.Text = path;
            fileStatusLabel.Text = "正在读取目录：" + path;
            SetStatus("正在读取 Android 目录", StatusKind.Busy);
            UpdateFileManagerSelection();
            try
            {
                string remoteCommand = "cd " + QuoteShellPath(path) + " && ls -la";
                CommandResult result = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(selected.Serial) + " shell " +
                    QuoteWindowsArgument(remoteCommand), 15000, manual);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));

                remoteFiles.AddRange(ParseRemoteDirectory(result.Output, path));
                currentRemotePath = path;
                remotePathBox.Text = path;
                fileSerial = selected.Serial;
                fileDirectoryLoaded = true;
                RenderRemoteFiles();
                int folders = remoteFiles.Count(f => f.IsDirectory);
                fileStatusLabel.Text = "共 " + remoteFiles.Count + " 项，" + folders + " 个文件夹";
                AppendLog("已读取 Android 目录：" + path + "，共 " + remoteFiles.Count + " 项。");
                SetStatus("Android 目录已就绪", StatusKind.Ready);
            }
            catch (Exception ex)
            {
                fileStatusLabel.Text = "读取失败：" + ex.Message;
                AppendLog("读取 Android 目录失败：" + ex.Message);
                SetStatus("读取 Android 目录失败", StatusKind.Error);
            }
            finally
            {
                fileLoading = false;
                UpdateFileManagerSelection();
            }
        }

        private void RenderRemoteFiles()
        {
            remoteFileList.BeginUpdate();
            try
            {
                remoteFileList.Items.Clear();
                foreach (RemoteFileEntry entry in remoteFiles)
                {
                    var item = new ListViewItem(entry.Name);
                    item.SubItems.Add(entry.TypeText);
                    item.SubItems.Add(entry.SizeText);
                    item.SubItems.Add(entry.Modified);
                    item.SubItems.Add(entry.Permissions);
                    item.Tag = entry;
                    remoteFileList.Items.Add(item);
                }
            }
            finally
            {
                remoteFileList.EndUpdate();
            }
        }

        private static List<RemoteFileEntry> ParseRemoteDirectory(string output, string path)
        {
            var entries = new List<RemoteFileEntry>();
            foreach (string line in (output ?? "").Split(new[] { '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries))
            {
                Match match = Regex.Match(line.Trim(),
                    @"^(?<perm>[bcdlps-][rwxStTs-]{9}[.@+]?)\s+\d+\s+\S+\s+\S+\s+" +
                    @"(?<size>\d+)\s+(?<date>\d{4}-\d{2}-\d{2})\s+(?<time>\d{2}:\d{2})\s+(?<name>.+)$");
                if (!match.Success)
                    continue;
                string name = match.Groups["name"].Value.Trim();
                int arrow = name.IndexOf(" -> ", StringComparison.Ordinal);
                if (arrow >= 0)
                    name = name.Substring(0, arrow);
                if (name.Length == 0 || name == "." || name == "..")
                    continue;

                string permissions = match.Groups["perm"].Value;
                bool directory = permissions[0] == 'd';
                bool link = permissions[0] == 'l';
                long size;
                long.TryParse(match.Groups["size"].Value, out size);
                entries.Add(new RemoteFileEntry
                {
                    Name = name,
                    FullPath = CombineRemotePath(path, name),
                    IsDirectory = directory,
                    IsLink = link,
                    Size = size,
                    SizeText = directory ? "" : FormatFileSize(size),
                    Modified = match.Groups["date"].Value + " " + match.Groups["time"].Value,
                    Permissions = permissions
                });
            }
            return entries.OrderByDescending(e => e.IsDirectory)
                .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private void UpdateFileManagerSelection()
        {
            DeviceInfo selected = GetSelectedDevice();
            fileDeviceLabel.Text = selected == null
                ? "当前设备：未选择设备"
                : "当前设备：" + selected.Model + " · " + selected.Serial +
                    (selected.IsOnline ? "" : "（离线）");
            UpdateFileButtons();
        }

        private void UpdateFileButtons()
        {
            DeviceInfo selected = GetSelectedDevice();
            bool ready = !busy && !fileLoading && !fileTransferring &&
                selected != null && selected.IsOnline;
            fileUploadButton.Enabled = ready;
            fileUploadFolderButton.Enabled = ready;
            fileDownloadButton.Enabled = ready && GetSelectedRemoteFile() != null;
            downloadPathBox.Enabled = !fileTransferring;
            remotePathBox.Enabled = !fileTransferring;
            remoteFileList.Enabled = !fileTransferring;
            downloadBrowseButton.Enabled = !fileTransferring;
            downloadOpenButton.Enabled = !fileTransferring;
        }

        private async Task NavigateRemoteParentAsync()
        {
            string parent = GetParentRemotePath(currentRemotePath);
            if (parent == currentRemotePath)
            {
                fileStatusLabel.Text = "已经位于 Android 存储根目录";
                return;
            }
            await LoadRemoteDirectoryAsync(parent, true);
        }

        private async Task OpenSelectedRemoteAsync()
        {
            RemoteFileEntry selected = GetSelectedRemoteFile();
            if (selected == null)
                return;
            if (selected.IsDirectory)
                await LoadRemoteDirectoryAsync(selected.FullPath, true);
            else
                fileStatusLabel.Text = "已选择“" + selected.Name + "”，点击“下载选中”保存到电脑。";
        }

        private RemoteFileEntry GetSelectedRemoteFile()
        {
            if (remoteFileList.SelectedItems.Count == 0)
                return null;
            return remoteFileList.SelectedItems[0].Tag as RemoteFileEntry;
        }

        private bool EnsureFileDevice()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected != null && selected.IsOnline)
                return true;
            MessageBox.Show(this, "请先连接并选择一台在线 Android 设备。", "文件管理",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void ShowFileError(string context, Exception ex, bool showMessage)
        {
            fileStatusLabel.Text = context + "失败：" + ex.Message;
            transferProgress.Value = 0;
            AppendLog(context + "失败：" + ex.Message);
            SetStatus(context + "失败", StatusKind.Error);
            if (showMessage)
                MessageBox.Show(this, context + "失败：\r\n" + ex.Message, "文件管理",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private async Task UploadFilesAsync()
        {
            if (!EnsureFileDevice())
                return;
            using (var dialog = new OpenFileDialog
            {
                Title = "选择要上传的文件", Filter = "所有文件 (*.*)|*.*", Multiselect = true
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    await UploadPathsAsync(dialog.FileNames);
            }
        }

        private async Task UploadFolderAsync()
        {
            if (!EnsureFileDevice())
                return;
            using (var dialog = new FolderBrowserDialog
            {
                Description = "选择要上传到 Android 的文件夹",
                SelectedPath = Directory.Exists(downloadPathBox.Text)
                    ? downloadPathBox.Text : DefaultDownloadDirectory()
            })
            {
                if (dialog.ShowDialog(this) == DialogResult.OK)
                    await UploadPathsAsync(new[] { dialog.SelectedPath });
            }
        }

        private async Task UploadPathsAsync(string[] paths)
        {
            if (paths == null || paths.Length == 0 || fileTransferring)
                return;
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null || !selected.IsOnline)
            {
                ShowFileError("上传", new InvalidOperationException("设备已离线。"), true);
                return;
            }

            string serial = selected.Serial;
            string destination = currentRemotePath;
            bool success = false;
            BeginFileTransfer("正在准备上传");
            try
            {
                for (int i = 0; i < paths.Length; i++)
                {
                    string name = Path.GetFileName(paths[i].TrimEnd(
                        Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar));
                    if (string.IsNullOrEmpty(name))
                        name = paths[i];
                    string operation = "正在上传 " + (i + 1) + "/" + paths.Length + "：" + name;
                    UpdateTransferProgress(0, operation);
                    CommandResult result = await RunAdbTransferAsync(
                        "-s " + QuoteArgument(serial) + " push " +
                        QuoteWindowsArgument(paths[i]) + " " + QuoteWindowsArgument(destination),
                        operation);
                    if (result.ExitCode != 0)
                        throw new InvalidOperationException(CleanOutput(result.Output));
                    AppendLog("已上传：" + paths[i]);
                }
                UpdateTransferProgress(100, "上传完成");
                fileStatusLabel.Text = "上传完成，共 " + paths.Length + " 项";
                SetStatus("文件上传完成", StatusKind.Ready);
                success = true;
            }
            catch (Exception ex)
            {
                ShowFileError("上传", ex, true);
            }
            finally
            {
                EndFileTransfer();
            }
            if (success)
                await LoadRemoteDirectoryAsync(destination, false);
        }

        private async Task DownloadSelectedAsync()
        {
            if (!EnsureFileDevice())
                return;
            RemoteFileEntry entry = GetSelectedRemoteFile();
            if (entry == null)
            {
                MessageBox.Show(this, "请先在列表中选择要下载的文件或文件夹。", "文件管理",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            string localDirectory;
            try
            {
                localDirectory = PrepareDownloadDirectory();
                string target = Path.GetFullPath(Path.Combine(localDirectory, entry.Name));
                if ((File.Exists(target) || Directory.Exists(target)) &&
                    MessageBox.Show(this, "本地已存在“" + entry.Name + "”。是否继续下载并覆盖？",
                        "下载文件", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                    return;
            }
            catch (Exception ex)
            {
                ShowFileError("下载", ex, true);
                return;
            }

            DeviceInfo selected = GetSelectedDevice();
            string serial = selected.Serial;
            string operation = "正在下载：" + entry.Name;
            BeginFileTransfer(operation);
            try
            {
                CommandResult result = await RunAdbTransferAsync(
                    "-s " + QuoteArgument(serial) + " pull " +
                    QuoteWindowsArgument(entry.FullPath) + " " +
                    QuoteWindowsArgument(localDirectory), operation);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));
                UpdateTransferProgress(100, "下载完成");
                fileStatusLabel.Text = "下载完成：" + localDirectory;
                SetStatus("文件下载完成", StatusKind.Ready);
                AppendLog("已下载到：" + localDirectory);
            }
            catch (Exception ex)
            {
                ShowFileError("下载", ex, true);
            }
            finally
            {
                EndFileTransfer();
            }
        }

        private void BeginFileTransfer(string message)
        {
            fileTransferring = true;
            transferProgress.Value = 0;
            fileStatusLabel.Text = message;
            SetBusy(true);
            SetStatus(message, StatusKind.Busy);
        }

        private void EndFileTransfer()
        {
            fileTransferring = false;
            SetBusy(false);
            UpdateFileManagerSelection();
        }

        private string PrepareDownloadDirectory()
        {
            string path = (downloadPathBox.Text ?? "").Trim();
            if (path.Length == 0)
                path = DefaultDownloadDirectory();
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(fullPath);
            settings.DownloadPath = fullPath;
            settings.Save();
            downloadPathBox.Text = fullPath;
            return fullPath;
        }

        private static string DefaultDownloadDirectory()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "Downloads", "AndroidRemote");
        }

        private void BrowseDownloadDirectory()
        {
            using (var dialog = new FolderBrowserDialog
            {
                Description = "选择 Android 文件的下载目录",
                SelectedPath = Directory.Exists(downloadPathBox.Text)
                    ? downloadPathBox.Text : DefaultDownloadDirectory()
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                downloadPathBox.Text = dialog.SelectedPath;
                settings.DownloadPath = dialog.SelectedPath;
                settings.Save();
                fileStatusLabel.Text = "下载目录已更新";
            }
        }

        private void OpenDownloadDirectory()
        {
            try
            {
                string path = PrepareDownloadDirectory();
                Process.Start(new ProcessStartInfo("explorer.exe", QuoteWindowsArgument(path))
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowFileError("打开下载目录", ex, true);
            }
        }

        private void UpdateToolButtons()
        {
            if (toolsDeviceLabel == null)
                return;
            DeviceInfo selected = GetSelectedDevice();
            bool ready = !busy && !fileTransferring && !appsLoading && !lanScanning;
            toolsDeviceLabel.Text = selected == null
                ? "当前设备：未选择设备"
                : "当前设备：" + selected.Model + " · " + selected.Serial +
                    (selected.IsOnline ? "" : "（离线）");
            multiMirrorButton.Enabled = ready && mirrorDeviceList.CheckedItems.Count > 0;
            mirrorRefreshButton.Enabled = !busy && !lanScanning && !appsLoading;
            string mirrorSerial = GetSelectedMirrorSerial();
            bool mirrorActive = GetMirrorSession(mirrorSerial) != null;
            mirrorActivateButton.Enabled = ready && mirrorActive;
            mirrorStopButton.Enabled = ready && mirrorActive;
            lanScanButton.Enabled = !busy && !lanScanning && !appsLoading;
            lanConnectButton.Enabled = ready && lanResultList.SelectedItems.Count > 0;
            lanSubnetBox.Enabled = !busy && !lanScanning;
            wirelessSwitchButton.Enabled = ready && selected != null &&
                selected.IsOnline && !selected.IsWireless;
            usbSwitchButton.Enabled = ready && selected != null &&
                selected.IsOnline && selected.IsWireless;
        }

        private void UpdateAppButtons()
        {
            if (appDeviceLabel == null)
                return;
            DeviceInfo selected = GetSelectedDevice();
            bool online = selected != null && selected.IsOnline;
            bool ready = !busy && !fileTransferring && !appsLoading && !lanScanning;
            appDeviceLabel.Text = selected == null
                ? "当前设备：未选择在线设备"
                : "当前设备：" + selected.Model + " · " + selected.Serial +
                    (online ? "" : "（离线）");
            appRefreshButton.Enabled = ready && online;
            appInstallButton.Enabled = ready && online;
            appExportButton.Enabled = ready && online &&
                string.Equals(appsSerial, selected == null ? null : selected.Serial,
                    StringComparison.OrdinalIgnoreCase) && appList.SelectedItems.Count > 0;
            thirdPartyOnlyCheck.Enabled = ready && online;
            apkExportPathBox.Enabled = !busy && !appsLoading;
            apkBrowseButton.Enabled = !busy && !appsLoading;
            apkOpenButton.Enabled = !busy && !appsLoading;
        }

        private async Task RestoreUsbAsync()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected == null || !selected.IsOnline || !selected.IsWireless)
            {
                MessageBox.Show(this, "请先选择一台在线的无线设备。", "恢复 USB 连接",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            var answer = MessageBox.Show(this,
                "请确认手机仍通过 USB 数据线连接电脑。是否发送 USB 模式命令？",
                "恢复 USB 连接", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
            if (answer != DialogResult.Yes)
                return;

            string serial = selected.Serial;
            string model = selected.Model;
            bool restored = false;
            SetBusy(true);
            SetStatus("正在恢复 USB 调试", StatusKind.Busy);
            try
            {
                CommandResult result = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(serial) + " usb", 12000, true);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));
                await RunProcessAsync(adbPath, "disconnect " + QuoteArgument(serial), 10000, true);
                AppendLog("已发送 USB 模式命令：" + serial);
                restored = true;
            }
            catch (Exception ex)
            {
                SetStatus("USB 切换失败", StatusKind.Error);
                AppendLog("USB 切换失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "恢复 USB 连接",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
            if (!restored)
                return;

            DeviceInfo usb = null;
            for (int attempt = 0; attempt < 5 && usb == null; attempt++)
            {
                await RefreshDevicesAsync(true);
                usb = devices.FirstOrDefault(d => d.IsOnline && !d.IsWireless &&
                    string.Equals(d.Model, model, StringComparison.OrdinalIgnoreCase));
                if (usb == null && attempt < 4)
                    await Task.Delay(800);
            }
            if (usb != null)
            {
                SelectDevice(usb.Serial);
                SetStatus("USB 连接已恢复", StatusKind.Ready);
            }
            else
                MessageBox.Show(this, "命令已发送。请保持数据线连接，然后点击“刷新设备”。",
                    "恢复 USB 连接", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        private static string GetLocalSubnet()
        {
            try
            {
                foreach (NetworkInterface adapter in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (adapter.OperationalStatus != OperationalStatus.Up ||
                        adapter.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                        continue;
                    string name = (adapter.Name ?? "").ToLowerInvariant();
                    if (name.Contains("virtual") || name.Contains("vmware") ||
                        name.Contains("loopback") || name.Contains("teredo"))
                        continue;
                    foreach (UnicastIPAddressInformation address in adapter.GetIPProperties().UnicastAddresses)
                    {
                        if (address.Address.AddressFamily != AddressFamily.InterNetwork)
                            continue;
                        byte[] bytes = address.Address.GetAddressBytes();
                        byte[] mask = address.IPv4Mask.GetAddressBytes();
                        var network = new byte[4];
                        for (int i = 0; i < 4; i++)
                            network[i] = (byte)(bytes[i] & mask[i]);
                        int prefix = 0;
                        foreach (byte value in mask)
                        {
                            for (int bit = 7; bit >= 0; bit--)
                            {
                                if ((value & (1 << bit)) != 0)
                                    prefix++;
                            }
                        }
                        if (prefix >= 20 && prefix <= 30)
                            return new IPAddress(network) + "/" + prefix;
                    }
                }
            }
            catch { }
            return "192.168.1.0/24";
        }

        private static bool TryParseSubnet(string input, out uint network, out int prefix)
        {
            network = 0;
            prefix = 24;
            string value = (input ?? "").Trim();
            string[] parts = value.Split('/');
            IPAddress address;
            if (parts.Length > 2 || !IPAddress.TryParse(parts[0], out address) ||
                address.AddressFamily != AddressFamily.InterNetwork)
                return false;
            if (parts.Length == 2 && (!int.TryParse(parts[1], out prefix) ||
                prefix < 20 || prefix > 30))
                return false;
            byte[] bytes = address.GetAddressBytes();
            int fullBytes = prefix / 8;
            int remaining = prefix % 8;
            if (remaining > 0)
                bytes[fullBytes] = (byte)(bytes[fullBytes] & (0xFF << (8 - remaining)));
            for (int i = fullBytes + (remaining > 0 ? 1 : 0); i < 4; i++)
                bytes[i] = 0;
            network = BitConverter.ToUInt32(bytes, 0);
            return true;
        }

        private async Task ScanLanAsync()
        {
            if (lanScanning || busy || appsLoading)
                return;
            uint network;
            int prefix;
            if (!TryParseSubnet(lanSubnetBox.Text, out network, out prefix))
            {
                MessageBox.Show(this, "请输入 IPv4 网段，例如 192.168.1.0/24。",
                    "局域网扫描", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            lanScanning = true;
            lanResultList.Items.Clear();
            lanStatusLabel.Text = "正在扫描，请稍候…";
            SetBusy(true);
            UpdateToolButtons();
            int port = (int)portBox.Value;
            int hostCount = (1 << (32 - prefix)) - 2;
            var tasks = new List<Task>();
            byte[] networkBytes = BitConverter.GetBytes(network);
            using (var throttle = new SemaphoreSlim(48))
            {
                for (int i = 1; i <= hostCount; i++)
                {
                    // 主机号从最后一个字节递增，避免跨过 63 后跳到相邻网段。
                    byte[] hostBytes = (byte[])networkBytes.Clone();
                    int offset = i;
                    for (int octet = 3; octet >= 0 && offset > 0; octet--)
                    {
                        int value = hostBytes[octet] + offset;
                        hostBytes[octet] = (byte)value;
                        offset = value >> 8;
                    }
                    tasks.Add(ScanLanHostAsync(new IPAddress(hostBytes),
                        port, throttle));
                }
                await Task.WhenAll(tasks);
            }
            lanStatusLabel.Text = lanResultList.Items.Count == 0
                ? "未发现开放 " + port + " 端口的设备"
                : "发现 " + lanResultList.Items.Count + " 台设备，请选择后连接";
            AppendLog("局域网扫描完成，发现 " + lanResultList.Items.Count + " 台设备。");
            lanScanning = false;
            SetBusy(false);
            await RefreshDevicesAsync(true);
        }

        private async Task ScanLanHostAsync(IPAddress address, int port, SemaphoreSlim throttle)
        {
            await throttle.WaitAsync();
            try
            {
                using (var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp))
                {
                    var endpoint = new IPEndPoint(address, port);
                    Task connect = Task.Factory.FromAsync(
                        (callback, state) => socket.BeginConnect(endpoint, callback, state),
                        socket.EndConnect, null);
                    Task completed = await Task.WhenAny(connect, Task.Delay(350));
                    if (completed != connect)
                        return;
                    await connect;
                    string serial = FormatSerial(address.ToString(), port);
                    RunOnUi(() =>
                    {
                        var item = new ListViewItem(serial);
                        item.SubItems.Add("端口已开放");
                        item.Tag = serial;
                        lanResultList.Items.Add(item);
                    });
                }
            }
            catch
            {
            }
            finally
            {
                throttle.Release();
            }
        }

        private async Task ConnectLanSelectedAsync()
        {
            if (lanResultList.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "请先选择一台扫描到的设备。", "连接设备",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string serial = lanResultList.SelectedItems[0].Tag as string;
            if (string.IsNullOrEmpty(serial))
                return;
            bool connected = false;
            SetBusy(true);
            SetStatus("正在连接 " + serial, StatusKind.Busy);
            try
            {
                CommandResult connect = await RunProcessAsync(adbPath,
                    "connect " + QuoteArgument(serial), 12000, true);
                CommandResult state = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(serial) + " get-state", 8000);
                if (connect.ExitCode != 0 || state.ExitCode != 0 || state.Output.Trim() != "device")
                    throw new InvalidOperationException("设备未就绪，请确认已允许无线调试。\r\n" +
                        CleanOutput(connect.Output));
                AppendLog("局域网设备连接成功：" + serial);
                connected = true;
            }
            catch (Exception ex)
            {
                lanStatusLabel.Text = "连接失败：" + ex.Message;
                AppendLog("局域网连接失败：" + ex.Message);
                MessageBox.Show(this, ex.Message, "连接设备",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
            finally
            {
                SetBusy(false);
            }
            if (!connected)
                return;
            await RefreshDevicesAsync(true, serial);
            SelectDevice(serial);
            SetStatus("设备已连接", StatusKind.Ready);
        }

        private async Task LoadAppsAsync(bool manual)
        {
            if (appsLoading || busy || fileTransferring || lanScanning)
                return;
            DeviceInfo selected = GetSelectedDevice();
            appList.Items.Clear();
            appsSerial = null;
            UpdateAppButtons();
            if (selected == null || !selected.IsOnline)
            {
                appStatusLabel.Text = "请先连接并选择在线设备";
                return;
            }

            appsLoading = true;
            appProgress.Style = ProgressBarStyle.Marquee;
            appStatusLabel.Text = "正在读取应用列表…";
            UpdateAppButtons();
            try
            {
                string command = "pm list packages" + (thirdPartyOnlyCheck.Checked ? " -3" : "");
                               CommandResult result = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(selected.Serial) + " shell " + command, 20000, manual);
                if (result.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(result.Output));
                var packages = new List<string>();
                foreach (string line in result.Output.Split(new[] { '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries))
                {
                    string value = line.Trim();
                    if (value.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
                        packages.Add(value.Substring(8).Trim());
                }
                foreach (string package in packages.Distinct(StringComparer.Ordinal)
                    .OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
                {
                    var item = new ListViewItem(package);
                    item.SubItems.Add(thirdPartyOnlyCheck.Checked ? "第三方" : "已安装");
                    item.SubItems.Add("选择后可导出 APK");
                    item.Tag = package;
                    appList.Items.Add(item);
                }
                appsSerial = selected.Serial;
                appStatusLabel.Text = "共 " + appList.Items.Count + " 个应用";
                AppendLog("已读取 " + appList.Items.Count + " 个 Android 应用。");
            }
            catch (Exception ex)
            {
                ShowAppError("读取应用列表", ex, manual);
            }
            finally
            {
                appsLoading = false;
                appProgress.Style = ProgressBarStyle.Continuous;
                appProgress.Value = 0;
                UpdateAppButtons();
            }
        }

        private async Task InstallApkAsync()
        {
            if (!EnsureAppDevice())
                return;
            using (var dialog = new OpenFileDialog
            {
                Title = "选择要安装的 APK", Filter = "Android APK (*.apk)|*.apk"
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                DeviceInfo selected = GetSelectedDevice();
                appsLoading = true;
                SetBusy(true);
                appProgress.Style = ProgressBarStyle.Marquee;
                appStatusLabel.Text = "正在安装 APK…";
                UpdateAppButtons();
                try
                {
                    CommandResult result = await RunProcessAsync(adbPath,
                        "-s " + QuoteArgument(selected.Serial) + " install -r " +
                        QuoteWindowsArgument(dialog.FileName), 5 * 60 * 1000, true);
                    if (result.ExitCode != 0)
                        throw new InvalidOperationException(CleanOutput(result.Output));
                    appProgress.Style = ProgressBarStyle.Continuous;
                    appProgress.Value = 100;
                    appStatusLabel.Text = "安装完成";
                    AppendLog("APK 安装成功：" + dialog.FileName);
                    MessageBox.Show(this, "APK 安装完成。", "安装 APK",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    ShowAppError("安装 APK", ex, true);
                }
                finally
                {
                    appsLoading = false;
                    SetBusy(false);
                    appProgress.Style = ProgressBarStyle.Continuous;
                    UpdateAppButtons();
                }
                await LoadAppsAsync(true);
            }
        }

        private async Task ExportSelectedApkAsync()
        {
            if (!EnsureAppDevice())
                return;
            if (appList.SelectedItems.Count == 0)
            {
                MessageBox.Show(this, "请先选择要导出的应用。", "导出 APK",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            string package = appList.SelectedItems[0].Tag as string;
            DeviceInfo selected = GetSelectedDevice();
            string directory;
            try
            {
                directory = PrepareApkDirectory();
            }
            catch (Exception ex)
            {
                ShowAppError("导出 APK", ex, true);
                return;
            }

            appsLoading = true;
            SetBusy(true);
            appProgress.Style = ProgressBarStyle.Marquee;
            appStatusLabel.Text = "正在导出 " + package + "…";
            UpdateAppButtons();
            try
            {
                CommandResult paths = await RunProcessAsync(adbPath,
                    "-s " + QuoteArgument(selected.Serial) + " shell pm path " +
                    QuoteArgument(package), 15000, true);
                if (paths.ExitCode != 0)
                    throw new InvalidOperationException(CleanOutput(paths.Output));
                var remotePaths = new List<string>();
                foreach (string line in paths.Output.Split(new[] { '\r', '\n' },
                    StringSplitOptions.RemoveEmptyEntries))
                {
                    string value = line.Trim();
                    if (value.StartsWith("package:", StringComparison.OrdinalIgnoreCase))
                        remotePaths.Add(value.Substring(8).Trim());
                }
                if (remotePaths.Count == 0)
                    throw new InvalidOperationException("未找到该应用的 APK 路径。");
                string packageDirectory = Path.Combine(directory, SanitizeFileName(package));
                Directory.CreateDirectory(packageDirectory);
                for (int i = 0; i < remotePaths.Count; i++)
                {
                    string remote = remotePaths[i];
                    string fileName = GetApkFileName(remote, i);
                    string local = Path.Combine(packageDirectory, fileName);
                    appStatusLabel.Text = "正在导出 " + (i + 1) + "/" + remotePaths.Count;
                    CommandResult pull = await RunProcessAsync(adbPath,
                        "-s " + QuoteArgument(selected.Serial) + " pull " +
                        QuoteWindowsArgument(remote) + " " + QuoteWindowsArgument(local),
                        10 * 60 * 1000, true);
                    if (pull.ExitCode != 0)
                        throw new InvalidOperationException(CleanOutput(pull.Output));
                }
                appProgress.Style = ProgressBarStyle.Continuous;
                appProgress.Value = 100;
                appStatusLabel.Text = "已导出 " + remotePaths.Count + " 个 APK";
                AppendLog("APK 已导出到：" + packageDirectory);
                MessageBox.Show(this, "已导出 " + remotePaths.Count + " 个 APK：\r\n" +
                    packageDirectory, "导出 APK", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                ShowAppError("导出 APK", ex, true);
            }
            finally
            {
                appsLoading = false;
                SetBusy(false);
                appProgress.Style = ProgressBarStyle.Continuous;
                UpdateAppButtons();
            }
        }

        private bool EnsureAppDevice()
        {
            DeviceInfo selected = GetSelectedDevice();
            if (selected != null && selected.IsOnline)
                return true;
            MessageBox.Show(this, "请先连接并选择一台在线 Android 设备。", "应用管理",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        private void ShowAppError(string context, Exception ex, bool showMessage)
        {
            appStatusLabel.Text = context + "失败：" + ex.Message;
            appProgress.Value = 0;
            AppendLog(context + "失败：" + ex.Message);
            SetStatus(context + "失败", StatusKind.Error);
            if (showMessage)
                MessageBox.Show(this, context + "失败：\r\n" + ex.Message, "应用管理",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
        }

        private string PrepareApkDirectory()
        {
            string path = (apkExportPathBox.Text ?? "").Trim();
            if (path.Length == 0)
                path = DefaultApkExportDirectory();
            string fullPath = Path.GetFullPath(path);
            Directory.CreateDirectory(fullPath);
            settings.ApkExportPath = fullPath;
            settings.Save();
            apkExportPathBox.Text = fullPath;
            return fullPath;
        }

        private static string DefaultApkExportDirectory()
        {
            string profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return Path.Combine(profile, "Downloads", "AndroidRemote", "APK");
        }

        private void BrowseApkDirectory()
        {
            using (var dialog = new FolderBrowserDialog
            {
                Description = "选择 APK 导出目录",
                SelectedPath = Directory.Exists(apkExportPathBox.Text)
                    ? apkExportPathBox.Text : DefaultApkExportDirectory()
            })
            {
                if (dialog.ShowDialog(this) != DialogResult.OK)
                    return;
                apkExportPathBox.Text = dialog.SelectedPath;
                settings.ApkExportPath = dialog.SelectedPath;
                settings.Save();
                appStatusLabel.Text = "APK 导出目录已更新";
            }
        }

        private void OpenApkDirectory()
        {
            try
            {
                string path = PrepareApkDirectory();
                Process.Start(new ProcessStartInfo("explorer.exe", QuoteWindowsArgument(path))
                {
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ShowAppError("打开 APK 目录", ex, true);
            }
        }

        private static string SanitizeFileName(string value)
        {
            string text = Regex.Replace(value ?? "", "[^a-zA-Z0-9_.-]+", "_");
            return text.Length == 0 ? "app" : text;
        }

        private static string GetApkFileName(string remotePath, int index)
        {
            string name = Path.GetFileName(remotePath.Replace('/', '\\'));
            if (string.IsNullOrEmpty(name))
                name = index == 0 ? "base.apk" : "split_" + index + ".apk";
            return SanitizeFileName(name);
        }

        private void RunOnUi(Action action)
        {
            try
            {
                if (InvokeRequired)
                    Invoke(action);
                else
                    action();
            }
            catch (InvalidOperationException) { }
        }

        private async Task<CommandResult> RunAdbTransferAsync(string arguments, string operation)
        {
            AppendLog("> adb " + arguments);
            var startInfo = new ProcessStartInfo
            {
                FileName = adbPath,
                Arguments = arguments,
                WorkingDirectory = runtimePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            var output = new StringBuilder();
            object outputLock = new object();
            Action<string> receive = line =>
            {
                if (string.IsNullOrEmpty(line))
                    return;
                lock (outputLock)
                    output.AppendLine(line);
                Match match = Regex.Match(line, @"(\d{1,3})\s*%");
                if (match.Success)
                {
                    int percent = Math.Max(0, Math.Min(100,
                        int.Parse(match.Groups[1].Value)));
                    UpdateTransferProgress(percent, operation + " " + percent + "%");
                }
            };

            using (var process = new Process { StartInfo = startInfo })
            {
                process.OutputDataReceived += (sender, e) => receive(e.Data);
                process.ErrorDataReceived += (sender, e) => receive(e.Data);
                process.Start();
                process.BeginOutputReadLine();
                process.BeginErrorReadLine();
                bool exited = await Task.Run(() => process.WaitForExit(TransferTimeoutMs));
                if (!exited)
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("文件传输超过 30 分钟，已停止。");
                }
                process.WaitForExit();
                string combined;
                lock (outputLock)
                    combined = output.ToString();
                if (!string.IsNullOrWhiteSpace(combined))
                    AppendLog(CleanOutput(combined));
                return new CommandResult { ExitCode = process.ExitCode, Output = combined };
            }
        }

        private void UpdateTransferProgress(int percent, string message)
        {
            Action update = () =>
            {
                transferProgress.Value = Math.Max(0, Math.Min(100, percent));
                fileStatusLabel.Text = message;
            };
            try
            {
                if (transferProgress.InvokeRequired)
                    transferProgress.BeginInvoke(update);
                else
                    update();
            }
            catch (InvalidOperationException) { }
        }

        private static string NormalizeRemotePath(string path)
        {
            string value = (path ?? "").Trim().Replace('\\', '/');
            if (value.Length == 0)
                return "/sdcard";
            if (!value.StartsWith("/", StringComparison.Ordinal))
                value = "/" + value;
            var parts = new Stack<string>();
            foreach (string part in value.Split('/'))
            {
                if (part.Length == 0 || part == ".")
                    continue;
                if (part == "..")
                {
                    if (parts.Count > 0)
                        parts.Pop();
                }
                else
                {
                    parts.Push(part);
                }
            }
            return "/" + string.Join("/", parts.Reverse().ToArray());
        }

        private static string CombineRemotePath(string path, string name)
        {
            return NormalizeRemotePath((path ?? "/sdcard").TrimEnd('/') + "/" + name);
        }

        private static string GetParentRemotePath(string path)
        {
            string value = NormalizeRemotePath(path);
            if (value == "/")
                return "/";
            int slash = value.LastIndexOf('/');
            return slash <= 0 ? "/" : value.Substring(0, slash);
        }

        private static string QuoteShellPath(string value)
        {
            return "'" + (value ?? "").Replace("'", "'\\''") + "'";
        }

        private static string QuoteWindowsArgument(string value)
        {
            string text = value ?? "";
            var result = new StringBuilder();
            result.Append('"');
            int backslashes = 0;
            foreach (char c in text)
            {
                if (c == '\\')
                {
                    backslashes++;
                    continue;
                }
                if (c == '"')
                {
                    result.Append('\\', backslashes * 2 + 1);
                    result.Append('"');
                    backslashes = 0;
                    continue;
                }
                result.Append('\\', backslashes);
                backslashes = 0;
                result.Append(c);
            }
            result.Append('\\', backslashes * 2);
            result.Append('"');
            return result.ToString();
        }

        private static string FormatFileSize(long size)
        {
            if (size < 1024)
                return size + " B";
            double value = size;
            string[] units = { "KB", "MB", "GB", "TB" };
            foreach (string unit in units)
            {
                value /= 1024.0;
                if (value < 1024.0 || unit == units[units.Length - 1])
                    return value.ToString("0.0") + " " + unit;
            }
            return size + " B";
        }

        private async Task<CommandResult> RunProcessAsync(string fileName, string arguments,
            int timeoutMs, bool logCommand = false)
        {
            if (logCommand)
                AppendLog("> " + Path.GetFileName(fileName) + " " + arguments);
            var startInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = runtimePath,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            using (var process = new Process { StartInfo = startInfo })
            {
                process.Start();
                Task<string> output = process.StandardOutput.ReadToEndAsync();
                Task<string> error = process.StandardError.ReadToEndAsync();
                bool exited = await Task.Run(() => process.WaitForExit(timeoutMs));
                if (!exited)
                {
                    try { process.Kill(); } catch { }
                    throw new TimeoutException("命令执行超时，请检查设备连接后重试。");
                }
                await Task.WhenAll(output, error);
                string combined = output.Result + "\r\n" + error.Result;
                if (logCommand)
                    AppendLog(CleanOutput(combined));
                return new CommandResult
                {
                    ExitCode = process.ExitCode,
                    Output = combined
                };
            }
        }

        private static string CleanOutput(string output)
        {
            string text = (output ?? "").Trim();
            return text.Length > 800 ? text.Substring(0, 800) + "…" : text;
        }

        private static string QuoteArgument(string value)
        {
            return "\"" + value.Replace("\"", "\\\"") + "\"";
        }

        private static string LogPath()
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AndroidRemote", "scrcpy.log");
        }

        private void OpenUrl(string url)
        {
            if (string.IsNullOrWhiteSpace(url))
                return;
            try
            {
                Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
                AppendLog("已打开链接：" + url);
            }
            catch (Exception ex)
            {
                AppendLog("打开链接失败：" + ex.Message);
                MessageBox.Show(this, "无法打开链接：\r\n" + url + "\r\n\r\n" + ex.Message,
                    "打开链接", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private enum StatusKind { Ready, Busy, Neutral, Error }

        private void SetStatus(string text, StatusKind kind)
        {
            statusLabel.Text = text;
            statusLabel.ForeColor = kind == StatusKind.Ready ? Theme.Green
                : kind == StatusKind.Error ? Theme.Red
                : kind == StatusKind.Busy ? Color.FromArgb(0, 90, 158) : SystemColors.ControlDarkDark;
            UpdateMirrorState();
        }

        private void UpdateButtonStates()
        {
            DeviceInfo selected = GetSelectedDevice();
            openButton.Enabled = !busy && selected != null && selected.IsOnline;
            connectButton.Enabled = !busy;
            refreshButton.Enabled = !busy;
            tcpipButton.Enabled = !busy && selected != null && selected.IsOnline && !selected.IsWireless;
            disconnectButton.Enabled = !busy &&
                (devices.Any(d => d.IsOnline && d.IsWireless) || !string.IsNullOrWhiteSpace(hostBox.Text));
            UpdateFileManagerSelection();
            RenderMirrorDevices();
            RenderActiveMirrors();
            UpdateAppButtons();
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
        }

        private void SetBusy(bool value)
        {
            busy = value;
            UpdateButtonStates();
        }

        [DllImport("user32.dll")]
        private static extern bool ShowWindow(IntPtr handle, int command);
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr handle);
    }
}
