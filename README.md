# AudioRoute（个人自用版）

> 状态：**P0 已实现并完成本机自测**（2026-12-26）。不发行、不登录、不联网、无遥测、无驱动、无虚拟声卡。

AudioRoute 是一个常驻托盘的 Windows 音频控制台：把「每个应用从哪个设备播放」和「系统当前用哪支麦克风」收进一个窗口和一个右下角快控小窗里。

| 主窗口 · 播放路由 | 快控小窗 · 播放 |
| --- | --- |
| ![播放路由](docs/screenshots/main-playback.png) | ![快控小窗播放](docs/screenshots/flyout-playback.png) |

| 主窗口 · 麦克风 | 快控小窗 · 麦克风 |
| --- | --- |
| ![麦克风](docs/screenshots/main-microphone.png) | ![快控小窗麦克风](docs/screenshots/flyout-microphone.png) |

---

## 已实现的功能（P0）

- **播放路由**
  - 自动发现当前有音频会话的应用（含图标、实时电平、音量、静音）和可用播放设备。
  - 矩阵点击「设为主输出」：调用 Windows 按应用端点策略（与系统「音量合成器」同源）把该应用定向到所选播放设备；应用重启后仍生效。
  - 应用正在播放时若当前音频流未立即跟随，会明确显示「重开生效」，并在应用下次打开声音时应用新输出（已实测：Edge 立即生效；LoopbackTone 需重开）。
  - 每应用音量滑杆 / 静音 / 实时回环电平，与 Windows 会话状态同步。
  - 目标设备断开时按设置回退到系统默认输出并标记「已回退」；设备恢复后自动重新应用。
  - 设备管理页可隐藏/显示设备（只影响 AudioRoute 里显示，不改 Windows 设备）。
  - 全部应用搜索、只看已路由筛选。
- **麦克风（全局默认输入）**
  - 列出采集设备及在线/已拔出状态，标出当前 Windows「默认输入」与「默认通信输入」。
  - 点击设备（主窗口或快控小窗）→ 同时设为 Windows 默认输入与默认通信输入 → 回读校验 → 更新界面。
  - 监听系统默认设备事件：在 Windows 设置里改了默认麦克风，界面自动同步。
  - 系统接口不可用时自动降级为提示 + 打开 Windows 声音设置。
- **托盘与快控小窗**
  - 托盘图标（自封装 `Shell_NotifyIcon`，无第三方托盘库），左键弹出右下角小窗，失焦 120 ms 延迟后收回（120 ms 动画）；支持 `Esc`、内部覆盖层设备列表、播放/麦克风页签、单应用音量/静音、一键切换默认麦克风。
  - 正常启动显示配置主窗口；`--autostart` 仅驻留托盘；关闭主窗口隐藏到托盘；单实例，再次启动会激活已有主窗口。
- **设置 / 诊断**
  - 开机自启（写当前用户 `Run` 键，指向当前 exe + `--autostart`）、主输出断开自动回退开关、日志级别（调试/信息/警告）。
  - 能力状态、最近 50 条事件、导出诊断包 ZIP（已脱敏，无音频数据）、还原所有系统修改。
  - 首次启动引导卡片；配置原子写入、备份轮转（3 份）与损坏自动回退。

**P1（未实现，已留扩展点）**：播放追加发送（一个应用同时输出多个设备）、场景/预设、设备别名、全局静音/暂停、麦克风电平测试。

---

## 快速使用

程序已发布为自包含绿色目录（不需要另装 .NET 运行时）：

```text
dist\AudioRoute\AudioRoute.exe
```

