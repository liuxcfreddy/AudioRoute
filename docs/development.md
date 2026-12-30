# 开发指南

本文档面向参与 AudioRoute 开发的贡献者，介绍仓库结构、文件约定、运行时数据、配置格式、日志诊断、依赖与构建发布流程。产品交互见 [产品与交互设计](product.md)，架构原理见 [技术架构](architecture.md)。

## 1. 组织原则

1. **单仓库、单应用项目**：UI、路由、互操作、存储、诊断都在 `src/AudioRoute.App`；只有需要独立运行的探针/测试工具才拆到 `tools/` 下的控制台小项目。
2. **源码与产物分离**：`src/`、`tests/`、`tools/`、`docs/` 与根目录配置文件入库；`dist/`、`artifacts/`、`bin/`、`obj/` 不入库。
3. **程序与用户数据分离**：程序放在任意目录（自包含绿色目录）；配置、日志、缓存等放在 `%LOCALAPPDATA%\AudioRoute\`。
4. **支持双版本发行，无驱动、无外部音频软件依赖**：便携版由 `dotnet publish` 生成自包含目录；安装版用 WiX 打成 per-machine MSI；开机自启由程序写当前用户的 `Run` 键；自包含发布不要求目标机器安装 .NET 运行时。
5. **只有 C# 一种语言**：没有跨语言 DTO/契约；配置结构由文档、单元测试与 `schemaVersion` 校验共同约束。

---

## 2. 仓库结构

当前结构（v0.4.4，94 个单元测试）：

```text
Audio-Routing/
├─ README.md · LICENSE · CONTRIBUTING.md · CHANGELOG.md · THIRD_PARTY_NOTICES.txt
├─ AudioRoute.sln · Directory.Build.props · Directory.Packages.props · global.json
├─ .editorconfig · .gitattributes · .gitignore
│
├─ docs/
│  ├─ README.md                         # 文档索引
│  ├─ product.md                        # 产品与交互设计（含 32 条验收标准）
│  ├─ architecture.md                   # 技术架构
│  ├─ development.md                    # 本文档
│  ├─ roadmap.md                        # 路线图、风险与执行复盘
│  ├─ testing.md                        # 测试与验收记录
│  ├─ releases/v0.4.4.md                # 当前发行说明（GitHub Release 正文与镜像正文；历史版本保留）
│  └─ screenshots/                      # 产品文档 / README 使用的主窗口各页与快控小窗截图
│
├─ site/                                # GitHub Pages 官网（独立静态站点，由 .github/workflows/pages.yml 发布）
│  ├─ index.html                        # 落地页标记（样式/脚本独立拆分）
│  ├─ .nojekyll
│  ├─ favicon-32.png · favicon-64.png · favicon.ico · apple-touch-icon.png
│  └─ assets/
│     ├─ css/styles.css                 # 官网样式（CSS 变量驱动深色→浅色滚动过渡）
│     ├─ js/app.js                      # 交互脚本（双源测速下载、滚动主题、图库、演示控件）
│     └─ screenshots/                   # 官网专用截图（hero + gallery 深/浅成对截图）
│
├─ installer/AudioRoute.Installer/      # 安装版（Windows Installer，WiX Toolset v6）
│  ├─ AudioRoute.Installer.wixproj      # WixToolset.Sdk/6.0.2；引用 UI/Util 扩展；输出 MSI 到 dist\installer
│  ├─ Package.wxs                       # perMachine + x64；Program Files\AudioRoute；开始菜单/ARP/升级/启动
│  └─ License.rtf                       # 安装向导许可协议页显示的 MIT 许可文本
│
├─ src/AudioRoute.App/                  # 正式应用（WPF，net10.0-windows，单进程）
│  ├─ AudioRoute.App.csproj · app.manifest（PerMonitorV2 DPI）· App.xaml(.cs) · GlobalUsings.cs
│  ├─ Core/AudioRouteController.cs      # 状态权威入口（partial：.Refresh.cs / .Commands.cs）：刷新/对账、命令、持久化、事件环；AppVersion.cs 统一版本号
│  ├─ Updates/                          # GiteeReleaseClient（Release JSON 解析/下载）、UpdateService（版本比较、更新包选择、启动安装）、UpdateModels.cs
│  ├─ Models/
│  │  ├─ ConfigModels.cs                # RoutesConfig / PlaybackRule / SceneConfig / UiConfig
│  │  ├─ RuntimeModels.cs               # AudioDeviceItem / MicrophoneDeviceItem / AudioAppItem / AppSnapshot
│  │  └─ DisplayFormatting.cs           # DeviceDisplay.ShortName + PlaybackOutputList.ForSwitcher
│  ├─ Audio/CoreAudioService.cs         # NAudio：端点枚举、默认设备、端点主音量/静音（IAudioEndpointVolume）、会话句柄、峰值、通知客户端
│  ├─ Routing/
│  │  ├─ PolicyAdapter.cs               # 按应用播放端点：Pack/Unpack SWD ID、Set/Get/Clear/ClearAll
│  │  └─ DefaultDeviceAdapter.cs        # IPolicyConfig：默认输出（eRender × 3 role）与默认麦克风（eCapture × 2 role）切换 + 回读
│  ├─ Interop/
│  │  ├─ AudioPolicyConfig.cs           # IAudioPolicyConfigFactory 原始 vtable（槽位 25/26/27）
│  │  ├─ PolicyConfigClient.cs          # IPolicyConfig COM 互操作（SetDefaultEndpoint）
│  │  ├─ HString.cs · ProcessResolver.cs · IconExtractor.cs · NativeMethods.cs
│  ├─ Storage/AppPaths.cs · AtomicJsonFile.cs · RouteStore.cs · UiSettingsStore.cs
│  ├─ Diagnostics/AppLog.cs · EventRing.cs · DiagnosticsExporter.cs
│  ├─ Shell/
│  │  ├─ TrayIconService.cs             # 自封装 Shell_NotifyIcon + 原生菜单（P/Invoke 在 Interop/TrayNativeMethods.cs）
│  │  ├─ SingleInstanceService.cs · AutostartService.cs
│  │  ├─ FlyoutStateMachine.cs          # 纯逻辑失焦/托盘状态机（可单测）
│  │  ├─ FlyoutController.cs · FlyoutPlacement.cs · FlyoutWindow.xaml(.cs) · FlyoutWindow.Picker.cs
│  │  └─ MainWindow.xaml(.cs) · IAudioRoutePage.cs
│  ├─ Views/PlaybackRoutesView(.Matrix.cs) · MicrophoneView · DevicesView · SettingsView · DiagnosticsView (.xaml/.cs)
│  ├─ ViewModels/MicRowVm.cs · DeviceRowVm.cs
│  ├─ Controls/MeterBar.cs · FlyoutAppRow.xaml(.cs) · FeedbackBannerStyler.cs
│  ├─ Themes/Theme.xaml（字体）· Theme.Dark.xaml · Theme.Light.xaml · ThemeManager.cs · Controls.xaml # 自绘 Fluent 双主题（无 WPF-UI）
│  └─ Assets/app.ico                    # 多尺寸图标，同时复制到输出目录供托盘加载
│
├─ tests/AudioRoute.Tests/              # xUnit（90 个测试）
│  ├─ FlyoutStateMachineTests.cs        # 快控小窗状态机（10）
│  ├─ FlyoutPlacementTests.cs           # 混合 DPI 多屏物理像素定位与页签高度切换底边锚定（5）
│  ├─ ThemeTests.cs                     # 主题值归一化、深浅主题 key 一致性（8）
│  ├─ StorageTests.cs                   # 原子写/备份恢复/损坏回退/配置归一化（13）
│  ├─ FormattingAndRoutingHelperTests.cs# 短名称/端点打包/路径/应用身份/默认输出切换排序/文件大小格式化（14）
│  ├─ DiagnosticsExporterTests.cs       # 诊断包脱敏与无音频校验（1）
│  └─ UpdateTests.cs                    # 更新版本解析、双源测速选择与回退阈值、更新包选择（39）
│
├─ tools/
│  ├─ PolicyProbe/                      # list / app-output / default-output / default-mic / endpoint-volume / snapshot / capture / session-volume
│  ├─ LoopbackTone/                     # 指定设备播放正弦测试音，用于端到端回环验证
│  └─ scripts/                          # _common · bootstrap · build · test · run · publish · package · release-gitee · set-gitee-token · clean · make-icon（PowerShell 5.1）
│
├─ dist/AudioRoute/                     # 发布产物（.gitignore 忽略；自包含绿色目录约 133 MB）
└─ artifacts/                           # 测试/探针产物（忽略）
```

**放置规则**

- 新的 UI 页面放 `Views/` + 对应 `ViewModels/`；纯逻辑（状态机、解析器、排序、规则）放可测试的类，不依赖 WPF 窗口。
- 官网（GitHub Pages 落地页）源码只放在 `site/`：`index.html` 只写结构，样式进 `site/assets/css/styles.css`，脚本进 `site/assets/js/app.js`，官网图片进 `site/assets/screenshots/`；项目文档与文档截图保留在 `docs/`，不要把官网文件混进 `docs/`。
- 未公开接口只出现在 `Interop/AudioPolicyConfig.cs` 与 `Interop/PolicyConfigClient.cs`；Routing 通过 `PolicyAdapter` / `DefaultDeviceAdapter` 使用它们。
- 探针与一次性脚本放 `tools/` 下，不混进 `src/AudioRoute.App`。
- 测试记录更新到 [testing.md](testing.md)，产品/架构/路线图分别更新对应文档。

---

## 3. 命名与代码规范

| 对象 | 规则 | 示例 |
| --- | --- | --- |
| 项目 / 命名空间 | PascalCase，点分前缀 | `AudioRoute.App`、`AudioRoute.App.Routing` |
| C# 类型 / 方法 / 属性 | 标准 .NET 约定：PascalCase；异步方法 `Async` 后缀；私有字段 `_camelCase` | `AudioRouteController.SetPrimary`、`SwitchDefaultOutputFromTrayAsync`、`_gate` |
| 文件 | 一个文件一个主要类型，文件名 = 类型名；XAML 视图 `XxxView.xaml` | `PolicyConfigClient.cs`、`MicrophoneView.xaml` |
| 界面文案 | 简体中文，直接写在各 View 的 XAML / 代码中（尚未抽取 `.resx` 资源） | 「设为系统默认」「总体输出音量」 |
| XAML 资源 | `AR.<区域>.<名称>`；主题色/刷集中在 `Theme.Dark.xaml` / `Theme.Light.xaml`，两套 key 必须一致 | `AR.Text.Primary`、`AR.Button.Secondary`、`AR.Slider`、`AR.PanelTint` |
| JSON | camelCase 字段；时间 ISO 8601 | `primaryEndpointId`、`defaultDeviceId` |
| 配置文件 | `routes.json`、`ui.json` | `%LOCALAPPDATA%\AudioRoute\config\` |
| 日志文件 | `<类别>-<yyyy-MM-dd>.log` | `audio-2026-12-26.log`、`app-2026-12-26.log` |
| 测试 | `<被测类>Tests`，方法名描述行为 | `FlyoutStateMachineTests`、`PlaybackOutputList_ForSwitcher_PutsCurrentDefaultFirstAndKeepsHiddenDefault` |
| 日志组件名 | 点分小写 | `routing.playback`、`audio.output`、`audio.input`、`audio.mic`、`storage` |
| 分支（建议） | `master`；`feat/<slug>`、`fix/<slug>`、`docs/<slug>` | `feat/default-output` |

- `.editorconfig`：4 空格、UTF-8（无 BOM）、LF；`<Nullable>enable</Nullable>`；`<WarningsAsErrors>nullable</WarningsAsErrors>`（可空性警告按错误处理）；`EnforceCodeStyleInBuild` + `AnalysisLevel=latest-minimum`；`dotnet format --verify-no-changes` 纳入 CI；其余编译/分析器警告保持为 0。
- 全局 `using` 仅限 `System.*` 与项目 `GlobalUsings.cs`；P/Invoke 集中在 `Interop/`（`NativeMethods`、`TrayNativeMethods`、`ProcessResolver`、`IconExtractor`、`HString`、`AudioPolicyConfig`），其他层不直接声明，并写清 `SetLastError` 与错误码。
- 平台相关 API 按需加 `OperatingSystem.IsWindowsVersionAtLeast(...)` 守卫；UI 不直接调用 Core Audio（经 `AudioRouteController`）。
- 异常处理：UI 层兜底提示；策略/设备错误转成 `OperationResult` / 路由状态并写入事件环；音频回调内异常不得逃逸。
- COM 约束：`PolicyConfigClient`（`IPolicyConfig`）每次调用在当前线程现场创建并释放，不跨线程缓存 RCW；只做 x64。
- 代码标识符与注释使用英文；界面文案为中文；提交信息可用中文或英文，保持一致即可。

---

## 4. 程序与运行时文件

### 4.1 程序目录（自包含绿色版）

```text
<安装目录>\
├─ AudioRoute.exe                  # 应用入口
├─ AudioRoute.dll                  # 应用代码
├─ ...（.NET 运行时与 WPF 依赖，自包含发布约 133 MB）
├─ Assets\app.ico                  # 托盘与窗口图标
├─ README.md
└─ THIRD_PARTY_NOTICES.txt · LICENSE
```

- 不写卸载注册项，不写 `Program Files`，不要求管理员权限。
- 开机自启：`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 值名 `AudioRoute`，内容 `"<当前 exe 完整路径>" --autostart`；可在设置页或引导卡片开关；移动目录后重新开关一次。
- 升级：应用启动时在后台检查一次新版本（GitHub 优先、失败回退 Gitee，仅查询 Release 元数据），发现新版本通过托盘图标弹出 Windows 通知，点击通知打开设置页；设置页「检查更新」会自动识别安装版/便携版：安装版下载 MSI 后启动安装向导（UAC）并退出当前进程；便携版下载 ZIP 到 `%LOCALAPPDATA%\AudioRoute\updates\` 并打开所在目录，退出程序后解压覆盖原目录（保留 `%LOCALAPPDATA%` 数据）。不做后台自动下载/自动安装。
- 发布：`tools\scripts\publish.ps1` 生成 `dist\AudioRoute\`（自包含，约 133 MB）；`-FrameworkDependent` 可生成依赖框架的精简发布（需安装 .NET 10 Desktop Runtime）。

### 4.2 用户数据目录

```text
%LOCALAPPDATA%\AudioRoute\
├─ config\
│  ├─ routes.json          # 播放规则、场景壳、设备显示偏好（权威配置）
│  ├─ routes.corrupt-*.json # 损坏的主配置隔离文件（如有）
│  ├─ ui.json              # 窗口位置、上次页签、引导完成、回退开关、日志级别等
│  └─ ui.json.bak          # 上一份 ui.json 备份
├─ backups\                # routes.<时间戳>.json，最多保留 3 份
├─ logs\
│  ├─ audio-YYYY-MM-DD.log # 路由、默认设备、端点音量、麦克风等音频事件
│  └─ app-YYYY-MM-DD.log   # 程序生命周期、存储、托盘/小窗、界面事件
├─ cache\icons\            # 预留目录（当前图标在内存中缓存）
├─ updates\                # v0.4.1 起：手动检查更新时下载的 MSI/ZIP 更新包（可随时删除）
└─ exports\                # 预留的导出目录
```

- 环境变量 `AUDIOROUTE_DATA_DIR` 可覆盖数据根目录（测试/探针用，避免污染日常配置）。
- 所有写入走 `AtomicJsonFile`：临时文件 → 写穿刷盘 → 原子替换；写 `routes.json` 前把旧文件复制到 `backups\` 并轮转到最多 3 份。
- 读取失败：主文件 → 最近可读备份 → 内置默认；损坏文件隔离为 `config\routes.corrupt-<时间戳>.json`，诊断页与日志提示；配置损坏不阻止启动。
- 日志写入失败静默降级；日志级别变更立即生效。
- **默认输出、默认麦克风、端点音量不在此目录保存**：它们是 Windows 的系统状态，由程序读写并每次刷新时回读。
- 诊断包默认导出到 `文档\AudioRoute\exports\audioroute-diagnostics-<时间戳>.zip`（`AUDIOROUTE_DATA_DIR` 覆盖数据目录时同样写入 `exports\`）。

### 4.3 手动卸载

1. 托盘菜单「退出 AudioRoute」。
2. 如需清除已写入的按应用输出策略：退出前在「诊断 → 还原所有系统修改」执行清理（只清除 AudioRoute 的播放规则与 Windows 按应用输出覆盖）。
3. 在设置里关闭「开机自动启动」，或删除 `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 的 `AudioRoute` 值。
4. 删除程序目录。
5. 可选：删除 `%LOCALAPPDATA%\AudioRoute`（会清掉播放规则、窗口位置、备份与日志）。
6. 默认输出、默认麦克风与音量是 Windows 设置，程序不会还原；需要时在 Windows 声音设置中手动改回。

