# 技术架构

## 1. 约束与结论

### 1.1 使用约束

| 项目 | 结论 |
| --- | --- |
| 目标用户 | Windows 11 桌面用户；单机、单用户会话、x64 |
| 验证环境 | Windows 11 26H2（build 26300.10251），x64 |
| 代码最低要求 | Windows 11 24H2（build 26100） |
| 分发方式 | 自包含绿色目录（`tools\scripts\publish.ps1`）+ 安装版 MSI（WiX v6）；暂未签名；启动时检查一次新版本并通知，另提供手动「检查更新」 |
| 账号 / 网络 | 无登录、无账号、无云同步、无遥测；仅在应用启动时检查一次新版本，以及用户主动检查/下载更新时访问 GitHub / Gitee Releases API 与下载地址（不携带 Token） |
| 界面语言 | 简体中文 |
| 程序形态 | 单进程 WPF 桌面应用，常驻托盘 |
| 开发前置 | **只需要 .NET 10 SDK**；不需要 WDK、Visual Studio、VB-CABLE、虚拟声卡或任何驱动 |

### 1.2 核心决策

| # | 决策 | 理由 |
| --- | --- | --- |
| D1 | **全部用 C# / .NET 10，UI 与逻辑同一个进程** | 轻量桌面工具不需要多进程、IPC、共享内存协议；一套工具链、一个可执行文件 |
| D2 | **播放路由：按应用设置默认播放端点** | 与 Windows 11「音量合成器」同源；单输出零额外延迟，程序退出仍可发声 |
| D3 | **麦克风：只做全局默认输入切换** | 项目范围不包含按应用分配麦克风；等价于调用 Windows 声音设置的「选择默认麦克风」，因此不需要虚拟声卡，也不处理麦克风音频流 |
| D4 | **不写内核/用户态驱动，不装虚拟声卡** | 功能与驱动完全解耦；无管理员、无重启、无蓝屏风险、无签名问题 |
| D5 | **音频相关只依赖 NAudio 3.4.x** | 端点/会话/音量/电平用它的 Core Audio 封装；P1 进程回环用它的现代 WASAPI；默认设备切换自写薄 COM 互操作 |
| D6 | **退出不撤销按应用播放策略，也不还原默认输出/默认麦克风/系统音量** | 这些都是 Windows 持久化的系统设置：退出后保持，下次启动重新对账；需要彻底恢复按应用策略时在诊断页执行「还原所有系统修改」（清空规则并调用 `ClearAllPersistedApplicationDefaultEndpoints`，不改默认输出与默认麦克风）——实现后确认这样更可靠，不会出现程序不在时应用被留在静音虚拟汇点的情况 |
| D7 | **全局默认输出切换一次设置三个渲染角色** | `SetDefaultPlayback` 同时写 `eConsole`、`eMultimedia`、`eCommunications` 并逐个回读校验；避免媒体、游戏或通信应用仍留在旧设备。Windows 11 设置界面通常只改默认输出与默认多媒体输出，二者语义差异见 §4.0 |
| D8 | **总体输出音量 / 默认麦克风输入音量走端点音量（v0.3.0）** | 用 NAudio 封装的 `MMDevice.AudioEndpointVolume`（`IAudioEndpointVolume`）读写当前默认输出设备（`eRender/eConsole`）与当前默认麦克风（`eCapture/eConsole`）的 `MasterVolumeLevelScalar` / `Mute`；不模拟按键、不修改应用会话音量，Windows 自己持久化，界面每 1 秒对账并允许外部（键盘/系统合成器）改变后同步 |
| D9 | **配置驱动 + 启动对账 + 异常后可恢复** | 播放规则持久化；异常退出残留的按应用策略可被启动对账或「还原所有系统修改」清理 |
| D10 | **更新检查保持手动、无凭证（v0.4.1）** | 设置页仅在用户点击时请求公开 Gitee API `releases/latest`，对比程序集版本；安装版下载 MSI 后通过 `msiexec`（UAC）升级，便携版下载 ZIP 由用户解压覆盖；不做后台轮询、不带 Token、不自动安装 |

### 1.3 两个未公开接口

本方案只涉及两个未公开的 Windows COM 接口，均被大量开源工具长期使用：

1. `Windows.Media.Internal.AudioPolicyConfig`（`IAudioPolicyConfigFactory`）：按应用设置默认播放端点。
2. `IPolicyConfig`（`PolicyConfigClient`）：设置 Windows 全局默认输出设备（eRender × 3 role）与默认输入设备（eCapture × 2 role）。

两者都封装在独立类里，M0 在本机 build 26300.10251 上先验证；失败时各自降级为手动入口（打开系统音量合成器 / 声音设置），不影响另一项功能。

---

## 2. 总体架构

### 2.1 进程内分层

```text
┌────────────────────────────── AudioRoute.exe ───────────────────────────────┐
│  WPF / .NET 10（普通用户权限，单实例，托盘常驻）                              │
│                                                                             │
│  Shell        TrayIconService · FlyoutWindow · FlyoutController · MainWindow │
│               SingleInstanceService · AutostartService                      │
│  UI           Views（播放矩阵/麦克风/设备/设置/诊断/引导）· Controls· Themes  │
│         FlyoutAppRow · MeterBar · FeedbackBannerStyler；双主题 Fluent（无 WPF-UI）│
│                                                                             │
│  Core         AudioRouteController（唯一权威状态与命令入口）                  │
│               AppSnapshot / AudioAppItem 等不可变快照 · EventRing             │
│  Storage      RouteStore · UiSettingsStore · AtomicJsonFile · AppPaths       │
│                                                                             │
│  Routing      PolicyAdapter（按应用输出策略 + ClearAll）                      │
│               DefaultDeviceAdapter（IPolicyConfig，按调用线程创建 RCW）       │
│  Audio        CoreAudioService（NAudio：端点/默认设备/会话/音量/电平/通知）     │
│  Interop      AudioPolicyConfig · PolicyConfigClient · HSTRING              │
│               ProcessResolver · IconExtractor · NativeMethods               │
│                                                                             │
│  Diagnostics  AppLog · DiagnosticsExporter                                  │
│  （P1 规划，尚未实现：ExtraSendPipeline、RingBuffer、DriftResampler）          │
└───────────────┬───────────────────────────────────────┬─────────────────────┘
                │ NAudio Core Audio / WASAPI             │ 自写 COM 薄互操作
                ▼                                       ▼
┌─────────────────────────────────────┐   ┌───────────────────────────────────┐
│ Windows Audio Engine                │   │ AudioPolicyConfig（按应用输出）    │
│  · 播放端点：JBL、显示器、蓝牙…      │   │ IPolicyConfig（全局默认麦克风）    │
│  · 采集端点：板载、USB、蓝牙…        │   └───────────────────────────────────┘
│  · 音频会话 / 音量 / 电平            │
│  · 进程回环（P1）                    │
└─────────────────────────────────────┘
```

### 2.2 各层职责

