# 新会话接手指南（JASM 架构重构 · 收尾阶段）

> 这份文档是给**下一个会话**的 Copilot 看的。Stage 0–4 + T2.6 + T2.7 已完成并已提交（`9f46ac0`），
> 收尾的 P1 → P3 三项验证**已全部通过**（详见下方各节的结果块），本轮只剩可选的日常维护。
>
> **新会话开始时的第一句话建议**：`读 NEXT-SESSION.md，先跑「起步动作」确认基线，再决定做什么。`

---

## 工作约定（每个回复都要遵守）

> **每次回复结束前提交 git，不要推送。**
>
> 原因见 P0：IDE / agent 的变更跟踪会从基线快照里把已删除的文件“恢复”回工作区，
> 已提交的内容是唯一可靠的真相。频繁提交让“正确状态”永远只隔一个 commit。
>
> ```powershell
> git add -A
> git restore --staged session-state    # session-state/ 已在 .gitignore 里，这条是双保险
> git commit -m "<type>: <summary>" -m "Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>"
> ```
>
> 注意：plan 模式下 `git` 写操作是**允许**的（`git add` / `git commit` 都能跑），
> 被拦截的只是 `Add-Content` / `Remove-Item` / `dotnet build` 这类 shell 命令。

---

## 起步动作（新会话第一轮就该做）

```powershell
cd D:\Project\Private\JASM
git --no-pager status --porcelain                          # 期望：clean
git --no-pager log --oneline -3                            # 期望：HEAD 是 "chore: verify Release build, publish and package convergence"
dotnet build src\GIMI-ModManager.sln -p:Platform=x64        # 期望 0 错误（警告见 P1）
dotnet test src\JASM.Tests\JASM.Tests.csproj                # 期望 95/95
```

四条都通过，说明上个会话的成果完好，可以放心往下做 P1 → P3。
任何一条不通过，先读文末的「陷阱清单」，尤其第 1 条。

---

## 0. 现状快照

### 已完成并验证

| 阶段 | 内容 | 验证结果 |
| --- | --- | --- |
| Stage 0 | 中央包管理（CPM）、pubxml TFM 对齐、CI 打包 Elevator、删除死配置 | 9 个项目构建 ✅ |
| Stage 1 | 删除静态服务定位器 `Core/AppContext.cs`，全面构造注入 | ✅ 0 处残留 |
| Stage 2 | Core 三组命名空间环全部消除；拆 `ISkinManagerService`；引入架构测试 | ✅ |
| Stage 3 | `LocalSettingsService` 下沉 Core；`JasmHttpOptions` + `ValidateDataAnnotations` | ✅ |
| Stage 4 | `TimeProvider` 注入；缓存刷新按钮；T4.2–T4.4 有证据地否决 | ✅ |
| T2.6 | `Services/ModHandling` 不再 `new` 页面，改用工厂接口 | ✅ |
| T2.7 | `Models` 不再依赖 `Services`（占位图下沉 `Models/PlaceholderImage.cs`） | ✅ |
| 本地化迁移 | `WinUI3Localizer` → `Microsoft.Extensions.Localization`：Core 的 `ReswStringLocalizerFactory` 读松散 `.resw`/`.resx`，WinUI 的 `UidLocalizer` 驱动 XAML 附加属性 | ✅ 113/113 通过 |

**当前基线**：9 个项目全部构建成功（Debug 与 Release）；测试 **113/113 通过**；根 `Directory.Packages.props` 47 条 `PackageVersion` / 56 处 `PackageReference`（全部无版本号）。

**本地化现状**：不再引用 `WinUI3Localizer`。`Strings/<culture>/*.resw` 仍是松散文件（发布后可直接替换/新增语言）；`Resources.resw` 的键裸用，其余文件键带 `/文件名/` 前缀，`Key.Property` 的第一个 `.` 之后是依赖属性名。en-us 的 `Settings.resw` / `Startup.resw` 仍被 `Content Remove` 排除，英文文本由 XAML 字面量兜底，因此 `IResourceCatalog.GetItems` **不**回退到 en-us（`IStringLocalizer` 才按键级回退）。详见 `docs/architecture.md` §3.2「本地化链路」。

