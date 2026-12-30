# 参与贡献

感谢你关注 AudioRoute！无论是问题反馈、文档改进、Bug 修复还是新功能，都欢迎参与。

- 主仓库（GitHub）：<https://github.com/liuxcfreddy/AudioRoute>
- 镜像仓库（Gitee，仅作同步）：<https://gitee.com/liuxcfreddy/AudioRoute>
- 问题反馈与 PR：<https://github.com/liuxcfreddy/AudioRoute/issues>

## 项目范围

AudioRoute 是一个 **Windows 11 x64 单进程桌面应用**（C# / .NET 10 / WPF），目标是：

- 把每个应用的播放输出定向到指定设备（Windows 按应用端点策略）；
- 切换 Windows 默认输出设备与默认麦克风；
- 控制总体输出音量与默认麦克风输入音量；
- 提供一个轻量的托盘快控小窗与配置主窗口。

**不接受的改动方向**（除非维护者明确同意）：

- 引入内核/用户态音频驱动、虚拟声卡（如 VB-CABLE）或按应用分配麦克风；
- 引入登录、账号、云同步、遥测、后台自动下载/安装或任何后台上传（启动时单次检查新版本并提醒不在禁止范围内）；
- 依赖管理员权限常驻服务或安装器才能运行核心功能；
- 引入 GPL/AGPL 等不兼容 MIT 的第三方代码。

## 开发环境

| 依赖 | 说明 |
| --- | --- |
| Windows 11 24H2+ x64 | 目标运行环境（开发与测试在 Windows 11 26H2 build 26300 上进行） |
| .NET SDK 10.x | 唯一构建前置；不需要 Visual Studio、WDK 或管理员权限 |
| PowerShell 5.1 | 运行 `tools\scripts\*` 脚本，兼容 Windows 自带版本 |

```powershell
# 检查 SDK（会自动寻找 %USERPROFILE%\.dotnet 下的用户级安装）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\bootstrap.ps1

# 还原并构建（Debug）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\build.ps1

# 运行单元测试
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\test.ps1

# 开发运行（-Autostart / -Page microphone / -ShowFlyout / -ExitOnly）
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\run.ps1

# 自包含发布到 dist\AudioRoute\
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\publish.ps1

# 生成双版本发行资产（便携 ZIP + 安装版 MSI + 发行说明 + SHA256SUMS）到 dist\release\
powershell -NoProfile -ExecutionPolicy Bypass -File tools\scripts\package.ps1
```

**安装版（MSI）** 位于 `installer\AudioRoute.Installer\`，使用 WiX Toolset v6（首次构建 `package.ps1` 时由 NuGet 自动还原，无需单独安装 WiX）。修改安装结构、快捷方式、ARP 元数据或升级逻辑时请同步更新 `docs/development.md` §8.5，并在 Windows 11 上实际完成一次「安装 → 从开始菜单启动 → 卸载」验证。

也可以直接使用 `dotnet`：

```powershell
dotnet build AudioRoute.sln -c Debug
dotnet test AudioRoute.sln -c Debug
dotnet run --project src\AudioRoute.App
```

**测试时请使用隔离数据目录**，不要污染日常配置：

```powershell
$env:AUDIOROUTE_DATA_DIR = "$env:TEMP\audioroute-dev"
```

`AUDIOROUTE_TEST_DISABLE_AUTOHIDE=1` 仅用于 UI 自动化测试（禁用快控小窗失焦自动收回），不要在日常运行时设置。

## 代码约定

- 语言与风格遵循 `.editorconfig`；`Nullable` 启用且可空性警告视为错误（`WarningsAsErrors=nullable`），提交前保持 `dotnet build` **0 警告 0 错误**。
- 保持单进程、单权威状态：业务状态集中在 `Core/AudioRouteController.cs`，UI 通过控制器命令修改并订阅 `StateChanged` 刷新。
- **COM 线程约束**：`DefaultDeviceAdapter` 的 `PolicyConfigClient`（`IPolicyConfig`）每次调用都在当前线程现场创建并释放，禁止跨 STA/MTA 缓存 RCW（会导致 `E_NOINTERFACE`）。
- **按应用端点 ID 必须打包**为 `\\?\SWD#MMDEVAPI#<端点ID>#{e6327cad-dcec-4949-ae8a-991e976a79d2}` 再传给 `AudioPolicyConfig`；来回转换统一走 `PolicyAdapter.PackEndpointId` / `UnpackEndpointId`，不要散落字符串拼接。
- 配置模型不持久化 PID，应用身份使用规范化后的 exe 完整路径；`routes.json` / `ui.json` 的变更必须通过 `RouteStore` / `UiSettingsStore` 的原子写入与迁移逻辑。
- UI 文案统一简体中文；控件补齐 `AutomationProperties.Name`，便于 UI Automation 测试。
- 新增或修改纯逻辑（状态机、排序、格式化、配置迁移、脱敏、主题归一化、多屏定位计算等）请附带 xUnit 测试，放在 `tests/AudioRoute.Tests`。
- **主题资源**：颜色/渐变/阴影放在 `Themes/Theme.Dark.xaml` 与 `Themes/Theme.Light.xaml`，两套 key 必须保持一致（`ThemeTests` 会校验）；界面控件使用 `DynamicResource` 引用主题资源，不要在 XAML/C# 中散落硬编码颜色；切换主题通过 `ThemeManager.Apply` 并写入 `ui.json.theme`。
- 涉及系统接口（按应用端点、默认设备切换、端点音量、回环采集）改动时，请用 `tools/PolicyProbe` 与 `tools/LoopbackTone` 给出实测结果。
- 提交前建议运行 `dotnet format AudioRoute.sln --verify-no-changes --no-restore`（CI 会执行同样检查）；`.editorconfig` 约束 file-scoped namespace，分析器豁免项需在 `.editorconfig` 注明原因。
- **官网与文档分离**：GitHub Pages 官网源码位于 `site/`（`index.html` + `assets/css` + `assets/js` + `assets/screenshots`），由 `.github/workflows/pages.yml` 发布；`docs/` 只放项目文档、发行说明与文档截图。