| 层 | 主要类 | 负责 | 不负责 |
| --- | --- | --- | --- |
| Shell | `TrayIconService`、`FlyoutWindow`、`FlyoutController`、`MainWindow`、`SingleInstanceService`、`AutostartService`、`FlyoutStateMachine` | 托盘、快控小窗显示/失焦/定位/动效、单实例、开机自启、主窗口 | 不直接调用音频 API |
| UI | `PlaybackRoutesView`、`MicrophoneView`、`DevicesView`、`SettingsView`、`DiagnosticsView`、`FlyoutAppRow`、`MeterBar`、`Themes` | 播放矩阵、麦克风列表、设备页、设置、引导、诊断、电平可视化 | 不写业务规则，不持久化路由（通过控制器命令） |
| Core/Storage | `AudioRouteController`、`RouteStore`、`UiSettingsStore`、`AtomicJsonFile`、`AppPaths`、`AppSnapshot`/`AudioAppItem`、`EventRing` | 命令入口、状态权威副本、对账、持久化、事件环 | 不直接调用 WASAPI（经 `CoreAudioService`） |
| Routing | `PolicyAdapter`、`DefaultDeviceAdapter` | 播放主输出策略（打包/解包端点 ID、清除/全部清除）、默认输出切换（三个渲染 role 设置 + 回读）与默认麦克风切换（两个采集 role 设置 + 回读） | 不处理音频帧 |
| Audio | `CoreAudioService`（`SessionHandle`、`EndpointVolumeInfo`） | 端点枚举、默认设备读取、端点主音量/静音读写（`GetDefaultEndpointVolume`、`TrySetDefaultEndpointVolume`、`TrySetDefaultEndpointMute`，默认输出与默认麦克风共用）、会话枚举与实时句柄、通知、50–60 ms 电平读取 | 不决定路由，不读写配置 |
| Interop | `AudioPolicyConfig`、`PolicyConfigClient`、`HString`、`ProcessResolver`、`IconExtractor`、`NativeMethods` | COM/WinRT 薄封装、HSTRING、进程路径与图标、Win32 互操作 | 不包含业务规则 |
| Diagnostics | `AppLog`、`DiagnosticsExporter` | 脱敏日志、事件环形缓冲、诊断包 ZIP | 不上传 |

- `AudioRouteController` 持有唯一权威状态，生成不可变 `AppSnapshot`；后台计时器每 1 秒刷新设备/会话/对账并可选事件触发立即刷新（默认设备/设备变化由 NAudio 通知客户端去抖 140 ms）。UI 订阅 `StateChanged` 刷新当前页与快控小窗；电平不进状态事件，UI 以约 30 Hz 调用 `GetPeak(appKey)` 读取控制器内的峰值字典（`CoreAudioService` 句柄每 60 ms 轮询 `MasterPeakValue` 更新）。
- P0 不创建任何自己的音频采集/渲染流：播放主输出由 Windows 直连，程序只做会话监控、音量/静音/电平和策略调用；麦克风只改系统默认设备。P1 追加发送才会引入音频流管线。

### 2.3 线程模型

| 线程 | 职责 | 规则 |
| --- | --- | --- |
| UI 线程（WPF Dispatcher） | 界面渲染、托盘消息、小窗定位与动效 | 不等待音频、不读大文件、不阻塞调用 COM 策略；策略调用放到控制线程并异步回报 |
| 控制线程（`AudioRouteController`） | 策略调用、设备/会话/默认设备事件处理、规则对账、配置写入 | 串行处理；单次策略失败只影响对应实体 |
| 计时器（`System.Threading.Timer`） | 配置延迟保存、状态广播、P1 电平/流健康检查 | 轻量，不阻塞 |
| 音频线程（仅 P1） | 进程回环采集、混音、渲染 | 无堆分配、无锁等待、无日志、不调用策略/UI |

---

## 3. 播放路由

### 3.1 路由模型

```text
PlaybackRule {
  app: AppIdentity
  primary: EndpointId | null                 // 主输出，最多一个
  sends: [ { endpoint, gainDb, delayMs } ]   // 追加发送，P1
  volume: 0.0 .. 1.0                         // 写回应用会话音量
  muted: bool                                // 写回应用会话静音
}
```

| 情况 | 路径 |
| --- | --- |
| 只有主输出（P0） | `PolicyAdapter` 把应用直接定向到主输出设备；程序只做会话监控、音量/静音/电平 |
| 主输出 + 追加发送（P1） | 主输出仍直连；`ExtraSendPipeline` 用 NAudio 进程回环捕获该应用，混音后渲染到每个追加设备 |
| 只有追加发送（P1） | 自动把增益最高的追加设备提升为「主（自动）」 |
| 无路由（界面上的「系统默认」选项） | 应用跟随 Windows 默认播放设备；程序只展示。「系统默认」是每个应用输出选择中的显式选项（v0.2.1）：主窗口矩阵的「系统默认」列与快控小窗应用设备选择覆盖层顶部的「系统默认」项都映射到 `AudioRouteController.ClearRoute(appKey)`（清除保存的按应用规则 + 清除 Windows 中该应用的持久化输出覆盖），之后该应用随全局默认输出切换。 |

### 3.2 主输出：按应用设置默认端点

- **机制**：通过 Windows 内部 WinRT 激活类 `Windows.Media.Internal.AudioPolicyConfig` 的激活工厂 `IAudioPolicyConfigFactory`（Windows 11 / 21H2+ IID：`ab3d4648-e242-459f-b02f-541c70306324`），调用 `SetPersistedDefaultAudioEndpoint(processId, eRender, role, endpointId)` / `GetPersistedDefaultAudioEndpoint(...)`。
- **C# 互操作**（`Interop/AudioPolicyConfig.cs`）：
  - 用 `combase.dll` 的 `WindowsCreateString` / `WindowsDeleteString` / `WindowsGetStringRawBuffer`（或 `Marshal.StringToHGlobalUni` + `HSTRING` 规则）处理 `HSTRING`；
  - 用 `RoGetActivationFactory("Windows.Media.Internal.AudioPolicyConfig", IID_IAudioPolicyConfigFactory, out factory)` 获取工厂（或等价激活方式）；
  - 接口按「`IInspectable` 三个方法 + 三个业务方法」的 vtable 槽位声明为 `[ComImport]` / 函数指针表，参数与调用约定按 x64 核对；
  - 先用 `PolicyProbe` 独立验证，再放入正式类。参考公开开源实现（EarTrumpet、SoundSwitch 等）的调用方式，但代码自行实现。
  - **实测细节（本机 build 26300.10251）**：传给接口的设备 ID 必须是打包后的 SWD 路径 `\\?\SWD#MMDEVAPI#<端点ID>#{e6327cad-dcec-4949-ae8a-991e976a79d2}`（直接传普通端点 ID 会返回 `E_INVALIDARG (0x80070057)`）；`Get` 返回的也是打包 ID，需去掉前缀/后缀还原；`Set` 时传空 HSTRING 即可清除该进程的策略。