**工作区状态**：**clean**。全部改动已进入提交 `9f46ac0`（106 个文件，+2371 / −675），`session-state/` 已加入 `.gitignore`。

### 未验证（本轮的 4 个任务来源）

| 项目 | 风险 | 结果 |
| --- | --- | --- |
| Release 配置构建 | `App.xaml.cs:117-122` 与 `:198-202` 的 `#else` 分支**从未编译过** | ✅ P1 通过（0 错误） |
| `dotnet publish` | Elevator 的 AOT 单文件、WinUI 的两个 pubxml 都只改过、没跑过 | ✅ P2 通过（AOT 无 `IL2026`/`IL3050`） |
| 包版本收敛 | 改过 CPM，没跑过 `--include-transitive` | ✅ P3 通过（134 个包 ID 各一个版本） |
| ~~提交~~ | ✅ **已完成**（`9f46ac0`，单次合并提交；原计划的 10 次拆分已放弃，理由见 P4） | — |

### 关键文档索引

| 文件 | 作用 |
| --- | --- |
| `docs/architecture.md` | 架构事实来源：§1.3 分层图、§1.4 R1–R7 规则、§1.5 依赖违规处置记录、§2 架构测试对照表、§3 组合根、§6 配置/时间/缓存 |
| `CONTRIBUTING.md` | 13 条架构规则 + Deleting Files + Settings/Time/Caching 约定 |
| `session-state/plan.md` | 完整计划与逐阶段落地记录（§9–§18），含被否决方案的证据 |
| `NEXT-SESSION.md` | 本文件 |

---

## P0 · 「幽灵文件复现」根因与处置（✅ 已解决，保留作参考）

### 现象

上一轮用 `remove_file` 删除的 11 个文件，在 2026-12-01 00:50:11 **全部重新出现**，且长度都是 **0 字节**。
同时新出现了一个 0 字节的 `src/Directory.Packages.props`。

**为什么这是 P0**：`src/Directory.Packages.props` 只要存在（哪怕是 0 字节），MSBuild 的
`GetDirectoryNameOfFileAbove` 就会在 `src/` 处停下，**整个 `src/` 下的中央包管理静默失效**。
症状是几十个 `CS0234` / `CS0246` / `NU1010` / `NU1015` 报错，出现在你根本没碰过的文件里。
这个事故在前两个会话里已经发生过 3 次。

### 根因（已用证据确认，不是推测）

IDE 的变更跟踪会把每个被改动文件的**基线快照**存在
`%LOCALAPPDATA%\Temp\CopilotBaseline\Deleted\<hash>\<原文件名>`。
实测该目录下有 **15 个 hash 桶**，里面正好是这 11 个文件加 3 个 probe 文件，**全部 0 字节**：

```
-1034738713   0  App.xaml.cs            -475733036   0  probe.txt
-1347833276   0  InternalName.cs        1532381360   0  AppContext.cs
-1833256911   0  Directory.Packages.props 1869065575   0  TestAppContext.cs
-1833256911   0  zz-probe.txt          2067173278   0  IModdableObject.cs
-1931955730   0  BenchmarkAppContext.cs 2067173278   0  INameable.cs
-241030895    0  LocalSettingsOptions.cs 269480497    0  JASM.Tests.csproj
-241030895    0  OptionsBase.cs         627081787    0  probe.txt
-45596290     0  Testing_Benchmark.cs   709539887    0  IniConfigHelpers.cs
-682590041    0  LocalSettingsService.cs 869176298   0  ILocalSettingsService.cs
```

链条是这样的：这些文件之前是用「清空内容」而不是真正删除来处理的 → 基线快照存的就是**空内容** →
一旦 IDE 回滚/重放变更（工作区重载、undo、或多次变更记录合并），它就把**基线内容**写回原路径 →
0 字节文件复活。`remove_file` 的删除本身没失败，是被后续的回滚覆盖了。

所以用户的猜想是对的：**是 IDE 的多条变更记录导致的重新创建**，不是文件系统问题。

### 为什么「每次回复都提交」能缓解

提交不能阻止回滚，但能把伤害降到最低：

1. 已提交的删除进的是**索引**，回滚只能在工作区放回一个**未跟踪**的 0 字节文件 →
   `git status` 立刻多出一条 `??`，一眼就能发现（而不再是伪装成 ` M` 的“正常修改”）。
