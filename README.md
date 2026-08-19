# Codex Wallpaper

一个轻量的 Windows 11 原生托盘应用，为 Codex 桌面端提供 PNG 静态壁纸和 MP4 动态壁纸。

程序不会修改、注入或替换 Codex 的任何文件。它在运行时创建独立壁纸窗口，并通过公开的 Win32 API 调整 Codex 顶层窗口透明度；退出或异常终止时会恢复原始窗口状态。

## 预览

![Codex Wallpaper 预览](assets/preview.png)

## 功能

- PNG 和 MP4 壁纸
- 覆盖、完整显示、拉伸三种填充方式
- 65%–95% Codex 不透明度
- MP4 静音、循环、非前台暂停
- 同时跟随多个 Codex 窗口和多显示器
- 托盘控制、开机启动和设置持久化
- 设置与托盘控制器可以退出，壁纸由无窗口后台宿主继续维持
- 独立 watchdog 负责崩溃恢复
- 不包含 Electron、Chromium、Node.js 或 WebView

## 使用

1. 安装并启动 Codex Wallpaper。
2. 选择 `.png` 或 `.mp4` 文件。
3. 调整透明度和填充方式，然后点击“应用设置”。
4. 关闭设置窗口后程序继续在托盘运行。

“立即恢复 Codex”会临时移除所有壁纸和透明度。再次从托盘选择“重新应用壁纸”即可恢复。

托盘中的“退出控制界面（壁纸继续）”只关闭设置和托盘，后台宿主仍会维持 PNG/MP4 壁纸；再次运行 `CodexWallpaper.exe` 即可重新打开控制界面。“完全停止壁纸并退出”才会先恢复 Codex，再结束所有后台进程。由于 Windows 会在所属进程结束时销毁壁纸窗口，因此持续显示壁纸时任务管理器中会保留一个低资源后台宿主进程。

## 构建

支持 Windows 11 x64，需要 PowerShell 和网络连接。构建脚本会把固定版本工具下载到 `.tools`，不会安装系统级 SDK。

```powershell
# 测试并生成便携单文件 EXE
.\scripts\build.ps1

# 同时生成按用户安装的 NSIS 安装包
.\scripts\build.ps1 -Installer
```

工具版本和 SHA-512 校验值固定在 `scripts/bootstrap-tools.ps1`。应用目标框架为 .NET 8，发布模式为 framework-dependent single-file；目标电脑需要 Microsoft .NET 8 Desktop Runtime x64。

## 数据与安全边界

应用只写入：

- `%LOCALAPPDATA%\CodexWallpaper`：配置、恢复记录和最多 7 天日志
- `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`：仅在用户启用开机启动时

媒体文件只保留原始绝对路径，不复制内容。日志不记录媒体内容。Codex 安装目录和 Codex 用户数据目录始终只读。

未签名安装包可能触发 Windows SmartScreen 提示。MP4 解码能力由 Windows Media Foundation 决定，建议使用 H.264/AAC 编码。

## 测试

```powershell
$env:DOTNET_CLI_HOME = (Resolve-Path .\.tools).Path
.\.tools\dotnet\dotnet.exe test .\CodexWallpaper.sln
```

本项目针对 Windows 商店版 Codex 的包族 `OpenAI.Codex_2p2nqsd0c76g0`。如果未来应用包身份改变，程序会安全地停止绑定，而不会匹配名称相似的其他窗口。