- **参数**：flow=`eRender`；同时写 `eConsole` 与 `eMultimedia` 两个 role；`processId` 为目标应用的会话 PID。写入后用 `Get` 回读校验。
- **清除（界面「系统默认」选项）**：对同一 PID/role 用空 HSTRING 调用 `SetPersistedDefaultAudioEndpoint`（实测成功），让应用恢复跟随系统默认；全部清除用 vtable 槽位 27 的 `ClearAllPersistedApplicationDefaultEndpoints`（仅「还原所有系统修改」和清理非运行应用规则时调用，之后立即重新应用剩余规则）。控制器 `ClearRoute(appKey)` 删除 `routes.json` 中的该应用规则、按 PID 清策略（应用未运行时退化为全局清除后立即重应用其余规则）、刷新快照，并记录 `已让 <应用> 跟随系统默认输出（清除专用路由）`。界面入口：主窗口矩阵「系统默认」列（v0.2.1，`PlaybackRoutesView` 的 `DefaultCellButton`；由 `UpdateRow` 根据 `app.HasRoute` 切换为高亮「✓ 系统默认」或「＋ 设为系统默认」）、快控小窗应用设备选择覆盖层顶部「系统默认」项（`FlyoutWindow.CreateFollowDefaultOption` / `FollowDefault_Click`；设备行默认设备徽标改为「默认设备」以区分「固定到默认设备」与「跟随系统默认」）、以及保留的「清除路由」链接。矩阵列签名包含默认输出设备名，默认输出变化时列头重建。
- **写入时机**：
  1. 用户设置/修改主输出时；
  2. 新会话出现、发现保存的规则当前未生效时重新应用；
  3. 程序启动对账时；若发现用户在系统音量合成器里手动改到了别的设备，提示冲突并让用户选择，不强行覆盖。
- **能力探测与回退**：启动时做一次轻量探测（工厂可创建、方法可调用；具体“无副作用探测”形式在 M0 定）。不可用时进入**手动模式**：播放矩阵只读，列头/行内提供「打开系统音量合成器」和复制设备名；设备列表、会话音量、静音、电平、麦克风切换仍正常。
- **单个应用失败**：返回 `NeedsManual` / `Failed`，行内提示原因与手动指引，不自动重试死循环。
- **本机验证结果**：build 26300.10251 上工厂创建、双 role 写入、回读、清除全部通过；实测真实应用 Edge 的音频流在设置后立即迁移到新端点，而测试程序 LoopbackTone 需要重开音频流（见 §8.2 与 §4.4）。

### 3.3 追加发送：NAudio 进程回环（P1）

- **机制**：NAudio 3.4.x 现代 WASAPI：

  ```csharp
  await using var recorder = await new WasapiRecorderBuilder()
      .WithProcessLoopback((uint)pid, ProcessLoopbackMode.IncludeTargetProcessTree)
      .WithFormat(48_000, 2, 32)   // 具体重载名以锁定版本为准；目标 48 kHz / 立体声 / float
      .BuildAsync();
  recorder.DataAvailable += (buffer, flags) => /* 拷贝到预分配环形缓冲 */;
  ```

  底层即 `ActivateAudioInterfaceAsync` + `VAD\Process_Loopback`，按目标进程树捕获。
- **启动条件**：应用 `sends` 非空且未在捕获时启动；最后一个发送移除后停止并释放。只有主输出的应用不启动捕获。
- **捕获语义**：捕获的是应用会话音量与静音处理之后的音频（post-volume、post-mute），不依赖输出端点。因此：
  - 推子、静音统一写回应用会话音量/静音，主输出与所有追加发送一起变化；
  - 每个追加发送另有独立 `gainDb`（−24…+12 dB）与 `delayMs`（0–200 ms）；
  - 不做消音/收集器；程序退出时主输出仍正常发声。
- **混音与渲染**：每个目标端点一个发送总线；各源数据在预分配缓冲中求和、延迟、软限幅（−1 dBFS 阈值），再写入该端点渲染流。发送参数变化通过原子配置快照生效，不重建流。
- **延迟与局限**：追加发送相对主输出多出捕获周期 + 缓冲 + 渲染，典型多 30–60 ms（蓝牙另加 100–300 ms）；不追求采样级同步。独占模式、ASIO、DRM/受保护内容可能无法捕获或只得到静音：此时保留主输出，行内提示不支持追加发送。
- **风险**：NAudio 3.x 的进程回环较新；若当前版本有缺陷，在 `Audio/Interop` 内退回自己封装的 `ActivateAudioInterfaceAsync`（接口定义明确），不推翻整体架构。

### 3.4 会话、音量与电平

- **会话发现**：对每个活动渲染端点取 `IAudioSessionManager2`，枚举 `IAudioSessionControl2`，以 PID 映射应用身份，订阅会话事件。NAudio 3 提供 `MMDeviceEnumerator`、`AudioSessionManager`、`SimpleAudioVolume`、`AudioMeterInformation` 等封装；缺失细节用薄 COM 互操作补齐。
- **音量与静音**：写 `ISimpleAudioVolume::SetMasterVolume / SetMute`。同一应用在多个端点有多个会话时，推子和静音同时作用于全部会话；监听 Windows 会话变化并回推 UI。
- **电平**：
  - 直连应用：轮询各会话 `IAudioMeterInformation.GetPeakValue`，30 Hz 合并取最大值；
  - 有追加发送的应用（P1）：额外采集捕获后的峰值；
  - 600 ms 峰值保持与平滑在 UI 侧做；`MeterState` 提供原子浮点槽位。
- **系统声音**：`System Sounds` 等无主进程会话在 v1 不单独路由，可显示为只读行或隐藏。

### 3.5 应用身份

```text
AppIdentity
  kind: "exe" | "aumid"
  key:  exe → 规范化小写完整路径（如 c:\program files\spotify\spotify.exe）
       aumid → 包族名 + "!" + AppUserModelID
  displayName（可随时从 exe/包刷新）
```

- **Win32 应用**：会话 PID → `QueryFullProcessImageName` 取完整路径；若为子进程，向上找有主窗口/主模块的根进程作为身份，捕获时用根 PID 的进程树。
- **打包应用**：优先用 `GetApplicationUserModelId`；音频宿主与窗口进程不同（如 UWP 独立宿主）时，通过包族名与窗口关联解析实际音频进程；解析失败则只支持主输出、不保证 P1 追加发送。
- **多窗口/多实例同一 exe**：合并为一个音源，不拆分。
- **图标**：从 exe 或包提取，缓存到 `cache/icons/<hash>.png`；失败用首字母色块。
- 规则按 `AppIdentity` 持久化，绝不持久化 PID。

---

## 4. 全局默认设备切换（默认输出与麦克风）

### 4.0 默认输出：全局切换（v0.2.0 新增）