2. 如果回滚把**错误内容**写回一个仍被跟踪的文件，`git status` 立刻显示 ` M`，
   `git checkout -- <file>` 一条命令恢复真相。
3. 正确状态永远只隔一个 commit，不会累积 111 个未提交路径。

### 当前状态（✅ 已落盘）

11 个文件与幽灵 props 已删除，删除已进索引并提交（`9f46ac0`，其中 5 个为 `D`、
6 个被 git 识别为 `R` 重命名）。`/session-state/` 已加入 `.gitignore`。
**若某天它们又复活了，执行下面的验收扫描即可发现。**

### 验收（必须无输出）

```powershell
cd D:\Project\Private\JASM
Get-ChildItem -Recurse -File -Include *.cs,*.xaml,*.json,*.props,*.pubxml -Path .\src |
  Where-Object { $_.Length -eq 0 -and $_.FullName -notmatch '\\(obj|bin)\\' } |
  Select-Object -ExpandProperty FullName

Test-Path .\src\Directory.Packages.props          # 期望 False
(Select-String -Path .\Directory.Packages.props -Pattern '<PackageVersion').Count   # 期望 47
```

### 若真的复活了怎么处理

```powershell
Remove-Item -Force -ErrorAction SilentlyContinue .\src\Directory.Packages.props
git rm -f <复活的路径>
git add -A ; git commit -m "chore: remove resurrected zero-byte files"
```

> 在 VS 里关掉这些文件的标签页再删，否则还会复活。

---

## P1 · 验证 Release 配置能编译

这是目前**最大的未知风险**：Release 专属代码从未编译过。全仓共 **10 处 `#else`/`#elif` 分支 + 1 处 `#if RELEASE`**：

| # | 位置 | DEBUG | Release | 静态审查 |
| --- | --- | --- | --- | --- |
| 1 | `Core\Services\SkinManagerService.cs:296` | `catch { throw; }` | `catch (e) { _logger.LogError(...); errorList.Add(...); }` | ✅ `_logger`/`errorList` 都在作用域内 |
| 2 | `WinUI\Helpers\HandlerServiceHelpers.cs:17` | `catch { throw; }` | `catch (ex) { ... return Result<T>.Error(...) }` | ✅ 三个参数都在签名里 |
| 3 | `WinUI\Services\ModHandling\ModPresetHandlerService.cs:38` | `catch { throw; }` | `Logger.LogError` + `Result.Error` | ✅ `Logger` 是 `public partial`，无配置依赖 |
| 4 | 同上 `:128` | 同上 | 同上 | ✅ |
| 5 | 同上 `:158` | 同上 | 同上 | ✅ |
| 6 | `WinUI\Services\ModHandling\ModSettingsService.cs:173` | `catch { throw; }` | `Logger.LogError` + `Result.Error` | ✅ |
| 7 | `WinUI\Services\CommandHandlerService.cs:28` | `catch { throw; }` | `Logger.LogError` + `List<string>` | ✅ |
| 8 | `WinUI\Services\ActivationService.cs:91` | `LogInformation("...DEBUG mode")` | `#elif RELEASE` → `LogInformation("...RELEASE mode")` | ✅ 仅日志 |
| 9 | `WinUI\App.xaml.cs:117` | `"_Debug"` | `string.Empty` | ✅ `FolderSuffix` 默认值就是 `string.Empty`，无 `[Required]` |
| 10 | `WinUI\App.xaml.cs:198` | `TokensPerPeriod = 1` | `TokensPerPeriod = 5` | ✅ int，`TokenLimit = 5` |
| ★ | `WinUI\Views\ShellPage.xaml.cs:82` | **不编译** | `DebugItem.Visibility = Visibility.Collapsed;` | ✅ `DebugItem` 是 `ShellPage.xaml:95` 的 `x:Name`，在 `NavigationView.MenuItems` 直接子级（**不在** `DataTemplate` 里，所以会生成页面字段） |

**★ 这一行是反向风险**：`#if RELEASE` 的代码在 Debug 下根本不参与编译，所以 Debug 构建通过**不能**证明它没问题。
已核对 `DebugItem` 确实会生成 `ShellPage` 的字段，这条也安全。