---

## 5. 配置文件规范

### 5.1 `routes.json`

```json
{
  "schemaVersion": 1,
  "activeSceneId": "default",
  "scenes": [
    {
      "id": "default",
      "name": "默认",
      "playback": [
        {
          "app": {
            "kind": "exe",
            "key": "c:\\program files\\spotify\\spotify.exe",
            "displayName": "Spotify"
          },
          "primaryEndpointId": "{0.0.0.00000000}.{a1b2c3d4-...}",
          "primaryEndpointName": "扬声器 (JBL PS3300)",
          "volume": 0.72,
          "muted": false,
          "sends": []
        }
      ]
    }
  ],
  "devicePrefs": {
    "hiddenPlayback": ["{0.0.0.00000000}.{...}"],
    "hiddenCapture": [],
    "aliases": {}
  }
}
```

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `schemaVersion` | int | 当前为 `1`；更高版本的文件不会加载（按不可用处理并回退备份/默认） |
| `activeSceneId` / `scenes` | string / array | 当前仅使用 `default` 场景；场景管理为 P1 |
| `playback[].app` | object | 应用身份（见 5.3） |
| `playback[].primaryEndpointId` / `primaryEndpointName` | string | 主输出端点 ID 与可读名称（名称用于显示/提示，在线时会刷新） |
| `playback[].volume` / `muted` | double / bool | 应用会话音量 0–1 与静音状态（最后已知/期望值；新会话出现时写回） |
| `playback[].sends` | array | 预留（P1 追加发送）；当前恒为空 |
| `devicePrefs.hiddenPlayback` / `hiddenCapture` | array | 在 AudioRoute 中隐藏的端点 ID；不改变系统设备，只影响显示 |
| `devicePrefs.aliases` | object | 预留（P1 设备别名） |

