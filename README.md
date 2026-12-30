# AudioRoute

> 开源的 Windows 11 音频控制台：把按应用播放路由、系统默认输出与麦克风切换、总体音量与麦克风输入音量收进一个主窗口和一个右下角快控小窗。

[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
![Platform](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4)
![.NET](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet)

**简体中文** | [English](README.en.md)

- **官网**：<https://liuxcfreddy.github.io/AudioRoute/>
- **下载**：[GitHub Releases](https://github.com/liuxcfreddy/AudioRoute/releases)（镜像：[Gitee Releases](https://gitee.com/liuxcfreddy/AudioRoute/releases)）
- **源码**：[GitHub（主仓库）](https://github.com/liuxcfreddy/AudioRoute) · [Gitee（镜像）](https://gitee.com/liuxcfreddy/AudioRoute)
- **版本**：v0.4.4 · [发行说明](docs/releases/v0.4.4.md) · [CHANGELOG](CHANGELOG.md)
- **许可**：MIT · 本地优先，无登录、无遥测、无广告

---

## 功能特性

- **按应用播放路由**：在矩阵中一键设置某个应用的播放主输出（与 Windows 音量合成器同源），同步显示每应用音量、静音与实时电平；支持随时切回「系统默认」；目标设备断开时可自动回退并在恢复后重新应用。
- **全局默认输出切换**：一次设置并回读校验默认输出、默认多媒体输出、默认通信输出三个角色。主窗口设备条、快控小窗、设备管理页和托盘右键菜单都可切换。
- **默认麦克风切换与输入音量**：一键同时切换 Windows 默认输入与默认通信输入；可直接调节当前默认麦克风的输入音量和静音状态。
- **总体输出音量**：直接控制当前默认输出设备的主音量与静音，键盘音量键或系统设置中的外部改动会自动同步。
- **托盘与快控小窗**：左键托盘图标弹出右下角快控小窗，右键打开系统菜单；支持失焦自动收回、关闭主窗口隐藏到托盘、开机自启与单实例运行。
- **双主题皮肤**：设置 →「外观」可在深色（深蓝黑，默认）与浅色（浅蓝白 + Windows 主题蓝 `#0078D4`）之间即时切换，并随 `ui.json` 持久化；主窗口与快控小窗同步生效。
- **检查更新与诊断**：启动时自动检查一次是否有新版本，发现新版本通过 Windows 通知提醒（点击通知打开设置页）；设置页也可手动检查更新：优先检测 GitHub（测速 ≥1 MB/s 使用），不达标自动切换 Gitee 镜像（≥500 KB/s），两端均不达标报错「检查失败」（不做后台自动安装或自动下载）；诊断页支持导出脱敏诊断包、重新应用路由与还原按应用系统覆盖。

---

## 界面预览

| 播放路由 | 快控小窗 · 播放 |
| --- | --- |
| ![播放路由](docs/screenshots/main-playback.png) | ![快控小窗播放](docs/screenshots/flyout-playback.png) |

| 麦克风 | 设备管理 |
| --- | --- |
| ![麦克风](docs/screenshots/main-microphone.png) | ![设备管理](docs/screenshots/main-devices.png) |

| 设置与检查更新 | 诊断与还原 |
| --- | --- |
| ![设置与检查更新](docs/screenshots/main-settings.png) | ![诊断](docs/screenshots/main-diagnostics.png) |

更多截图见 [`docs/screenshots/`](docs/screenshots/)。

---

## 下载与安装

**系统要求**：Windows 11 24H2（build 26100）及以上，x64。自包含 .NET 10 运行时，无需驱动、虚拟声卡或 VB-CABLE。

| 版本 | 下载 | 说明 |
| --- | --- | --- |
| **安装版（推荐）** | [`AudioRoute-0.4.4-x64.msi`](https://github.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-x64.msi) | 中文安装向导，默认安装到 `C:\Program Files\AudioRoute\`，带开始菜单快捷方式和卸载入口。安装、升级需 UAC 管理员权限。 |
| **便携版** | [`AudioRoute-0.4.4-win-x64-portable.zip`](https://github.com/liuxcfreddy/AudioRoute/releases/download/v0.4.4/AudioRoute-0.4.4-win-x64-portable.zip) | 解压后双击 `AudioRoute\AudioRoute.exe` 运行，无需管理员权限，不写开始菜单或卸载列表。 |

- **升级与更新**：直接运行新版 MSI 可自动升级安装版；已安装 0.4.1 – 0.4.3 可在启动时收到更新通知，也可在「设置 → 检查更新」中升级到 v0.4.4（GitHub 优先，Gitee 镜像兜底），0.4.0 及更早请下载 v0.4.4 手动升级。便携版退出后解压覆盖原目录即可。
- **代码签名**：安装包暂未签名，Windows 可能提示「未知发布者」或 SmartScreen；请核对发布页提供的 `SHA256SUMS.txt`（`Get-FileHash <文件> -Algorithm SHA256`）。
- **下载源**：主下载源为 GitHub Releases；国内网络直连下载较慢时，也可在 [Gitee 镜像发行页](https://gitee.com/liuxcfreddy/AudioRoute/releases/tag/v0.4.4) 获取完全相同的文件（SHA-256 一致）。
- **数据与卸载**：配置、规则与日志保存在 `%LOCALAPPDATA%\AudioRoute`。卸载程序不会删除该目录；两个版本共用这份配置，请不要同时运行。
- **开机自启**：在设置页或首次引导中开关（写入当前用户 `Run` 键）。若从便携版换到安装版，请重新开关一次自启，让路径指向新的程序位置。

---

## 使用说明

1. **按应用改道**：进入「播放路由」页，在目标设备列点击「设为主输出」；点击「系统默认」列可恢复跟随 Windows 默认输出。
2. **切换系统默认设备**：播放页顶部设备条、快控小窗或托盘右键菜单可一键切默认输出；麦克风页或快控小窗麦克风页签可切默认麦克风。
3. **托盘操作**：左键托盘图标打开/收起快控小窗；右键菜单可切默认输出、开关自启或退出程序。关闭主窗口只是隐藏到托盘，只有「退出 AudioRoute」才真正结束进程。
4. **退出与还原**：退出程序**不会撤销**按应用路由、默认设备或音量设置（它们与 Windows 原生设置一致）。需要清理时在应用行选择「系统默认」，或在「诊断 → 还原所有系统修改」清除按应用覆盖。
5. **更换皮肤**：进入「设置 → 外观」可在深色（默认）与浅色（浅蓝白 + Windows 主题蓝 `#0078D4`）之间即时切换，选择自动保存。

---

## 适用范围与限制

- 界面目前仅提供**简体中文**，仅支持 Windows 11 x64（24H2+）。
- **不做按应用麦克风分配**：麦克风只支持全局默认输入切换；应用内部单独指定的麦克风需在该应用内修改。
- 按应用路由以应用（exe）为单位；部分应用不会迁移已打开的音频流，界面会提示「重开生效」。独占模式（WASAPI Exclusive / ASIO）可能不受系统策略影响。
- 按应用端点与默认设备切换依赖部分 Windows 未公开接口；系统重大更新后若接口变化，程序会降级提示并提供打开系统设置的入口。
- 部分蓝牙免提或专用设备不暴露端点音量控制，此时对应滑杆会禁用并显示「不可用」。

---

## 工作原理

AudioRoute 是单进程 WPF 应用（C# / .NET 10），使用 [NAudio](https://github.com/naudio/NAudio) 访问 Core Audio 会话与电平信息，不注入其他进程、不改写音频流：

- 按应用播放输出：`AudioPolicyConfig` 按应用端点策略；
- 默认输出与默认麦克风：`IPolicyConfig` 写入默认设备并回读校验；
- 总体输出与麦克风输入音量：公开的 `IAudioEndpointVolume` 端点音量接口。

详细设计见 [技术架构](docs/architecture.md)。

---

## 从源码构建

前置要求：**.NET 10 SDK**（x64）。生成 MSI 所需的 WiX Toolset v6 会通过 NuGet 自动还原。

```powershell
# 构建与测试
dotnet build AudioRoute.sln -c Debug
dotnet test AudioRoute.sln -c Debug

# 自包含便携目录发布（输出到 dist\AudioRoute）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\publish.ps1

# 一键打包便携 ZIP + 安装版 MSI + 校验文件（输出到 dist\release）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\package.ps1
```

更多脚本、探针工具与打包发布说明见 [开发指南](docs/development.md)。

---

## 测试、文档与贡献

- **单元测试**：`dotnet test` 共 57 项（状态机、配置存储与恢复、路由辅助逻辑、诊断包脱敏、检查更新）；逐项验收记录见 [测试与验收](docs/testing.md)。
- **项目文档**：
  - [产品与交互设计](docs/product.md)
  - [技术架构](docs/architecture.md)
  - [开发指南](docs/development.md)
  - [路线图与风险](docs/roadmap.md)
  - [文档索引](docs/README.md)
- **参与贡献**：阅读 [CONTRIBUTING.md](CONTRIBUTING.md)，或在 [GitHub Issues](https://github.com/liuxcfreddy/AudioRoute/issues) 提交问题与建议。提交前请运行测试并附上验证结果。

---

## 许可证

本项目以 [MIT License](LICENSE) 开源。第三方组件及其许可见 [THIRD_PARTY_NOTICES.txt](THIRD_PARTY_NOTICES.txt)。

> 注：部分 Windows 系统接口未公开，请在遵守当地法律法规的前提下使用。
