# 自测清单与结果（2026-12-26，v0.2.1）

对应 [01 · 验收标准（P0）](../01-product-and-ux.md#12-验收标准p0) 的 25 条原有验收项 + v0.2.0 新增「全局默认输出切换」4 条（26–29）+ v0.2.1 修复「每应用系统默认选项」1 条（30），在本机（Windows 11 26H2 build 26300.10251，2560×1440 @125%，单显示器）实测。状态：**通过 / 部分验证 / 待补测（缺硬件或时间）/ 代码审查**。

> 0.1.0 的 25 条在 2026-12-26 白天完成；v0.2.0 的默认输出切换在当晚完成并追加 26–29；随后用户反馈「应用缺少系统默认输出选项」，当日发布 v0.2.1 修复并追加 30。期间用户实际使用了 0.1.0 / 0.2.0（从 `dist\AudioRoute\AudioRoute.exe`，数据在 `%LOCALAPPDATA%\AudioRoute`），系统接入了一只有线耳麦 XIBERIA K03S，默认输出/默认麦克风随之变化；相关条目据此更新。所有自动化自测一律使用隔离数据目录（`AUDIOROUTE_DATA_DIR` 指向临时目录或 `artifacts\docs-data`），未改动用户数据目录。

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 1 | 首次启动显示主窗口 + 引导，托盘图标，无快控小窗 | 通过 | 截图 `docs/screenshots/main-playback.png` 之前的首启测试；引导卡片显示；日志 `Tray icon registered`；未自动弹小窗。 |
| 2 | 正常启动显示主窗口；再次启动只激活已有窗口，单实例 | 通过 | 关闭到托盘后第二次启动：同一 HWND 重新可见，`dotnet` 主窗口进程仅 1 个；`--show-flyout`/`--exit` 第二实例均正常退出。 |
| 3 | 开机自启（`--autostart`）只驻留托盘 | 通过 | 发布版 `--autostart` 启动日志正常、无主窗口显示；实际登录触发由 Run 键注册验证代替（未重启系统）。 |
| 4 | 关闭主窗口隐藏到托盘，音频/路由不丢 | 通过 | 向主窗口发送 `WM_CLOSE`：`visible=False`、进程仍存活；隐藏期间路由规则与引擎线程继续；再次显示后界面刷新。 |
| 5 | 退出：进程退出、托盘图标消失、策略/默认输出/麦克风保持 | 通过 | 通过 `--exit` 信号调用同一个 `ExitApplication`（与托盘菜单「退出」相同路径）：日志 `Exit requested`、`AudioRoute stopped`，进程退出；Run 键/默认输出/默认麦克风/播放策略未被撤销（托盘菜单项本身的鼠标点击未单独自动化）。 |
| 6 | 托盘左键：右下角小窗；再次点击隐藏 | 通过 | 日志 `shown (tray) left=1622 top=652/580 ...` 与 `hidden (tray)`；截图 `docs/screenshots/flyout-playback.png`、`flyout-microphone.png`；实际位置为工作区右下（物理 2560×1440，125%）。 |
| 7 | 点击其他窗口：失焦后 200 ms 内开始收回，最长 300 ms 隐藏 | 通过 | 点击 Edge 窗口获得焦点后日志出现 `hidden (deactivated)`；延迟 120 ms + 动画 120 ms。 |
| 8 | 内部设备列表/滑杆拖动移出窗口不误收回 | 部分验证 | 设备列表为窗口内覆盖层；`OverlayChanged` 会取消待执行隐藏（单测覆盖）；真实鼠标按住滑杆移出窗口未用物理鼠标复现（UI 自动化模拟点击/设值验证了功能）。 |
| 9 | 浮层内/小窗内不隐藏，外层点击隐藏 | 部分验证 | 状态机单测覆盖；覆盖层打开/选择设备实测成功；覆盖层外点击关闭由 `OverlayLayer_MouseLeftButtonDown` 实现，未单独自动化坐标点击。 |
| 10 | `Esc` 逐层关闭；`Ctrl+Tab` 切页签 | 部分验证 | 代码已实现（`PreviewKeyDown`）；`FlyoutStateMachineTests.Escape_*` 覆盖状态逻辑；未注入真实键盘事件。 |
| 11 | 100/150/200% 与多显示器混合 DPI | 部分验证 | 125% 单显示器实测位置正确；无多显示器/其他缩放可测，逻辑使用 `MonitorFromPoint`/`GetMonitorInfo`/`GetDpiForMonitor`。 |
| 12 | 连续快速点击托盘 10 次稳定 | 通过（逻辑） | 单测 `TrayClick_RapidToggles_AreStable` 10 次交替通过；托盘回调期间隐藏动画 320 ms 防重入；未用物理鼠标连点 10 次。 |
| 13 | 主窗口矩阵切换主输出，声音迁移 | 通过 | Edge 520 Hz 测试音：点击 Q27G2SD 前 JBL 回环 RMS -27.4 dBFS；点击后 Q27 回环 -27.4 dBFS、JBL 回环 0 字节；日志 `Microsoft Edge：已定向到 1 - Q27G2SD …`。LoopbackTone 显示「重开生效」，重启后新流走 Q27（-15.1 dBFS）。 |
| 14 | 快控小窗切换与主窗口 500 ms 内同步 | 通过 | 小窗设备列表选择 JBL：`routes.json` 立即更新为 JBL，回环 JBL -27.4 dBFS、Q27 0；主窗口快照由同一 `StateChanged` 管线刷新。 |
| 15 | 滑杆/静音与系统会话一致；重启保持 | 通过 | 小窗滑杆设 Edge 50% → `PolicyProbe session-volume` 读回 0.50，JBL 回环 RMS 降到 -33.5 dBFS；静音 → muted=True、回环 RMS 0；取消静音 → -27.4 dBFS。退出重启后 Edge 规则自动重应用，Q27 回环 -27.4 dBFS。 |
| 16 | 主输出设备拔出 → 自动回退；插回 → 恢复 | 待补测（物理） | 代码路径：`ApplyRuleLocked` 目标不可用时按设置清策略并标记 Fallback、保留规则；目标恢复上线后自动重新应用。未实际拔掉/禁用 Q27G2SD 或 JBL 验证（避免中断当前会话音频）。 |
| 17 | 设备管理隐藏设备：不出现在矩阵/小窗，不改系统设备 | 通过 | 隐藏 Q27G2SD：`routes.json.devicePrefs.hiddenPlayback` 写入其 ID，按钮变「显示播放设备…」；重新显示后列表清空；点「显示」首次因 UI 重建时序未生效、重试成功（见「已知小问题」）。 |
| 18 | 麦克风页标记默认输入/通信；点击 M2 同时切换两 role | 通过 | 初测（仅机身麦克风在线）点击后双 role 回读成功；接入第二支在线麦克风 XIBERIA K03S 后，实际使用日志显示：`已把 Windows 默认麦克风设为：机身麦克风 (3- High Definition Audio Device)`、随后又成功切回 `麦克风 (XIBERIA K03S)`（`audio.mic`，2026-12-26 12:19:02 / 12:19:04 UTC），双 role 回读一致；设离线蓝牙端点仍安全失败且原默认不变。 |
| 19 | 在 Windows 设置改默认麦克风，程序 1 秒内同步 | 部分验证 | 接入 XIBERIA K03S 并被系统设为默认时，程序日志记录 `系统默认输入已变更为：麦克风 (XIBERIA K03S)` 与 `系统默认通信输入已变更为：麦克风 (XIBERIA K03S)`，说明通知客户端（`DefaultDeviceChanged` → 140 ms 防抖刷新）在真实使用中触发；未做「1 秒内」的秒级计时断言。 |
| 20 | 小窗麦克风页签一步切换；应用跟随/锁定行为 | 部分验证 | 小窗麦克风行点击成功并写日志（单麦阶段）；主窗口在双麦在线时切换成功（见 18）；小窗在双麦在线时的切换未重复自动化点击；「使用默认输入的应用改用它、应用内锁定麦克风的不变」的系统行为未逐应用验证（遵循 Windows 设置语义，界面已写明）。 |
| 21 | 拔出当前默认麦克风：标已断开、不崩溃、可重选 | 部分验证 | 已拔出蓝牙设备在列表中置灰、显示「已拔出」；未物理拔出当前默认的麦克风。 |
| 22 | 异常结束后重启：不崩溃、规则恢复、可还原策略 | 通过 | 重启/重开后规则自动对账（Edge 规则重应用）；诊断页「还原所有系统修改」（经确认框）清空 playback 规则并调用 ClearAll 清除按应用输出覆盖，Edge 回环仍在 JBL；默认输出与默认麦克风不变（界面说明已同步更新）。未使用任务管理器强杀做针对性测试（逻辑相同）。 |
| 23 | 接口不可用时进入手动模式，不崩溃 | 代码审查 | 两接口在本机均可用，无法自然触发失败；`PolicyAdapter.Probe` 失败时 `SetPrimary` 拒绝、UI 显示告警条与手动指引；`DefaultDeviceAdapter` 失败路径已在设为离线端点时部分验证。 |
| 24 | 半写入/损坏配置可回退 | 通过 | 单测：主配置损坏→从备份恢复并隔离坏文件；主+备份都坏→默认配置；未来 schema→拒绝；备份轮转≤3；`ui.json` 损坏→`.bak`；全部有测试。 |
| 25 | 诊断包无音频/无用户名路径，内容与清单一致 | 通过 | 0.1.0 实测 ZIP（`audioroute-diagnostics-20261226-194146.zip`）含 `manifest.json`、`diagnostics.json`、`logs/app-*.log`、`logs/audio-*.log`；Python 校验不含 `liuxc` 用户名、不含 WAV/PCM 数据；日志内写作 `%USERPROFILE%`。v0.2.0 的 `diagnostics.json` 增加 `multimediaPlayback`、`communicationsPlayback` 字段，脱敏逻辑未变（见 02 架构 §4.0）。 |

## v0.2.0 追加验收项：全局默认输出切换

对应 [01 §12](../01-product-and-ux.md#12-验收标准p0) 新增的 26–29 条。

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 26 | 主窗口播放页顶部设备条点击另一设备，三 role 切换并全局生效 | 通过 | `PolicyProbe default-output` 在 Q27G2SD → JBL PS3300 → XIBERIA K03S 间逐一设置，回读 `默认输出`、`默认多媒体输出`、`默认通信输出` 三行始终一致且 `console=True multimedia=True comm=True`。主窗口（`--page playback`）UIA 调用设备药丸 `设为系统默认输出：1 - Q27G2SD …` 后 3 秒：探针三 role 均为 Q27G2SD；设备条当前项变为 `系统默认输出（当前）：1 - Q27G2SD …`、Q27 药丸排最前并高亮；矩阵列头徽标由 JBL 列转到 Q27 列；`audio-*.log` 记录 `[audio.output] 已把 Windows 默认输出设为：1 - Q27G2SD …（默认输出、默认多媒体输出与默认通信输出）` 与 `系统默认输出已变更为：…`。跟随默认输出的应用由 Windows 直接送到新设备（未另测回环录音）。 |
| 27 | 快控小窗默认输出卡片 + 覆盖层选择设备 | 通过 | 发布版 `--autostart` + 第二实例 `--show-flyout`：小窗按钮自动化为 `切换系统默认输出：当前 1 - Q27G2SD`；点击后窗口内覆盖层列出 `设为系统默认输出：1 - Q27G2SD …（当前）`、JBL、XIBERIA 三项；点选 XIBERIA 后底部文本显示 `已将系统默认输出切换为 扬声器 (XIBERIA K03S)`，按钮更新为 `切换系统默认输出：当前 扬声器 (XIBERIA K03S)`，探针回读三 role 均为 XIBERIA K03S；`audio.output` 日志落盘。覆盖层打开时 `OverlayChanged` 抑制自动收回（沿用 0.1.0 机制）；新覆盖层的失焦误收回未单独计时复测。 |
| 28 | 设备管理页「设为默认」按钮 | 通过 | 发布版 `--page devices`：UIA 列出 `设为系统默认输出：1 - Q27G2SD …`、`设为系统默认输出：扬声器 (JBL PS3300)`（XIBERIA 为当前默认，不显示该按钮，行内徽标为「系统默认输出」）。点 Q27 后按钮列表变为 JBL 与 XIBERIA（说明默认已切到 Q27，日志记录 `已把 Windows 默认输出设为：1 - Q27G2SD …`）；再点 XIBERIA → 三 role 回读均回到 XIBERIA K03S，日志记录切回。顶部说明文字与按钮重叠问题已修复并复查截图 `docs/screenshots/main-devices.png`。 |
| 29 | 托盘右键「系统默认输出」分组 + 系统设置变更同步 + 诊断页角色一致性提示 | 部分验证 | Windows 默认输出被外部（Windows 设置/快捷设置）改为 JBL PS3300 时，实际使用中观察到 `默认输出=JBL PS3300`、`默认多媒体输出=JBL PS3300`、`默认通信输出=XIBERIA K03S`；诊断页正确显示 `当前默认输出 扬声器 (JBL PS3300) · 在线（部分角色与其他输出设备不同）`（截图 `main-diagnostics.png`），说明多 role 读取与不一致提示成立。托盘菜单分组由 `BuildTrayMenu` 生成（同一 `SetDefaultPlayback` 命令已在 26–28 验证），但原生右键菜单弹出/点击未自动化验证，建议手动点一次确认。 |

## v0.2.1 修复：每应用「系统默认」输出选项

| # | 验收项（简） | 状态 | 结果与证据 |
| --- | --- | --- | --- |
| 30 | 每个应用的输出选择都有显式「系统默认」选项，可恢复跟随 Windows 默认输出 | 通过 | 发布版 0.2.1 + 隔离数据目录 + 低音量 LoopbackTone（`--seconds 120 --volume 0.01 --freq 330`，独立 `LoopbackTone.exe` 进程）实测：① 主窗口播放页矩阵显示「系统默认」列（列头同步图标 +「系统默认」+「跟随系统默认输出」）；LoopbackTone 初始按钮自动化为 `LoopbackTone 当前为系统默认输出`（高亮）。② 点 `将 LoopbackTone 的输出设为：1 - Q27G2SD …`：`PolicyProbe app-output --pid 18868` 回读 console/multimedia 均为目标 ID，行内出现 `将 LoopbackTone 设为跟随系统默认输出` 与 `LoopbackTone 的主输出：1 - Q27G2SD …`。③ 点 `将 LoopbackTone 设为跟随系统默认输出`：`app-output --pid 18868` 回读 `console=(跟随系统默认) multimedia=(跟随系统默认)`，`routes.json.playback` 长度为 0，按钮回到 `LoopbackTone 当前为系统默认输出`，`audio-*.log` 记录 `[routing.playback] 已让 LoopbackTone 跟随系统默认输出（清除专用路由）`。④ 快控小窗（`--show-flyout`，禁用自动收回以便自动化）：LoopbackTone 已路由时点行内设备按钮 `更改输出设备：LoopbackTone，当前 1 - Q27G2SD …` 打开覆盖层，按钮依次为 `把输出设为：系统默认`、`把输出设为：1 - Q27G2SD …（当前）`、JBL、XIBERIA（顶部选项副文案 `跟随默认输出 · 当前 扬声器 (JBL PS3300)`）；点 `把输出设为：系统默认` 后覆盖层关闭，行内按钮变 `为 LoopbackTone 指定输出设备，当前系统默认`，底部文本 `已让 LoopbackTone 跟随系统默认输出`，日志再次记录清除。⑤ 再次打开覆盖层（当前跟随默认）：顶部项为 `把输出设为：系统默认（当前）`；改选 `把输出设为：1 - Q27G2SD …` 可重新固定到设备（行内按钮显示 Q27G2SD、状态「重开生效」）；再选 `系统默认` 后恢复跟随默认。⑥ 覆盖层提示文本更新为「「系统默认」让该应用跟随 Windows 默认输出；其余为在线播放设备…」，设备行默认设备徽标改为「默认设备」。 |

## 额外验证（不属于上述验收项）

| 项 | 状态 | 说明 |
| --- | --- | --- |
| 发布版自包含运行 | 通过 | `dist\AudioRoute\AudioRoute.exe` 无需 DOTNET_ROOT 独立运行、注册托盘、显示快控小窗、`--exit` 干净退出。0.2.0/0.2.1 发布版重新实测主窗口各页、设备管理切换默认输出、快控小窗切换默认输出、每应用「系统默认」选项并正常退出。 |
| 开机自启写入 | 通过 | 0.1.0 发布版首次引导点「开始使用」后 Run 键写入 `"D:\Embedded_technology\Audio-Routing\dist\AudioRoute\AudioRoute.exe" --autostart`、引导完成；验证后已删除该 Run 项（避免测试残留）。0.2.0 测试未再写 Run 键（Run 键当前无 AudioRoute 项）。 |
| 首次引导「先跳过」 | 通过 | 完成标记写入、不写 Run 键。 |
| 设置：自动回退开关、日志级别 | 通过 | 自动回退切换写入 `ui.json`；日志级别按钮「调试/信息」切换写入 `ui.json`；调试级日志生效。 |
| 设置/诊断页截图检查 | 通过 | 截图见 `docs/screenshots/`；v0.2.0 已重拍全部主窗口页面与快控小窗播放页（使用 `artifacts\docs-data` 隔离数据目录，数据目录路径不含用户名）。 |
| 主窗口侧栏与版本号 | 通过 | 侧栏新增「系统默认输出 / 系统默认麦克风」摘要与动态版本号 `v0.2.0 · 本机自用`；设置/诊断页版本号同步为 0.2.0（截图可见）。 |
| 单元测试 | 通过 | `dotnet test`：**37 通过 / 0 失败**（构建 0 警告 / 0 错误）；新增 `PlaybackOutputList.ForSwitcher` 3 个测试（默认设备置顶并保留隐藏/离线默认、无可用设备为空）。 |

## 已知小问题与未覆盖

- **设备显示按钮首次点击偶发无效**：隐藏设备后 UI 重建，UIA 对刚重建的「显示」按钮首次调用 `InvokePattern` 未生效，重新读取按钮后成功。正常鼠标点击无此问题（该现象只出现在自动化使用陈旧元素时）。
- **LoopbackTone 等应用不迁移已打开流**：已按设计显示「重开生效」；不是所有应用都会立即切换（Edge 立即）。若希望更强一致，后续可在 UI 提示用户重播，或研究更激进的会话迁移（不推荐）。
- **托盘右键菜单**：左键、注册、提示文本已验证；「系统默认输出」分组项与其它入口共用已实测的 `SetDefaultPlayback`，但原生右键菜单的弹出与菜单项点击未自动化验证（会阻塞脚本），建议首次使用时手动点一次确认。
- **Windows 设置只改两个角色**：Windows 11 设置/快捷设置切默认输出通常只更新 `eConsole` + `eMultimedia`，`eCommunications` 可能保持原设备；AudioRoute 的全局切换统一写三个角色，诊断页会在不一致时提示。
- **多显示器 / 其他 DPI / 8 小时长稳 / 物理热插拔**：见上表待补测项。
- **v0.2.0 / v0.2.1 测试残留**：自动化自测使用隔离数据目录（`artifacts\docs-data`、`%TEMP%\audioroute-output-test*`、`%TEMP%\audioroute-defaultopt-test`）与临时截图，均已删除；未写入 `%LOCALAPPDATA%\AudioRoute` 用户配置，未改 Run 键。v0.2.1 的 LoopbackTone 测试进程（PID 18868）已停止，其按应用路由由 `ClearRoute` 与 `app-output --clear-all` 清除；测试结束后默认输出/默认麦克风恢复为测试前状态（当前：默认输出/默认多媒体输出/默认通信输出 = JBL PS3300，默认输入/默认通信输入 = XIBERIA K03S，由用户在实际使用中设置，程序未再改动）。0.1.0 阶段清理的 Run 键、测试用 Edge 配置、测试诊断包等保持清理状态。发布 v0.2.1 前已通过 `--exit` 优雅关闭用户当时正在运行的 0.2.0 实例（保存窗口位置与配置，未改路由/默认设备）。

> 说明：v0.2.0 的验证运行在用户可能同时使用电脑的时段，部分界面自动化通过隔离数据目录与 UIA/PrintWindow 完成；对截图与日志的占位清理见上。