- 双击运行：进入配置主窗口（首次会显示引导卡片，可勾选开机自启）。
- 托盘图标左键：右下角快控小窗；右键：打开控制台 / 开机自启 / 退出。
- 日常使用：把 `dist\AudioRoute\` 整个文件夹复制到自己喜欢的位置（如 `D:\Apps\AudioRoute\`）后运行 `AudioRoute.exe`；如果移动了目录，在「设置」里重新开关一次开机自启。
- 退出后**不会撤销**已保存的按应用播放策略（Windows 仍按这些设置播放，行为同系统音量合成器）；要彻底恢复系统默认行为：**诊断 → 还原所有系统修改**（会清除 AudioRoute 的播放规则和 Windows 中按应用保存的输出覆盖；不改默认麦克风）。

开发脚本（PowerShell 5.1 可用，自动寻找 `%USERPROFILE%\.dotnet` 下的 .NET 10 SDK）：

| 脚本 | 作用 |
| --- | --- |
| `tools\scripts\bootstrap.ps1` | 检查 .NET 10 SDK，缺则打印用户级安装指引 |
| `tools\scripts\build.ps1` | `dotnet build AudioRoute.sln -c Debug` |
| `tools\scripts\test.ps1` | 运行 xUnit 单元测试（当前 34 个） |
| `tools\scripts\run.ps1` | 开发运行（可 `-Autostart` / `-Page microphone`） |
| `tools\scripts\publish.ps1` | 自包含发布到 `dist\AudioRoute\`（win-x64，约 133 MB） |
| `tools\scripts\clean.ps1` | 清理 `dist/`、`artifacts/`（不动用户配置） |

运行环境：Windows 11 24H2（build 26100）及以上，x64；本机为 Windows 11 26H2（build 26300.10251）。**不需要**管理员权限运行程序、不需要 WDK/Visual Studio、不需要 VB-CABLE 或任何虚拟声卡。开发机已通过用户级安装装好 .NET SDK 10.0.405（`C:\Users\liuxc\.dotnet`）。

---

## 技术栈（实际使用）

| 层 | 实现 |
| --- | --- |
| 语言 / 运行时 | C# / .NET 10（WPF，`net10.0-windows`，单进程） |
| 界面 | WPF + 自绘 Fluent 深色样式（资源字典；**未使用 WPF-UI**） |
| 托盘 | 自封装 `Shell_NotifyIcon` + 原生 Win32 弹出菜单（**未使用 H.NotifyIcon**） |
| 音频会话 / 电平 / 设备 | NAudio 3.4.0（`MMDeviceEnumerator`、`AudioSessionManager`、`SimpleAudioVolume`、`AudioMeterInformation`、通知客户端） |
| 按应用播放端点 | 自写 C# 薄 COM 互操作：`Windows.Media.Internal.AudioPolicyConfig` / `IAudioPolicyConfigFactory`（x64 vtable 槽位 25/26/27；设备 ID 按 `\\?\SWD#MMDEVAPI#<id>#{e6327cad-...}` 打包） |
| 默认麦克风切换 | 自写 C# COM 互操作：`IPolicyConfig::SetDefaultEndpoint`（每次调用现场创建/释放 COM 客户端，避免跨 STA/MTA 复用 RCW）；`GetDefaultAudioEndpoint` 回读 |
| 数据 | `%LOCALAPPDATA%\AudioRoute\` 下 JSON（`routes.json` / `ui.json`）+ 原子写 + 备份；可用 `AUDIOROUTE_DATA_DIR` 覆盖（测试用） |

---

## 已完成的验证（本机实测）

- `dotnet build AudioRoute.sln`：0 警告 / 0 错误；`dotnet test`：**34 通过 / 0 失败**（Flyout 状态机 10、存储/恢复 13、诊断导出 1、格式化/端点打包 10）。
- **接口探针**（`tools/PolicyProbe`）：
  - 按应用播放端点可用；把测试音进程设为 Q27G2SD 后回读两 role 均为目标，清除后回到跟随系统默认。
  - 默认麦克风切换接口可用；设为当前在线机身麦克风回读成功；尝试设为已拔出蓝牙设备失败且不改变原默认。
- **播放路由端到端**（Edge 播放 520 Hz 测试音，真实应用）：
  - 在 AudioRoute 里把 Microsoft Edge 设为 Q27G2SD → 日志「Microsoft Edge：已定向到 1 - Q27G2SD …」；JBL 回环 RMS -27.4 dBFS → **Q27G2SD 回环 RMS -27.4 dBFS，JBL 0 字节**。
  - 快控小窗设备列表把 Edge 切回 JBL → JBL 恢复 -27.4 dBFS，Q27 为 0。
  - 快控小窗滑杆把 Edge 调到 50% → 会话音量 0.50，JBL 回环 RMS 降到 -33.5 dBFS（约 −6 dB）。
  - 快控小窗静音/取消静音 → 会话 muted=True/False，回环 RMS 0 / -27.4 dBFS。
  - 「清除路由」→ 规则清空，声音立即回到 JBL（Q27 0，JBL -27.4 dBFS）。
  - 退出并重启 AudioRoute → Edge 规则自动重新应用，回环 Q27 持续 -27.4 dBFS。
  - LoopbackTone（进程回环测试音）不重启时旧流不会自动迁移，界面如实显示「重开生效」；重启该程序后新流直接走 Q27（-15.1 dBFS）。
- **快控小窗**：真实托盘/第二实例触发显示在工作区右下角；点击其他窗口后按 120 ms 延迟 + 120 ms 动画收回（日志 `hidden (deactivated)`）；设备选择覆盖层、播客/麦克风页签、麦克风切换均已通过 UI Automation 实测。
- **麦克风**：主窗口与快控小窗点击当前在线机身麦克风 → 回读两 role 成功 → 日志「已把 Windows 默认麦克风设为：机身麦克风…（默认输入与默认通信输入）」；界面自动同步。
- **其他**：隐藏/显示设备持久化；设置中自动回退开关、日志级别（调试/信息）生效；诊断包导出（ZIP 内无用户名、无音频文件）；「还原所有系统修改」清空规则并清除按应用策略；关闭到托盘 + 第二实例唤回主窗口（单实例）；首次引导「先跳过」与发布版「开始使用」写入开机自启（测试后已移除该 Run 项）。
- **托盘空闲占用**（发布版 `--autostart`，无窗口，15 s 采样）：私有内存约 **66 MB**、工作集约 **116 MB**；空闲 CPU 约 **2.5% 单核**。窗口/小窗不可见时暂停 60 ms 电平轮询、对账周期 2 s 且不重建隐藏界面；可见时恢复 1 s 对账与 60 ms 电平读取。

> 完整逐项状态与未覆盖项见 [docs/testing/manual-checklist.md](docs/testing/manual-checklist.md)。

---

## 已知限制 / 尚未在本机覆盖的验证

- **默认麦克风**：本机当前只有一支在线麦克风（机身麦克风；蓝牙耳麦未连接），因此「切换到另一支在线麦克风」只验证了接口调用与回读逻辑，没有第二支真实在线麦克风可对比；设为离线设备会安全失败。
- **多显示器 / 混合 DPI**：本机为单显示器 2560×1440 @125%，已验证 125% 下右下角贴靠；多显示器混合 DPI 需在有副屏时再确认（代码使用 `MonitorFromPoint` + `GetMonitorInfo` + `GetDpiForMonitor`）。
- **设备热插拔回退**：主输出目标断开→自动回退、重新插入→自动恢复的代码路径已实现；本机测试未实际拔掉/禁用 Q27G2SD 或 JBL 做物理验证，也没有热插拔麦克风。建议实际使用时验证一次。
- **托盘右键菜单**：托盘左键、开机自启、退出等回调已验证；原生右键菜单弹出与菜单项点击未自动化点击（弹窗菜单会阻塞脚本），已由代码审查覆盖。
- **8 小时长稳**：开发期间连续运行/多次切换、捕获均正常，但未跑满 8 小时；建议日常挂机观察。
- **未强制触发「接口不可用」路径**：两个接口在本机均可用；手动降级模式的代码路径存在但未通过故障注入实测。
- **应用已有的音频流**：部分应用（如测试程序 LoopbackTone）不会立即迁移到新端点，需暂停/重播或重启应用；AudioRoute 会显示「重开生效」并在下次打开声音时自动应用。
- **退出语义**：按最终实现，退出 AudioRoute 不撤销已保存的按应用播放策略（同 Windows 设置）；需要还原时用诊断页「还原所有系统修改」。
- 旧版设计文档里提到的 WPF-UI、H.NotifyIcon、追加发送 P1 等未在 P0 启用/实现；以本 README 与 docs 内更新后的说明为准。

---

## 文档索引

| 文档 | 内容 |
| --- | --- |
| [01 · 产品与交互设计](docs/01-product-and-ux.md) | 功能范围、启动/托盘行为、快控小窗、主窗口、验收标准 |
| [02 · 技术架构](docs/02-architecture.md) | 单进程 .NET 10 架构、播放/麦克风路由原理、数据与可靠性 |
| [03 · 工程结构与文件管理](docs/03-project-layout.md) | 实际仓库结构、命名规范、运行时文件、脚本与测试 |
| [04 · 路线图、风险与本机环境](docs/04-roadmap-and-risks.md) | 里程碑完成情况、风险闭环、本机环境与后续建议 |
| [自测清单](docs/testing/manual-checklist.md) | 25 条验收项逐项结果与证据 |

---

## 目录速览

```text
src/AudioRoute.App/       正式应用（WPF，单进程）
  Core/                   AudioRouteController（路由状态机、对账、持久化）
  Audio/                  CoreAudioService（设备/会话/电平/通知）
  Routing/                PolicyAdapter、DefaultDeviceAdapter
  Interop/                AudioPolicyConfig、PolicyConfigClient、HString、图标、进程
  Storage/                AppPaths、AtomicJsonFile、RouteStore、UiSettingsStore
  Shell/                  TrayIconService、FlyoutWindow/Controller、MainWindow、单实例、自启
  Views/                  PlaybackRoutesView、MicrophoneView、DevicesView、SettingsView、DiagnosticsView
  Controls/               FlyoutAppRow、MeterBar
  Themes/                 Theme.xaml（颜色/字体/渐变）、Controls.xaml（Fluent 风格样式）
  Diagnostics/            AppLog、EventRing、DiagnosticsExporter
tests/AudioRoute.Tests/   xUnit 单元测试（34）
tools/PolicyProbe/        M0 接口探针 + 回环 RMS 测量 + 会话音量/静音控制
tools/LoopbackTone/       测试音发生器（可指定设备，多实例）
tools/scripts/            bootstrap/build/test/run/publish/clean/make-icon
docs/                     方案、验收清单、截图
dist/AudioRoute/          自包含发布产物（绿色版，133 MB）
```
