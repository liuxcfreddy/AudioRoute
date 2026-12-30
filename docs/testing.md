# 测试与验收

本文档记录 AudioRoute 的测试方式与逐项验收结果。验收条目对应 [产品与交互设计](product.md#12-验收标准p0) 第 12 节的 32 条标准：1–25 为 P0 基础项，26–29 为全局默认输出切换（v0.2.0），30 为每应用「系统默认」选项（v0.2.1），31–32 为总体输出音量与默认麦克风输入音量（v0.3.0）；v0.4.1 的安装版图标修复与检查更新见第 7 节，v0.4.2 双源测速检查更新见第 9 节，v0.4.3 双主题与快控小窗混合 DPI / 页签高度修复见第 10 节，v0.4.4 启动检查更新通知与官网动效见第 11 节。

- **测试环境**：Windows 11 26H2（build 26300.10251，x64），2560×1440 @125%，单显示器；音频设备包括 USB 音箱 JBL PS3300、显示器音频 Q27G2SD、USB 耳麦 XIBERIA K03S、板载麦克风及若干蓝牙端点。
- **状态图例**：通过 / 部分验证 / 待补测（缺硬件或时间）/ 代码审查。

---

## 自动化与工具

| 层级 | 内容 | 运行方式 |
| --- | --- | --- |
| 构建 | `dotnet build AudioRoute.sln -c Debug`：0 警告 / 0 错误 | `tools\scripts\build.ps1` |
| 单元测试（94 个，全部通过） | 快控状态机（10）；快控小窗混合 DPI 物理像素定位与页签高度切换底边锚定（5）；主题归一化与深浅主题资源 key 一致性（8）；配置原子写/备份恢复/损坏回退/归一化（13）；端点 ID 打包、短设备名、路径规范化、应用身份、默认输出切换排序 `PlaybackOutputList.ForSwitcher`、文件大小格式化（14）；诊断包脱敏与无音频校验（1）；检查更新（版本解析、Release JSON、双源测速阈值与回退选择、结果评估、启动检查与通知文案，43） | `tools\scripts\test.ps1` |
| 系统接口探针 | `PolicyProbe`：`list`、`app-output`、`default-output`、`default-mic`、`endpoint-volume`、`snapshot`、`capture`、`session-volume` | `dotnet tools\PolicyProbe\bin\Debug\net10.0-windows\PolicyProbe.dll <command>` |
| 回环测试音 | `LoopbackTone` 向指定/默认端点播放正弦测试音（可调频率、音量、时长），配合 `PolicyProbe capture` 验证声音实际到达哪个端点 | `tools\LoopbackTone\bin\Debug\net10.0-windows\LoopbackTone.exe` |
| 界面验证 | UI Automation（`InvokePattern` / `RangeValuePattern` 等）+ Win32 `PrintWindow` 截图 + 应用日志 | 隔离数据目录下对发布版实测 |

**测试隔离约定**

- 自动化测试始终使用 `AUDIOROUTE_DATA_DIR` 指向临时数据目录或 `artifacts\docs-data`，不改动 `%LOCALAPPDATA%\AudioRoute` 下的日常配置。
- `AUDIOROUTE_TEST_DISABLE_AUTOHIDE=1` 仅用于 UI 自动化时保持快控小窗不因失焦收回，正常使用不要设置。
- 会改变系统状态的测试（端点音量、默认设备、按应用路由、Run 键等）在测试结束后恢复初始值/清理测试残留。

---

## 1. P0 基础验收（1–25）

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 1 | 首次启动显示主窗口 + 引导，托盘图标，无快控小窗 | 通过 | 隔离数据目录首次启动：引导卡片显示，日志 `Tray icon registered`，未自动弹小窗。 |
| 2 | 正常启动显示主窗口；再次启动只激活已有窗口，单实例 | 通过 | 关闭到托盘后第二次启动：同一主窗口重新可见，仅 1 个应用进程；`--show-flyout` / `--exit` 第二实例信号均正常生效。 |
| 3 | 开机自启（`--autostart`）只驻留托盘 | 通过 | 发布版 `--autostart` 启动日志正常、无主窗口显示；Run 键写入由引导「开始使用」验证，实际登录自启由系统按 Run 键机制执行。 |
| 4 | 关闭主窗口隐藏到托盘，音频/路由不丢 | 通过 | 向主窗口发送 `WM_CLOSE`：窗口隐藏、进程存活；隐藏期间路由规则与刷新继续；再次显示后界面刷新。 |
| 5 | 退出：进程退出、托盘图标消失、策略/默认输出/麦克风保持 | 通过 | `--exit` 信号与托盘菜单「退出」走同一 `ExitApplication` 路径：日志 `Exit requested` / `AudioRoute stopped`，进程退出；Run 项、默认输出、默认麦克风与已保存播放规则均未被撤销。 |
| 6 | 托盘左键：右下角小窗；再次点击隐藏 | 通过 | 日志记录 `shown (tray) left=1622 top=652 …` 与 `hidden (tray)`；显示位置为工作区右下角；截图见 [screenshots](screenshots/)。 |
| 7 | 点击其他窗口：失焦后 200 ms 内开始收回，最长 300 ms 隐藏 | 通过 | 点击其他窗口使其失焦后日志出现 `hidden (deactivated)`；状态机延迟 120 ms + 隐藏动画 120 ms。 |
| 8 | 内部设备列表/滑杆拖动移出窗口不误收回 | 部分验证 | 设备列表为窗口内覆盖层；`OverlayChanged` 会取消待执行隐藏（状态机单测覆盖）；真实鼠标按住滑杆移出窗口未做物理复现（UI 自动化模拟设值验证了功能）。 |
| 9 | 浮层内/小窗内不隐藏，外层点击隐藏 | 部分验证 | 状态机单测覆盖；覆盖层打开/选择设备实测成功；覆盖层外点击关闭由 `OverlayLayer_MouseLeftButtonDown` 实现，未单独自动化坐标点击。 |
| 10 | `Esc` 逐层关闭；`Ctrl+Tab` 切页签 | 部分验证 | `FlyoutWindow.PreviewKeyDown` 实现逐层处理，页签切换已实现并被状态机测试覆盖；未注入真实键盘事件。 |
| 11 | 100/150/200% 与多显示器混合 DPI | 部分验证 | 单显示器 125% 下位置正确；无多显示器/其他缩放环境，逻辑使用 `MonitorFromPoint` + `GetMonitorInfo` + `GetDpiForMonitor`。 |
| 12 | 连续快速点击托盘 10 次稳定 | 通过（逻辑） | 单测 `TrayClick_RapidToggles_AreStable` 10 次交替通过；托盘回调有动画防重入；未用物理鼠标连点 10 次。 |
| 13 | 主窗口矩阵切换主输出，声音迁移 | 通过 | Microsoft Edge 播放 520 Hz 测试音：点 Q27G2SD 前 JBL 回环 RMS -27.4 dBFS；点击后 Q27 回环 -27.4 dBFS、JBL 回环 0 字节；日志记录 `Microsoft Edge：已定向到 1 - Q27G2SD …`。LoopbackTone 的已打开流不立即迁移，界面显示「重开生效」，重启后新流走 Q27（-15.1 dBFS）。 |
| 14 | 快控小窗切换与主窗口 500 ms 内同步 | 通过 | 小窗设备列表选择 JBL：`routes.json` 立即更新为 JBL，回环 JBL -27.4 dBFS、Q27 0；主窗口快照由同一 `StateChanged` 管线刷新。 |
| 15 | 滑杆/静音与系统会话一致；重启保持 | 通过 | 小窗滑杆设 Edge 50% → `PolicyProbe session-volume` 读回 0.50，JBL 回环 RMS 降到 -33.5 dBFS；静音 → muted=True、回环 RMS 0；取消静音 → -27.4 dBFS。退出重启后 Edge 规则自动重应用，Q27 回环 -27.4 dBFS。 |
| 16 | 主输出设备拔出 → 自动回退；插回 → 恢复 | 待补测（物理） | 代码路径：`ApplyRuleLocked` 目标不可用时按设置清除按应用策略并标记 Fallback、保留规则；目标恢复上线后自动重新应用。未实际物理拔掉/禁用在线播放设备验证。 |
| 17 | 设备管理隐藏设备：不出现在矩阵/小窗，不改系统设备 | 通过 | 隐藏 Q27G2SD：`routes.json.devicePrefs.hiddenPlayback` 写入其 ID，按钮变为显示操作；重新显示后列表清空；当前默认输出/默认麦克风始终保留在切换列表/麦克风页。 |
| 18 | 麦克风页标记默认输入/通信；点击 M2 同时切换两 role | 通过 | 单麦克风阶段点击机身麦克风回读双 role 成功；接入第二支在线麦克风 XIBERIA K03S 后，日志记录切换默认麦克风到「机身麦克风」再切回「麦克风 (XIBERIA K03S)」，双 role 回读一致（`audio.mic`）；设为已拔出蓝牙端点安全失败且原默认不变。 |
| 19 | 在 Windows 设置改默认麦克风，程序 1 秒内同步 | 部分验证 | 接入 XIBERIA K03S 并被系统设为默认时，日志记录 `系统默认输入已变更为：麦克风 (XIBERIA K03S)` 与 `系统默认通信输入已变更为：麦克风 (XIBERIA K03S)`（`DefaultDeviceChanged` → 140 ms 防抖刷新）；未做秒级计时断言。 |
| 20 | 小窗麦克风页签一步切换；应用跟随/锁定行为 | 部分验证 | 小窗麦克风行点击成功并写日志；主窗口在两支在线麦克风间切换成功（见 18）；「使用默认输入的应用跟随切换、应用内锁定麦克风的不变」的系统行为未逐应用验证（遵循 Windows 设置语义，界面已写明）。 |
| 21 | 拔出当前默认麦克风：标已断开、不崩溃、可重选 | 部分验证 | 已拔出蓝牙设备在列表中置灰并显示「已拔出」；未物理拔出当前默认麦克风。 |
| 22 | 异常结束后重启：不崩溃、规则恢复、可还原策略 | 通过 | 规则持久化并在重启/刷新时自动对账（Edge 规则重新应用）；诊断页「还原所有系统修改」（带确认框）清空 playback 规则并调用 `ClearAllPersistedApplicationDefaultEndpoints` 清除按应用输出覆盖，Edge 回环仍在 JBL；默认输出与默认麦克风不变。 |
| 23 | 接口不可用时进入手动模式，不崩溃 | 代码审查 | 两接口在测试机均可用，无法自然触发失败；`PolicyAdapter.Probe` 失败时 `SetPrimary` 拒绝写入、界面显示告警条与手动指引；`DefaultDeviceAdapter` 失败路径在设为离线端点时部分验证。 |
| 24 | 半写入/损坏配置可回退 | 通过 | 单元测试：主配置损坏→从备份恢复并隔离坏文件；主+备份都坏→默认配置；未来 schema→拒绝加载；备份轮转 ≤3；`ui.json` 损坏→`.bak`。 |
| 25 | 诊断包无音频/无用户名路径，内容与清单一致 | 通过 | 实测 ZIP 含 `manifest.json`、`diagnostics.json`、`logs/app-*.log`、`logs/audio-*.log`；校验不含 Windows 用户名与 WAV/PCM 数据，日志内用户目录写作 `%USERPROFILE%`；v0.2.0 起 `diagnostics.json` 增加多媒体/通信输出与端点音量字段。 |

---

## 2. 全局默认输出切换（26–29，v0.2.0）

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 26 | 主窗口播放页顶部设备条点击另一设备，三 role 切换并全局生效 | 通过 | `PolicyProbe default-output` 在 Q27G2SD、JBL PS3300、XIBERIA K03S 间逐一设置，回读默认输出、默认多媒体输出、默认通信输出三行始终一致且 `console=True multimedia=True comm=True`。主窗口（`--page playback`）触发设备药丸 `设为系统默认输出：1 - Q27G2SD …` 后：探针三 role 均为 Q27G2SD；设备条当前项变为 `系统默认输出（当前）：1 - Q27G2SD …` 且药丸排最前、高亮；矩阵列头「默认输出」徽标转到 Q27 列；`audio-*.log` 记录 `[audio.output] 已把 Windows 默认输出设为：…` 与 `系统默认输出已变更为：…`。跟随默认输出的应用由 Windows 直接送到新设备。 |
| 27 | 快控小窗默认输出卡片 + 覆盖层选择设备 | 通过 | 发布版 `--autostart` + 第二实例 `--show-flyout`：按钮自动化为 `切换系统默认输出：当前 1 - Q27G2SD`；触发后窗口内覆盖层列出 `设为系统默认输出：1 - Q27G2SD …（当前）`、JBL、XIBERIA 三项；选择 XIBERIA 后底部显示 `已将系统默认输出切换为 扬声器 (XIBERIA K03S)`，按钮更新为对应名称，探针回读三 role 均为 XIBERIA K03S。覆盖层打开时 `OverlayChanged` 抑制自动收回（沿用既有状态机机制）。 |
| 28 | 设备管理页「设为默认」按钮 | 通过 | `--page devices`：非默认在线播放设备显示 `设为默认`（自动化名称 `设为系统默认输出：<设备名>`），当前默认行显示「系统默认输出」徽标且无该按钮；点击 Q27G2SD → 探针三 role 切到 Q27G2SD 且按钮列表更新；再点 XIBERIA → 三 role 回读回到 XIBERIA K03S。顶部说明布局问题已修复。 |
| 29 | 托盘右键「系统默认输出」分组 + 系统设置变更同步 + 诊断页角色一致性提示 | 部分验证 | Windows 设置/快捷设置把默认输出改为 JBL PS3300 时，观察到 `默认输出=JBL PS3300`、`默认多媒体输出=JBL PS3300`、`默认通信输出=XIBERIA K03S`；诊断页正确显示 `当前默认输出 扬声器 (JBL PS3300) · 在线（部分角色与其他输出设备不同）`（截图 `main-diagnostics.png`）。托盘菜单分组由 `BuildTrayMenu` 生成并复用已验证的 `SetDefaultPlayback`，但原生右键菜单弹出与点击未自动化验证，建议首次使用时手动确认。 |

---

## 3. 每应用「系统默认」输出选项（30，v0.2.1）

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 30 | 每个应用的输出选择都有显式「系统默认」选项，可恢复跟随 Windows 默认输出 | 通过 | 隔离数据目录 + 低音量 LoopbackTone（`--seconds 120 --volume 0.01 --freq 330`，独立 `LoopbackTone.exe` 进程）实测：① 主窗口矩阵显示「系统默认」列；LoopbackTone 初始按钮自动化为 `LoopbackTone 当前为系统默认输出`（高亮）。② 触发 `将 LoopbackTone 的输出设为：1 - Q27G2SD …`：`PolicyProbe app-output --pid` 回读 console/multimedia 均为目标；行内出现 `将 LoopbackTone 设为跟随系统默认输出` 与 `LoopbackTone 的主输出：1 - Q27G2SD …`。③ 触发 `将 LoopbackTone 设为跟随系统默认输出`：回读 `console=(跟随系统默认) multimedia=(跟随系统默认)`，`routes.json.playback` 清空，按钮回到 `LoopbackTone 当前为系统默认输出`，日志记录 `[routing.playback] 已让 LoopbackTone 跟随系统默认输出（清除专用路由）`。④ 快控小窗：已路由时点行内设备按钮打开覆盖层，顶部依次为 `把输出设为：系统默认`、当前设备（当前）、其它设备；选「系统默认」后覆盖层关闭，行内按钮变为 `为 LoopbackTone 指定输出设备，当前系统默认`，底部提示 `已让 LoopbackTone 跟随系统默认输出`。⑤ 再次打开覆盖层（当前跟随默认）：顶部项为 `把输出设为：系统默认（当前）`；改选 Q27G2SD 可重新固定到设备（状态「重开生效」）；再选「系统默认」恢复跟随。⑥ 设备行默认设备徽标为「默认设备」，底部提示说明「系统默认」与固定设备的区别。 |

---

## 4. 总体输出音量与默认麦克风输入音量（31–32，v0.3.0）

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 31 | 总体输出音量滑杆 + 静音（主窗口与快控小窗），外部改变同步 | 通过 | `PolicyProbe endpoint-volume` 初始：输出 0.34（34%，未静音，`available=True`）。主窗口播放页滑杆 `RangeValuePattern.SetValue(50)` → 滑杆读回 50，探针 `volume=0.5 (50%) muted=False`；触发 `静音系统输出` → 探针 `muted=True`、按钮名变为 `取消静音系统输出`，再触发 → `muted=False`，日志 `[audio.output] 系统输出已静音 / 系统输出已取消静音`。快控小窗播放页签滑杆设 45 → 探针 0.45，静音/取消静音通过。外部同步：探针 `--output --set 0.42` 后 1.6 s 主窗口滑杆自动变为 42，恢复 0.34 后变为 34。测试后恢复 34%、未静音。 |
| 32 | 默认麦克风输入音量滑杆 + 静音（主窗口与快控小窗），切换默认麦克风更新 | 通过 | 探针初始：默认麦克风输入 1.0（100%，未静音，`available=True`）。主窗口麦克风页滑杆设 80 → 探针 `volume=0.8 (80%)`；`静音默认麦克风` / `取消静音默认麦克风` → `muted=True/False`，日志 `[audio.input] 系统默认麦克风已静音 / 已取消静音`；恢复 100。快控小窗（`ui.json.lastFlyoutTab=microphone`）输入滑杆设 70 → 探针 0.7，静音/取消静音通过；恢复 100。测试结束探针确认输出 34% 未静音、输入 100% 未静音。切换默认麦克风后滑杆由 `RefreshLocked` 重读新默认麦克风端点音量自动更新；不支持的采集设备的禁用/「不可用」分支为代码审查（测试机在线麦克风均支持）。 |

---

## 5. 其他核查项

| 项 | 状态 | 说明 |
| --- | --- | --- |
| 发布版自包含运行 | 通过 | `dist\AudioRoute\AudioRoute.exe` 无需 DOTNET_ROOT 独立运行、注册托盘、显示快控小窗、`--exit` 干净退出；各发布版本均实测主窗口各页、默认输出切换、系统默认选项、端点音量控制。 |
| 开机自启写入 | 通过 | 引导「开始使用」写入 `HKCU\...\Run` 的 `AudioRoute` 值（`"<exe>" --autostart`）；验证后已删除测试写入的 Run 项。 |
| 首次引导「先跳过」 | 通过 | 完成标记写入 `ui.json`，不写 Run 键。 |
| 设置：自动回退开关、日志级别 | 通过 | 自动回退切换写入 `ui.json`；日志级别按钮（调试/信息）切换写入 `ui.json` 并立即影响日志输出。 |
| 主窗口侧栏与版本号 | 通过 | 侧栏显示「系统默认输出 / 系统默认麦克风」摘要与动态版本号（v0.4.1 起读取 `AppVersion`，显示 `v0.4.1 · MIT`）；设置页与诊断包版本号同步读取程序集版本。 |
| 截图 | 通过 | 主窗口各页与快控小窗截图位于 [screenshots](screenshots/)，使用隔离数据目录与 `PrintWindow`/置顶截图捕获。 |
| 单元测试 | 通过 | `dotnet test`：77 通过 / 0 失败**（构建 0 警告 / 0 错误）。 |

---

## 6. 安装版与发行资产（v0.4.0 新增）

| 项目 | 状态 | 结果与证据 |
| --- | --- | --- |
| 安装版工程（WiX v6）构建 | 通过 | `installer\AudioRoute.Installer\AudioRoute.Installer.wixproj`（`WixToolset.Sdk/6.0.2` + `WixToolset.UI.wixext` / `WixToolset.Util.wixext` 6.0.2，由 NuGet 自动还原）`dotnet build -c Release`：**0 警告 / 0 错误**，产出 `AudioRoute-0.4.0-x64.msi`（47.9 MB）。用 WindowsInstaller COM 检查 MSI：Template `x64;2052`、ProductName `AudioRoute`、ProductVersion `0.4.0`、Manufacturer `AudioRoute`、ProductLanguage `2052`、258 个文件行；Shortcut 表含 `StartMenuShortcut`（`ApplicationProgramsFolder` → `AudioRoute`，Feature `MainFeature`）；UI 控件文本为简体中文（WixUI_InstallDir + `<Cultures>zh-CN</Cultures>`）；ARP 属性（`ARPPRODUCTICON`、`ARPCOMMENTS`、`ARPHELPLINK`、`ARPURLINFOABOUT`、`ARPURLUPDATEINFO`）与 Upgrade 表（固定 UpgradeCode `0183A136-1AD9-4CB7-AEBC-3685377D07A6`）存在。 |
| MSI 安装（UAC 提权） | 通过 | 用 `Start-Process msiexec -Verb RunAs`（UAC 确认）静默执行 `msiexec /i AudioRoute-0.4.0-x64.msi /qn /norestart /l*v ...`，退出码 0。安装后：`C:\Program Files\AudioRoute\AudioRoute.exe`（文件版本 0.4.0.0）及 255 个伴随文件存在，`AudioRoute.dll` 的 SHA-256 与 `dist\AudioRoute\AudioRoute.dll` 一致；`C:\ProgramData\Microsoft\Windows\Start Menu\Programs\AudioRoute\AudioRoute.lnk` 存在；`HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\{ProductCode}` 中 `DisplayName=AudioRoute`、`DisplayVersion=0.4.0`、`Publisher=AudioRoute`、`InstallLocation=C:\Program Files\AudioRoute\`、`UninstallString=MsiExec.exe /X{ProductCode}`、`WindowsInstaller=1`、`NoModify=1`，帮助/关于链接与注释正确。 |
| 开始菜单快捷方式启动 | 通过 | 通过开始菜单快捷方式 `AudioRoute.lnk` 启动，进程可执行文件路径为 `C:\Program Files\AudioRoute\AudioRoute.exe`；隔离数据目录日志显示 `AudioRoute 0.4.0.0 starting`、`Tray icon registered`、`Started. autostart=False showFlyout=False`；`AudioRoute.exe --exit` 干净退出，无残留进程。 |
| MSI 卸载 | 通过 | 提权执行 `msiexec /x {ProductCode} /qn /norestart`，退出码 0；`C:\Program Files\AudioRoute`、开始菜单 `AudioRoute` 文件夹、Uninstall 注册表项全部移除；无残留进程；`%LOCALAPPDATA%\AudioRoute` 用户配置未受影响（设计如此）。重复安装→卸载完整流程在最终产物上再次验证通过。 |
| 便携版 ZIP | 通过 | `dist\release\AudioRoute-0.4.0-win-x64-portable.zip`（57.8 MB）含 256 个条目，ZIP 条目均使用正斜杠并位于顶层 `AudioRoute/` 下（含 `AudioRoute.exe`、`LICENSE`、`README.md`、`THIRD_PARTY_NOTICES.txt`、`Assets/app.ico`）；解压到临时目录后运行 `AudioRoute.exe --autostart`（隔离数据目录）正常启动并干净退出。 |
| 校验文件 | 通过 | `dist\release\SHA256SUMS.txt` 由 `package.ps1` 生成，包含 MSI、便携 ZIP 与发行说明的 SHA-256（小写十六进制，`hash  filename` 格式），可用 `Get-FileHash` 复核。 |
| 代码签名 | 未做 | 当前无代码签名证书；安装包与可执行文件未签名，Windows 可能显示「未知发布者」/SmartScreen。发布说明已注明。 |

> 安装版验证需要管理员权限；测试在 Windows 11 26H2 上通过 UAC 提权静默执行，安装/卸载均无需重启。安装与卸载测试后系统恢复到测试前状态（无 AudioRoute 安装项残留）。

## 7. 安装版图标修复与检查更新（v0.4.1）

| 项目 | 状态 | 结果与证据 |
| --- | --- | --- |
| 安装版工程（WiX v6）构建 | 通过 | `dotnet build installer\AudioRoute.Installer\AudioRoute.Installer.wixproj -c Release`：**0 警告 / 0 错误**，产出 `AudioRoute-0.4.1-x64.msi`（约 47.9 MB）；便携 ZIP `AudioRoute-0.4.1-win-x64-portable.zip`（约 57.8 MB）；`package.ps1` 生成 `RELEASE_NOTES-v0.4.1.md` 与 `SHA256SUMS.txt`。 |
| 开始菜单快捷方式图标 | 通过 | 修复前广告快捷方式 `IconLocation=,0`，`SHGetFileInfo` 返回空白快捷方式图标；在 `Package.wxs` 的 `Shortcut` 增加 `Icon="AudioRoute.ico"` 与 `IconIndex="0"` 后，`IconLocation=C:\Windows\Installer\{ProductCode}\AudioRoute.ico,0`，提取到的图标为彩色 AudioRoute 图标（带快捷方式角标，底图为蓝青渐变 + 白色均衡器条），不再空白。安装后的 `AudioRoute.lnk` 可正常启动 `C:\Program Files\AudioRoute\AudioRoute.exe`（0.4.1.0）。 |
| 任务栏按钮图标 | 通过 | 安装版运行并打开设置页后，对任务栏 `Shell_TrayWnd` 使用 `PrintWindow` 检查：修复前 AudioRoute 任务栏按钮为空白文档图标；修复后按钮显示彩色品牌图标（蓝青渐变 + 白色均衡器条），且主窗口 `WM_GETICON` 大/小图标句柄均有效。 |
| ARP 图标 | 通过 | 新增 `ArpDisplayIcon` 组件后，卸载注册表项 `DisplayIcon=C:\Program Files\AudioRoute\Assets\app.ico`；`ARPPRODUCTICON`、`ARPCOMMENTS`、帮助/关于/更新链接与版本 0.4.1 正确。 |
| 安装 / 重装 / 卸载（UAC 提权） | 通过 | `Start-Process msiexec -Verb RunAs` 静默安装 `AudioRoute-0.4.1-x64.msi` 退出码 0；文件版本 `0.4.1.0`；通过开始菜单快捷方式启动成功；重装退出码 0；卸载 `msiexec /x {ProductCode} /qn /norestart` 退出码 0，`C:\Program Files\AudioRoute`、开始菜单 `AudioRoute` 文件夹与 ARP 项全部移除，`%LOCALAPPDATA%\AudioRoute` 保持不动。重复安装后再次验证通过。 |
| 检查更新：已是最新/高于线上 | 通过 | 安装版（隔离数据目录）设置页点击「检查更新」：真实请求 Gitee `/releases/latest` 返回 v0.4.0；当前 0.4.1 显示 `当前版本高于 Gitee 最新发布（v0.4.0），无需更新。`，当前版本显示 `v0.4.1`，关于页显示 `AudioRoute 0.4.1`；日志写入 `[update]` 检查结果。 |
| 检查更新：发现新版本与便携版下载 | 通过 | 用 `-p:Version=0.3.9` 构建的调试版本（非发布产物）对真实 Gitee v0.4.0 测试：卡片显示「发现新版本 v0.4.0」、发行说明与 `便携版（ZIP）更新包：AudioRoute-0.4.0-win-x64-portable.zip`；点击下载后进度条 0%→100%，文件落盘 `%TEMP%\audioroute-update-ui\updates\`（60,578,731 字节），SHA-256 与官方 `SHA256SUMS.txt` 一致（`3c18cc29…5467f`）；完成后自动打开所在目录并更新按钮为「打开所在文件夹」。 |
| 下载取消与错误处理 | 通过 | 下载中点击「取消下载」后状态显示 `已取消下载更新。`，`.download` 临时文件被清理，按钮恢复可重试；Gitee 403/429、超时、无 Release、无匹配资产与非法版本号均有对应中文提示分支（单元测试覆盖解析/评估异常，网络错误分支为代码审查 + 真实 API 成功路径验证）。 |
| 安装版自动更新路径 | 部分验证 | 资产选择（`AudioRoute-<ver>-x64.msi`）与安装版识别（匹配 HKLM Uninstall `InstallLocation`）由单元测试 + 注册表实测覆盖；启动安装程序调用 `msiexec /i`（UAC 提权）与手动安装命令一致并已实测；因 v0.4.1 发布前线上最新为 v0.4.0（低于当前版本），未用更高版本 Release 做完整「下载 MSI→自动退出→升级」端到端演练。 |
| 单元测试与构建 | 通过 | `dotnet test`：**57 通过 / 0 失败**（新增 20 个检查更新测试）；`dotnet build AudioRoute.sln -c Debug`：0 警告 / 0 错误；发布构建 0 警告 / 0 错误。 |

> v0.4.1 测试使用隔离数据目录；真实用户配置未修改。最终包生成后按第 6 节相同方式复核了 MSI 安装/开始菜单启动/卸载流程。

---

## 8. 已知未覆盖与说明

- **托盘原生右键菜单**：左键、注册、提示文本已验证；「系统默认输出」分组项与其它入口共用已实测的 `SetDefaultPlayback`，但原生右键菜单的弹出与点击未自动化验证（会阻塞自动化脚本），建议首次使用时手动确认一次。
- **多显示器 / 其他 DPI / 8 小时以上长稳 / 物理热插拔**：见上表「部分验证」「待补测」项。
- **端点音量不可用分支**：测试机两台在线麦克风与三台在线播放设备均支持端点音量，不支持的设备分支（禁用控件、显示「不可用」）为代码审查。
- **接口不可用降级**：测试机两个系统接口可用，降级路径为代码审查 + 离线端点失败用例部分验证。
- **已打开音频流不迁移的应用**：如 LoopbackTone 需要重开声音，界面显示「重开生效」并在下次打开音频流时应用；不是缺陷，已在文档与界面说明。
- **测试隔离与恢复**：自动化验证使用隔离数据目录与临时文件，结束后已删除；端点音量在测试后恢复初始值（输出 34%、输入 100%、均未静音）；未保留测试用 Run 键、测试诊断包或测试用音频策略；MSI 安装/卸载测试后程序目录、快捷方式与 ARP 项均无残留。
- **安装向导界面视觉**：MSI 的对话框表文本、尺寸与流程来自 WiX 官方 `WixUI_InstallDir`（中文本地化），并通过表数据检查确认；未逐屏人工点击走完整个向导（静默安装/卸载路径已完整实测）。
- **安装版自动更新端到端**：v0.4.1 发布时线上最新 Release 为 v0.4.0，低于当前版本，无法用真实更高版本演练「下载 MSI→启动 msiexec→退出旧进程→升级完成」；该路径的资产选择/版本比较/安装版识别已在单测与手工环境验证，`msiexec /i` 与 UAC 提权已单独实测。后续发布 v0.5.0+ 时建议补一次端到端验证。
- **检查更新预览**：检查更新卡片中的发行说明以纯文本显示 Markdown 原文（截断至 4000 字并滚动），未做富文本渲染；Gitee Release 正文较长时可在「打开发布页」查看完整排版。

## 9. 双源测速检查更新与 v0.4.2 发布验证（2026-12-29）

| 项目 | 状态 | 结果与证据 |
| --- | --- | --- |
| 双源阈值与回退逻辑（单元测试） | 通过 | `dotnet test`：**77 通过 / 0 失败**（构建 0 警告 / 0 错误）。阈值二进制单位验证：GitHub 恰好 1,048,576 B/s 通过、少 1 B/s 不通过；Gitee 恰好 512,000 B/s 通过、少 1 B/s 不通过。假客户端确定性覆盖：GitHub 达标直选且不请求 Gitee；GitHub 0.8 MB/s（低于 1 MB/s）而 Gitee 0.8 MB/s（高于 500 KB/s）时切到 Gitee；GitHub API 抛异常或超时回退 Gitee；两端低于阈值抛 `检查失败：…` 并含两端速度；用户取消直接抛出异常而不回退 Gitee。 |
| 文件大小格式化回归 | 通过 | 实测发现自定义数字格式 `0.1` 中 `1` 为字面字符，导致 57.8 MB 显示为 `581 MB`；改为 `0.0`（Invariant Culture）并新增 `FormatBytes_UsesProperDecimalPlaceholder` 回归测试（57.8 MB / 47.9 MB / 500 KB / 512 B 断言通过）。 |
| GitHub Releases 主发布 | 通过 | `https://github.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.2`（标签指向代码发布提交 `8d1ee25`）：含 MSI、便携 ZIP、发行说明与 `SHA256SUMS.txt` 四个附件。公开 API `/releases/latest` 返回 `v0.4.2`；公开 URL 下载 `SHA256SUMS.txt` 与本地逐字节一致；MSI/ZIP 分段请求返回 `206`（普通 URL 在开启 VPN 时验证通过，未绕参数用正常 GitHub IP 也返回 200/206）。 |
| Gitee Releases 镜像 | 通过 | `https://gitee.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.2`：包含同样 4 个附件；公开 `/releases/latest` 返回 `v0.4.2`；API 返回的资产 URL 已采用新路径 `/liuxcfreddy/AudioRoute/...`；公开下载 `SHA256SUMS.txt` 与本地逐字节一致（GitHub 与 Gitee 文件完全相同）。 |
| 模拟旧版本检查与真实下载（便携包 URL） | 通过 | 用同一套 v0.4.2 源码以 `-p:Version=0.4.1` 编 Debug 测试包（隔离数据目录，非发布产物）：点击「检查更新」后真实请求 GitHub API 并对选中 MSI/ZIP 地址做分段测速，显示 `发现新版本 v0.4.2`、`当前 v0.4.1 → 最新 v0.4.2 · 便携版（ZIP）`、`更新源：GitHub · 测速 4.73 MB/s · AudioRoute-0.4.2-win-x64-portable.zip · 57.8 MB`；点击下载后从选中的 GitHub 地址完整下载 `60,589,081` 字节文件，SHA-256 为 `712a17d9…ce5c`，与线上 `SHA256SUMS.txt` 完全一致。 |
| 安装版 MSI 0.4.1 → 0.4.2 升级安装 | 通过 | 在本机已装 0.4.1 的基础上执行 `AudioRoute-0.4.2-x64.msi /qn`（UAC 提权），返回码 0；Windows Installer Restart Manager 正常关闭旧进程；升级后 `ARP` 仅 1 项且 `DisplayVersion=0.4.2`，exe 文件版本 `0.4.2.0`（`ProductVersion 0.4.2+8d1ee25`），`DisplayIcon` 与开始菜单快捷方式图标路径正常，ARP 的帮助/关于/更新链接已更新为 GitHub 地址。 |
| 安装版实机检查更新（UpToDate 路径） | 通过 | 安装后的 v0.4.2 分别在隔离数据目录与用户正常数据目录下点击「检查更新」：真实测速 GitHub 分别达 `8.48 MB/s` 与 `7.17 MB/s`（≥ 1 MB/s），选中 GitHub 源并显示 `当前已是最新版本（最新发布 v0.4.2）。` `更新源：GitHub · 测速 …`；页面显示 `当前版本 v0.4.2 · 安装版`、关于区 `AudioRoute 0.4.2`、侧栏 `v0.4.2 · MIT`（设置截图已更新为本次实机截图）。 |
| Gitee 回退实机路径 | 部分验证（单测全覆盖） | 本机开启 VPN 后 GitHub 实测速度均 ≥1 MB/s，真实网络检查均走 GitHub；GitHub 低速/断连回退到 Gitee 的分支由上述确定性单元测试覆盖，Gitee 的公开 API、镜像 Release 与资产下载地址已单独实测可用。 |

## 10. v0.4.3 双主题、混合 DPI 多屏定位与页签高度修复（2026-12-30）

测试环境补充：主屏 1920×1080 @100%（96 DPI）位于 `(0,0)`，副屏 3200×2000 @200%（192 DPI）位于 `(1920,-410)`；另在 2026-12-30 核验 `dotnet format --verify-no-changes` 通过（无输出）。

| 项目 | 状态 | 结果与证据 |
| --- | --- | --- |
| 深色/浅色运行时可切换 | 通过 | 隔离数据目录启动 `--page settings`，UI Automation 依次点击「浅色」「深色」：`ui.json.theme` 由 `dark` → `light` → `dark`；`PrintWindow` 截图确认浅色为浅蓝白 + `#0078D4`、深色保持原深蓝黑；进程存活无 UI 异常日志。 |
| 浅色页面与快控小窗截图检查 | 通过 | 浅色下设置页、播放路由页、麦克风页、快控小窗均通过 `PrintWindow`/屏幕捕获检查，资源 key 无缺失；托盘快控小窗浅色卡片与蓝色强调正常。 |
| 混合 DPI 双屏快控小窗定位 | 通过 | 真实托盘左键消息（`CallbackMessage` + `WM_LBUTTONUP`）触发：主屏点击 → `(1494,630)-(1922,1034)` DPI 96；副屏点击 → `(4268,689)-(5124,1498)` DPI 192；主屏→副屏→主屏反复切换均落在点击屏幕工作区内且完整显示。 |
| 快控小窗页签切换高度锚定回归 | 通过 | 主屏 96 DPI 弹窗：初始 `(1494,560)-(1922,1034)`（高 474）→ 切「麦克风」`(1494,623)-(1922,1034)`（高 411）→ 切回「播放」`(1494,560)-(1922,1034)`（高 474），底部保持 `1034` 不变、切回后顶部恢复 `560`；重复切换一致。 |
| v0.4.3 打包 | 通过 | `tools\scripts\package.ps1`：测试 90/90 通过，Release 发布 0 警告 0 错误；产出 `AudioRoute-0.4.3-x64.msi`（50,252,398 字节，SHA-256 `2572cbff98356d900b36a3d720be142b0fae2d1a9552e9df436ecc324a8b90fb`）、`AudioRoute-0.4.3-win-x64-portable.zip`（60,593,057 字节，SHA-256 `c80da1079fc23f3831839e2f1ae4f5c3cebae0a6bfd2accb132100deb6e08b3c`）、`RELEASE_NOTES-v0.4.3.md` 与 `SHA256SUMS.txt`。 |
| 单元测试与格式/构建 | 通过 | `dotnet build`：0 警告 0 错误；`dotnet test`：90 通过 / 0 失败；`dotnet format --verify-no-changes --no-restore`：通过（退出码 0）；主题资源 key 深/浅各 51 个完全一致。 |

## 11. v0.4.4 启动检查更新、Windows 通知与官网动效（2026-12-30）

| 项目 | 状态 | 结果与证据 |
| --- | --- | --- |
| 启动检查逻辑（单元测试） | 通过 | `dotnet test`：**94 通过 / 0 失败**。新增 4 项：GitHub 可达时只请求 GitHub 且不调用测速；GitHub 抛异常时回退 Gitee；当前版本与线上一致时判定 `UpToDate` 且不生成通知；发现新版本时生成含最新版与当前版的 `UpdateNotification`。 |
| 代码规范与格式 | 通过 | `dotnet format AudioRoute.sln --verify-no-changes --no-restore`：退出码 0；`dotnet build AudioRoute.sln -c Debug`：0 警告 0 错误；`node --check site/assets/js/app.js`：通过。审阅中修正启动检查日志可读性、`UpToDate` 测试版本语义、移除官网未使用的 `.span-12` 样式，并同步「关于」与隐私说明文案。 |
| 官网首屏与响应式 | 通过 | 浏览器实测 `site/index.html`：无控制台错误；功能卡片 5 张（`span-7` + `span-5`、下方 3 张 `span-4`）；滚动驱动 `--sep` / `--depth` 更新，`prefers-reduced-motion` 下跳过动效；删除「实时电平同步」悬浮标签与功能页更新横幅后无残留引用。 |
| v0.4.4 打包 | 通过 | `tools\scripts\package.ps1`：测试 94/94 通过，Release 发布 0 警告 0 错误；产出 `AudioRoute-0.4.4-x64.msi`（50,248,302 字节，SHA-256 `57ae4d4bb1b8977b652794833a76606ba2272c0afeca5d23a9bbc6a56f669681`）、`AudioRoute-0.4.4-win-x64-portable.zip`（60,595,833 字节，SHA-256 `f437d8b06494f0ea0ab5f1d4a4cf695dca284a101040a461d18c93577d8c518f`）、`RELEASE_NOTES-v0.4.4.md` 与 `SHA256SUMS.txt`。 |