**静态审查结论：10 处全部类型正确、引用的成员在两种配置下都存在，预计 Release 能编译通过。** 但仍需真实编译确认。

```powershell
cd D:\Project\Private\JASM
dotnet build src\GIMI-ModManager.sln -c Release -p:Platform=x64
```

**期望**：`0 Error(s)`，警告只有两类已知噪声（见下方结果块）。

### ✅ 实测结果（2026-12-01）

```
20 个警告
 0 个错误
```

20 条警告**全部是既有噪声**，与本次重构无关：

| 数量 | 代码 | 来源 | 处置 |
| --- | --- | --- | --- |
| 18 | `NU1507` | 本机 `%AppData%\NuGet\NuGet.Config` 配了 2 个包源（nuget.org + HuaweiCloud），9 个项目 × 2 个还原阶段 | 忽略，**不要**加仓库级 `NuGet.config` |
| 2 | `PRI263` | `Files/Strings/Settings.resw`、`Startup.resw` 没有中性语言资源，WinUI 打包既有告警 | 与本轮无关，未处理 |

**结论**：10 处 `#else`/`#elif` 分支 + `#if RELEASE` 全部编译通过，静态审查的结论被证实。
Release 下 `dotnet test -c Release` 同样 **80/80** 通过。

若报错，最可能的三个点：
1. `LocalSettingsServiceOptions.FolderSuffix` 被加了 `[Required]`/`[MinLength(1)]`，`string.Empty` 触发告警 → 看 `src/GIMI-ModManager.Core/Services/LocalSettingsServiceOptions.cs`（当前**没有**任何校验特性，默认就是 `string.Empty`）。
2. `App.xaml.cs:306` 附近的 `InjectServiceLocator` 在 Release 下缺少某个注册。
3. `ShellPage.xaml.cs:84` 的 `DebugItem` 字段生成失败（例如有人把那个 `NavigationViewItem` 挪进了 `DataTemplate`）。

**同时跑一次 Release 测试**（确认没有 `#if DEBUG` 依赖）：

```powershell
dotnet test src\JASM.Tests\JASM.Tests.csproj -c Release
```

---

## P2 · 验证 `dotnet publish`

`Build/Release.py` 是官方的发布脚本，直接跑它最接近真实发布路径：

```powershell
cd D:\Project\Private\JASM
python Build\Release.py
```

它会依次执行（`Build/Release.py:48/60/70`）：

| 顺序 | 命令 | 关注点 |
| --- | --- | --- |
| 1 | `dotnet publish src\Elevator\Elevator.csproj /p:PublishProfile=FolderProfile.pubxml -c Release` | **AOT 单文件**，最容易失败（`PublishAot` + `IlcDisableReflection`） |
| 2 | `dotnet publish src\JASM.AutoUpdater\JASM.AutoUpdater.csproj /p:PublishProfile=FolderProfile.pubxml -c Release` | 自包含时脚本会跳过 |
| 3 | `dotnet publish src\GIMI-ModManager.WinUI\GIMI-ModManager.WinUI.csproj /p:PublishProfile=FolderProfile.pubxml -c Release` | 框架依赖 |
| 4 | `dotnet publish ... /p:PublishProfile=FolderProfileSelfContained.pubxml -c Release` | 自包含，需要 `python Build\Release.py SelfContained` |

**注意**：`Release.py` **从不传 `-r`**（`Build/Release.py:70`），RID 完全由 pubxml 里的
`RuntimeIdentifier` 决定。Stage 0 曾误以为需要三 RID 展开，已回退，不要重犯。

