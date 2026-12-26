# AudioRoute（个人自用版）

> 状态：**v0.3.0**（2026-12-26）。P0 已实现并完成本机自测；v0.2.0 新增**全局默认输出切换**；v0.2.1 修复「应用缺少**系统默认**输出选项」；**v0.3.0 新增总体输出音量与默认麦克风输入音量滑杆（含静音）**——主窗口与快控小窗都可直接调节系统总输出大小和麦克风输入大小。不发行、不登录、不联网、无遥测、无驱动、无虚拟声卡。

AudioRoute 是一个常驻托盘的 Windows 音频控制台：把「Windows 当前默认输出」「每个应用从哪个设备播放」和「系统当前用哪支麦克风」收进一个窗口和一个右下角快控小窗里。

| 主窗口 · 播放路由（含默认输出设备条） | 快控小窗 · 播放（含默认输出卡片） |
| --- | --- |
| ![播放路由](docs/screenshots/main-playback.png) | ![快控小窗播放](docs/screenshots/flyout-playback.png) |

| 主窗口 · 麦克风 | 主窗口 · 设备管理（设为默认） |
| --- | --- |
| ![麦克风](docs/screenshots/main-microphone.png) | ![设备管理](docs/screenshots/main-devices.png) |

| 主窗口 · 诊断 | 快控小窗 · 麦克风 |
| --- | --- |
| ![诊断](docs/screenshots/main-diagnostics.png) | ![快控小窗麦克风](docs/screenshots/flyout-microphone.png) |

| 快控小窗 · 选择输出设备（顶部「系统默认」选项） |
| --- |
| ![快控小窗设备选择](docs/screenshots/flyout-picker.png) |

---

## 已实现的功能

### 全局默认输出切换（v0.2.0 新增）

- 一键切换 **Windows 默认输出设备**：同时设置「默认输出（eConsole）」「默认多媒体输出（eMultimedia）」「默认通信输出（eCommunications）」，逐个回读校验（`DefaultDeviceAdapter.SetDefaultPlayback`）；跟随系统默认输出的应用立即改用新设备，已单独指定按应用路由的应用不受影响。
- 四个入口：
  1. **主窗口「播放路由」页顶部「系统默认输出」设备条**：列出在线播放设备（当前默认高亮 + ✓，排最前），点另一个设备立即切换；
  2. **快控小窗「播放」页签顶部默认输出卡片**：点击打开窗口内设备选择覆盖层，点选即切换，底部给出成功/失败提示；
  3. **「设备管理」页**：在线且非当前默认的播放设备显示「设为默认」按钮；当前默认行显示「系统默认输出」徽标；
  4. **托盘右键菜单**：「系统默认输出」分组列出在线设备，当前默认带勾选，点击切换。
- 主窗口侧栏显示「系统默认输出」摘要；托盘悬停提示包含当前输出与麦克风。
- 监听 Windows 默认设备变化，界面与勾选自动同步。Windows 11 设置通常只改默认输出与默认多媒体输出，默认通信输出可能仍留在旧设备；诊断页会如实显示「部分角色与其他输出设备不同」，在 AudioRoute 里点任一设备即把三者统一。
- 退出不还原（属于 Windows 系统设置）；「还原所有系统修改」也不改默认输出。

### 总体输出音量与默认麦克风输入音量（v0.3.0 新增）

- **总体输出音量**（系统默认输出设备主音量，等同于系统音量合成器里的输出设备主音量）：
  - 主窗口「播放路由」页顶部「系统默认输出」卡片新增：静音按钮 + 0–100 滑杆 + 百分比；
  - 快控小窗「播放」页签顶部默认输出卡片新增同样的滑杆 + 静音按钮 + 百分比（卡片上半仍是切换默认输出的入口）。
- **默认麦克风输入音量**（当前系统默认麦克风的输入音量/静音）：
  - 主窗口「麦克风」页新增「默认麦克风输入音量」卡片（大号百分比 + 静音按钮 + 滑杆 + 当前设备名）；
  - 快控小窗「麦克风」页签顶部新增输入音量卡片（静音按钮 + 滑杆 + 百分比）。
- 写入通过 Windows Core Audio 的 `IAudioEndpointVolume`（`MasterVolumeLevelScalar` / `Mute`）。用键盘音量键、Windows 音量合成器或系统设置从外部改变音量后，界面在 1–2 秒内自动同步；切换默认输出/默认麦克风后滑杆自动对应新设备。
- 不支持的设备（部分由驱动独占音量的蓝牙免提/专用采集设备）会禁用控件并显示「不可用」，不会崩溃。