## 打包与发布（维护者）

- 版本号唯一来源是 `Directory.Build.props` 的 `<Version>`；发布前在 `CHANGELOG.md` 与 `docs\releases\v<version>.md` 写好发行说明。
- 运行 `tools\scripts\package.ps1` 生成 `dist\release\` 下的资产（MSI、便携 ZIP、发行说明、`SHA256SUMS.txt`），并用真实 Windows 账户验证 MSI 的安装、开始菜单启动与卸载。
- 正式发布以 GitHub Releases 为主：在 GitHub 主仓库创建 `v<version>` 标签对应的 Release 并上传 `dist\release\` 中的 MSI、便携 ZIP、发行说明与 `SHA256SUMS.txt`。
- Gitee 仅作为镜像：`tools\scripts\release-gitee.ps1` 用于同步 Gitee 镜像 Release（令牌可提前用 `tools\scripts\set-gitee-token.ps1` 存入 Windows 凭据管理器，或临时用 `GITEE_TOKEN` / `-Token` 提供；令牌不要写入 git config、仓库或提交到 Git）。客户端启动检查与设置页检查优先 GitHub、失败时回退 Gitee 镜像，因此每次正式发布后仍需同步 Gitee Release。
- 发布标签约定为 `v<version>`（例如 `v0.4.4`）。
- 更新检查只在应用启动时执行一次，以及用户手动点击「检查更新」时访问更新接口；不做周期轮询，客户端中不得写入任何 Token/凭证。修改更新逻辑或发布资产命名（`AudioRoute-<ver>-x64.msi`、`AudioRoute-<ver>-win-x64-portable.zip`）时，请同步更新 `Updates/` 单元测试与发行说明。

## 提交 Pull Request

1. 从 `master` 创建特性分支（如 `feat/default-output`、`fix/flyout-picker`）。
2. 保持提交聚焦、信息清晰（推荐 `type: summary`，如 `feat: ...`、`fix: ...`、`docs: ...`）。
3. 提交前运行 `tools\scripts\test.ps1`，确认全部通过；涉及界面/系统交互的改动请说明验证方式与结果。
4. PR 描述中说明：改动目的、主要实现、验证证据、对现有功能/系统设置的影响、已知限制。
5. 如果新增了会改动 Windows 系统状态的测试步骤，请确保测试后还原（默认设备、端点音量、Run 键、按应用策略等），不要提交个人数据、日志或导出包。

## 报告问题

提交 Issue 时请尽量包含：

- Windows 版本（`winver`）、系统架构、AudioRoute 版本（设置页或诊断页可见）；
- 复现步骤与期望行为、实际行为；
- 相关音频设备类型（扬声器/显示器音频/蓝牙/麦克风等，无需提供序列号）；
- 如可能，附上诊断页导出的诊断包（`诊断 → 导出诊断包`，已对用户名路径做脱敏）或相关日志片段；**不要上传音频内容或敏感个人信息**。

## 许可

向本项目提交贡献即表示你同意以 [MIT License](LICENSE) 授权你的贡献。