**期望产物**：
- `src\Elevator\bin\Release\Publish\Elevator.exe`（单文件，AOT）
- `src\GIMI-ModManager.WinUI\bin\Release\Publish\`（含 `GIMI-ModManager.WinUI.exe`）
- `output\JASM\`（脚本最后一步把 Elevator 和 WinUI 拷到一起）

**验证 Elevator 的 AOT 没有把反射用坏**：Elevator 只做 UAC 提权 + 命名管道 + `SetForegroundWindow` + 模拟 F10，
不涉及反射，AOT 理论上安全；但 `PublishAot` 的 trim 警告（`IL2026`/`IL3050`）必须为 0，否则运行时会崩。
详见 `docs/architecture.md` §4 与 `session-state/plan.md` 附录 A。

### ✅ 实测结果（2026-12-01）

| 步骤 | 结果 |
| --- | --- |
| Elevator AOT | ✅ `src\Elevator\bin\Release\Publish\Elevator.exe` 1.85 MB（+ `Elevator.pdb`）；`IL2026`/`IL3050`/`IL2104` **0 条** |
| JASM.AutoUpdater | ✅ 产物齐全（`JASM - Auto Updater.exe` 等） |
| WinUI 框架依赖 | ✅ `bin\Release\Publish\` **809 个文件 / 258 MB**（含 691 个 `Assets\` 资源），`JASM - Just Another Skin Manager.exe` 141 KB |
| WinUI 自包含 | ✅ `FolderProfileSelfContained.pubxml` 单次干净发布 **1290 个文件**，含 `coreclr.dll`、`hostfxr.dll`、`Microsoft.WindowsAppRuntime*.dll` |
| `output\JASM\`（默认） | ✅ 873 文件 / 258 MB：`Elevator.exe`、`JASM - Just Another Skin Manager.exe`、`JASM - Auto Updater_New\`、`Assets\` 均在位 |
| `output\JASM\`（SelfContained） | ✅ 1290 文件：同上，但 `coreclr.dll` 在位且**无** `JASM - Auto Updater_New\`（脚本按设计跳过） |
| 压缩包 | ✅ `JASM_v2.22.9.7z` 102.5 MB；`SelfContained_JASM_v2.22.9.7z` 133.5 MB；`7z h -scrcsha256` 成功打印 SHA256 |

压缩包内容抽查：`JASM\Elevator.exe`、`JASM\JASM - Just Another Skin Manager.exe`、
`JASM\JASM - Auto Updater_New\JASM - Auto Updater.exe`、`CHANGELOG.txt` 均在归档内。
两条分支（默认 / `SelfContained`）都从**干净目录**跑通，`exit code 0`。

**`Build/Release.py` 现在可以直接在本机跑**（本次改了四处，都是本地可运行性，CI 行为不变）：

1. `open(JASM_CSPROJ, encoding="utf-8-sig")` —— 本机默认编码是 GBK，直接 `open()` 会在读 csproj 时抛
   `UnicodeDecodeError: 'gbk' codec can't decode byte 0xbf`（csproj 带 UTF-8 BOM）。
2. `findSevenZip()`：先看 `PATH`，再看 `C:\Program Files\7-Zip\7z.exe` / `C:\Program Files (x86)\7-Zip\7z.exe`
   —— **官方安装包不会把自己加进 PATH**，只看 `shutil.which("7z")` 会误判为没装。找到后命令里用
   带引号的完整路径（目录名含空格）。完全没有 7z 时打印提示后 `exit(0)`；`GITHUB_ENV` 缺失也不再 `exit(1)`。
3. 修掉 3 处非法转义序列（`\P`、`\d`）的 `SyntaxWarning`，并把 `os.mkdir` 改成 `os.makedirs(..., exist_ok=True)`，
   这样脚本可以重复运行。