### 每应用「系统默认」输出选项（v0.2.1 修复）

- 每个应用的输出选择都有显式的 **「系统默认」** 选项，用于让应用统一跟随 Windows 默认输出设备：
  - **主窗口播放路由矩阵**：新增「系统默认」列（在音源列右侧）。跟随默认的应用在该列高亮显示「✓ 系统默认」；已指定专用输出的应用显示「＋ 设为系统默认」，点一下即清除专用路由并恢复跟随 Windows 默认输出。
  - **快控小窗**：点应用行的输出按钮打开选择覆盖层，顶部第一项固定为「系统默认」（当前生效时高亮 + ✓，并显示「跟随默认输出 · 当前 <当前默认设备>」）；选择后行内按钮变回「系统默认」，底部提示「已让 <应用> 跟随系统默认输出」。设备行中的当前默认设备徽标改为「默认设备」——点它表示把应用**固定**到该设备。
  - 主窗口原有的「清除路由」链接保留，与「设为系统默认」等效。
- 恢复跟随后，再切换「系统默认输出」设备，这些应用会随之改用新设备。

### 播放路由（按应用）

- 自动发现当前有音频会话的应用（含图标、实时电平、音量、静音）和可用播放设备。
- 矩阵点击「设为主输出」：调用 Windows 按应用端点策略（与系统「音量合成器」同源）把该应用定向到所选播放设备；应用重启后仍生效；点「系统默认」列或在小窗选择「系统默认」即可切回跟随系统默认。
- 应用正在播放时若当前音频流未立即跟随，会明确显示「重开生效」，并在应用下次打开声音时应用新输出（已实测：Edge 立即生效；LoopbackTone 需重开）。
- 每应用音量滑杆 / 静音 / 实时回环电平，与 Windows 会话状态同步。
- 目标设备断开时按设置回退到系统默认输出并标记「已回退」；设备恢复后自动重新应用。
- 设备管理页可隐藏/显示设备（只影响 AudioRoute 里显示，不改 Windows 设备）；隐藏设备不再出现在矩阵和快控小窗，但当前默认输出仍保留在默认输出切换列表，当前默认麦克风仍保留在麦克风页。
- 应用搜索、「只看已路由」筛选。

### 麦克风（全局默认输入）

- 列出采集设备及在线/已拔出状态，标出当前 Windows「默认输入」与「默认通信输入」。
- 点击设备（主窗口或快控小窗）→ 同时设为 Windows 默认输入与默认通信输入 → 回读校验 → 更新界面。
- 监听系统默认设备事件：在 Windows 设置里改了默认麦克风或插拔设备（如接入 USB 耳麦被系统设为默认），日志记录变更并自动同步界面。
- 系统接口不可用时自动降级为提示 + 打开 Windows 声音设置。

### 托盘与快控小窗

- 托盘图标（自封装 `Shell_NotifyIcon`，无第三方托盘库），左键弹出右下角小窗，失焦 120 ms 延迟后收回（120 ms 动画）；支持 `Esc`、内部覆盖层设备列表（含每应用「系统默认」选项）、播放/麦克风页签、单应用音量/静音、一键切换默认麦克风与默认输出。
- 正常启动显示配置主窗口；`--autostart` 仅驻留托盘；关闭主窗口隐藏到托盘；单实例，再次启动会激活已有主窗口。

### 设置 / 诊断 / 数据

- 开机自启（写当前用户 `Run` 键，指向当前 exe + `--autostart`）、主输出断开自动回退开关、日志级别（调试/信息/警告）。
- 诊断页：能力状态、当前默认输出（三个角色一致性提示）、当前默认麦克风、最近 50 条事件、导出诊断包 ZIP（已脱敏，无音频数据）、重新应用当前路由、还原所有系统修改（清空按应用规则与 Windows 按应用输出覆盖；不改默认输出/默认麦克风）。
- 首次启动引导卡片；配置原子写入、备份轮转（3 份）与损坏自动回退。

**P1（未实现，已留扩展点）**：播放追加发送（一个应用同时输出多个设备）、场景/预设、设备别名、全局静音/暂停、麦克风电平测试、默认输出全局快捷键。

---

## 快速使用

程序已发布为自包含绿色目录（不需要另装 .NET 运行时）：

```text
dist\AudioRoute\AudioRoute.exe
```

