# 03 · 工程结构与文件管理（个人自用版）

## 1. 管理原则

1. **单仓库、单项目优先**：UI、路由、互操作、存储、诊断都在 `src/AudioRoute.App`；只有需要独立运行的探针才拆成 `tools/` 下的小控制台项目。
2. **源码与产物分离**：`src/`、`tests/`、`tools/`、`docs/` 入库；`dist/`、`artifacts/`、`bin/`、`obj/` 不入库。
3. **程序与用户数据分离**：程序放自己选的目录（如 `D:\Apps\AudioRoute\`）；配置、日志、缓存放 `%LOCALAPPDATA%\AudioRoute\`。
4. **无安装器、无驱动、无外部音频软件依赖**：发布就是 `dotnet publish` 出来的文件夹；开机自启由程序写当前用户的 `Run` 键；电脑上只需 .NET 10 运行时（开发机需 SDK）。
5. **只有 C# 一种语言**：没有跨语言 DTO/契约；配置结构靠文档 + 单元测试 + `schemaVersion` 迁移守护。

---

## 2. 仓库目录结构（目标）

当前实际结构（2026-12-26，v0.3.0，已实现并通过 37 个单元测试）：

```text
Audio-Routing/
├─ README.md · THIRD_PARTY_NOTICES.txt · AudioRoute.sln
├─ Directory.Build.props · Directory.Packages.props · global.json
├─ .editorconfig · .gitignore
│
├─ docs/
│  ├─ 01-product-and-ux.md · 02-architecture.md · 03-project-layout.md · 04-roadmap-and-risks.md
│  ├─ screenshots/                      # 实际界面截图（主窗口各页、快控小窗两页）
│  └─ testing/manual-checklist.md       # 25 条验收项逐项结果与证据
│
├─ src/AudioRoute.App/                  # 正式应用（WPF，net10.0-windows，单进程）
│  ├─ AudioRoute.App.csproj · app.manifest（PerMonitorV2 DPI）· App.xaml(.cs) · GlobalUsings.cs
│  ├─ Core/AudioRouteController.cs      # 状态权威入口：刷新/对账、命令、持久化、事件环
│  ├─ Models/
│  │  ├─ ConfigModels.cs                # RoutesConfig / PlaybackRule / SceneConfig / UiConfig
│  │  ├─ RuntimeModels.cs               # AudioDeviceItem / MicrophoneDeviceItem / AudioAppItem / AppSnapshot
│  │  └─ DisplayFormatting.cs           # DeviceDisplay.ShortName + PlaybackOutputList.ForSwitcher（默认输出切换排序）
│  ├─ Audio/CoreAudioService.cs         # NAudio：端点枚举、默认设备、端点主音量/静音（IAudioEndpointVolume）、会话句柄、峰值、通知客户端
│  ├─ Routing/
│  │  ├─ PolicyAdapter.cs               # 按应用播放端点：Pack/Unpack SWD ID、Set/Get/Clear/ClearAll
│  │  └─ DefaultDeviceAdapter.cs        # IPolicyConfig：默认输出（eRender × 3 role）与默认麦克风（eCapture × 2 role）切换 + 回读（每次调用现场创建 RCW）
│  ├─ Interop/
│  │  ├─ AudioPolicyConfig.cs           # IAudioPolicyConfigFactory 原始 vtable（槽位 25/26/27）
│  │  ├─ PolicyConfigClient.cs          # IPolicyConfig COM 互操作（SetDefaultEndpoint）
│  │  ├─ HString.cs · ProcessResolver.cs · IconExtractor.cs · NativeMethods.cs
│  ├─ Storage/AppPaths.cs · AtomicJsonFile.cs · RouteStore.cs · UiSettingsStore.cs
│  ├─ Diagnostics/AppLog.cs · EventRing.cs · DiagnosticsExporter.cs
│  ├─ Shell/
│  │  ├─ TrayIconService.cs             # 自封装 Shell_NotifyIcon + 原生菜单
│  │  ├─ SingleInstanceService.cs · AutostartService.cs
│  │  ├─ FlyoutStateMachine.cs          # 纯逻辑失焦/托盘状态机（可单测）
│  │  ├─ FlyoutController.cs · FlyoutWindow.xaml(.cs)
│  │  └─ MainWindow.xaml(.cs) · IAudioRoutePage.cs
│  ├─ Views/PlaybackRoutesView · MicrophoneView · DevicesView · SettingsView · DiagnosticsView (.xaml/.cs)
│  ├─ ViewModels/MicRowVm.cs · DeviceRowVm.cs
│  ├─ Controls/MeterBar.cs · FlyoutAppRow.xaml(.cs)
│  ├─ Themes/Theme.xaml · Controls.xaml # 自绘 Fluent 深色样式（无 WPF-UI）
│  └─ Assets/app.ico                    # 多尺寸图标，同时复制到输出目录供托盘加载
│
├─ tests/AudioRoute.Tests/              # xUnit（37 个测试）
│  ├─ FlyoutStateMachineTests.cs        # 快控小窗状态机
│  ├─ StorageTests.cs                   # 原子写/备份恢复/损坏回退/配置归一化
│  ├─ FormattingAndRoutingHelperTests.cs# 短名称/端点打包/路径/应用身份/默认输出切换排序
│  └─ DiagnosticsExporterTests.cs       # 诊断包脱敏与无音频校验
│
├─ tools/
│  ├─ PolicyProbe/                      # list / app-output / default-output / default-mic / endpoint-volume / snapshot / capture / session-volume
│  ├─ LoopbackTone/                     # 指定设备播放正弦测试音，用于端到端回环验证
│  └─ scripts/_common.ps1 · bootstrap.ps1 · build.ps1 · test.ps1 · run.ps1 · publish.ps1 · clean.ps1 · make-icon.ps1
│
├─ dist/AudioRoute/                     # 发布产物（.gitignore 忽略；自包含绿色版约 133 MB）
└─ artifacts/                           # 测试/探针产物（忽略）
```

**放置规则**

- 新的 UI 页面放 `Views/` + 对应 `ViewModels/`；纯逻辑（状态机、解析器、规则）放可测试的类，不依赖 WPF 窗口。
- 未公开接口只出现在 `Interop/AudioPolicyConfig.cs` 与 `Interop/PolicyConfigClient.cs`；Routing 通过 `PolicyAdapter` / `DefaultDeviceAdapter` 使用它们。
- 探针/一次性脚本放 `tools/` 下，不混进 `src/AudioRoute.App`。
- 手工验收清单放 `docs/testing/manual-checklist.md`，每个里程碑结束勾选一次。

---

## 3. 命名与代码规范

| 对象 | 规则 | 示例 |
| --- | --- | --- |
| 项目/命名空间 | PascalCase，点分前缀 | `AudioRoute.App`、`AudioRoute.App.Routing` |
| C# 类型/方法/属性 | 标准 .NET 约定：PascalCase；异步方法 `Async` 后缀；私有字段 `_camelCase` | `PolicyAdapter.SetAppDefaultEndpointAsync` |
| 文件 | 一个文件一个主要类型，文件名 = 类型名；XAML 视图 `XxxView.xaml` | `PolicyConfigClient.cs`、`MicrophoneView.xaml` |
| 界面文案 | 放资源文件（`zh-CN`），不硬编码中文；键名 `Area_Element_Text` | `Mic_SetDefaultFailed_Message` |
| XAML 资源 | `AR.<区域>.<名称>` | `AR.Common.AccentBrush` |
| JSON | camelCase 字段；枚举 lowerCamelCase；时间 UTC ISO 8601 | `primaryEndpointId`、`defaultDeviceId` |
| 配置文件 | 约定名 | `routes.json`、`ui.json` |
| 日志文件 | `<类别>-<yyyy-MM-dd>.log` | `audio-2026-12-26.log`、`app-2026-12-26.log` |
| 测试 | `<被测类>Tests`，方法名描述行为 | `PlaybackRouterTests.RemovedPrimary_MarksRuleIncomplete` |
| 日志组件名 | 点分小写 | `routing.playback`、`routing.mic`、`shell.flyout` |
| 分支（可选） | `main`；`feat/<slug>`、`fix/<slug>` | `feat/flyout` |

- `.editorconfig`：4 空格、UTF-8 无 BOM、LF；`<Nullable>enable</Nullable>`、`<TreatWarningsAsErrors>true</TreatWarningsAsErrors>`、分析器开启。
- 全局 `using` 仅限 `System.*`；P/Invoke 集中并写清 `SetLastError` 与错误码。
- 平台相关 API 可按需加 `OperatingSystem.IsWindowsVersionAtLeast(10, 0, 26100)` 守卫；UI 不直接调用 Core Audio。
- 异常处理：UI 层兜底提示；策略/设备错误转成实体状态（`Ok / NeedsManual / Unavailable / Failed`）；音频回调（P1）内异常不得逃逸。
- 代码标识符与注释用英文；界面文案中文；提交信息可用中文或英文，保持一致。

---

## 4. 程序与运行时文件

### 4.1 程序目录（绿色版）

```text
D:\Apps\AudioRoute\                # 自己选的位置，示例
├─ AudioRoute.exe                  # 框架依赖发布时另有少量 DLL；自包含发布时约 150 MB
├─ THIRD_PARTY_NOTICES.txt
└─ ...（发布输出）
```

- 不写注册表卸载项，不写 `Program Files`，不要求管理员权限。
- 开机自启：`HKCU\Software\Microsoft\Windows\CurrentVersion\Run` 值名 `AudioRoute`，内容 `"<当前 exe 完整路径>" --autostart`；程序设置里可开关；移动目录后重新开关一次。
- 升级：关闭程序 → 用新发布文件夹覆盖旧文件（保留 `%LOCALAPPDATA%` 数据）→ 重新启动。没有自动更新器。
- 发布选项：开发调试用 `dotnet run`；日常使用推荐 `tools\scripts\publish.ps1` 生成 `dist\AudioRoute\`（已发布的自包含绿色版约 133 MB）。若用 `-FrameworkDependent` 发布（体积小），需安装 .NET 10 Desktop Runtime。

### 4.2 用户数据目录

```text
%LOCALAPPDATA%\AudioRoute\
├─ config\
│  ├─ routes.json          # 场景、播放规则、播放/麦克风设备显示偏好（权威）
│  ├─ ui.json              # 窗口位置、上次页签、引导完成、缓冲策略、日志级别等
│  └─ migrations.log       # 迁移/损坏恢复记录（追加，小文件）
├─ backups\                # 最近 3 份可读配置备份
├─ logs\
│  ├─ audio-YYYY-MM-DD.log # 路由与音频核心事件，保留 7 天，单文件上限 20 MB
│  └─ app-YYYY-MM-DD.log   # 程序生命周期/UI/Shell 事件
└─ cache\
   └─ icons\
      ├─ index.json        # 哈希 → 来源、最后使用时间
      └─ <hash>.png        # 32/48 px 图标，LRU 上限 300 个 / 10 MB
