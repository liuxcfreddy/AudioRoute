# Changelog

本项目遵循 [Semantic Versioning](https://semver.org/lang/zh-CN/)；所有重要改动记录在此文件。

## 0.4.4 — 2026-12-30

### 新增：启动时检查更新并通过 Windows 通知提醒

- 应用启动后在后台执行一次轻量检查（依次请求 GitHub、失败时回退 Gitee Releases API，不做下载测速），发现新版本时通过托盘图标弹出 Windows 通知提醒，点击通知打开设置页；无新版本或网络失败时静默，不打扰用户。
- 设置页仍保留手动「检查更新」与下载/安装流程；不做后台自动下载或自动安装。设置页「关于」文案同步为「启动时检查更新（仅提醒，不自动安装）」。
- `UpdateService` 新增启动检查与通知文案构造，`TrayIconService` 支持 `Shell_NotifyIcon(NIF_INFO)` 通知与点击回调；补充 4 个启动检查单元测试（单元测试共 94 个）。

### 官网与文档

- 官网源码迁移到 `site/`（`index.html`、`assets/css/styles.css`、`assets/js/app.js`、`assets/screenshots/`），由 GitHub Pages Actions 部署，资源与页面逻辑拆分维护。
- 首屏示例窗口新增滚动驱动的深度交换动效：主窗上移、快控小窗下沉后前后景深互换并回到原坐标，尊重 `prefers-reduced-motion`；移除旧的「实时电平同步」悬浮标签与功能页更新横幅。
- 同步更新 README、官网、开发/产品/架构/测试文档与 v0.4.4 发行说明。

## 0.4.3 — 2026-12-30

### 新增：浅色皮肤（浅蓝白 + Windows 主题蓝）

- 新增深浅双主题资源字典（`Themes/Theme.Dark.xaml` / `Themes/Theme.Light.xaml`）与运行时切换服务 `Themes/ThemeManager.cs`；默认保持原深蓝黑配色。
- 浅色皮肤使用浅蓝白背景与 Windows 默认强调蓝 `#0078D4`，覆盖主窗口、托盘快控小窗、设备选择浮层、播放矩阵、提示条、滚动条与电平条。
- 设置 → 新增「外观」卡片，可切换 **深色 / 浅色**；选择写入 `ui.json` 的 `theme` 字段（`dark` / `light`），重启后保持，切换即时生效。
- 主窗口 DWM 标题栏深浅色属性与主题同步；新增 `AutomationProperties.Name` 便于 UI 自动化测试。

### 修复

- **快控小窗在混合 DPI 双屏上出现在错误屏幕且显示不完整**：改用物理像素 + Win32 `SetWindowPos` 按点击所在显示器的工作区定位；跨 DPI 显示器复用时先移入目标工作区触发 `WM_DPICHANGED` 再锚定。新增 `FlyoutPlacement` 纯函数与单元测试。
- **快控小窗切换「麦克风 / 播放」页签后错位吸底**：`SizeChanged` 触发时 HWND 仍为旧高度，导致用旧高度计算顶部位置、切回较高页签时窗口越过工作区底部；改为使用已布局完成的 `ActualHeight` 计算底边锚点，页签切回后恢复原始顶部位置。
- `dotnet format --verify-no-changes` 发现的 `AudioRouteController.cs` UTF-8 BOM 与 `.editorconfig` 冲突已修复。

### 规范与工程化

- 启用 `EnforceCodeStyleInBuild` 与 `AnalysisLevel=latest-minimum`，在 `.editorconfig` 中约束 file-scoped namespace 并记录有意保留的分析器豁免；新增 GitHub Actions CI（format verify + build + test）。
- 拆出 `FeedbackBannerStyler` 统一 4 个页面的反馈条样式；拆分大型 partial 文件：`AudioRouteController.Refresh.cs` / `.Commands.cs`、`PlaybackRoutesView.Matrix.cs`、`FlyoutWindow.Picker.cs`；托盘 P/Invoke 移入 `Interop/TrayNativeMethods.cs`。
- 补充核心音频服务非清理路径的调试日志、关键按钮的自动化名称；单元测试由 77 个增至 90 个（主题归一化/主题字典 key 一致性、快控小窗定位）。
- 版本号更新为 `0.4.3`；发行说明新增 `docs/releases/v0.4.3.md`。

## 0.4.2 — 2026-12-29

### 更新：检查更新双源测速选择（GitHub 优先，Gitee 镜像兜底）

- **GitHub 优先**：先请求 GitHub Releases API 检查连通性，再对当前版本类型对应的更新包下载地址做分段测速（最多采样 4 MB、最长采样 6 秒），实测速度 **≥ 1 MB/s（1,048,576 B/s）** 时选用 GitHub 进行版本检查与后续下载。
- **Gitee 镜像回退**：GitHub API 失败、超时、被限流或测速低于 1 MB/s 时自动改用 Gitee 镜像（`liuxcfreddy/AudioRoute`）；同样测速要求 **≥ 500 KB/s（512,000 B/s）** 才选用。
- **明确失败报错**：两端均不可用、无对应更新包或速度低于阈值时，设置页以警示色显示 **`检查失败：…`**，列出 GitHub 与 Gitee 各自的速度或失败原因。
- **界面与交互**：卡片说明写明两档阈值；检查过程实时显示当前正在检测哪个源；结果和更新卡片显示所选源与实测速度，回退时注明「GitHub 未达标，已自动切换」；「打开发布页」打开所选源（未检查时默认 GitHub Releases）；设置页显示当前版本类型（安装版/便携版）。
- **架构与脚本**：更新客户端拆分为通用 `ReleaseApiClient`（支持 GitHub `api.github.com` 与 Gitee `api/v5` 两个源），`UpdateService` 支持注入 `IUpdateReleaseClient` 便于确定性测试；`release-gitee.ps1` 默认仓库名改为 `AudioRoute`（用于同步 Gitee 镜像）。
- **仓库角色**：GitHub（`liuxcfreddy/AudioRoute`）为主仓库与主发布源，Gitee（`liuxcfreddy/AudioRoute`）为镜像；安装器 ARP 链接与 `RepositoryUrl` 指向 GitHub 主库；v0.4.2 安装包与便携包同时上传到 GitHub Releases 与 Gitee Releases（文件与 SHA-256 一致）。
- **同时修复**：更新卡片文件大小格式化字符串误写为 `0.1`（自定义数字格式中 `1` 为字面字符，导致 57.8 MB 显示为 `581 MB`），改为正确的 `0.0` 并补充回归测试。
- **测试**：`UpdateTests` 扩充双源选择、阈值边界、回退顺序、用户取消与资产 URL 归属测试，并补充文件大小格式化测试；单元测试总数由 57 增至 **77 个**。

## 0.4.1 — 2026-12-27

### 修复

- **安装版开始菜单与任务栏图标空白**：MSI 广告快捷方式增加显式 `Icon="AudioRoute.ico"` / `IconIndex="0"`；开始菜单快捷方式与运行中窗口的任务栏按钮均显示 AudioRoute 彩色图标（此前系统为广告快捷方式生成空白图标）。
- **ARP 图标**：安装时显式写入 `DisplayIcon=[INSTALLFOLDER]Assets\app.ico`，Windows「设置 → 应用 → 已安装的应用」显示应用图标。
- 版本号统一由 `Core/AppVersion.cs` 读取程序集版本（主窗口侧栏、设置页与诊断包不再各自维护回退版本号）；设置页关于文案更新为「不自动更新（仅手动检查）」。

### 新增：检查更新（Gitee Releases）

- 设置页新增「检查更新」卡片：显示当前版本；点击「检查更新」调用 Gitee API（`GET /api/v5/repos/liuxcfreddy/audio-route/releases/latest`）比较版本号，显示最新版本、更新包名称、发行说明与「打开发布页」按钮。
- 按版本类型自动匹配更新包：安装版（通过 HKLM Uninstall 的 `InstallLocation` 识别）选择 `AudioRoute-<ver>-x64.msi`，下载到 `%LOCALAPPDATA%\AudioRoute\updates\`，完成后调用 `msiexec /i`（UAC 提权）并自动退出当前进程；便携版选择 `AudioRoute-<ver>-win-x64-portable.zip`，下载后打开所在目录，提示退出后解压覆盖原目录。
- 下载支持进度条/百分比、取消（清理 `.download` 临时文件）与超时保护（检查 20 秒、下载 30 分钟）；Gitee 返回 403/429 时提示 API 频率限制；无已发布版本、无对应更新包或版本号无法识别时给出明确提示，不崩溃。
- 客户端不包含任何 Gitee Token，不做后台自动检查或自动更新；只有用户点击「检查更新」或下载时才访问网络。
- 新增 `Updates/UpdateModels.cs`、`Updates/UpdateService.cs`（含 `GiteeReleaseClient`、版本比较与更新包选择）；新增 20 个单元测试（Tags 解析/版本比较、Release JSON 解析、更新包选择、检查结果评估），共 57 个测试通过。

### 验证

- `dotnet build` 0 警告 0 错误；`dotnet test` 57/57 通过。
- 安装版 MSI：静默安装/卸载退出码 0；开始菜单快捷方式图标与任务栏按钮图标均为彩色品牌图标；ARP `DisplayIcon` 正确写入。
- 设置页 UI 自动化（隔离数据目录）：当前 0.4.1 对比线上 v0.4.0 提示「当前版本高于 Gitee 最新发布」；模拟旧版本 0.3.9 时发现 v0.4.0、选择便携 ZIP，下载 60.6 MB 后 SHA-256 与 `SHA256SUMS.txt` 一致；取消下载会清理临时文件。

## 0.4.0 — 2026-12-26

### 开源发布准备

- **开源许可**：新增 [MIT License](LICENSE)；`THIRD_PARTY_NOTICES.txt` 更新为 MIT 开源声明；发布目录同时包含 `LICENSE`。
- **贡献指南**：新增 [CONTRIBUTING.md](CONTRIBUTING.md)（开发环境、脚本、代码约定、测试与 PR 流程、Issue 报告要求）。
- **界面文案**：主窗口标题栏标识由「自用版」改为「开源版」；侧栏版本标识改为 `v0.4.0 · MIT`；设置页关于文案改为「MIT 开源 · 本地运行 · 无登录 · 无遥测 · 无自动更新」；程序集描述改为「开源的 Windows 11 音频路由与默认设备控制台」。
- **项目元数据**：`Directory.Build.props` 增加 `RepositoryUrl`、`PackageLicenseExpression`、`Copyright`。
- **文档重构**：
  - 重写根 `README.md` 为开源项目主页（功能特性、运行与构建、工作原理、验证、限制、贡献、许可、English 简介）；
  - `docs/01-product-and-ux.md` → [docs/product.md](docs/product.md)
  - `docs/02-architecture.md` → [docs/architecture.md](docs/architecture.md)
  - `docs/03-project-layout.md` → [docs/development.md](docs/development.md)（按实际实现重写：配置格式、匹配规则、日志/诊断、脚本与构建）
  - `docs/04-roadmap-and-risks.md` → [docs/roadmap.md](docs/roadmap.md)
  - `docs/testing/manual-checklist.md` → [docs/testing.md](docs/testing.md)
  - 新增 [docs/README.md](docs/README.md) 文档索引；
  - 全部文档去除「个人自用」定位，统一为开源项目表述，并修正与实现不一致的说明。
- **发布脚本**：`tools\scripts\publish.ps1` 复制 `LICENSE` 到发布目录。
- **截图**：重拍主窗口各页截图（展示「开源版」标识与 `v0.4.0 · MIT`），快控小窗截图沿用 v0.3.0。

### 新增：安装版（MSI）与双版本发行

- **安装版**：新增 `installer/AudioRoute.Installer`（WiX Toolset v6.0.2，`WixToolset.Sdk` + UI/Util 扩展，通过 NuGet 自动还原，无额外全局工具依赖）：
  - Windows Installer（MSI）x64 per-machine 包；默认安装到 `C:\Program Files\AudioRoute\`（`ProgramFiles6432Folder`），向导允许更改目录；
  - 中文标准安装向导（`WixUI_InstallDir`，`<Cultures>zh-CN</Cultures>`）：欢迎 → 许可协议（MIT，`License.rtf`）→ 安装目录 → 确认安装 → 进度 → 完成，完成页可选「立即启动 AudioRoute」；
  - 开始菜单（所有用户）创建 `AudioRoute\AudioRoute.lnk` 广告快捷方式，卸载时清理该文件夹；
  - 在「设置 → 应用 → 已安装的应用」（ARP）注册：ProductName/Publisher/Version、`ARPPRODUCTICON`、`ARPCOMMENTS`、帮助/关于/更新链接、`ARPINSTALLLOCATION`（写入 InstallLocation）、`ARPNOMODIFY`；
  - 固定 `UpgradeCode` + `MajorUpgrade`（新版本 MSI 自动替换旧版本）；`perMachine` 需要 UAC 提权；卸载不会删除 `%LOCALAPPDATA%\AudioRoute` 用户数据；
  - 安装包暂未做代码签名，可能触发 Windows「未知发布者」/SmartScreen 提示。
- **便携版**：`dist\AudioRoute\` 自包含绿色目录继续提供；新增 `AudioRoute-<ver>-win-x64-portable.zip`（顶层 `AudioRoute/` 目录、正斜杠 ZIP 条目、包含 `LICENSE`/`README.md`/`THIRD_PARTY_NOTICES.txt`）。
- **打包脚本**：新增 `tools\scripts\package.ps1`（测试 → publish → WiX MSI → 便携 ZIP → 发行说明复制 → `SHA256SUMS.txt`，产物输出到 `dist\release\`）；`tools\scripts\release-gitee.ps1` 可通过 Gitee API（`GITEE_TOKEN`）创建 Release 并上传资产。
- **发行说明**：新增 `docs\releases\v0.4.0.md`；README、CONTRIBUTING、开发指南与测试文档补充两个版本的下载、安装、卸载、自启路径与验证说明。
- **验证**：MSI 构建 0 警告 0 错误；UAC 提权静默安装/卸载均返回 0；安装后 `C:\Program Files\AudioRoute\AudioRoute.exe`（0.4.0.0）可从开始菜单快捷方式启动；ARP 表单与 `InstallLocation` 正确写入；卸载后程序目录、开始菜单文件夹与 ARP 项全部清除；便携 ZIP 解压后可独立运行。

## 0.3.0 — 2026-12-26

### 新增：总体输出音量与默认麦克风输入音量控制

- **总体输出音量（系统默认输出设备主音量）**：
  - 主窗口「播放路由」页顶部「系统默认输出」卡片新增一行：静音按钮 + 0–100 滑杆 + 百分比；
  - 快控小窗「播放」页签顶部默认输出卡片内新增同样的滑杆 + 静音按钮 + 百分比（卡片上半仍为切换默认输出的入口）；
  - 通过 `MMDevice.AudioEndpointVolume`（`IAudioEndpointVolume`）读写当前 Windows 默认输出（`eRender/eConsole`）的 `MasterVolumeLevelScalar` 与 `Mute`，等同于系统音量合成器里的输出设备主音量。
- **默认麦克风输入音量**：
  - 主窗口「麦克风」页新增「默认麦克风输入音量」卡片（右侧大号百分比 + 静音按钮 + 滑杆 + 当前设备名）；
  - 快控小窗「麦克风」页签顶部新增「系统默认麦克风输入音量」卡片（静音按钮 + 滑杆 + 百分比）；
  - 控制当前默认麦克风（`eCapture/eConsole`）的端点音量与静音；切换默认麦克风后自动显示新默认麦克风的值。
- 外部改变同步：程序每秒对账时重读端点音量/静音（隐藏托盘时 2 秒）；用键盘音量键、Windows 音量合成器或系统设置修改后，界面在 1–2 秒内同步；拖动滑杆期间快照刷新不会把滑块拉回（`IsMouseCaptureWithin`）也不会触发递归写入。
- 不支持的设备（部分由驱动独占音量的蓝牙免提/专用采集设备）或接口失败：滑杆/静音按钮禁用并显示「不可用」，主窗口警示横幅/麦克风提示条或快控小窗底部提示给出原因，不崩溃。
- 底层：`CoreAudioService` 新增 `EndpointVolumeInfo`、`GetDefaultEndpointVolume`、`TrySetDefaultEndpointVolume`、`TrySetDefaultEndpointMute`；`AudioRouteController` 新增 `SetOutputVolume`、`SetOutputMute`、`SetInputVolume`、`SetInputMute` 与快照字段 `OutputVolume/OutputMuted/OutputVolumeAvailable`、`InputVolume/InputMuted/InputVolumeAvailable`；静音切换记日志 `[audio.output]` / `[audio.input]`。
- 诊断：`diagnostics.json` 增加 `endpointVolume.output/input`（available/volume/muted）；`PolicyProbe` 新增 `endpoint-volume [--output] [--input] [--set 0..1] [--mute true|false]` 用于读写验证。
- 版本号 0.3.0；自测清单新增第 31–32 项，截图与文档同步更新（主窗口播放/麦克风、快控小窗播放/麦克风）。

### 实测

- 输出音量：主窗口滑杆 34% → 50%，探针回读 0.50；静音/取消静音读回 `muted=True/False`；快控小窗播放页签设 45% 回读 0.45 并静音/取消静音通过；外部通过探针设为 0.42/恢复 0.34 后主窗口滑杆同步为 42/34。
- 输入音量：主窗口滑杆 100% → 80%，探针回读 0.80；静音/取消静音读回 `muted=True/False`；快控小窗麦克风页签设 70% 回读 0.70 并静音/取消静音通过。
- 测试结束后已恢复初始值：输出 34% 未静音、输入 100% 未静音。`dotnet build` 0 警告 0 错误；`dotnet test` 37/37 通过。

## 0.2.1 — 2026-12-26

### 修复：应用缺少「系统默认」输出选项

- **主窗口播放路由矩阵**新增「系统默认」列（位于音源列与设备列之间，宽 120 DIP；音源列 286 DIP、设备列最小 158 DIP，宽度计算预留垂直滚动条，默认 1180 DIP 窗口 + 3 台设备时四列撑满且无横向滚动条）：
  - 应用当前跟随系统默认：该列高亮显示「✓ 系统默认」，右侧设备列均为「＋ 设为主输出」；
  - 应用已指定专用输出：该列显示「＋ 设为系统默认」，点击即清除该应用路由与 Windows 按应用输出策略，恢复跟随 Windows 默认输出（与原来的「清除路由」等效）。
  - 列头为同步图标 +「系统默认」+ 副标题「跟随系统默认输出」；矩阵宽度分配与重建签名计入新列与默认输出名称。
- **快控小窗应用设备选择覆盖层**顶部新增「系统默认」选项（同步图标 +「系统默认」+「跟随默认输出 · 当前 <设备短名>」）：选择后应用恢复跟随系统默认，行内输出按钮更新为「系统默认」，底部提示「已让 <应用> 跟随系统默认输出」。当前正跟随默认时该项高亮并在右侧打 ✓，自动化名称带 `（当前）`。设备列表中的 Windows 默认设备徽标由「系统默认」改为「默认设备」，避免与「跟随系统默认」混淆（点它表示把应用固定到该设备）。
- 快控小窗应用行未指定专用输出时，输出按钮文案由「跟随默认」改为「系统默认」，自动化名称相应改为 `…当前系统默认`。
- 控制器 `ClearRoute` 的日志与提示改为「已让 <应用> 跟随系统默认输出（清除专用路由）」/「已让 <应用> 跟随系统默认输出」；同时修复主窗口「清除路由」成功后旧错误横幅不清除的问题。
- 版本号 0.2.1；更新自测清单（新增第 30 项）与文档/截图。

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

首个公开版本（P0）。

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

- 见 README「已知限制」与 [测试与验收](docs/testing.md)。