> 没有麦克风路由、默认设备或音量字段：默认输出/默认麦克风/端点音量由 Windows 保存，程序只负责切换与回读。

### 5.2 `ui.json`

```json
{
  "schemaVersion": 1,
  "onboardingCompleted": true,
  "lastFlyoutTab": "playback",
  "window": { "left": 180, "top": 120, "width": 1180, "height": 760, "maximized": false },
  "playbackFallbackToDefault": true,
  "bufferProfile": "stable",
  "logLevel": "info",
  "theme": "dark",
  "lastExportDirectory": null
}
```

- `theme` 取值 `dark`（深蓝黑，默认）或 `light`（浅蓝白 + Windows 主题蓝 `#0078D4`）；非法值归一化为 `dark`；设置页「外观」切换后立即生效并写入该字段，重启后保持。
- 窗口位置还原时校验可见性；宽高小于 960×620 时归一化为默认 1180×760。
- 开机自启状态不存 `ui.json`，以 `HKCU\...\Run` 为准。
- 每次保存把旧 `ui.json` 复制为 `ui.json.bak`；`ui.json` 损坏时从 `.bak` 恢复，否则使用默认配置。

### 5.3 应用与设备匹配规则

**应用**

- 当前只支持 `kind = "exe"`：`key` 为规范化小写完整路径；运行时按进程可执行文件完整路径匹配并聚合该应用的所有音频会话（含子进程解析）。
- 应用未运行时仍显示已保存规则；exe 被移动或改名后旧规则不会自动绑定新路径，可在界面选择「系统默认」或重新指定输出。
- 永不持久化 PID、窗口句柄或图标二进制内容。