```

- 环境变量 `AUDIOROUTE_DATA_DIR` 可覆盖数据根目录，供测试/探针使用，避免污染真实配置。
- 所有写入走「临时文件 → 刷盘 → 原子替换」；替换前把旧的可读文件复制到 `backups\` 轮转 3 份。
- 读取失败：主文件 → 最近通过校验的备份 → 内置默认；坏文件改名 `*.corrupt-<timestamp>` 留存，诊断页提示。配置坏了不能阻止启动。
- 日志写入失败静默降级；日志级别变更后立即生效。
- **系统默认麦克风不在此目录中保存**：它是 Windows 的设置，由 `DefaultDeviceAdapter` 读写系统状态；界面始终反映当前 Windows 值。
- 没有 `state/ownership.json`、没有 `micInputs`、没有虚拟声卡配置。

### 4.3 手动“卸载”

1. 托盘菜单「退出 AudioRoute」（停止追加发送并清除程序写入的按应用播放策略）。
2. 托盘右键取消「开机自启」，或删除 `HKCU\...\Run` 的 `AudioRoute` 值。
3. 删除程序目录（如 `D:\Apps\AudioRoute`）。
4. 可选：删除 `%LOCALAPPDATA%\AudioRoute`（会清掉播放规则、窗口位置、缓存与日志）。
5. 需要的话，在 Windows 声音设置里把默认麦克风改回原设备（程序不会自动改回）。

---

## 5. 配置文件规范

### 5.1 `routes.json`（权威播放路由配置）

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
          "sends": [],
          "volume": 0.72,
          "muted": false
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

字段说明：

| 字段 | 类型 | 说明 |
| --- | --- | --- |
| `schemaVersion` | int | 当前 `1`；不兼容改动 +1 并在 `Storage/Migrations` 提供迁移 |
| `activeSceneId` / `scenes` | string / array | 至少含 `default`；场景切换只应用播放路由、播放音量/静音，不改设备级设置 |
| `playback[].app` | object | 应用身份（见 §5.3） |
| `playback[].primaryEndpointId` / `Name` | string | 播放主输出端点 ID 与可读名称（名称用于显示/提示） |
| `playback[].sends` | array | P0 恒为空；P1 使用 `{ endpointId, endpointName, gainDb, delayMs }` |
| `playback[].volume` / `muted` | double / bool | 应用会话音量 0–1 与静音状态（最后已知/期望值；启动或会话出现时写回） |
| `devicePrefs.hiddenPlayback` / `hiddenCapture` | array | 隐藏的端点 ID；不改变系统设备，只影响 AudioRoute 中显示 |
| `devicePrefs.aliases` | object | 设备别名（P1） |

> 没有麦克风路由字段、没有 `micInputs`、没有默认麦克风字段：默认麦克风由 Windows 保存，程序只负责切换。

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
  "lastExportDirectory": null
}
```