**目标**：一键把 Windows 默认输出切到所选播放设备，收进主窗口播放页顶部设备条、快控小窗默认输出卡片、设备管理页「设为默认」按钮、托盘右键菜单「系统默认输出」分组四个入口；四处共用控制器命令 `AudioRouteController.SetDefaultPlayback(endpointId)`。

- **接口与实现（`DefaultDeviceAdapter.SetDefaultPlayback`）**：与麦克风同样的 `PolicyConfigClient` / `IPolicyConfig`，每个入口的 `Task.Run` 线程内现场创建并释放 COM 客户端，调用：
  ```text
  IPolicyConfig::SetDefaultEndpoint(deviceId, eRender, eConsole)
  IPolicyConfig::SetDefaultEndpoint(deviceId, eRender, eMultimedia)
  IPolicyConfig::SetDefaultEndpoint(deviceId, eRender, eCommunications)
  ```
  随后用 `IMMDeviceEnumerator::GetDefaultAudioEndpoint(eRender, role)` 依次回读三个 role，三者都等于目标设备才判定成功（`DefaultPlaybackSetResult`：ConsoleOk / MultimediaOk / CommunicationsOk / HResult / Message）；任一不一致时返回失败角色清单与实际 HRESULT。控制器先校验设备存在且在线、接口可用，再调用适配器。
- **数据流**：点击入口 → `Task.Run(() => controller.SetDefaultPlayback(id))` → `DefaultDeviceAdapter.SetDefaultPlayback` → `RefreshLocked()` 重读三个默认渲染 role 与端点/会话，重建 `AppSnapshot`（`DefaultPlaybackId/Name`、`DefaultPlaybackMultimediaId`、`DefaultPlaybackCommId/Name`；播放设备的 `IsDefault` / `IsDefaultCommunication`）→ 记 `[audio.output]` 事件（成功「已把 Windows 默认输出设为：…」、失败「切换默认输出失败：…」、变化「系统默认输出已变更为：…」）→ `StateChanged`。**不写 `routes.json`**（Windows 已持久化）。
- **同步系统变化**：NAudio 通知客户端的 `DefaultDeviceChanged`（Render 的 Console / Multimedia / Communications 任一变化，经 140 ms 去抖）与周期对账都会重读默认输出；界面徽标、药丸高亮、设备管理行与托盘菜单勾选随之更新。
- **统一切换列表**：`Models/DisplayFormatting.cs` 的 `PlaybackOutputList.ForSwitcher` 供快控小窗、播放页设备条、托盘菜单共用：只取在线且未隐藏的播放设备，外加当前默认（即使被隐藏或离线，保证当前输出始终可见），当前默认排最前，其次按名称；有 3 个单元测试覆盖。
- **按应用路由不受影响**：切换默认输出只影响跟随系统默认输出的应用；已保存按应用路由的应用仍走各自端点（与 Windows 语义一致，界面说明已写明）。
- **三个角色可能不一致**：Windows 11 设置 / 快捷设置改默认输出时通常只写 `eConsole` + `eMultimedia`，`eCommunications` 可能保留在旧设备（本机实际使用中观察到：默认输出与默认多媒体输出 = JBL PS3300，默认通信输出 = XIBERIA K03S）。AudioRoute 的全局切换会把三者统一为目标设备；诊断页显示「当前默认输出」并在三个 role 不一致时提示「部分角色与其他输出设备不同」；`diagnostics.json` 同时导出三者 ID。
- **退出与还原**：与默认麦克风一样属于用户主动改的 Windows 系统设置，退出不还原；「还原所有系统修改」也不改动默认输出（界面文字已写明）。
- **降级**：`DefaultDeviceAdapter.Probe()` 失败时四个入口禁用/提示，并指引打开 Windows 声音设置；界面仍通过设备事件跟随系统变化。
- **探针**：`PolicyProbe default-output [--set-name <子串> | --set <端点ID>]` 打印并设置三个渲染 role 的默认设备。

### 4.1 功能定义

**不做**：按应用分配麦克风、虚拟麦克风、采集麦克风音频流、麦克风增益/静音/降噪、录制。

**只做**：全局选择 Windows 默认麦克风（同时设置「默认输入设备」与「默认通信输入设备」），等价于在 Windows 声音设置里切换输入设备，只是收进 AudioRoute 的麦克风页与托盘小窗，操作更顺手。

### 4.2 接口与实现（`DefaultDeviceAdapter`）

- **读取当前默认设备**：`IMMDeviceEnumerator::GetDefaultAudioEndpoint(eCapture, role, &device)`，分别读取 `eConsole`（默认输入）与 `eCommunications`（默认通信输入）；可同时读出设备 ID、FriendlyName、状态。
- **设置默认设备**：通过 COM 创建 `PolicyConfigClient` 并查询 `IPolicyConfig`（一个未公开但被 SoundSwitch、NirSoft SoundVolumeView 等长期使用的接口），调用：
  ```text
  IPolicyConfig::SetDefaultEndpoint(deviceId, eCapture, eConsole)
  IPolicyConfig::SetDefaultEndpoint(deviceId, eCapture, eCommunications)
  ```
  两次调用后立即用 `GetDefaultAudioEndpoint` 回读两个 role，全部等于目标设备才判定成功。若只成功一个 role，UI 标注哪个 role 没成功并给出错误；重试或打开 Windows 声音设置。
- **C# 互操作**：`[ComImport]` 声明 `PolicyConfigClient` 类与 `IPolicyConfig` 接口（前 10 个槽位为占位方法，`SetDefaultEndpoint` 为第 11 个方法，对应 vtable 槽位 13）。**关键实现约束**：`IPolicyConfig` 的 RCW 是线程套间绑定的；控制器在 UI STA 线程构造、命令在 `Task.Run` 的 MTA 线程执行，曾出现 `E_NOINTERFACE (0x80004002)`。因此 `DefaultDeviceAdapter` 每次调用都在**当前线程**新建并释放 `PolicyConfigClient`，不跨线程缓存。实测通过。
- **为什么不用别的**：Windows 没有公开的「设置默认音频设备」Win32 API；`IPolicyConfig` 是系统设置自己使用的调用路径。随着 Windows 版本变化，M0 会先在本机 build 26300 上验证。
- **同步系统变化**：通过 `IMMNotificationClient`（NAudio 的 `MMDeviceEnumerator` 可注册回调或自写薄实现）监听：
  - `OnDefaultDeviceChanged(eCapture, role, newDeviceId)` → 重新读取两个 role 并推送 UI 更新；
  - `OnDeviceStateChanged` / `OnDeviceAdded` / `OnDeviceRemoved` → 刷新采集设备列表。
- **不改音频流**：本功能不会打开任何麦克风采集；因此不会触发系统麦克风占用指示（由实际使用麦克风的应用触发）。
- **退出不还原**：这是对 Windows 系统设置的直接修改，且用户明确把它当系统配置来用；退出后保持，与在 Windows 设置里改一致。诊断页「还原所有系统修改」只清理由程序保存的播放规则和 Windows 的按应用输出覆盖，不改默认麦克风（界面文字写明）。实测：用 `PolicyProbe default-mic --set` 设为当前在线机身麦克风，回读 `consoleOk=True commOk=True`；尝试设为已拔出的蓝牙端点时安全失败且原默认不变。

