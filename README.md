# JASM - Just Another Skin Manager

JASM 是一款用于某款游戏的 mod（皮肤）管理器，界面基于 **WinUI 3 + Windows App SDK**。

本仓库是 [Jorixon/JASM](https://github.com/Jorixon/JASM) 的维护分支。上游作者已停止积极开发，
本分支在其基础上做了现代化改造（见[本分支的改动](#本分支的改动)），注释与文档统一为中文。

> ⚠️ **修改 mod 之前请务必备份。**

未处理异常会写入应用目录下的 `logs\log.txt`。

## 本分支的改动

| 方面 | 说明 |
| --- | --- |
| 运行时 | 目标框架升级到 **.NET 11**（`net11.0` / `net11.0-windows10.0.22621.0`），Windows App SDK **2.7.0** |
| 本地化 | 用 `Microsoft.Extensions.Localization` 取代 WinUI3Localizer，资源为 `Strings\<lang>\*.resw` 松散文件（`en-us`、`es-ar`、`ru-ru`、`zh-cn`） |
| 依赖注入 | 移除静态服务定位器与静态 `App.MainWindow`，统一构造函数注入；窗口与线程切换分别走 `IWindowManagerService`、`IUiDispatcher` |
| 分层 | 用 `R1`–`R7` 约束依赖方向，由 `JASM.Tests` 中的 NetArchTest 用例守护，详见 [docs/architecture.md](docs/architecture.md) |
| 测试 | 从 VSTest 迁移到 **xunit.v3 + Microsoft.Testing.Platform**（当前 119 个用例） |
| 包管理 | 集中包管理（`Directory.Packages.props`）加传递固定版本，全解决方案每个包只解析出一个版本 |
| 时间与可测性 | 统一注入 `TimeProvider`，业务代码不再直接调用 `DateTime.Now` / `Task.Delay` |
| HTTP | 类型化客户端 + Polly 8 弹性管道（令牌桶限流 + 线性重试），可调项放在 `appsettings.json` 的 `Jasm:Http` 节 |
| 打包 | 不再捆绑 7-Zip，解压走 SharpCompress；只有发布脚本需要本机安装 `7z` |
| 文档 | 全解决方案中文 XML 注释，架构说明见 [docs/architecture.md](docs/architecture.md) |

## 功能

- 深色主题的现代界面
- 支持把文件直接拖入窗口
- 自动把未分类的 mod 归入对应角色目录
- 在角色之间移动 mod
- 直接从应用启动 3DMigoto 启动器和/或游戏
- 监视角色目录，增删 mod 后自动刷新
- 编辑 mod 的合并 ini 按键切换设置
- 把 JASM 管理的所有 mod 导出（复制）到指定目录
- 用 **F10** 或界面按钮刷新游戏内 mod（需要提权辅助进程，见下文）

## 快捷键

| 按键 | 作用 |
| --- | --- |
| `SPACE` | 在角色视图中切换选中 mod 的启用状态 |
| `F10` | 刷新游戏内 mod（需 Elevator 进程与游戏同时在运行） |
| `F5` | 在角色视图中从磁盘重新读取该角色的 mod |
| `CTRL + F` | 在角色列表中定位到搜索框 |
| `ESCAPE` | 从角色视图返回角色列表 |
| `F1` | 在角色视图中打开可选的游戏内皮肤 |

## 运行要求

- Windows 10 1809 或更高版本（依据 Windows App SDK 的官方要求）
- [.NET 11 桌面运行时](https://dotnet.microsoft.com/download/dotnet)
- [Windows App SDK 2.7 运行时](https://learn.microsoft.com/windows/apps/windows-app-sdk/downloads)
- [WebP 图像扩展](https://apps.microsoft.com/detail/9pg2dk419drg)（仅 Windows 10 需要，缺失时封面图无法显示）

缺少依赖时应用会给出提示并提供下载链接。

## 下载与运行

可从 [Releases](https://github.com/CiQiubai/JASM/releases) 页面获取构建产物，也可以按下节自行编译。
解压后运行 `JASM - Just Another Skin Manager.exe`，建议创建快捷方式。

上游的发布页与截图仍在 [GameBanana](https://gamebanana.com/tools/14574)。

## 从源码构建

环境准备参考 [安装 Windows App SDK 开发工具](https://learn.microsoft.com/windows/apps/windows-app-sdk/set-up-your-development-environment)。
用 Visual Studio 打开解决方案时，`src/.vsconfig` 会声明所需的组件（.NET 11 运行时、Windows 11 SDK 26100、WinUI C# 支持等）；
该文件需与 `TargetFramework` 保持同步，否则 VS 会提示安装过时的运行时。

```powershell
git clone https://github.com/CiQiubai/JASM
cd JASM

# 构建：必须显式指定 Platform，否则 WinUI 项目会报错
dotnet build src\JASM.ModManager.sln -c Debug -p:Platform=x64

# 测试（xunit.v3 + Microsoft.Testing.Platform）
dotnet test src\JASM.ModManager.sln

# 发布：产出 output\ 与 JASM_v{version}.7z，默认包含 Elevator.exe
python Build\Release.py                 # 框架依赖
python Build\Release.py SelfContained   # 自包含（不构建 AutoUpdater）
```

也可以在 Visual Studio 中打开 `src\JASM.ModManager.sln`，右键 `JASM.ModManager.WinUI` 项目选择发布。

`Build\Release.py` 会先在 `PATH` 中查找 `7z`，找不到再查 `C:\Program Files\7-Zip\7z.exe`；
两者都不存在时仍会铺好 `output\`，只是跳过压缩步骤。

## 命令行

```powershell
.\'JASM - Just Another Skin Manager.exe' --help
# 关闭正在运行的实例，并以指定游戏启动 JASM
.\'JASM - Just Another Skin Manager.exe' --switch --game genshin
```

`--game` 支持的取值（不区分大小写）：`Genshin`、`Honkai`、`WuWa`、`ZZZ`。

## 数据与配置位置

| 内容 | 位置 |
| --- | --- |
| 应用设置（预设、目录等） | `%LOCALAPPDATA%\JASM\ApplicationData_<游戏>` |
| 当前选择的游戏 | `%LOCALAPPDATA%\JASM\game.json` |
| 运行配置 | 应用目录下的 `appsettings.json`（`Jasm:Http` 节控制重试次数与间隔） |
| 日志 | 应用目录下的 `logs\log.txt` |
| 临时文件 | `%TEMP%\JASM_TMP` |
| 单个 mod 的设置 | mod 文件夹内以 `.JASM_` 开头的文件（如 `.JASM_ModConfig.json`、`.JASM_Cover`），导出时会被剔除 |

## Elevator 提权进程

游戏以管理员权限运行时，普通权限的 JASM 无法向其窗口发送按键。`Elevator.exe` 是一个可选的小型提权代理：
JASM 通过命名管道向它发送一条 `1` 命令，由它向游戏发送 **F10** 完成刷新。它不监听任何全局热键。
键盘输入使用 [H.InputSimulator](https://github.com/HavenDV/H.InputSimulator)。
信任边界与协议细节见 [docs/architecture.md](docs/architecture.md) 第 4 章。

## 已知限制

- 页面导航会累积内存（以未托管内存为主），长时间使用后建议重启；这是上游遗留问题。
- 切换主题后界面可能不稳定，切换后建议重启应用。
- 浅色主题未做适配，观感较差。
- 拖放在部分环境下不够可靠。
- `Elevator.exe` 可能被杀毒软件误报，需要时请从 Releases 页面手动下载。
- 上游作者主要在两台 Windows 11 机器上测试，Windows 10 只在虚拟机中验证过。

## 第三方组件与许可

- 角色与武器数据来自 [genshin-impact-tools](https://github.com/tokafew420/genshin-impact-tools)，部分图片同源。
- 解压使用 [SharpCompress](https://github.com/adamhathcock/sharpcompress)（MIT）。本项目不再分发 7-Zip。
- 本地化基于 `Microsoft.Extensions.Localization`（MIT），资源为 `Strings\` 下的松散 `.resw` 文件。
- 键盘输入使用 `H.InputSimulator`（MIT）。

## 常见问题

### 应用无法启动

多为 Windows App SDK 运行时未正确安装所致。可改用自包含版本（`SelfContained_JASM_vx.x.x.7z`），
或删除 `%LOCALAPPDATA%\JASM` 后重试。后者会清空设置（预设、目录路径等），但不会改动 mod 及其配置，删除前建议先备份。

### 图片不显示

Windows 10 上通常是因为缺少 [WebP 图像扩展](https://apps.microsoft.com/detail/9pg2dk419drg)。

### 与 XXMI 的兼容性

JASM 目前与 XXMI 不完全兼容：可在 XXMI 中为该游戏设置的目录里放一个空的 `3dmigoto loader.exe`。
如果希望从 JASM 启动 XXMI，可把快捷方式做成符号链接。

### 内存占用偏高

见「已知限制」。页面导航产生的内存不会及时释放，重启应用即可恢复。

## 参与贡献

请先阅读 [CONTRIBUTING.md](CONTRIBUTING.md) 与 [docs/architecture.md](docs/architecture.md)。
分层规则由测试守护，改动代码前务必了解 `R1`–`R7`。