- 窗口位置还原时校验：至少 120 × 80 DIP 位于可见显示器工作区，否则居中主显示器。
- 开机自启状态不存 `ui.json`，以 `HKCU\...\Run` 为准。
- 备份：每次写 `routes.json` 前复制旧文件到 `backups\routes.<utc-timestamp>.json`，保留 3 份；`ui.json` 仅保留 1 份 `.bak`。

### 5.3 应用与设备匹配规则

**应用**

- `kind = "exe"`：`key` 为规范化小写完整路径；启动后按进程完整路径（含根进程解析）匹配。exe 被移动/改名后不自动关联，旧规则显示「应用未找到」，可一键删除。
- `kind = "aumid"`：`key` 为 `packageFamilyName!AppUserModelId`；AUMID 变化时允许按 `packageFamilyName` 唯一匹配。
- 永不持久化 PID、窗口句柄或图标二进制内容。

**设备**

1. 优先按端点 ID 精确匹配在线设备。
2. ID 不存在时，用保存的 `containerId + friendlyName + kind` 在在线端点中查找；唯一命中才自动重绑并提示「设备已重新匹配」。
3. 多个候选或没有候选：不静默改绑，标记「目标不可用」，由用户重新选择。
4. 断开设备不从规则中删除；`hidden*` 中超过 90 天未再出现的 ID 可清理。