### 4.3 语义与限制

- **生效范围**：只影响遵循系统默认输入设备（或默认通信设备）的应用；在应用内单独指定/锁定了麦克风的应用不会被改变，这是 Windows 设置本身的行为，不是缺陷。
- **生效时机**：多数应用在下次打开麦克风时读取新默认设备；有些支持默认设备切换通知的应用会立即跟随。不保证正在通话的应用热切换输入（与 Windows 设置行为一致）。
- **默认输入与默认通信输入不同**：界面分别显示两个 role 与徽标；用户点击某个麦克风后两者统一设为该设备。程序不主动把两者合并，除非用户点击。
- **默认设备失效**：当默认麦克风被拔出/禁用，Windows 可能保持原默认 ID（指向失效端点）或自动切换；本程序只如实回读并显示「默认麦克风不可用」，不替用户自动写新默认。
- **列表**：`IMMDeviceEnumerator.EnumAudioEndpoints(eCapture, DEVICE_STATE_ACTIVE | DEVICE_STATE_UNPLUGGED | DEVICE_STATE_DISABLED)` 枚举采集端点（P0 至少列活动与拔出设备；禁用设备可按设置显示），隐藏设备（`devicePrefs.hiddenCapture`）不显示。
- **设备显示名/图标**：使用 `PKEY_Device_FriendlyName`、形态/图标映射与蓝牙标识；不修改系统设备名。
- **失败回退**：`IPolicyConfig` 不可用或调用失败时，行内显示失败原因，提供「打开 Windows 声音设置」（`ms-settings:sound` 或 `ms-settings:apps-volume`），用户可手动切换；同时界面继续通过设备事件跟随系统变化。

---

## 5. 技术实现细节

### 5.1 NAudio 与 COM 边界

- **NAudio 3.4.x（MIT）**，经 `Directory.Packages.props` 锁定精确版本：
  - 设备枚举、会话、音量、电平、事件：`NAudio.CoreAudioApi` 下的 `MMDeviceEnumerator`、`MMDevice`、`AudioSessionManager`、`SimpleAudioVolume`、`AudioMeterInformation` 等；
  - P1 进程回环与渲染：`WasapiRecorderBuilder.WithProcessLoopback(...).BuildAsync()`、`WasapiPlayer` 等现代 WASAPI。
- **自己实现**：`Interop/AudioPolicyConfig.cs`（按应用输出）与 `Interop/PolicyConfigClient.cs`（默认输出与默认麦克风切换）。NAudio 若已提供稳定封装可用其封装，否则用自写薄 COM；不让 Routing/UI 直接接触 COM 细节。
- **边界**：`PolicyAdapter` / `DefaultDeviceAdapter` 内部吞掉 COM 细节与 HRESULT，向上返回 `Ok / NeedsManual / Unavailable / Failed(code, message)`。

### 5.2 P0 的数据流（没有音频流）

```text
播放主输出：
  用户点矩阵格 / 小窗设备菜单
    → AudioRouteController.SetPlaybackPrimaryAsync(app, endpoint)
      → PolicyAdapter.SetAppDefaultEndpoint(pid, endpoint)  [eRender × 2 roles]
      → Get 回读校验
      → 更新 PlaybackRuntime / 保存 routes.json
      → 发 StateChanged，UI 刷新

默认输出全局切换（v0.2.0）：
  用户点播放页设备条 / 快控小窗默认输出卡片+覆盖层 / 设备页「设为默认」/ 托盘「系统默认输出」项
    → AudioRouteController.SetDefaultPlayback(endpoint)
      → DefaultDeviceAdapter.SetDefaultPlayback(endpoint)  [eRender × eConsole/eMultimedia/eCommunications]
      → GetDefaultAudioEndpoint 逐个回读校验
      → RefreshLocked 重新读取默认渲染设备与端点并刷新 AppSnapshot（DefaultPlayback*/DefaultPlaybackComm*/DefaultPlaybackMultimediaId）
      → 记事件（audio.output）并发 StateChanged；不写 routes.json（Windows 已持久化）

麦克风默认切换：
  用户点麦克风行 / 小窗麦克风列表
    → AudioRouteController.SetDefaultMicrophone(endpoint)
      → DefaultDeviceAdapter.SetDefaultMicrophone(endpoint)  [eCapture × eConsole/eCommunications]
      → GetDefaultAudioEndpoint 回读校验
      → RefreshLocked 重新读取默认设备并刷新 AppSnapshot 的默认麦克风字段
      → 记事件（audio.mic）并发 StateChanged；不写 routes.json（Windows 已持久化）

单应用音量 / 静音：
  UI 滑杆/按钮 → AudioRouteController → ISimpleAudioVolume（全部会话）→ 回推 StateChanged

总体输出音量 / 默认麦克风输入音量（v0.3.0）：
  主窗口播放页顶部卡片 / 快控小窗默认输出卡片 / 主窗口麦克风页 / 快控小窗麦克风页签 的滑杆与静音按钮
    → AudioRouteController.SetOutputVolume / SetOutputMute / SetInputVolume / SetInputMute
      → CoreAudioService.GetDefaultAudioEndpoint(Render 或 Capture, Console).AudioEndpointVolume
      → 写 MasterVolumeLevelScalar 或 Mute（当前线程同步调用，失败返回 OperationResult.Fail 并写日志）
      → 更新控制器字段与 AppSnapshot（OutputVolume/OutputMuted/OutputVolumeAvailable、InputVolume/InputMuted/InputVolumeAvailable）
      → RaiseStateChanged；不写 routes.json（Windows 已持久化）
  外部改变（键盘音量键 / Windows 音量合成器 / 系统设置）：
    周期 RefreshLocked 每 1 s（隐藏托盘时 2 s）重读端点音量 → 快照更新 → 滑杆/图标/百分比同步

电平：
  UI 30 Hz 定时读 MeterState（后台从 IAudioMeterInformation 轮询并平滑）
```

### 5.3 P1 音频管线（追加发送；简要）

- 内部格式：48 kHz、32-bit float、立体声；仅用于 P1 追加发送。
- 预分配环形缓冲与混音缓冲；回调零分配、零锁、零日志；无锁 SPSC；配置通过原子快照切换；异常不逃逸回调。
- 每条有独立消费者的路径用「缓冲水位 → 重采样比微调」防时钟漂移；欠载/溢出计数进诊断页。
- 多声道端点（5.1/7.1）在 v1 不做混音：只取前左/前右或标记不支持；主输出直连仍保留原生多声道。
- 预期新增延迟：追加发送约 30–60 ms + 目标设备延迟；蓝牙另加 100–300 ms。不做采样级同步。

### 5.4 资源目标

