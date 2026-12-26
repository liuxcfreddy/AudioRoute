# Changelog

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