**设备**

- 按端点 ID 精确匹配在线设备；找不到时标记目标不可用并按设置回退到系统默认输出（或等待设备恢复），设备重新上线后自动重新应用原规则。
- 尚未实现按容器/名称模糊重绑、断连设备列保留计时或长期隐藏 ID 清理。

### 5.4 配置恢复

- 主配置损坏 → 隔离坏文件 → 读取最近可读备份（`backups\routes.*.json`）→ 仍失败则使用默认配置；诊断页横幅与日志给出提示。
- `ui.json` 损坏 → `ui.json.bak` → 默认配置。
- 当前无跨版本迁移目录（`Migrations`）；如未来提升 `schemaVersion`，应在此补充迁移函数与测试。

---

## 6. 日志、脱敏与诊断

- 日志行格式：`<ISO8601 UTC> <LEVEL> [<component>] <message>`，例：`2026-12-26T12:44:25.180Z INFO [routing.playback] 已让 LoopbackTone 跟随系统默认输出（清除专用路由）`。
- 级别：`debug / info / warn / error`；设置页提供 调试 / 信息 / 警告 三个按钮，选择写入 `ui.json.logLevel` 并立即生效；没有自动回退计时。
- 日志组件：`system`、`storage`、`app`、`tray`、`flyout`、`routing.playback`、`audio.output`、`audio.input`、`audio.mic`、`diagnostics` 等；`audio*` 与 `routing*` 写入 `audio-*.log`，其余写入 `app-*.log`。
- 脱敏：把用户目录路径替换为 `%USERPROFILE%`，去掉换行保持单行；不记录音频内容、窗口标题、剪贴板或麦克风采样数据。
- 日志保留：启动时清理 7 天前的日志文件（未实现单文件大小上限）。
- 「导出诊断包」ZIP 内容（导出到 `文档\AudioRoute\exports\`）：
  - `manifest.json`：应用版本、Windows 版本、OS 描述、进程架构、日志级别、文件清单；
  - `diagnostics.json`：能力探测、当前默认输出（含多媒体/通信输出）、当前默认麦克风、端点音量、播放/采集设备列表、应用与路由状态、最近事件、配置警告；
  - `logs\`：最近 2 天的脱敏日志（`app-*.log`、`audio-*.log`）。

---

## 7. 依赖与许可

| 依赖 | 版本 | 许可 | 用途 |
| --- | --- | --- | --- |
| .NET 10 / WPF | SDK 10.0.405（`global.json`）；运行版本 10.0.16 | MIT | 运行时与 UI 框架 |
| NAudio（`NAudio` 元包） | 3.4.0 | MIT | 端点枚举、默认设备读取、端点音量/静音、会话/音量/电平、通知客户端 |
| CommunityToolkit.Mvvm | 8.4.2（已引用，当前以代码后置为主） | MIT | MVVM 基础（预留） |
| Microsoft.Extensions.DependencyInjection | 10.0.16（已引用，当前由 App 手工组装） | MIT | 依赖注入（预留） |
| xUnit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 3.1.5 / 18.13.0 | Apache-2.0 / Apache-2.0 / MIT | 单元测试（仅测试时使用） |
| **未使用** WPF-UI、H.NotifyIcon.Wpf、WinForms | — | — | 界面样式自绘；托盘为自封装 `Shell_NotifyIcon` |

- 版本集中在 `Directory.Packages.props`，升级前先跑 `tools\scripts\test.ps1` 与探针回归。
- 本项目以 MIT 许可开源（见 `LICENSE`）；不引入 GPL/AGPL 组件；第三方许可文本在 `THIRD_PARTY_NOTICES.txt`，发布时复制到输出目录。

---

## 8. 构建、测试与运行

### 8.1 前置环境

- **唯一必装**：.NET 10 SDK（x64）。脚本会自动寻找 `%USERPROFILE%\.dotnet` 下的用户级安装，即使不在系统 `PATH` 中。
  - 用户级安装示例：`dotnet-install.ps1 -Channel 10.0 -InstallDir "$env:USERPROFILE\.dotnet" -NoPath`。
  - 自包含发布版不需要目标机器安装 .NET 运行时。
- 不需要 Visual Studio、WDK、VB-CABLE。
- PowerShell 脚本兼容 Windows PowerShell 5.1（脚本为纯 ASCII，避免 PS 5.1 的 UTF-8 无 BOM 问题）。

### 8.2 脚本

| 脚本 | 作用 | 产物/说明 |
| --- | --- | --- |
| `tools\scripts\bootstrap.ps1` | 检查 .NET 10 SDK（自动寻找用户级目录）；缺则打印安装指引 | 控制台报告 |
| `tools\scripts\build.ps1` | `dotnet build AudioRoute.sln -c Debug`（可 `-Configuration Release`） | 各项目 `bin\...` |
| `tools\scripts\test.ps1` | `dotnet test AudioRoute.sln -c Debug`（90 个测试）；可 `-NoBuild` | 控制台报告 |
| `tools\scripts\run.ps1` | 开发运行；`-Autostart` 静默自启、`-Page microphone` 指定页、`-ShowFlyout`、`-ExitOnly` | 启动调试版 |
| `tools\scripts\publish.ps1` | `dotnet publish src\AudioRoute.App -c Release -r win-x64 --self-contained true -p:DebugType=None -o dist\AudioRoute`，复制 `THIRD_PARTY_NOTICES.txt`、`README.md`、`LICENSE`；`-FrameworkDependent` 可选 | `dist\AudioRoute\`（约 133 MB） |
| `tools\scripts\package.ps1` | 一键打包：跑测试 → `publish.ps1` → 构建 WiX MSI → 生成便携版 ZIP（正斜杠条目）→ 复制发行说明 → 生成 `SHA256SUMS.txt`；可 `-SkipTests` / `-SkipInstaller` | `dist\release\`：`AudioRoute-<ver>-x64.msi`、`AudioRoute-<ver>-win-x64-portable.zip`、`RELEASE_NOTES-v<ver>.md`、`SHA256SUMS.txt` |
| `tools\scripts\release-gitee.ps1` | 用 Gitee API 创建 Release（标签默认 `v<version>`）并上传 `dist\release\` 中的 ZIP/MSI/说明/SHA256；令牌依次取 `-Token`、`GITEE_TOKEN` 环境变量、Windows 凭据管理器（由 `set-gitee-token.ps1` 保存；Gitee 私人令牌需勾选 projects 权限） | 在 Gitee 仓库生成 Release 与附件 |
| `tools\scripts\set-gitee-token.ps1` | 把 Gitee API 令牌保存到当前用户的 Windows 凭据管理器（DPAPI 加密，不写入 git 配置或仓库）；未传 `-Token` 时隐藏输入；`-Remove` 删除凭据 | 凭据管理器通用凭据 `AudioRoute:GiteeToken` |
| `tools\scripts\clean.ps1` | 删除 `dist/`、`artifacts/`（不动 `%LOCALAPPDATA%\AudioRoute`） | — |
| `tools\scripts\make-icon.ps1` | 生成多尺寸 `Assets\app.ico` | 图标文件 |

- 构建与运行：见 [CONTRIBUTING.md](../CONTRIBUTING.md)。
- 测试隔离：设置 `AUDIOROUTE_DATA_DIR=%TEMP%\audioroute-dev`；`AUDIOROUTE_TEST_DISABLE_AUTOHIDE=1` 仅用于 UI 自动化测试（禁用快控小窗失焦自动收回），不要在日常运行时设置。
- 命令行参数：`--autostart`（启动到托盘）、`--show-flyout`（显示快控小窗）、`--exit`（退出已有实例）、`--page playback|microphone|devices|settings|diagnostics`（启动时定位页面）。

### 8.3 测试

| 层级 | 内容 | 何时跑 |
| --- | --- | --- |
| 单元测试（94 个） | 快控状态机（10）；快控小窗混合 DPI 物理像素定位与页签高度切换底边锚定（5）；主题归一化与深浅主题 key 一致性（8）；配置原子写/备份恢复/损坏回退/归一化（13）；端点 ID 打包、短设备名、路径规范化、应用身份、默认输出切换排序 `PlaybackOutputList.ForSwitcher` 与文件大小格式化（14）；诊断包脱敏与无音频校验（1）；检查更新（版本 Tag 解析与比较、Release JSON 解析、双源测速阈值与回退选择、检查结果评估、启动检查与通知文案，43） | 每次改动后、提交前 |
| 探针（`tools/`） | `PolicyProbe list / app-output / default-output / default-mic / endpoint-volume / snapshot / capture / session-volume`；`LoopbackTone` 验证声音是否真的到达目标端点（回环 RMS） | 改动路由/接口/音频代码后；Windows 大版本更新后 |
| 手工 + UI Automation | 按 [验收标准](product.md#12-验收标准p0) 的 32 条逐项验证，实际结果与证据见 [测试与验收](testing.md) | 每个版本与改动核心路径后 |

- GitHub Actions CI（`.github/workflows/ci.yml`）在 push / PR 时运行 `dotnet format --verify-no-changes`、`dotnet build` 与 `dotnet test`；提交前本地运行 `tools\scripts\test.ps1` 与 `dotnet format --verify-no-changes`。
- 测试使用的真实端点示例：USB 音箱、显示器音频（HDMI/DP）、蓝牙耳机/免提、板载麦克风等，以贡献者实际硬件为准。

### 8.4 版本与 CHANGELOG

- SemVer：当前 `0.4.4`；版本号来源 `Directory.Build.props` 的 `<Version>`（主窗口侧栏、设置页、诊断包、程序集与 MSI/发行文件名均通过它或 `AppVersion` 读取）。
- `CHANGELOG.md` 记录每个版本的改动（0.1.0 – 0.4.4 已记录），新改动请补充对应条目；每个正式版本的发行说明写在 `docs\releases\v<version>.md`。
- 不做后台自动下载/自动安装，仅启动时检查一次新版本并通过 Windows 通知提醒，以及设置页手动「检查更新」（GitHub / Gitee Releases API，无 Token、无遥测）；无代码签名；GitHub Actions 仅做 format / build / test 检查，不做自动发布流水线；`dist/` 不入库。

### 8.5 安装版（MSI）与发行流程

安装版工程位于 `installer\AudioRoute.Installer\`，使用 **WiX Toolset v6.0.2**（`WixToolset.Sdk` 通过 NuGet 还原，扩展 `WixToolset.UI.wixext` / `WixToolset.Util.wixext` 版本集中在 `Directory.Packages.props`）：

- **包属性**：`perMachine`、`x64`、`Language=2052`、`UpgradeCode=0183a136-1ad9-4cb7-aebc-3685377d07a6`（跨版本固定，默认 `MajorUpgrade` 在安装新版本时移除旧版本）、`ProductCode` 每次构建自动生成。
- **安装目录**：`ProgramFiles6432Folder\AudioRoute`（x64 下即 `C:\Program Files\AudioRoute`）；允许用户在向导中更改。
- **文件**：`<Files Include="$(var.PublishDir)\**" Directory="INSTALLFOLDER">` 自动收集 `dist\AudioRoute\` 下全部文件并逐文件生成组件；`AudioRoute.exe` 单独成组件以挂载开始菜单快捷方式。
- **快捷方式**：`ApplicationProgramsFolder`（`ProgramMenuFolder\AudioRoute`）下的广告快捷方式 `AudioRoute.lnk`（目标 `AudioRoute.exe`），必须同时指定 `Icon="AudioRoute.ico"` 与 `IconIndex="0"`，否则 Windows 会为广告快捷方式显示空白图标（v0.4.1 修复，同时修复运行中窗口的任务栏按钮图标）；卸载时通过 `RemoveFolder` 清理文件夹。
- **ARP（设置 → 应用）**：`DisplayName=AudioRoute`、`Publisher=AudioRoute`、`ProductVersion=0.4.4`、`ARPPRODUCTICON`、`ARPCOMMENTS`、`ARPHELPLINK`/`ARPURLINFOABOUT`/`ARPURLUPDATEINFO`、`ARPNOMODIFY=1`；`ArpDisplayIcon` 组件显式写入 `DisplayIcon=[INSTALLFOLDER]Assets\app.ico`；`SetARPINSTALLLOCATION` 自定义动作把 `InstallLocation` 写为 `[INSTALLFOLDER]`（客户端「检查更新」用它识别安装版并选择 MSI）。
- **向导**：`WixUI_InstallDir`（中文，`<Cultures>zh-CN</Cultures>`）：欢迎 → 许可协议（`License.rtf`）→ 安装目录 → 确认安装 → 进度 → 完成；完成页提供「立即启动 AudioRoute」复选框（`WixShellExec` 自定义动作，`Wix4UtilCA_X64`）。
- **升级/卸载**：`MajorUpgrade` + 固定 UpgradeCode；卸载移除安装目录中的 MSI 组件、开始菜单文件夹与 ARP 项；`%LOCALAPPDATA%\AudioRoute` 用户数据不删除。运行 `msiexec /i <msi>` 需要管理员权限（UAC）。
- **签名**：当前无代码签名证书，安装包未签名（Windows 可能显示未知发布者）；校验完整性请使用 `SHA256SUMS.txt`。
- **打包**：`tools\scripts\package.ps1` 依次：测试（可 `-SkipTests`）→ `publish.ps1` → `dotnet build installer\...\wixproj -c Release` → 复制 MSI 到 `dist\release\` → 用 `ZipArchive` 手动生成条目名为正斜杠的 `AudioRoute-<ver>-win-x64-portable.zip`（顶层目录 `AudioRoute/`）→ 复制 `RELEASE_NOTES-v<ver>.md` → 生成 `SHA256SUMS.txt`。
- **发布到 Gitee**：`release-gitee.ps1` 的令牌来源优先级为 `-Token` 参数、`GITEE_TOKEN` 环境变量、Windows 凭据管理器通用凭据 `AudioRoute:GiteeToken`（通过 `tools\scripts\set-gitee-token.ps1` 交互式保存，Windows DPAPI 加密；不要写入 git config 或仓库）。脚本调用 `POST /api/v5/repos/{owner}/{repo}/releases` 创建发行版（正文来自 `docs\releases\v<ver>.md`），再对 ZIP/MSI/说明/SHA256 逐个调用 `POST .../releases/{id}/attach_files` 上传。Token 需要账号的 projects / 发行版权限。手工方式：在 Gitee 仓库「发行版 → 新建发行版」填写 `v0.4.1` 并上传 `dist\release\` 下的文件；客户端「检查更新」读取 `/releases/latest` 并按资产名 `AudioRoute-<ver>-x64.msi` / `AudioRoute-<ver>-win-x64-portable.zip` 选择下载。

---

## 9. 文档与决策管理

- 产品与交互以 [product.md](product.md) 为准，技术实现以 [architecture.md](architecture.md) 为准；实现与原设计不一致时，先更新对应文档并在 `CHANGELOG.md` 记录，再改代码。
- 关键决策直接写入对应文档（如托盘实现方式、NAudio 版本、未公开接口实测结论），不单独维护 ADR 流程。
- 每个版本结束时更新 [testing.md](testing.md) 的验收记录与 [roadmap.md](roadmap.md) 的进度。

---

## 10. 当前状态

| 路径 | 状态 |
| --- | --- |
| `README.md`、`LICENSE`、`CONTRIBUTING.md`、`docs/*`、`docs/screenshots/` | 已按 v0.4.4 更新（含启动检查更新通知、官网动效与规范/测试记录） |
| `src/`、`tests/`、`tools/`、`THIRD_PARTY_NOTICES.txt`、`CHANGELOG.md` | `dotnet build` 0 警告 0 错误，94 个单元测试通过 |
| `dist/AudioRoute/` | 由 `publish.ps1` 生成的自包含便携目录（0.4.4，约 133 MB） |
| `dist/installer/` · `dist/release/` | WiX 构建的 `AudioRoute-0.4.4-x64.msi`；`package.ps1` 汇总的 MSI、便携 ZIP、发行说明与 `SHA256SUMS.txt` |
| `installer/AudioRoute.Installer/` | WiX v6 安装版工程（已实测安装/启动/卸载，见 [测试与验收](testing.md)） |
| Git 仓库 | 已提交源码（`dist/`、`artifacts/`、`bin/`、`obj/` 已被 `.gitignore` 忽略） |
| VB-CABLE / 虚拟声卡 / 驱动 | **不需要** |