| 指标 | 目标 |
| --- | --- |
| 空闲（托盘、无路由） | CPU 接近 0%；不创建音频流、不持续渲染 UI |
| 内存（主窗口关闭、托盘驻留） | 私有工作集目标 < 100 MB（实际以 M3 实测为准，不达标先查泄漏/绑定） |
| 主输出切换 | 点击到听到变化 < 300 ms（Windows 策略生效时间为主） |
| 麦克风切换 | 点击到回读成功 < 300 ms；系统设置/界面同步 1 s 内 |
| 快控小窗热唤起 | < 100 ms |
| P1 追加发送（启用后） | 单核 CPU 增量 < 3%；8 小时无新增欠载/溢出 |

---

## 6. 系统接口与外部依赖

| 能力 | 接口 / 实现 | 说明 |
| --- | --- | --- |
| 端点枚举、热插拔、默认设备事件 | `IMMDeviceEnumerator`、`IMMNotificationClient`（NAudio 或薄互操作） | 播放/采集设备列表、状态、`OnDefaultDeviceChanged` 同步 |
| 会话发现、音量、静音、电平 | `IAudioSessionManager2`、`IAudioSessionControl2`、`ISimpleAudioVolume`、`IAudioMeterInformation`、会话事件 | 应用音源、推子、静音、电平 |
| 按应用播放端点定向 | `Windows.Media.Internal.AudioPolicyConfig` / `IAudioPolicyConfigFactory`（未公开） | 主输出；集中在 `PolicyAdapter`；已实测 |
| 全局默认输出切换 | `IPolicyConfig::SetDefaultEndpoint` + `GetDefaultAudioEndpoint` 回读（未公开） | 设置默认输出、默认多媒体输出、默认通信输出；集中在 `DefaultDeviceAdapter.SetDefaultPlayback`；已实测 |
| 全局默认麦克风切换 | `IPolicyConfig::SetDefaultEndpoint` + `GetDefaultAudioEndpoint` 回读（未公开） | 设置默认输入与默认通信输入；集中在 `DefaultDeviceAdapter.SetDefaultMicrophone`；已实测 |
| 总体输出音量 / 麦克风输入音量 | `IAudioEndpointVolume`（NAudio `MMDevice.AudioEndpointVolume`，公开 Core Audio API） | `MasterVolumeLevelScalar` 0..1 与 `Mute`；默认输出与默认麦克风分别读/写；`CoreAudioService.GetDefaultEndpointVolume` / `TrySetDefaultEndpointVolume` / `TrySetDefaultEndpointMute`；已实测 JBL PS3300（输出）与 XIBERIA K03S（输入）可读写 |
| 物理输出渲染 / 进程回环（P1） | NAudio 3.4.x 现代 WASAPI：`WasapiRecorderBuilder.WithProcessLoopback`、`WasapiPlayer` | 追加发送；P0 不创建音频流 |
| 应用身份与图标 | `QueryFullProcessImageName`、包身份 API、`SHGetFileInfo` / `ExtractIconEx` | 应用列表与规则持久化 |
| 麦克风权限状态 | 系统隐私设置 / 系统错误码（只读） | 多用于提示不能改的原因；本程序不打开麦克风 |

**外部依赖**：.NET 10、NuGet 包（NAudio 3.4.0、CommunityToolkit.Mvvm 8.4.2、Microsoft.Extensions.DependencyInjection 10.0.16；测试用 xUnit、Microsoft.NET.Test.Sdk）。界面样式和托盘均为自实现，**没有 WPF-UI、没有 H.NotifyIcon、没有驱动、没有虚拟声卡、没有管理员安装、没有后台服务**。

---

## 7. 状态、持久化与生命周期

### 7.1 内存状态

- `AppSnapshot`（不可变快照）：播放/采集设备列表、应用列表、播放规则状态、当前默认输出（默认输出/默认多媒体输出/默认通信输出 + 在线状态）、当前默认麦克风（默认输入/默认通信输入 + 在线状态）、端点音量（`OutputVolume`/`OutputMuted`/`OutputVolumeAvailable`、`InputVolume`/`InputMuted`/`InputVolumeAvailable`，v0.3.0）、能力标记（PolicyAvailable / DefaultDeviceAvailable）、运行状态与最近错误。
- 端点音量 UI 保护：四个滑杆在程序内写值前设置 `_updatingOutputVolume` / `_updatingInputVolume`（或 `_updating`）标志避免事件回调递归；拖动中用 `IsMouseCaptureWithin` 防止周期刷新把滑块拉回旧值；后端写入失败时主窗口显示警示横幅/提示条，快控小窗在底部覆盖提示 4 秒。`diagnostics.json` 增加 `endpointVolume.output/input`（available/volume/muted）。
- `PlaybackRoutesView`：播放页顶部设备药丸条与矩阵列头由快照重建（签名包含设备默认标记，默认输出变化时重建列头）；药丸点击调用 `SetDefaultPlayback`，成功清除临时错误，失败在页顶警示条显示原因。
- `PlaybackRuntime`：每个规则对应的会话集合、策略结果（Ok / Manual / Failed / Fallback）、回退标记。
- `MeterState`：原子浮点槽位，UI 30 Hz 读取。
- `MicrophoneView` / 快控小窗麦克风页：根据快照生成设备列表与默认标记，不持有独立“选中项”，始终以 Windows 当前默认值为准。

### 7.2 持久化文件（详见 03）

```text
%LOCALAPPDATA%\AudioRoute\
├─ config\routes.json      # 场景、播放规则、播放设备显示偏好
├─ config\ui.json          # 窗口位置、上次页签、引导完成、缓冲策略、日志级别等
├─ backups\                # 最近 3 份可读配置备份
├─ logs\                   # audio-YYYY-MM-DD.log / app-YYYY-MM-DD.log
└─ cache\icons\            # 应用图标缓存
```