### 5.4 配置迁移

- 每个 `schemaVersion` 有迁移函数（如 `V1ToV2`），迁移前自动备份，迁移后写回新版本。
- 不认识的更高版本：拒绝写入，只读加载备份并提示用户。
- 迁移前后样例放 `tests/AudioRoute.Tests/Fixtures/`。

---

## 6. 日志、脱敏与诊断

- 日志行格式：`<ISO8601 UTC> <LEVEL> [<component>] <message> key=value...`
  例：`2026-12-26T10:15:32.123Z INFO [routing.playback] route_applied app=spotify.exe target=... result=ok`
- 级别：`debug/info/warn/error`；默认 `info`；诊断模式打开的 `debug` 仅当次运行或 24 小时后自动恢复 `info`。
- 写日志线程：控制线程、UI/Shell 线程、诊断服务；音频回调线程（P1）不写日志，只更新原子计数器/错误槽位。
- 脱敏：把 `C:\Users\<name>\...` 替换为 `%USERPROFILE%\...`；不记录音频内容、窗口标题、剪贴板、浏览记录、麦克风采样数据。
- 日志保留 7 天，单文件上限 20 MB；`app-*.log` 与 `audio-*.log` 分开。
- 「导出诊断包」ZIP 内容：
  - `manifest.json`（时间、版本、Windows build、文件清单）；
  - `diagnostics.json`（按应用策略与默认设备接口能力探测、当前默认输入/默认通信输入、设备摘要、播放规则快照、事件最后 50 条、P1 流欠载/溢出计数）；
  - `logs\` 中最近 2 天的脱敏日志。
  - 导出前在诊断页展示清单；默认保存到用户选择的位置或 `%USERPROFILE%\Documents\AudioRoute\exports\`，导出完成提示路径。

---

## 7. 依赖与许可

| 依赖 | 版本策略 | 许可 | 用途 |
| --- | --- | --- | --- |
| .NET 10 / WPF | SDK 10.0.405（`global.json`）；运行版本 10.0.16 | MIT | 运行时与 UI 框架 |
| NAudio（`NAudio` 元包 3.4.0，解析到 `NAudio.Core/Wasapi/...` 3.4.0） | 中央版本锁定 3.4.0 | MIT | 端点枚举、默认设备读取、会话/音量/电平、通知客户端；P1 现代 WASAPI 与进程回环待用 |
| CommunityToolkit.Mvvm | 8.4.2（已引用，当前代码以代码后置为主） | MIT | MVVM 基础（预留） |
| Microsoft.Extensions.DependencyInjection | 10.0.16（已引用，当前由 App 手工组装） | MIT | 依赖注入（预留） |
| xUnit / xunit.runner.visualstudio / Microsoft.NET.Test.Sdk | 2.9.3 / 3.1.5 / 18.13.0 | Apache-2.0 / Apache-2.0 / MIT | 单元测试（37 个） |
| **未使用** WPF-UI、H.NotifyIcon.Wpf、WinForms | — | — | 界面样式自绘；托盘为自封装 `Shell_NotifyIcon` |

- 版本集中在 `Directory.Packages.props`，升级前先跑 `tools\scripts\test.ps1` 与探针回归。
- 不引入 GPL/AGPL 组件；第三方许可文本在 `THIRD_PARTY_NOTICES.txt`，发布时复制到输出目录。
- **不需要** VB-CABLE、虚拟声卡、驱动或任何外部音频软件。

---

## 8. 构建、测试与日常使用

### 8.1 前置环境

- **唯一必装**：.NET 10 SDK（x64）。本机已通过用户级安装装好 **10.0.405** 到 `C:\Users\liuxc\.dotnet`（无需管理员）；脚本会自动找到它，即使它不在系统 `PATH` 中。
  - 安装方式（备查）：官方 `dotnet-install.ps1 -Channel 10.0 -InstallDir "$env:USERPROFILE\.dotnet" -NoPath`。
  - 日常运行的 `dist\AudioRoute\AudioRoute.exe` 是自包含发布，不需要机器上安装 .NET 运行时。
- 不需要 Visual Studio、WDK、VB-CABLE、Python/Node（它们可留作他用）。
- PowerShell 脚本兼容本机自带的 Windows PowerShell 5.1（脚本为纯 ASCII，避免 PS 5.1 的 UTF-8 无 BOM 问题）。

### 8.2 脚本

| 脚本 | 作用 | 产物/说明 |
| --- | --- | --- |
| `tools\scripts\bootstrap.ps1` | 检查 .NET 10 SDK（自动寻找用户级目录）；缺则打印安装指引 | 控制台报告 |
| `tools\scripts\build.ps1` | `dotnet build AudioRoute.sln -c Debug`（可 `-Configuration Release`） | 各项目 `bin\...` |
| `tools\scripts\test.ps1` | `dotnet test AudioRoute.sln -c Debug`（37 个测试）；可 `-NoBuild` | 控制台报告 |
| `tools\scripts\run.ps1` | 开发运行；`-Autostart` 静默自启、`-Page microphone` 指定页、`-ShowFlyout`、`-ExitOnly` | 启动调试版 |
| `tools\scripts\publish.ps1` | `dotnet publish src\AudioRoute.App -c Release -r win-x64 --self-contained true -p:DebugType=None -o dist\AudioRoute`，复制 `THIRD_PARTY_NOTICES.txt` 与 `README.md`；`-FrameworkDependent` 可选 | `dist\AudioRoute\`（约 133 MB 自包含绿色目录） |
| `tools\scripts\clean.ps1` | 删除 `dist/`、`artifacts/`（不动 `%LOCALAPPDATA%\AudioRoute`） | — |
| `tools\scripts\make-icon.ps1` | 生成多尺寸 `Assets/app.ico` | 图标文件 |

- 日常使用：直接双击 `dist\AudioRoute\AudioRoute.exe`（或把整个 `dist\AudioRoute\` 复制到 `D:\Apps\AudioRoute\`）。首次启动在引导卡片里保留「开机自动启动」并点「开始使用」即可写入当前用户 `Run` 键；移动目录后重新开关一次。
- 开发调试可用 `run.ps1`；数据目录可用 `AUDIOROUTE_DATA_DIR` 指到临时目录避免污染日常配置；`AUDIOROUTE_TEST_DISABLE_AUTOHIDE=1` 仅用于 UI 自动化测试（禁用失焦自动收回）。
- 发布版默认数据目录为 `%LOCALAPPDATA%\AudioRoute`；本仓库 `dist\AudioRoute` 是 2026-12-26 构建的自包含版本（0.3.0，含全局默认输出切换、每应用「系统默认」选项、总体输出音量与默认麦克风输入音量控制）。

### 8.3 测试

| 层级 | 内容 | 何时跑 |
| --- | --- | --- |
| 单元测试（37 个） | 快控状态机（10）；配置原子写/备份恢复/损坏回退/归一化（13）；端点 ID 打包、短设备名、路径规范化、应用身份、默认输出切换排序 `PlaybackOutputList.ForSwitcher`（13）；诊断包脱敏与无音频校验（1） | 每次改动后、提交前 |
| 探针（`tools/`） | `PolicyProbe list/app-output/default-output/default-mic/endpoint-volume/snapshot/capture/session-volume`；`LoopbackTone` 测声音是否真的到了目标端点（回环 RMS） | 改动路由/接口/音频代码后；Windows 大版本更新后 |
| 手工 + UI Automation | 按 [01 §12](01-product-and-ux.md#12-验收标准p0) 的 25 条逐项验证，实际结果见 [docs/testing/manual-checklist.md](testing/manual-checklist.md) | 每个里程碑与改动核心路径后 |

- 不需要 GitHub Actions / CI；本地 `tools\scripts\test.ps1` 足够。
- 真实端点参考：JBL PS3300、Q27G2SD 显示器音频、Air4 SE 蓝牙免提、Spark MINI 蓝牙、板载 Realtek 麦克风/耳机等；应用以自己日常用的为准。

### 8.4 版本与 CHANGELOG

- 简单 SemVer：当前 `0.3.0`；版本号来源 `Directory.Build.props` 的 `<Version>`（主窗口侧栏、设置页与诊断版本号均动态读取程序集版本）。
- `CHANGELOG.md` 记录每次自用版本改动（0.1.0、0.2.0、0.2.1、0.3.0 已记录）。
- 无安装包、无签名、无 CI 发布流水线；`dist/` 不入库，源码已用 Git 提交。

---

## 9. 文档与决策管理

- `docs/01..04` 是唯一方案来源；实现中发现更简单的做法，先改对应文档并在 `CHANGELOG.md` 记一句，再改代码。
- 关键决策直接写进对应文档（例如最终托盘库、NAudio 精确版本、M0 实测结论），不再单独维护 ADR 流程。
- 每次里程碑结束更新 `docs/04-roadmap-and-risks.md` 的进度与 `docs/testing/manual-checklist.md` 的结果。

---

## 10. 当前状态

| 路径 | 状态 |
| --- | --- |
| `README.md`、`docs/01..04`、`docs/testing/manual-checklist.md`、`docs/screenshots/` | 已完成并按实现更新 |
| `src/`、`tests/`、`tools/`、`THIRD_PARTY_NOTICES.txt`、`CHANGELOG.md` | 已创建；`dotnet build` 0 警告 0 错误，37 个单元测试通过 |
| `dist/AudioRoute/` | 已发布自包含绿色版（0.3.0，约 133 MB），已实测可独立运行 |
| Git 仓库 | 已初始化并提交源码（`dist/`、`artifacts/`、`bin/`、`obj/` 已被 `.gitignore` 忽略） |
| .NET 10 SDK | 已用户级安装 10.0.405（`C:\Users\liuxc\.dotnet`） |
| VB-CABLE / 虚拟声卡 / 驱动 | **不需要** |
