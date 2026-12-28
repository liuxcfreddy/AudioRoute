# AudioRoute

> 开源的 Windows 11 音频控制台：把「每个应用从哪个设备播放」「Windows 当前默认输出」「总体输出音量 / 麦克风输入音量」和「系统默认麦克风」收进一个主窗口和一个右下角快控小窗里。

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)

- **仓库**：<https://gitee.com/liuxcfreddy/audio-route>（GitHub 镜像：<https://github.com/liuxcfreddy/AudioRoute>）
- **官网**：<https://liuxcfreddy.github.io/AudioRoute/>（GitHub Pages 托管，下载包仍从 Gitee Releases 分发）
- **当前版本**：v0.4.1（2026-12-27）· 变更见 [CHANGELOG.md](CHANGELOG.md) · 发行说明见 [docs/releases/v0.4.1.md](docs/releases/v0.4.1.md)
- **下载**：[Gitee Releases](https://gitee.com/liuxcfreddy/audio-route/releases) 提供 **安装版（`AudioRoute-0.4.1-x64.msi`）** 与 **便携版（`AudioRoute-0.4.1-win-x64-portable.zip`）** 两个功能相同的版本
- **许可**：MIT · 本地优先，无登录、无遥测、无广告；仅手动检查/下载更新时访问 Gitee

---

## 界面预览

| 主窗口 · 播放路由 | 快控小窗 · 播放 |
| --- | --- |
| ![播放路由](docs/screenshots/main-playback.png) | ![快控小窗播放](docs/screenshots/flyout-playback.png) |

| 主窗口 · 麦克风 | 主窗口 · 设备管理 |
| --- | --- |
| ![麦克风](docs/screenshots/main-microphone.png) | ![设备管理](docs/screenshots/main-devices.png) |

| 主窗口 · 诊断 | 快控小窗 · 麦克风 |
| --- | --- |
| ![诊断](docs/screenshots/main-diagnostics.png) | ![快控小窗麦克风](docs/screenshots/flyout-microphone.png) |

| 快控小窗 · 选择输出设备（顶部「系统默认」选项） |
| --- |
| ![快控小窗设备选择](docs/screenshots/flyout-picker.png) |

> 截图源文件都保存在仓库的 [`docs/screenshots/`](docs/screenshots/) 目录中。Gitee 渲染 README 时会把仓库内图片请求重定向到图片 CDN 域名 `raw.giteeusercontent.com`；如果上图未显示，通常是当前网络无法访问该域名（README 路径本身无误）——克隆仓库后在本地查看 Markdown 即可正常显示，或换用可访问该域名的网络/代理。

---

## 功能特性

### 按应用播放路由

- 自动发现当前有音频会话的应用（图标、实时电平、音量、静音）和可用播放设备。
- 在矩阵里点击「设为主输出」，通过 Windows 按应用端点策略（与系统「音量合成器」同源）把该应用定向到所选设备；应用重启后仍生效。
- 每应用音量滑杆 / 静音 / 实时回环电平，与 Windows 会话状态同步。
- 目标设备断开时按设置回退到系统默认输出并标记「已回退」；设备恢复后自动重新应用。
- 部分应用不会迁移已经打开的音频流（如测试程序 LoopbackTone），界面会如实显示「重开生效」，并在下一次打开声音时应用新输出。

### 全局默认输出切换

- 一键切换 Windows 默认输出设备：同时设置「默认输出（eConsole）」「默认多媒体输出（eMultimedia）」「默认通信输出（eCommunications）」并逐角色回读校验。
- 四个入口：
  1. 主窗口「播放路由」页顶部「系统默认输出」设备条；
  2. 快控小窗「播放」页签顶部默认输出卡片（点击打开窗口内设备选择覆盖层）；
  3. 「设备管理」页在线播放设备的「设为默认」按钮；
  4. 托盘右键菜单「系统默认输出」分组（当前默认带勾选）。
- 跟随系统默认输出的应用立即改用新设备；已单独指定按应用路由的应用不受影响。

### 每应用「系统默认」输出选项

- 主窗口播放矩阵在音源列右侧固定一列「系统默认」：跟随默认的应用高亮「✓ 系统默认」，已指定专用输出的应用显示「＋ 设为系统默认」，点一下即清除专用路由并恢复跟随 Windows 默认输出。
- 快控小窗点应用行的输出按钮打开设备选择覆盖层，顶部第一项固定为「系统默认」（当前生效时高亮 + ✓，并显示当前默认设备）；设备行里的「默认设备」徽标表示把该应用**固定**到当前默认设备，而不是跟随。

### 总体输出音量与默认麦克风输入音量

- **总体输出音量**：主窗口播放页顶部卡片与快控小窗播放页签卡片内各有一条 `静音按钮 + 0–100 滑杆 + 百分比`，控制当前默认输出设备的主音量（等同于系统音量合成器里的输出设备主音量）。
- **默认麦克风输入音量**：主窗口麦克风页与快控小窗麦克风页签各有一条输入音量滑杆 + 静音按钮 + 百分比，控制当前默认麦克风的端点音量/静音。
- 通过 Windows Core Audio 的 `IAudioEndpointVolume` 读写；用键盘音量键、Windows 音量合成器或系统设置从外部改变后，界面在 1–2 秒内自动同步；切换默认输出/默认麦克风后滑杆自动对应新设备。
- 不支持的设备（部分由驱动独占音量的蓝牙免提等）会禁用控件并显示「不可用」，不会崩溃。

### 麦克风（全局默认输入）

- 列出采集设备及在线/已断开状态，标出当前 Windows「默认输入」与「默认通信输入」。
- 点击设备（主窗口或快控小窗）→ 同时设为 Windows 默认输入与默认通信输入 → 回读校验 → 更新界面。
- 监听系统默认设备事件：在 Windows 设置里修改默认麦克风或接入新耳麦被系统设为默认时，界面自动同步。
- 接口不可用时降级为提示 + 打开 Windows 声音设置。

### 托盘与快控小窗

- 自封装 `Shell_NotifyIcon` + 原生 Win32 弹出菜单，无第三方托盘库依赖。
- 左键托盘图标弹出工作区右下角快控小窗；失焦约 240 ms 内自动收回；支持 `Esc`、页签切换、设备选择覆盖层、应用音量/静音、默认输出/麦克风切换与总体音量控制。
- 正常启动显示配置主窗口；`--autostart` 仅驻留托盘；关闭主窗口隐藏到托盘；单实例，再次启动会唤回已有主窗口。

### 设置、诊断与数据

- 开机自启（当前用户 `Run` 键，指向 exe + `--autostart`）、主输出断开自动回退开关、日志级别。
- **检查更新（v0.4.1）**：设置页可手动检查 Gitee Releases 最新版本；发现新版本时展示发行说明并按当前版本类型下载更新包——安装版下载 MSI、启动安装程序（UAC）并退出当前进程；便携版下载 ZIP 并提示退出后解压覆盖。下载显示进度、可取消；不后台自动检查、不自动安装、不上传数据。
- 诊断页：接口能力状态、当前默认输出（三角色一致性提示）、当前默认麦克风、最近 50 条事件、导出脱敏诊断包 ZIP、重新应用当前路由、还原所有系统修改。
- 首次启动引导卡片；配置原子写入、3 份备份轮转、损坏自动回退并隔离坏文件。
- 隐藏/显示设备（只影响 AudioRoute 显示，不改 Windows 设备）。

> **规划中（P1）**：播放追加发送（一个应用同时输出多个设备）、场景/预设、设备别名、全局静音/暂停、麦克风电平测试、默认输出全局快捷键。详见 [路线图](docs/roadmap.md)。

---

## 快速开始

系统要求：**Windows 11 24H2（build 26100）及以上、x64**。程序运行时不需要驱动、WDK、VB-CABLE、虚拟声卡或单独的 .NET 运行时。

### 两个发行版本：安装版与便携版

自 v0.4.0 起同时提供两个功能完全相同的版本（发布文件见 Gitee [Releases](https://gitee.com/liuxcfreddy/audio-route/releases) 页面，或运行 `tools\scripts\package.ps1` 在本地 `dist\release\` 生成）：

| 版本 | 文件 | 特点 |
| --- | --- | --- |
| **安装版（MSI）** | `AudioRoute-0.4.1-x64.msi` | Windows Installer 标准安装流程：中文安装向导（欢迎 → 许可协议 → 安装目录 → 确认安装 → 完成）；默认安装到 `C:\Program Files\AudioRoute\`；在开始菜单创建带正确彩色图标的「AudioRoute」快捷方式；在「设置 → 应用 → 已安装的应用」注册（支持修复与卸载）；可从向导最后一页直接启动。需要管理员权限（UAC）；支持同 UpgradeCode 的 MSI 升级安装。 |
| **便携版（ZIP）** | `AudioRoute-0.4.1-win-x64-portable.zip` | 免安装绿色版：解压后双击 `AudioRoute\AudioRoute.exe` 即可运行，无需管理员权限，不写开始菜单/注册表，不随系统卸载列表出现。 |

- 两个版本功能完全相同，共用同一套 `%LOCALAPPDATA%\AudioRoute` 配置（不要同时运行两份）；无论哪个版本，程序本身都以普通用户权限运行。
- 安装包与可执行文件目前**未做代码签名**，Windows 可能显示「未知发布者」或 SmartScreen 提示；可使用随发布提供的 `SHA256SUMS.txt` 校验文件完整性（`Get-FileHash <文件> -Algorithm SHA256`）。
- 安装版的卸载入口：Windows「设置 → 应用 → 已安装的应用 → AudioRoute → 卸载」，或重新运行 MSI 选择删除。卸载会移除程序目录与开始菜单快捷方式，但**保留** `%LOCALAPPDATA%\AudioRoute` 中的个人规则与日志。
- 更新：设置页「检查更新」会从 Gitee Releases 获取最新版本；安装版下载 MSI 后启动安装程序（UAC）并退出当前进程，便携版下载 ZIP 到 `%LOCALAPPDATA%\AudioRoute\updates\` 并提示退出后解压覆盖。不后台自动检查、不自动安装。
- 安装版在安装时写入所有用户的开始菜单快捷方式（`%ProgramData%\Microsoft\Windows\Start Menu\Programs\AudioRoute\AudioRoute.lnk`）；开机自启仍然由程序在「设置」里开关（写入当前用户 `Run` 项）。若此前用便携版开启过开机自启，安装版运行后请重新开关一次自启，让自启路径指向安装目录。

### 从源码构建与打包

构建只需要 **.NET 10 SDK**（x64）；生成 MSI 时 WiX Toolset v6 会作为 NuGet 包自动还原，不需要单独安装 WiX。项目自带 PowerShell 5.1 脚本，会自动寻找 `%USERPROFILE%\.dotnet` 下的用户级 SDK 安装：

| 脚本 | 作用 |
| --- | --- |
| `tools\scripts\bootstrap.ps1` | 检查 .NET 10 SDK，缺失时打印用户级安装指引 |
| `tools\scripts\build.ps1` | `dotnet build AudioRoute.sln -c Debug` |
| `tools\scripts\test.ps1` | 运行 xUnit 单元测试 |
| `tools\scripts\run.ps1` | 开发运行（支持 `-Autostart` / `-Page microphone` / `-ShowFlyout` / `-ExitOnly`） |
| `tools\scripts\publish.ps1` | 自包含发布到 `dist\AudioRoute\`（win-x64） |
| `tools\scripts\package.ps1` | 一键产出 **便携版 ZIP + 安装版 MSI**（`dist\release\`）以及 `RELEASE_NOTES`、`SHA256SUMS.txt` |
| `tools\scripts\release-gitee.ps1` | 通过 Gitee API 创建 Release 并上传 `dist\release\` 中的资产（自动读取 Windows 凭据管理器中的令牌，或 `GITEE_TOKEN` / `-Token`） |
| `tools\scripts\set-gitee-token.ps1` | 将 Gitee API 令牌保存到 Windows 凭据管理器（当前用户，DPAPI 加密；`-Remove` 删除），不写入 git 配置或仓库 |
| `tools\scripts\clean.ps1` | 清理 `dist\`、`artifacts\`（不动用户配置） |
| `tools\scripts\make-icon.ps1` | 生成多尺寸 `Assets\app.ico` |

```powershell
# 在仓库根目录执行：测试 -> 发布便携版 -> 构建 MSI -> 打包与校验
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\package.ps1

# 产物在 dist\release\：
#   AudioRoute-0.4.1-x64.msi
#   AudioRoute-0.4.1-win-x64-portable.zip
#   RELEASE_NOTES-v0.4.1.md
#   SHA256SUMS.txt

# 仅生成自包含便携目录（开发/调试）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\publish.ps1
.\dist\AudioRoute\AudioRoute.exe
```

也可以直接用 `dotnet` 构建应用与安装包：

```powershell
dotnet build AudioRoute.sln -c Debug
dotnet test AudioRoute.sln -c Debug
dotnet build installer\AudioRoute.Installer\AudioRoute.Installer.wixproj -c Release   # 需要先 publish 到 dist\AudioRoute
```

使用体验：
- 首次启动会显示欢迎引导卡片，可勾选开机自启。
- 托盘左键：快控小窗；托盘右键：打开控制台 / 系统默认输出 / 开机自启 / 退出。
- 收起主窗口（X）只是隐藏到托盘；托盘菜单「退出 AudioRoute」才真正退出。
- 配置与日志保存在 `%LOCALAPPDATA%\AudioRoute\`（可用环境变量 `AUDIOROUTE_DATA_DIR` 指向其他目录）。

### 让应用统一跟随系统默认输出

1. 主窗口 → 播放路由：在应用行找到「系统默认」列，点击「设为系统默认」；
2. 或快控小窗 → 点应用行的输出按钮 → 选择设备选择覆盖层顶部的「系统默认」。

之后切换顶部「系统默认输出」设备条或快控小窗默认输出卡片，这些应用会一起改用新设备。

### 还原与卸载

- 退出程序**不会撤销**已保存的按应用播放策略，也不还原默认输出、默认麦克风与系统音量（它们都是 Windows 自身的设置）。
- 只恢复按应用输出：在应用行选择「系统默认」，或「诊断 → 还原所有系统修改」（清空 AudioRoute 的播放规则与 Windows 中按应用保存的输出覆盖，不改默认输出/默认麦克风/音量）。
- 彻底移除：
  - **安装版**：在「设置 → 应用 → 已安装的应用」卸载 AudioRoute（或重新运行 MSI 选择删除），再按需删除 `%LOCALAPPDATA%\AudioRoute`（如已开启开机自启，卸载前先在程序「设置」里关闭）；
  - **便携版**：退出程序 → 在「设置」关闭开机自启 → 删除解压目录与 `%LOCALAPPDATA%\AudioRoute`。

---

## 工作原理

- **单进程 WPF 应用**（C# / .NET 10）：UI、路由状态机、配置与日志同在一个进程；没有后台服务、没有驱动、没有虚拟声卡、不注入其他进程。
- **按应用播放端点**：调用 Windows 内部接口 `Windows.Media.Internal.AudioPolicyConfig`（`IAudioPolicyConfigFactory`），按进程设置/清除 `eRender` 的默认端点（`eConsole` + `eMultimedia`）；端点 ID 需打包为 `\\?\SWD#MMDEVAPI#<id>#{e6327cad-dcec-4949-ae8a-991e976a79d2}`。该接口未公开，Windows 大版本更新后可能失效；失效时程序降级为只读矩阵并指引使用系统音量合成器。
- **默认输出与默认麦克风切换**：通过 `IPolicyConfig::SetDefaultEndpoint` 设置默认设备，并用 `GetDefaultAudioEndpoint` 回读校验。全局切换默认输出时一次设置 `eRender` 的三个角色；切换麦克风时设置 `eCapture` 的默认输入与默认通信输入。
- **总体输出 / 麦克风输入音量**：通过公开的 Core Audio `IAudioEndpointVolume`（`MasterVolumeLevelScalar` / `Mute`）读写当前默认输出与默认麦克风的端点音量。
- **音频会话与电平**：使用 [NAudio](https://github.com/naudio/NAudio) 3.4 的 `MMDeviceEnumerator`、`AudioSessionManager`、`SimpleAudioVolume`、`AudioMeterInformation` 与设备通知客户端。
- **安全与隐私**：不录音、不保存音频、无遥测；日志与诊断包对用户名路径脱敏；只修改用户主动操作的系统设置（按应用输出、默认设备、端点音量）。仅当用户在设置页点击「检查更新」或下载更新包时才访问 Gitee API/下载地址（不携带 Token、不上传本机信息）。
- **检查更新**：使用公开 Gitee v5 API `GET /repos/liuxcfreddy/audio-route/releases/latest` 解析最新稳定版本号（支持 `v` 前缀与预发布后缀），与程序集版本比较；按安装版/便携版匹配 `AudioRoute-<ver>-x64.msi` 或 `AudioRoute-<ver>-win-x64-portable.zip`。安装版通过 HKLM Uninstall 的 `InstallLocation` 与当前程序目录匹配来识别；下载文件保存到 `%LOCALAPPDATA%\AudioRoute\updates\`，不校验签名（项目暂未签名）。
- **分发与安装**：便携版为自包含 ZIP；安装版使用 [WiX Toolset v6](https://wixtoolset.org/) 构建的 **Windows Installer（MSI）** 包：`perMachine` + `x64`、安装到 `Program Files\AudioRoute`、中文标准安装向导（`WixUI_InstallDir`）、带显式彩色图标的开始菜单快捷方式、ARP 卸载/修复入口与图标、`MajorUpgrade` 升级与 `ARPINSTALLLOCATION`。两个版本共用同一份自包含发布目录 `dist\AudioRoute\`。

详细设计、数据流与线程模型见 [技术架构](docs/architecture.md)。

---

## 验证与质量

- **构建**：`dotnet build AudioRoute.sln` 0 警告 / 0 错误。
- **单元测试**：`dotnet test` **57 通过 / 0 失败**（快控状态机 10、配置原子写/备份/恢复/归一化 13、格式化/端点打包/默认输出切换排序 13、诊断包脱敏 1、检查更新 20）。
- **探针工具**：`tools\PolicyProbe` 可在真实系统上验证：按应用端点（`app-output`）、默认输出三角色（`default-output`）、默认麦克风（`default-mic`）、端点音量/静音（`endpoint-volume`）、会话快照（`snapshot`）、回环 RMS（`capture`）、会话音量与静音（`session-volume`）；`tools\LoopbackTone` 用于生成测试音。
- **真实设备端到端验证**（发布版 + UI Automation + 回环采集/接口回读）：
  - 把 Edge 定向到 Q27G2SD：旧设备回环归零、新设备回环正常；清除路由或设为「系统默认」后恢复跟随默认；
  - 在 Q27G2SD / JBL PS3300 / XIBERIA K03S 之间切换默认输出：三个角色回读一致；主窗口设备条、快控小窗覆盖层、设备管理页与托盘共用命令均生效；
  - 主窗口与快控小窗的总体输出音量、麦克风输入音量滑杆与静音按钮：独立探针回读数值与静音状态一致；外部修改音量后界面自动同步；
  - 设置页「检查更新」：实测查询 Gitee 最新发布（v0.4.0）并比较版本；模拟旧版本时发现新版本、展示发行说明并下载便携 ZIP，SHA-256 与 `SHA256SUMS.txt` 一致，取消下载会清理临时文件；
  - 安装版 MSI：安装/升级/卸载、开始菜单与任务栏图标、ARP 图标与 `InstallLocation`、开机自启路径；
  - 快控小窗定位、失焦收回、覆盖层、页签、单实例、关闭到托盘、诊断包脱敏、配置损坏回退等。

逐项验收结果、测试环境与未覆盖项见 [测试与验收](docs/testing.md)。

---

## 已知限制

- **系统版本**：仅支持 Windows 11 x64（24H2+）；不提供 ARM64 版本，不支持多用户同时会话。
- **未公开接口的兼容性**：按应用端点与默认设备切换依赖 Windows 未公开接口；Windows 重大更新后可能失效，程序会降级为手动指引（打开系统音量合成器 / 声音设置）。
- **应用已有音频流**：部分应用不会立即迁移已打开的音频流，需要重新打开声音或重启应用（界面会显示「重开生效」）。
- **默认输出角色差异**：Windows 11 设置/快捷设置通常只修改默认输出与默认多媒体输出，默认通信输出可能保留旧设备；AudioRoute 的全局切换会统一三者，诊断页会在不一致时提示。
- **按应用路由粒度**：以应用（exe）为单位，不拆分同一应用的多个窗口；使用独占模式（WASAPI Exclusive / ASIO）或自带输出选择的应用可能不受系统策略影响。
- **端点音量支持范围**：部分蓝牙免提或专用采集设备不暴露端点音量控制，此时滑杆禁用并显示「不可用」。
- **验证覆盖**：界面在单显示器 2560×1440 @125% 下验证；多显示器混合 DPI、物理热插拔回退、8 小时以上长稳未在发布前全部覆盖。托盘原生右键菜单的弹出/点击未自动化（其调用的切换命令已在其他入口验证）。
- **检查更新**：仅支持从 Gitee Releases 获取最新正式版；未登录 API 有每小时约 60 次的频率限制；更新包未做代码签名校验，请核对发布页的 `SHA256SUMS.txt`；不提供增量更新或后台自动更新。
- **退出与还原**：退出不撤销按应用路由、默认设备与音量设置，原因与还原方式见上文「还原与卸载」。

---

## 参与贡献

欢迎提交 Issue、改进文档、修复 Bug 或实现新功能：

- 阅读 [CONTRIBUTING.md](CONTRIBUTING.md)（开发环境、代码约定、测试要求、提交 PR 流程）；
- 在 [Gitee Issues](https://gitee.com/liuxcfreddy/audio-route/issues) 反馈问题或建议；
- 提交前请运行 `tools\scripts\test.ps1` 并说明验证环境与结果。

## 许可证

本项目以 [MIT License](LICENSE) 开源。第三方组件及其许可见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。

> 说明：AudioRoute 使用到的部分 Windows 系统接口未公开，相关实现为社区常见做法；请在符合当地法律法规与软件许可的前提下使用。

---

## 文档

| 文档 | 内容 |
| --- | --- |
| [产品与交互设计](docs/product.md) | 功能范围、默认输出/系统默认选项/音量交互、快控小窗、主窗口、状态与降级、验收标准（32 条） |
| [技术架构](docs/architecture.md) | 单进程 .NET 10 架构、播放路由、默认设备切换、端点音量、数据流、可靠性与安全 |
| [开发指南](docs/development.md) | 仓库结构、命名与编码约定、运行时文件、构建/测试/发布脚本、依赖与探针工具 |
| [路线图与风险](docs/roadmap.md) | 里程碑与完成情况、风险清单与应对、执行复盘、后续计划 |
| [测试与验收](docs/testing.md) | 单元测试、探针工具、逐项验收结果、安装版/便携版验证与已知未覆盖项 |
| [v0.4.1 发行说明](docs/releases/v0.4.1.md) | 图标修复、检查更新用法、下载与校验说明（历史版本：[v0.4.0](docs/releases/v0.4.0.md)） |
| [文档索引](docs/README.md) | 全部文档入口 |

---

## 项目结构

```text
Audio-Routing/
├─ README.md · LICENSE · CONTRIBUTING.md · CHANGELOG.md · THIRD_PARTY_NOTICES.txt
├─ AudioRoute.sln · Directory.Build.props · Directory.Packages.props · global.json
├─ .editorconfig · .gitignore · .gitattributes
├─ docs/                       产品、架构、开发指南、路线图、测试、发行说明与截图
├─ installer/AudioRoute.Installer/  WiX v6 安装版工程（Package.wxs、License.rtf、wixproj）
├─ src/AudioRoute.App/         正式应用（WPF，单进程 .NET 10）
│  ├─ Core/                    AudioRouteController（唯一权威状态与命令入口）、AppVersion
│  ├─ Models/                  配置、运行时快照、显示格式化与切换排序
│  ├─ Audio/                   CoreAudioService（设备/会话/电平/端点音量/通知）
│  ├─ Routing/                 PolicyAdapter、DefaultDeviceAdapter
│  ├─ Interop/                 AudioPolicyConfig、PolicyConfigClient、HSTRING 等
│  ├─ Storage/                 原子写入、配置存储、路径
│  ├─ Shell/                   主窗口、快控小窗、托盘、单实例、自启
│  ├─ Views/                   播放路由、麦克风、设备管理、设置、诊断
│  ├─ Updates/                 GiteeReleases 客户端、版本比较与更新服务
│  ├─ Controls/ · Themes/      Fluent 深色样式与自绘控件
│  └─ Diagnostics/             日志、事件环、诊断包导出
├─ tests/AudioRoute.Tests/     xUnit 单元测试（57 个）
├─ tools/PolicyProbe/          系统接口探针（路由、默认设备、端点音量、回环测量）
├─ tools/LoopbackTone/         测试音发生器
└─ tools/scripts/              bootstrap / build / test / run / publish / package / release-gitee / set-gitee-token / clean / make-icon
```

`dist/` 与 `artifacts/` 为构建/发布产物，不纳入版本控制。`dist\release\` 为 `package.ps1` 产出的发行资产（MSI、便携 ZIP、校验文件）。

---

## English

**AudioRoute** is an open-source Windows 11 audio control panel built with C# / .NET 10 / WPF. It gives you one place — a main window plus a compact tray flyout — to:

- route each application's playback to a chosen output device;
- switch the Windows default playback device globally (console + multimedia + communications roles);
- set any app back to **System default** so it follows the Windows default output again;
- control the master volume of the current default output and the input volume of the current default microphone;
- switch the Windows default microphone (console + communications).

It runs locally with no drivers, no virtual audio cables, no telemetry and no background network access; the only network requests happen when you explicitly click "Check for updates" (Gitee Releases) or download an update package. The UI is currently Simplified Chinese.

**Website**: <https://liuxcfreddy.github.io/AudioRoute/>

**Downloads** (v0.4.1, on the Gitee Releases page):

- `AudioRoute-0.4.1-x64.msi` — standard Windows Installer package (per-machine, installs to `Program Files\AudioRoute`, Start Menu shortcut with the app icon, Apps & Features entry; UAC required).
- `AudioRoute-0.4.1-win-x64-portable.zip` — portable edition, just unzip and run `AudioRoute\AudioRoute.exe` (no admin required).

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\package.ps1   # builds portable ZIP + MSI into dist\release
```

Licensed under the [MIT License](LICENSE). Contributions are welcome — see [CONTRIBUTING.md](CONTRIBUTING.md) (in Chinese) and the [documentation index](docs/README.md).