- 不保存默认输出与默认麦克风：它们是 Windows 系统状态，读取即可；重启后仍显示 Windows 当前设置。
- 写入：同目录 `*.tmp` → 刷盘 → 原子替换；替换前复制旧文件到 `backups\`。读取失败按「主文件 → 最近可读备份 → 默认值」回退，损坏文件改名留存，配置问题不阻塞启动。

### 7.3 启动对账

1. 读取 `routes.json`（含迁移）与 `ui.json`。
2. 初始化 Core Audio，枚举播放/采集端点与音频会话；读取当前默认输入/默认通信输入。
3. 解析每个应用与播放设备（当前实现：端点 ID 精确匹配在线设备；找不到则标记目标不可用/回退，未实现按名称自动重绑；应用按 exe 完整路径精确匹配）。
4. 应用播放规则：策略可用时逐条确保应用指向主输出；目标设备不可用时按设置回退或标记；发现用户在系统里手动改过则提示冲突、不覆盖。
5. 注册默认设备事件；刷新麦克风页与快控小窗。
6. 正常启动则显示主窗口；`--autostart` 则只驻留托盘。

### 7.4 退出与异常

- **正常退出**（托盘菜单）：停止刷新/电平计时器 → 保存 `ui.json` 与 `routes.json` → 释放会话句柄、通知客户端、适配器 → 写日志退出。**不撤销**按应用播放策略、默认输出与默认麦克风；Windows 继续按这些设置工作，下次启动时对账接管（规则已保存的应用自动重新校验/应用）。
- **异常退出**：效果相同：按应用播放策略保留；重启后对账恢复。仅诊断页「还原所有系统修改」会清空 `scenes[].playback` 并调用 `ClearAllPersistedApplicationDefaultEndpoints()`，之后刷新即清空矩阵；默认输出与默认麦克风不变。
- 不设 `ownership.json`；P0 不接管默认系统设备。
- **冻结首列 / 名称自动重绑 / 24 小时断连列** 等体验细节不在首个实现内；以实际界面为准。

---

## 8. 可靠性与已知限制

### 8.1 故障处理

| 情况 | 处理 |
| --- | --- |
| 播放设备断开 | 监听设备事件；按设置临时回退到系统默认并标注，或保持等待；设备回来后可一键恢复 |
| 蓝牙 A2DP ↔ 免提切换 | 端点可能重建或短暂消失；刷新端点/会话并重新对账播放规则；不猜测延续旧端点 |
| 默认麦克风被拔出/禁用 | 回读当前默认并显示不可用；刷新设备列表；不替用户自动改选；恢复后事件刷新 |
| 在系统设置/音量合成器中手动修改 | 监听默认设备事件与会话事件，同步 UI；对播放策略检查冲突、提示而不强制覆盖 |
| 按应用策略调用失败 | 单应用行内降级；整体不可用则进入手动模式（矩阵只读 + 打开系统音量合成器），其余功能正常 |
| 默认设备接口失败 | 麦克风页标明失败与原因，提供打开 Windows 声音设置；设备列表与同步仍工作 |
| 系统休眠/恢复 | 触发设备/会话重枚举与默认设备回读；必要时重新应用规则 |
| 应用退出/重启 | 释放该应用的运行态，保留规则；新进程出现时重新应用 |
| 程序崩溃 | 重启后读配置、对账恢复；已写入的系统默认麦克风不受影响；按应用播放策略可用「还原所有系统修改」清理 |

### 8.2 明确的限制

1. 两个能力依赖未公开接口（按应用端点、默认设备切换），Windows 更新后可能失效；均封装并有手动回退。
2. 麦克风切换只影响跟随系统默认输入/默认通信输入的应用；应用内单独指定麦克风的不受影响，也不会被程序改动。
3. 麦克风切换不处理音频流：没有独立增益、静音、降噪、虚拟声卡，也不支持按应用分配麦克风（当前明确不需要）。
4. 播放路由以应用为粒度，不拆分同一 exe 的多个窗口/会话；独占模式/ASIO/DRM 内容不适配。
5. 追加发送（P1）相对主输出有 30–60 ms 额外延迟，且不与主输出采样同步；独占/受保护内容可能无法捕获。
6. 单用户、本机、Windows 11 x64；不做 ARM64、多用户同时会话。
7. 退出后已保存的播放规则仍由 Windows 生效（行为同系统音量合成器的按应用输出设置）；要逐条恢复用「清除路由」，要全部恢复用「还原所有系统修改」（后者也会清掉用户在 Windows 里手动设置的按应用输出覆盖）。
8. **待生效状态**：部分应用（实测 LoopbackTone）不会迁移已经打开的音频流，只会在下一次打开音频流时采用新的按应用输出；Edge 实测立即迁移。AudioRoute 通过会话所在端点检测这种状态，显示 `PendingActivation` /「重开生效」，并在应用重新打开声音后自动转为「已定向」。
9. 应用没运行时清除其规则：Windows 里按身份保存的覆盖无法按 PID 定向清除，AudioRoute 会调用全局清除后立刻重新应用其它剩余规则；因此 `ClearRoute` 可能在极短时间内影响其它应用的端点覆盖，随后恢复。应用正在运行/有会话时只清目标应用的 PID。

---

## 9. 安全与隐私

- 不录音、不写音频到磁盘、不打开麦克风采集（P0）；P1 只临时捕获播放应用（进程回环）用于追加发送。
- 不注入第三方进程、不加载 DLL 到应用、不修改系统文件、不写驱动、不装虚拟声卡。
- 默认不联网：无遥测、崩溃上传、账号登录；仅在应用启动时检查一次新版本，以及用户在设置页手动点击「检查更新」或下载更新包时访问 GitHub / Gitee Releases API 与下载地址，不上传本机数据，客户端不含 Token。
- 程序本体以普通用户权限运行；开机自启只写 `HKCU\...\Run`；仅 MSI 安装/升级/卸载需要 UAC 管理员提权。
- 日志脱敏：`C:\Users\<name>\...` → `%USERPROFILE%\...`；不记录窗口标题、音频内容或 PCM。
- 只修改两类系统设置：
  1. 按应用的默认播放端点（退出保留；清除单条规则或「还原所有系统修改」时清除）；
  2. Windows 默认输入/默认通信输入设备（用户主动切换，退出保持）。
- 第三方组件许可：NAudio 3.4、CommunityToolkit.Mvvm、Microsoft.Extensions.DependencyInjection、.NET 10/WPF（MIT），测试用 xUnit（Apache-2.0），汇总在 `THIRD_PARTY_NOTICES.txt`。
- 端点音量（总体输出/输入音量、静音）是 Windows 的系统设置：程序只在用户拖动滑杆或点静音时写入，不保存到 `routes.json`/`ui.json`，退出不还原；外部通过键盘或系统设置改变后界面同步显示。

---

## 10. 技术选型与放弃的方案

### 10.1 选型清单

| 层 | 选型 | 说明 |
| --- | --- | --- |
| 运行时 | .NET 10 LTS（C# 14） | 需先安装 .NET 10 SDK（本机当前只有 .NET 8 运行时） |
| UI | WPF + 自绘 Fluent 双主题资源字典（`Theme.Dark.xaml` / `Theme.Light.xaml`，浅色强调色 `#0078D4`）+ CommunityToolkit.Mvvm + Microsoft.Extensions.DependencyInjection | 未采用 WPF-UI；主窗口 Windows 11 无边框圆角（WindowChrome + DWM 深浅色同步），快控小窗为透明无边框窗口 + 自绘圆角卡片/阴影；主题由 `ThemeManager` 运行时切换并持久化到 `ui.json` |
| 托盘/小窗 | 自封装 `Shell_NotifyIcon` + 原生弹出菜单 + 自写 HwndSource 回调窗口 | M0 对比后采用，无 H.NotifyIcon/WinForms 依赖 |
| Core Audio | NAudio 3.4.0（MIT） | 设备/会话/音量/电平/通知（`MMDeviceEnumerator`、`CreateNotificationClient`、`AudioSessionManager`、`SimpleAudioVolume`、`AudioMeterInformation`）；P1 进程回环仍待实现 |
| 按应用播放端点 | 自写 `Interop/AudioPolicyConfig`（原始函数指针 + HSTRING） | 已实测：打包/解包 SWD 端点 ID，双 role 设/读/清 |
| 默认输出 / 麦克风切换 | 自写 `Interop/PolicyConfigClient`（`IPolicyConfig`，按调用现场创建 RCW） | 已实测：`SetDefaultEndpoint`（eRender × 3 role、eCapture × 2 role）+ `GetDefaultAudioEndpoint` 回读 |
| 配置 | `System.Text.Json` + `schemaVersion` 迁移 | 体量小、可读、可备份 |
| 更新检查 | `Updates/GiteeReleaseClient` + `UpdateService`（`HttpClient`，公开 Gitee API） | 手动触发；解析 Release JSON、SemVer 比较、按版本类型选择 MSI/ZIP、流式下载与进度；无第三方依赖 |
| 测试 | xUnit + `tools/` 探针（PolicyProbe、LoopbackTone） | 本机可跑，无外部服务 |