`output\` 与根目录的 `JASM_v*.7z` / `SelfContained_JASM_v*.7z` 已加入 `.gitignore` —— 产物有 258 MB，**千万不要** `git add` 进去。

> 注意：`dotnet publish` **不会清理** `bin\Release\Publish\`，`shutil.copytree(..., dirs_exist_ok=True)` 也不会。
> 交替跑两种 pubxml 会叠加文件（实测叠加后出现过 1287 个文件的假象）。
> **想看到可信的文件数，先删 `bin\Release\Publish\` 和 `output\`**。CI 从干净检出开始，不受影响。

---

## P3 · 确认 NuGet 包版本收敛

Stage 0 全面改造了 `Directory.Packages.props`（去掉了 7 个 csproj 里 54 处 `Version=`），需要确认没有因此产生多版本并存：

```powershell
cd D:\Project\Private\JASM
dotnet list src\GIMI-ModManager.sln package --include-transitive
dotnet list src\GIMI-ModManager.sln package --outdated
```

**验收标准**：
1. `--include-transitive` 输出里，同一个包 ID **只出现一个版本**（`CentralPackageTransitivePinningEnabled=true` 应保证这点）。
2. `--outdated` 里没有 `Microsoft.Extensions.*` 11.0.x 系列的落后版本（本轮已统一到 11.0.0）。
3. 忽略 `NU1507`（本机 `%AppData%\NuGet\NuGet.Config` 有多个源导致的告警，**不要**为此新增仓库级 `NuGet.config`）。

### ✅ 实测结果（2026-12-01）

首次运行时发现 **3 个传递依赖仍然多版本并存**（`CentralPackageTransitivePinningEnabled` 只能抬升
**已在 `Directory.Packages.props` 里出现**的包，这 3 个包没有顶层引用，所以没被 pin）：

| 包 | 低版本来源 | 处置 |
| --- | --- | --- |
| `Microsoft.Extensions.Logging` | `BenchmarkDotNet → Microsoft.Diagnostics.Runtime → Microsoft.Diagnostics.NETCore.Client` 要 `6.0.0` | pin `11.0.0` |
| `Microsoft.Extensions.DependencyInjection` | 同上 | pin `11.0.0` |
| `Microsoft.Extensions.DependencyModel` | `Microsoft.Testing.Extensions.CodeCoverage 18.12.0` 要 `10.0.10` | pin `11.0.0` |

已在 `Directory.Packages.props` 新增 `Label="Transitive pins"` 分组（3 条 `PackageVersion`，44 → **47** 条）。
修复后：**204 条解析结果 / 134 个包 ID，无任何多版本**；`--outdated` 9 个项目全部「没有更新」；
Debug/Release 构建均 0 错误、测试均 80/80。

> 排查工具：`dotnet nuget why <csproj> <PackageId>` 可以直接打印依赖链（比翻 `project.assets.json` 快）。
> 注意本机 CLI 输出是**中文**，脚本里用 `项目“(.+)”具有以下包引用` / `顶级包` / `可传递的包` 匹配。

---

## P4 · 拆分提交（⚠️ 已放弃，改为单次合并提交）

原本计划按 `session-state/plan.md` §9.5 拆成 10 个提交。**已放弃**，理由：

1. 用户的新要求是「每次回复结束都提交」，首要目标是**尽快让工作可恢复**，
   而 Stage 0–4 + T2.6 + T2.7 的改动互相咬合（例如 `Directory.Packages.props` 是后面所有
   命名空间迁移的前提），按文件粒度回退任何一个提交都无法独立构建。
2. 拆分需要 `git add -p` 式的交互，在 agent 会话里不可靠。

**实际做法**：`9f46ac0` 单次提交 106 个文件（+2371 / −675），提交信息按 Stage 分段列出。
`git log` 里仍能看清每个阶段改了什么。

若将来需要更细的历史，用 `git rebase -i 64fa4cb` 重新切分即可 —— 提交信息里的分段标题
就是现成的切分点。**不要再为此重做一遍工作。**

---

## 陷阱清单（血泪经验，务必先读）

### 1. 0 字节 `Directory.Packages.props` = 全项目编译失败

MSBuild 的 `GetDirectoryNameOfFileAbove` 从项目目录往上找**第一个** `Directory.Packages.props`。
`src/` 下只要有一个（哪怕 0 字节），`src/` 下所有项目就都用它 → CPM 失效 → 几十个 `CS0234`/`NU1010`。
**看到成片 `CS0246` 而你没改过那些文件时，第一件事就是跑 0 字节扫描。**

### 2. 不要用「清空文件内容」代替删除

`replace_string_in_file` 把文件内容删空，会在磁盘上留下 0 字节文件，而且 VS 标签页一刷新就复活。
删除一律用 `git rm`（跟踪文件）或 `Remove-Item`（未跟踪文件）。

**为什么清空特别危险**：IDE 会把改动前的**基线快照**存到
`%LOCALAPPDATA%\Temp\CopilotBaseline\Deleted\<hash>\<原文件名>`。
如果你先清空再删除，基线里存的就是**空内容**；之后任何一次回滚（工作区重载 / undo /
变更记录合并）都会把这份空内容写回原路径。实测该目录下 15 个 hash 桶里
躺着 11 个 0 字节的项目源文件，就是它们复活的源头。

**推论**：看到 `git status` 里冒出一个不该存在的 `??` 0 字节文件，就是回滚发生了。
删掉它，重新提交。

### 3. WinUI 的 `obj\*.g.cs` 会残留

移动命名空间后，`obj\` 下 XAML 生成的 `.g.cs` 可能仍指向旧命名空间，导致莫名其妙的 `CS0234`。
处理：删掉 `src\GIMI-ModManager.WinUI\obj\` 后重新构建。

### 4. 构建命令的形式

```powershell
# 单项目（快，日常用）
dotnet build src\GIMI-ModManager.Core\GIMI-ModManager.Core.csproj -p:Platform=x64