- 双击运行：进入配置主窗口（首次会显示引导卡片，可勾选开机自启）。
- 切默认输出：快控小窗顶部「系统默认输出」卡片 → 选设备；或主窗口播放页顶部设备条直接点；或设备管理页「设为默认」；或托盘右键「系统默认输出」。
- 让某个应用重新跟随系统默认：主窗口播放页矩阵「系统默认」列点「设为系统默认」，或在快控小窗点该应用的输出按钮 → 选覆盖层顶部的「系统默认」。
- 调总音量 / 麦克风音量：主窗口播放页顶部卡片「总体输出音量」滑杆、麦克风页「默认麦克风输入音量」滑杆；或在快控小窗播放/麦克风页签顶部卡片里直接拖滑杆或点静音。
- 托盘图标左键：右下角快控小窗；右键：打开控制台 / 系统默认输出 / 开机自启 / 退出。
- 日常使用：把 `dist\AudioRoute\` 整个文件夹复制到自己喜欢的位置（如 `D:\Apps\AudioRoute\`）后运行 `AudioRoute.exe`；如果移动了目录，在「设置」里重新开关一次开机自启。
- 退出后**不会撤销**已保存的按应用播放策略，也不还原默认输出/默认麦克风（Windows 仍按这些设置工作）；要彻底恢复按应用输出：**诊断 → 还原所有系统修改**（会清除 AudioRoute 的播放规则和 Windows 中按应用保存的输出覆盖；不改默认输出与默认麦克风）。

开发脚本（PowerShell 5.1 可用，自动寻找 `%USERPROFILE%\.dotnet` 下的 .NET 10 SDK）：

| 脚本 | 作用 |
| --- | --- |
| `tools\scripts\bootstrap.ps1` | 检查 .NET 10 SDK，缺则打印用户级安装指引 |
| `tools\scripts\build.ps1` | `dotnet build AudioRoute.sln -c Debug` |
| `tools\scripts\test.ps1` | 运行 xUnit 单元测试（当前 37 个） |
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
| 默认输出 / 麦克风切换 | 自写 C# COM 互操作：`IPolicyConfig::SetDefaultEndpoint`（每次调用现场创建/释放 COM 客户端，避免跨 STA/MTA 复用 RCW）；`GetDefaultAudioEndpoint` 回读。输出写 eRender × 3 role，麦克风写 eCapture × 2 role |
| 总体输出 / 麦克风输入音量 | NAudio 封装的 `IAudioEndpointVolume`（`MMDevice.AudioEndpointVolume`）：读/写 `MasterVolumeLevelScalar` 与 `Mute`，分别作用于当前默认输出设备（eRender/eConsole）与当前默认麦克风（eCapture/eConsole） |
| 数据 | `%LOCALAPPDATA%\AudioRoute\` 下 JSON（`routes.json` / `ui.json`）+ 原子写 + 备份；可用 `AUDIOROUTE_DATA_DIR` 覆盖（测试用） |

---

## 已完成的验证（本机实测）

- `dotnet build AudioRoute.sln`：0 警告 / 0 错误；`dotnet test`：**37 通过 / 0 失败**（Flyout 状态机 10、存储/恢复 13、格式化/端点打包/默认输出列表排序 13、诊断导出 1）。
- **默认输出切换探针**（`tools/PolicyProbe default-output`）：
  - 在 Q27G2SD、JBL PS3300、XIBERIA K03S 三台在线设备间切换，每次 `console=True multimedia=True comm=True`、`hr=0x00000000`；回读三 role 一致。
- **默认输出切换应用内实测**（发布版 `dist\AudioRoute\AudioRoute.exe`）：
  - 主窗口播放页顶部设备条点击「设为系统默认输出：1 - Q27G2SD」→ 探针回读三 role 均变为 Q27G2SD，设备条当前项与矩阵列头「默认输出」同步更新，日志 `[audio.output] 已把 Windows 默认输出设为：…`。
  - 快控小窗默认输出卡片 → 覆盖层（当前默认带 ✓ 排最前）→ 选择 XIBERIA K03S → 三 role 均切到 XIBERIA K03S，底部提示「已将系统默认输出切换为 …」，卡片按钮更新；覆盖层打开期间不误收回。
  - 设备管理页点击 Q27G2SD「设为默认」→ 三 role 切到 Q27；再点 XIBERIA K03S「设为默认」→ 切回 XIBERIA；当前默认行显示「系统默认输出」徽标且不再显示「设为默认」。
  - 实际使用中还观察到 Windows 11 设置只改默认输出+默认多媒体输出（JBL PS3300）而默认通信输出仍为 XIBERIA K03S；诊断页正确提示「部分角色与其他输出设备不同」。
- **总体输出音量 / 默认麦克风输入音量（v0.3.0）**：发布版 0.3.0 + 隔离数据目录实测（`PolicyProbe endpoint-volume` 独立回读）：
  - 初始：输出 34% 未静音、默认麦克风输入 100% 未静音（均 `available=True`）。
  - 主窗口「系统输出音量」滑杆设 50% → 读回 0.50；点「静音系统输出」/「取消静音系统输出」→ `muted=True/False`，日志 `[audio.output]`。
  - 主窗口「默认麦克风输入音量」滑杆设 80% → 读回 0.80；静音/取消静音 → `muted=True/False`，日志 `[audio.input]`。
  - 快控小窗播放页签输出滑杆设 45% → 读回 0.45 并静音/取消静音通过；快控小窗麦克风页签输入滑杆设 70% → 读回 0.70 并静音/取消静音通过。
  - 外部通过探针把输出改为 0.42 / 恢复 0.34，主窗口滑杆在 1 秒内自动同步为 42 / 34。测试后输出恢复 34%、输入恢复 100%、两者未静音。
- **每应用「系统默认」选项（v0.2.1）**：发布版 + 隔离数据目录 + 低音量 LoopbackTone 实测：
  - 主窗口矩阵新增「系统默认」列；LoopbackTone 初始显示高亮的「LoopbackTone 当前为系统默认输出」。点 Q27G2SD 设为主输出后，`PolicyProbe app-output --pid` 回读 console/multimedia 均为目标；点「设为系统默认」后回读 `console=(跟随系统默认) multimedia=(跟随系统默认)`，`routes.json.playback` 清空，日志记录「已让 LoopbackTone 跟随系统默认输出（清除专用路由）」。
  - 快控小窗应用设备选择覆盖层顶部出现「系统默认」选项：已路由时选它 → 覆盖层关闭、行内按钮变为「当前系统默认」、底部提示「已让 LoopbackTone 跟随系统默认输出」；再次打开时该项带 `（当前）` 并高亮；仍可从列表选 Q27G2SD 重新固定到设备，再选「系统默认」恢复跟随。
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
- **快控小窗**：真实托盘/第二实例触发显示在工作区右下角；点击其他窗口后按 120 ms 延迟 + 120 ms 动画收回（日志 `hidden (deactivated)`）；设备选择覆盖层、播放/麦克风页签、默认输出切换、麦克风切换均已通过 UI Automation 实测。
- **麦克风**：主窗口与快控小窗点击当前在线机身麦克风 → 回读两 role 成功 → 日志「已把 Windows 默认麦克风设为：机身麦克风…（默认输入与默认通信输入）」；界面自动同步。后续接入第二支在线麦克风（XIBERIA K03S）后，实际使用日志显示在机身麦克风与 XIBERIA K03S 间切换成功，系统把默认麦克风改为 XIBERIA K03S 时程序也记录到变更。
- **其他**：隐藏/显示设备持久化；设置中自动回退开关、日志级别（调试/信息）生效；诊断包导出（ZIP 内无用户名、无音频文件）；「还原所有系统修改」清空规则并清除按应用策略；关闭到托盘 + 第二实例唤回主窗口（单实例）；首次引导「先跳过」与发布版「开始使用」写入开机自启（测试后已移除该 Run 项）。
- **托盘空闲占用**（0.1.0 发布版实测，0.2.0 保持同一机制）：`--autostart` 无窗口 15 s 采样私有内存约 **66 MB**、工作集约 **116 MB**、空闲 CPU 约 **2.5% 单核**。窗口/小窗不可见时暂停 60 ms 电平轮询、对账周期 2 s 且不重建隐藏界面；可见时恢复 1 s 对账与 60 ms 电平读取。

> 完整逐项状态与未覆盖项见 [docs/testing/manual-checklist.md](docs/testing/manual-checklist.md)。

---

## 已知限制 / 尚未在本机覆盖的验证

- **托盘右键菜单**：菜单构建代码已更新（「系统默认输出」分组与勾选由同一控制器命令驱动，该命令已在其他入口实测）；但原生右键菜单的弹出与菜单项点击未做自动化点击验证，建议首次使用时手动点一次确认。
- **Windows 设置与 AudioRoute 的角色差异**：在 Windows 设置/快捷设置切默认输出通常只更新默认输出与默认多媒体输出，默认通信输出可能保持旧设备；AudioRoute 的全局切换会统一三者为同一设备。若三个角色不一致，诊断页会提示。
- **多显示器 / 混合 DPI**：本机为单显示器 2560×1440 @125%，已验证 125% 下右下角贴靠；多显示器混合 DPI 需在有副屏时再确认（代码使用 `MonitorFromPoint` + `GetMonitorInfo` + `GetDpiForMonitor`）。
- **设备热插拔回退**：主输出目标断开→自动回退、重新插入→自动恢复的代码路径已实现；未实际拔掉/禁用在线播放设备做物理验证；默认设备被拔出时 Windows 的自动回退行为仅由事件监听覆盖。
- **在 Windows 设置切默认麦克风后的 1 秒内同步**：实际使用日志中已记录到系统默认输入/通信输入变更被发现并刷新；未做逐帧计时验证。应用内切麦（机身麦克风 ↔ XIBERIA K03S）已实测成功。
- **8 小时长稳**：开发期间连续运行/多次切换、捕获均正常，但未跑满 8 小时；建议日常挂机观察。
- **未强制触发「接口不可用」路径**：两个接口在本机均可用；手动降级模式的代码路径存在但未通过故障注入实测。
- **应用已有的音频流**：部分应用（如测试程序 LoopbackTone）不会立即迁移到新端点，需暂停/重播或重启应用；AudioRoute 会显示「重开生效」并在下次打开声音时自动应用。
- **退出语义**：退出 AudioRoute 不撤销已保存的按应用播放策略，也不还原默认输出/默认麦克风（同 Windows 设置）；需要还原按应用策略时用诊断页「还原所有系统修改」。
- 旧版设计文档里提到的 WPF-UI、H.NotifyIcon、追加发送 P1 等未启用/未实现；以本 README 与 docs 内更新后的说明为准。

---

## 文档索引

| 文档 | 内容 |
| --- | --- |
| [01 · 产品与交互设计](docs/01-product-and-ux.md) | 功能范围、全局默认输出切换、每应用「系统默认」选项、总体输出/麦克风输入音量、启动/托盘行为、快控小窗、主窗口、验收标准（25 + 4 + 1 + 2 条） |
| [02 · 技术架构](docs/02-architecture.md) | 单进程 .NET 10 架构、默认输出与麦克风切换原理、播放路由、数据与可靠性 |
| [03 · 工程结构与文件管理](docs/03-project-layout.md) | 实际仓库结构、命名规范、运行时文件、脚本与测试 |
| [04 · 路线图、风险与本机环境](docs/04-roadmap-and-risks.md) | 里程碑完成情况、风险闭环、本机环境与后续建议 |
| [自测清单](docs/testing/manual-checklist.md) | 25 条原验收项 + v0.2.0 默认输出 4 项 + v0.2.1 系统默认选项 1 项（#30）+ v0.3.0 音量滑杆 2 项（#31–32），逐项结果与证据 |

---

## 目录速览

```text
src/AudioRoute.App/       正式应用（WPF，单进程）
  Core/                   AudioRouteController（路由状态机、默认输出/麦克风切换、对账、持久化）
  Audio/                  CoreAudioService（设备/会话/电平/通知/端点音量与静音）
  Models/                 ConfigModels、RuntimeModels、DisplayFormatting（短名称 + 默认输出切换排序）
  Routing/                PolicyAdapter、DefaultDeviceAdapter（默认输出 ×3 role / 麦克风 ×2 role）
  Interop/                AudioPolicyConfig、PolicyConfigClient、HString、图标、进程
  Storage/                AppPaths、AtomicJsonFile、RouteStore、UiSettingsStore
  Shell/                  TrayIconService、FlyoutWindow/Controller、MainWindow、单实例、自启
  Views/                  PlaybackRoutesView、MicrophoneView、DevicesView、SettingsView、DiagnosticsView
  Controls/               FlyoutAppRow、MeterBar
  Themes/                 Theme.xaml（颜色/字体/渐变）、Controls.xaml（Fluent 风格样式）
  Diagnostics/            AppLog、EventRing、DiagnosticsExporter
tests/AudioRoute.Tests/   xUnit 单元测试（37）
tools/PolicyProbe/        M0 接口探针（含 default-output 默认输出切换、endpoint-volume 端点音量/静音）+ 回环 RMS 测量 + 会话音量控制
tools/LoopbackTone/       测试音发生器（可指定设备，多实例）
tools/scripts/            bootstrap/build/test/run/publish/clean/make-icon
docs/                     方案、验收清单、截图
dist/AudioRoute/          自包含发布产物（0.3.0 绿色版，133 MB）
```