### 10.2 放弃的方案与原因

| 方案 | 为什么不用 |
| --- | --- |
| 按应用分配麦克风 + 虚拟麦克风（VB-CABLE/自研驱动） | 需求已改为全局选择默认麦克风；无需虚拟声卡、无需管理员/重启，复杂度大幅降低 |
| 自研 C++ 内核驱动 + EV 证书 + Microsoft 签名 | 项目不需要驱动，也没有驱动签名与维护成本 |
| C++ 独立音频引擎 + 命名管道 IPC | 多进程/多构建链；P0 根本没有音频流，P1 的追加发送用 NAudio 3 足够 |
| Electron / Tauri 界面 | 常驻成本高，托盘/小窗透明与失焦控制更麻烦；WPF 更直接 |
| Hook/注入应用音频 API | 不稳定、可能被杀软/反作弊拦截，永不采用 |
| 直接集成 Voicemeeter 或其它混音器 | 功能大、界面复杂，不符合“轻量、只做需要的事”的定位 |
| 设备级安装框架 / MSIX / 后台自动更新 | 当前不提供自动下载/安装器；使用 WiX MSI + 便携 ZIP 双版本，启动时检查新版本并用 Windows 通知提醒，更新由设置页手动检查并在用户确认后下载/启动安装 |

---

## 11. 验证结论（2026-12-27 已完成）

| 验证项 | 结果 | 证据 / 备注 |
| --- | --- | --- |
| 安装版图标与字体检查（v0.4.1） | **通过** | MSI 广告快捷方式增加显式 `Icon="AudioRoute.ico"`/`IconIndex="0"` 后，开始菜单快捷方式与任务栏按钮图标均为彩色品牌图标；显式写入 ARP `DisplayIcon` 后，已安装应用列表可显示应用图标；卸载/升级退出码 0 |
| 检查更新（v0.4.1） | **通过** | 真实请求 Gitee `releases/latest` 解析 v0.4.0；当前 0.4.1 识别为「高于最新发布」，模拟旧版本 0.3.9 时发现 v0.4.0 并选择便携 ZIP，下载 60.6 MB 后 SHA-256 与 `SHA256SUMS.txt` 一致；取消下载清理 `.download` 临时文件；单元测试覆盖版本解析/比较、JSON 解析、更新包选择与评估（20 项） |
| 按应用播放端点 | **通过** | 打包 SWD 端点 ID 后 `Set/Get/Clear` 成功；Edge 音频流立即从 JBL 迁移到 Q27G2SD，回环 RMS -27.4 dBFS；LoopbackTone 重开后同样迁移 |
| 总体输出音量 / 默认麦克风输入音量（v0.3.0） | **通过** | `PolicyProbe endpoint-volume` 初始读到输出 0.34（34%，未静音）、默认麦克风输入 1.0（100%，未静音），两者 `available=True`。主窗口播放页把「系统输出音量」滑杆设到 50 → 探针回读输出 `volume=0.5`；点静音/取消静音 → `muted=True/False` 且按钮自动化名称与日志 `[audio.output] 系统输出已静音/已取消静音` 对应。主窗口麦克风页把「默认麦克风输入音量」滑杆设到 80 → 探针回读输入 `volume=0.8`；静音/取消静音 → `muted=True/False` 与 `[audio.input]` 日志。快控小窗播放页签输出滑杆（45 → 0.45，静音/取消静音）与麦克风页签输入滑杆（70 → 0.7，静音/取消静音）同样实测通过。外部改变（探针设 0.42 / 恢复 0.34）后主窗口滑杆自动同步为 42 / 34。测试后输出恢复 0.34、输入恢复 1.0、两者未静音。 |
| 每应用「系统默认」选项（v0.2.1） | **通过** | 主窗口矩阵 LoopbackTone：先点 Q27G2SD「设为主输出」→ 按应用策略写入（`app-output --pid` 回读 console/multimedia 均为目标），行内出现「＋ 设为系统默认」；点击后 `app-output` 回读 `console=(跟随系统默认) multimedia=(跟随系统默认)`、`routes.json.playback` 清空、日志记录 `已让 LoopbackTone 跟随系统默认输出（清除专用路由）`。快控小窗覆盖层顶部出现「系统默认」（跟随默认时高亮 + ✓）；点选后行内按钮变为「当前系统默认」、底部提示「已让 LoopbackTone 跟随系统默认输出」；再次打开覆盖层并从设备列表选 Q27G2SD 可重新固定到设备，随后再选「系统默认」恢复跟随。 |
| 全局默认输出切换（v0.2.0） | **通过** | `PolicyProbe default-output --set-name` 在 Q27G2SD、JBL PS3300、XIBERIA K03S 间切换，三个 role（Console/Multimedia/Communications）全部回读 true；主窗口设备药丸、快控小窗默认输出卡片+覆盖层、设备管理「设为默认」按钮均实测切换成功并写 `audio.output` 日志；托盘右键菜单项未自动化点击（见自测清单） |
| 默认麦克风切换 | **通过** | `PolicyProbe default-mic --set` 双 role 回读成功；不存在/已拔出端点安全失败；出现第二支在线麦克风（XIBERIA K03S）后，实际使用中在机身麦克风与 XIBERIA K03S 间切换成功并记录 `audio.mic` 日志；默认输入/通信输入随系统设置变化被监听到 |
| 托盘 + 快控小窗 | **通过** | 自封装 `Shell_NotifyIcon` 注册、托盘触发显示、工作区右下角物理像素定位（v0.4.3 起支持混合 DPI 多屏：100% 主屏 + 200% 副屏实测）、切换页签高度变化底边锚定、120 ms 延迟失焦收回、内部覆盖层设备列表、页签切换均已验证 |
| 进程回环（P1 预备） | **未实现** | 仅保留 P1 规划；NAudio 3.4 提供 `WasapiRecorderBuilder.WithProcessLoopback(...).BuildAsync()`，正式实现前需用 `LoopbackTone` 做 30 分钟稳定性探针 |