# 全解决方案
dotnet build src\GIMI-ModManager.sln -p:Platform=x64

# 测试
dotnet test src\JASM.Tests\JASM.Tests.csproj
```

### 5. 行尾

仓库没有 `.gitattributes`，markdown / csproj 是 `i/lf w/crlf`。
**唯一例外**：`src\JASM.SourceGenerators\JASM.SourceGenerators.csproj` 是 `i/lf w/lf`，别动它。
检查某个文件：

```powershell
$t = [System.IO.File]::ReadAllText((Resolve-Path .\CONTRIBUTING.md).Path)
"CRLF=$(([regex]::Matches($t,"`r`n")).Count) bareLF=$(([regex]::Matches($t,"(?<!`r)`n")).Count)"
```

### 6. 架构测试失败时

`CoreLayeringTests`（R1–R4，NetArchTest 反射）与 `WinUiLayeringTests`（R6，源码文本扫描）失败时，
**改 `using`，不要改测试**。真需要例外，就在 `docs/architecture.md` §1.5 写理由，再加进
`WinUiLayeringTests.AcceptedExceptions` 白名单。

### 7. `#if RELEASE` 的代码在 Debug 下根本不编译

`dotnet build` 默认 Debug，所以 `#if RELEASE` 块（`Views\ShellPage.xaml.cs:82-86`）**永远是盲区**：
Debug 全绿不代表它没问题。改到 `x:Name` 引用、`#if` 块时，务必单独跑一次 `-c Release`。
同理，`#if DEBUG` 的 `#else` 分支也是盲区（全仓 10 处，清单见 P1）。

---

## 完成判据

全部满足才算收尾完成：

- [x] P0：0 字节扫描无输出；`src\Directory.Packages.props` 不存在；根 CPM 为 47 条
- [x] P4：提交完成（`9f46ac0`）；`git status` 干净；`session-state/` 已 gitignore
- [x] P1：`dotnet build -c Release` **0 错误**（20 条既有噪声警告，见 P1）；Release 下测试 **80/80**
- [x] P2：`python Build\Release.py` 与 `python Build\Release.py SelfContained` 均跑通并生成 7z；`output\JASM\Elevator.exe` 与 `JASM - Just Another Skin Manager.exe` 都在位；AOT 无 `IL2026`/`IL3050`
- [x] P3：`--include-transitive` 无同包多版本（134 个包 ID 各一个版本）；`--outdated` 无更新
- [x] Debug 配置再跑一次 `dotnet test`，**80/80** 仍全绿

---

## 明确不做的事

| 项目 | 原因 |
| --- | --- |
| Stage 5（拆程序集 / CQRS / 领域事件） | 规模与收益不匹配，`session-state/plan.md` 只记录了触发条件，本轮不执行 |
| 引入 `IMemoryCache` 替换 `ApiGameBananaCache` | 已论证是负收益：需要 `[Obsolete]` 的 `ISystemClock`、丢失 `GetAll<T>`、多一个包，而该缓存没有内存压力（`plan.md` §14） |
| 为 `CharacterModList` 再加一层缓存 | 它已有 `_mods` + `Lock _modsLock` + 双 `FileSystemWatcher`，缓存本来就存在 |
| 把 `Contracts → Entities` 也解掉 | 需要为每个实体再抽一层 DTO，收益远低于成本，已作为 R1 的明确例外记录在 `docs/architecture.md` §1.5 |
| 新增仓库级 `NuGet.config` | `NU1507` 只是本机多源告警，加配置文件会污染所有开发者的环境 |
