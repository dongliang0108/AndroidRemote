# Android 远程控制（AndroidRemote）

一款基于 [scrcpy](https://github.com/Genymobile/scrcpy) 的 Windows 图形化远程控制工具。
将 scrcpy、ADB 及全部运行依赖内嵌进**单个 exe**，双击即用，无需安装、无需配置环境变量。

支持多设备投屏、局域网扫描、USB / 无线一键切换、录屏、设备信息、双向剪贴板、Android 文件传输与 APK 管理。

- 内嵌运行时：**scrcpy 3.3.4**
- 平台：Windows x64（.NET Framework 4.0 及以上）
- 形态：单文件绿色程序（约 17 MB）

---

## 目录

- [主要功能](#主要功能)
- [界面与标签页](#界面与标签页)
- [下载与运行](#下载与运行)
- [快速上手](#快速上手)
- [从源码构建](#从源码构建)
- [项目结构](#项目结构)
- [常见问题](#常见问题)
- [赞助作者](#赞助作者)
- [致谢与许可](#致谢与许可)

---

## 主要功能

| 分类 | 说明 |
| --- | --- |
| 屏幕投屏 | 低延迟镜像，支持亮屏 / 息屏 / 全屏 / 置顶启动，可转发音频 |
| 多设备 | 设备列表含历史记录，在线自动置顶；支持同时对多台设备开独立投屏窗口 |
| 连接方式 | USB 调试、无线调试（Android 11+ 随机端口）、一键有线转无线 |
| 局域网扫描 | 自动扫描当前网段指定 ADB 端口，发现可连接设备 |
| 录屏 | 投屏同时录制 MP4，自动保存到「视频\AndroidRemote」，可限制录制时长 |
| 剪贴板 | Windows ↔ Android 双向复制粘贴，Android 9 及更早自动使用兼容模式 |
| 文件管理 | 浏览 `/sdcard`，上传文件 / 整个文件夹，下载文件或文件夹，实时进度 |
| 应用管理 | 查看已安装应用、安装本地 APK、导出 APK（含分包 base + split） |
| 系统托盘 | 关闭主窗口仅隐藏到托盘，投屏不中断；双击托盘图标恢复 |
| 单实例 | 重复启动会自动激活已打开的主窗口 |

---

## 界面与标签页

程序顶部为选项卡布局：

1. **启动投屏** —— 启动参数、设备列表、设备信息与连接操作。
2. **其他参数设置** —— 追加自定义 scrcpy 参数、码率 / 分辨率 / 帧率等。
3. **文件管理** —— 与手机双向传输文件。
4. **设备工具** —— 多设备投屏、局域网扫描、USB / 无线切换。
5. **应用管理** —— 安装 / 导出 APK。
6. **使用帮助** —— 完整图文操作说明。
7. **赞助作者** —— 支持作者持续维护的入口（见下文）。

也可通过顶部菜单「设备 / 帮助」快速跳转。

---

## 下载与运行

### 直接运行

1. 获取 `AndroidRemote.exe`。
2. 双击运行。首次启动会把内嵌的 scrcpy / ADB 解压到本地运行目录（进度窗口结束后进入主界面）。
3. 用数据线连接手机并允许 USB 调试，或在手机上开启无线调试后填写 IP 与端口连接。

> 运行目录位于当前用户的本地应用数据目录，仅在使用对应版本时解压一次。

### 环境要求

- Windows 10 / 11 x64
- .NET Framework 4.0 及以上（Windows 10/11 通常已自带）
- 手机端已开启「开发者选项 → USB 调试」或「无线调试」

---

## 快速上手

### USB 连接

1. 手机进入「设置 → 关于手机」，连续点击版本号 7 次开启开发者选项。
2. 打开「开发者选项 → USB 调试」，用数据线连接电脑。
3. 手机弹窗选择「允许调试」，回到程序点击「刷新设备」。
4. 选中设备后点击「开启投屏」。

### 无线连接（Android 11+）

1. 手机与电脑连接同一 Wi-Fi，打开「开发者选项 → 无线调试」。
2. 首次使用配对码时，可在终端执行 `adb pair 手机IP:配对端口`。
3. 在程序填写无线调试页面显示的 IP 与连接端口，点击「输入 IP 连接设备」。

### 一键有线转无线

先用 USB 连接手机，点击「一键有线转无线」。程序会自动重启 ADB 无线模式、获取手机 Wi-Fi IP 并完成连接。

---

## 从源码构建

构建脚本会把 scrcpy 运行时作为资源嵌入到最终 exe。

### 前置条件

- Windows + 已安装 .NET Framework（提供 `csc.exe`）
- 在**源码目录的上一级**放置运行时目录 `scrcpy-win64-v3.3.4`，需包含：
  `adb.exe`、`AdbWinApi.dll`、`AdbWinUsbApi.dll`、`avcodec-61.dll`、`avformat-61.dll`、
  `avutil-59.dll`、`libusb-1.0.dll`、`scrcpy.exe`、`scrcpy-server`、`SDL2.dll`、`swresample-5.dll`

### 构建命令

在源码目录（含 `build.ps1`）执行：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

指定输出路径：

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -OutputPath 'D:\publish\AndroidRemote.exe'
```

构建成功后，默认在项目根目录生成 `AndroidRemote.exe`（约 17 MB），全部运行依赖已内嵌。

---

## 项目结构

| 文件 | 职责 |
| --- | --- |
| `AndroidRemote.cs` | 程序入口、单实例、运行时解压、主题与内嵌资源 |
| `MainForm.cs` | 主窗体：字段、菜单、托盘、标签页装配、通用控件工厂 |
| `MainForm.Pages.cs` | 各标签页界面构建（含「赞助作者」页与 `SponsorLinks`） |
| `MainForm.Logic.cs` | 业务逻辑：连接、投屏、设备/文件/应用管理、日志 |
| `app.manifest` | 应用清单（DPI 感知等） |
| `build.ps1` | 打包脚本（生成图标、嵌入运行时、调用 csc 编译） |
| `app-logo.png` / `app-logo-transparent.png` | 应用图标源图 |

> 代码风格：目标为 .NET Framework 4.0 / C# 5.0，请勿使用字符串插值、`?.` 等新语法。

---

## 常见问题

- **提示「手机未就绪 / already connected」**：多为残留的失效 TCP 会话。程序会自动断开并重连；若仍失败，请确认手机与本机在同一网络、无线调试仍开启，必要时在手机上重新配对。
- **看不到设备**：确认已允许 USB / 无线调试授权；更换数据线或接口；点击「刷新设备」。
- **投屏卡顿**：在「其他参数设置」中降低码率或分辨率、关闭音频转发。
- **关闭程序后仍在后台**：这是设计行为——主窗口关闭会隐藏到系统托盘，投屏继续运行；需在托盘菜单选择「退出」才会真正结束程序。

---

## 赞助作者

`AndroidRemote` 是一款免费、开源的工具。如果它帮到了你，欢迎通过程序内置的 **「赞助作者」** 标签页支持后续开发与维护。

该页面直接展示 **微信支付 / 支付宝 收款二维码**（图片内嵌在 exe 中），二维码来自源码目录下的
`wxpay.png` 与 `alipay.png`；替换这两个文件后重新打包即可更新收款码。

> 若你正在二次分发或自行构建本仓库，请一并替换二维码图片，并在
> `MainForm.Pages.cs` 的 `SponsorLinks` 数组中把网页占位链接改成你自己的真实地址：
>
> ```csharp
> private static readonly Tuple<string, string>[] SponsorLinks = new[]
> {
>     Tuple.Create("前往赞助主页", "https://example.com/sponsor"),
>     Tuple.Create("GitHub Sponsors", "https://github.com/sponsors/your-username"),
>     Tuple.Create("爱发电", "https://ifdian.net/a/your-username"),
>     Tuple.Create("反馈问题 / 求功能", "https://github.com/your-username/AndroidRemote/issues"),
> };
> ```

---

## 致谢与许可

- 本项目底层依赖优秀的开源项目 [scrcpy](https://github.com/Genymobile/scrcpy)（Apache-2.0），由其提供屏幕镜像与控制能力。
- ADB 来自 Android Platform Tools。

本项目随附的 scrcpy / ADB 二进制文件分别遵循其原始许可证。二次分发时请保留相应版权声明。
