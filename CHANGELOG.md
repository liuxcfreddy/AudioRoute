# Changelog

## 0.2.0 — 2026-12-26

### 新增：全局默认输出切换

- 一键切换 Windows 默认输出设备：`DefaultDeviceAdapter.SetDefaultPlayback` 同时设置默认输出（eConsole）、默认多媒体输出（eMultimedia）与默认通信输出（eCommunications），逐角色回读校验；跟随系统默认输出的应用立即改用新设备，已单独指定路由的应用不受影响。
- 四个入口：
  - 主窗口「播放路由」页顶部「系统默认输出」设备条：当前默认高亮 + ✓，点其他在线设备药丸即切换；
  - 快控小窗「播放」页签顶部「系统默认输出」卡片：点击打开窗口内设备选择覆盖层（当前默认排最前并打勾），点选即切换并提示结果；
  - 「设备管理」页：在线且非默认的播放设备显示「设为默认」按钮，当前默认行显示「系统默认输出」徽标；
  - 托盘右键菜单：「系统默认输出」灰色分组 + 在线设备勾选项。
- 主窗口侧栏新增「系统默认输出」摘要；托盘悬停提示更新为「输出 · 麦克风（· N 路路由）」。
- 诊断页新增「当前默认输出」；三个渲染 role 不一致时提示「部分角色与其他输出设备不同」；`diagnostics.json` 增加 `multimediaPlayback` / `communicationsPlayback`。
- 「还原所有系统修改」说明更新：不改默认输出与默认麦克风。
- `PolicyProbe` 新增 `default-output [--set-name <子串> | --set <端点ID>]`；`list` / `default-output` 打印默认输出、默认多媒体输出、默认通信输出。
- 抽出 `PlaybackOutputList.ForSwitcher` 统一快控小窗、播放页设备条、托盘菜单的设备排序，新增 3 个单元测试（共 37 个）。
- 版本号升至 0.2.0；主窗口侧栏版本改为读取程序集版本（此前硬编码为 v0.1.0）。

### 修复

- 设备管理页顶部说明文字在水平 StackPanel 中溢出并与右侧按钮重叠；改为两列 Grid 约束文本宽度并更新说明文案。
- 主窗口隐藏时不再每 2 秒重建视觉树（仅可见时刷新）；托盘驻留暂停电平轮询、对账周期放宽到 2 s（v0.1.0 末次改动，随 0.2.0 发布）。

### 实测

- `PolicyProbe default-output`：Q27G2SD / JBL PS3300 / XIBERIA K03S 之间切换，三 role 回读均为 true。
- 主窗口设备条、快控小窗默认输出卡片（含覆盖层）、设备管理页「设为默认」均已通过 UI Automation + 探针回读验证并写入 `[audio.output]` 日志；托盘右键菜单项为代码审查 + 共用命令已验证（未自动化点击原生菜单）。
- `dotnet build` 0 警告 0 错误；`dotnet test` 37/37 通过。

## 0.1.0 — 2026-12-26

首个个人自用版本（P0）。

### 新增

- 播放路由：按应用选择播放主输出设备（Windows `AudioPolicyConfig`，与系统音量合成器同源），矩阵点击设为主输出；每应用音量滑杆、静音、实时电平；搜索与「只看已路由」；`PendingActivation`「重开生效」状态。
- 麦克风：全局选择 Windows 默认麦克风（同时设置默认输入与默认通信输入，双 role 回读校验）；监听系统默认设备变化自动同步。
- 托盘与快控小窗：自封装 `Shell_NotifyIcon` + 原生菜单；右下角无边框圆角快控面板；120 ms 延迟失焦收回 + 120 ms 动画；内部覆盖层设备选择器；播放/麦克风页签；单实例与第二实例唤醒。
- 主窗口：无边框圆角深色 Fluent 风格，播放路由 / 麦克风 / 设备管理 / 设置 / 诊断五页；首次启动欢迎引导卡片。
- 设置：开机自启（HKCU Run）、主输出断开自动回退、日志级别。
- 诊断：能力探测、当前默认麦克风、最近 50 条事件、诊断包 ZIP（脱敏、无音频）、重新应用当前路由、还原所有系统修改（带确认对话框）。
- 数据：`%LOCALAPPDATA%\AudioRoute` 下 `routes.json` / `ui.json` 原子写入、每份配置保留 3 份备份、损坏自动回退并隔离坏文件。
- 工具：`tools/PolicyProbe`（list / app-output / default-mic / snapshot / capture / session-volume / clear-all）、`tools/LoopbackTone`。
- 脚本：`bootstrap` / `build` / `test` / `run` / `publish` / `clean` / `make-icon`（PowerShell 5.1 兼容）。
- 测试：34 个 xUnit 单元测试（快控状态机、存储/恢复/配置归一化、格式化/端点打包/身份、诊断导出）。
- 发布：`dist/AudioRoute` 自包含 win-x64 绿色版（约 133 MB）。

### 修复（开发中实测发现）

- `AudioPolicyConfig` 的设备 ID 需要打包成 `\\?\SWD#MMDEVAPI#<id>#{e6327cad-dcec-4949-ae8a-991e976a79d2}`，直接传端点 ID 会 `E_INVALIDARG`。
- `IPolicyConfig` 的 COM 客户端不能跨 STA（UI 线程）→ MTA（`Task.Run`）复用，否则 `E_NOINTERFACE`；改为每次调用现场创建/释放。
- 周期刷新完成后未触发 `StateChanged`，界面不更新；已补。
- 快控小窗从播放页签切到麦克风页签时两页内容重叠；`RefreshFromController` 重新计算页签可见性修复。
- 快控小窗底部默认麦克风长名称被截断；增加短名称显示（完整名保留在 Tooltip）。
- 主窗口应用少时矩阵列右侧空白过大；输出列改为随可用宽度自动伸展。

### 已知限制

- 见 README「已知限制 / 尚未在本机覆盖的验证」与 `docs/testing/manual-checklist.md`。
