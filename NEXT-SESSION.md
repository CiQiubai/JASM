# 新会话接手指南（JASM 架构重构 · 收尾阶段）

> 这份文档是给**下一个会话**的 Copilot 看的。上一个会话在 plan 模式下完成了 Stage 0–4 + T2.6 + T2.7，
> 但 plan 模式禁止 shell 写操作，导致 4 件事无法完成。本文档把它们写成可执行的命令清单。
>
> **新会话开始时的第一句话建议**：`读 NEXT-SESSION.md，按 P0 → P4 顺序执行。`

---

## 起步动作（新会话第一轮就该做）

```powershell
cd D:\Project\Private\JASM
git --no-pager status --porcelain | Measure-Object          # 期望 111 条
dotnet build src\GIMI-ModManager.sln -p:Platform=x64        # 期望 0 警告 0 错误
dotnet test src\JASM.Tests\JASM.Tests.csproj                # 期望 80/80
```

三条都通过，说明上个会话的成果完好，可以放心往下做 P0 → P4。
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

**当前基线**：9 个项目全部构建成功；测试 **80/80 通过**；根 `Directory.Packages.props` 44 条 `PackageVersion` / 55 处 `PackageReference`（全部无版本号）。

**工作区状态**（`git status --porcelain` 共 **111** 条）：11 个删除（` D`）+ 66 个修改（` M`）+ 34 个新增（`??`）。全部未提交，HEAD 仍是 `64fa4cb`。

### 未验证（本轮的 4 个任务来源）

| 项目 | 风险 |
| --- | --- |
| Release 配置构建 | `App.xaml.cs:117-122` 与 `:198-202` 的 `#else` 分支**从未编译过** |
| `dotnet publish` | Elevator 的 AOT 单文件、WinUI 的两个 pubxml 都只改过、没跑过 |
| 包版本收敛 | 改过 CPM，没跑过 `--include-transitive` |
| 提交 | 111 个变更路径全未提交，`session-state/` 还是未跟踪状态 |

### 关键文档索引

| 文件 | 作用 |
| --- | --- |
| `docs/architecture.md` | 架构事实来源：§1.3 分层图、§1.4 R1–R7 规则、§1.5 依赖违规处置记录、§2 架构测试对照表、§3 组合根、§6 配置/时间/缓存 |
| `CONTRIBUTING.md` | 13 条架构规则 + Deleting Files + Settings/Time/Caching 约定 |
| `session-state/plan.md` | 完整计划与逐阶段落地记录（§9–§18），含被否决方案的证据 |
| `NEXT-SESSION.md` | 本文件 |

---

## P0 · 修复「幽灵文件复现」（**最高优先级，先做这个**）

### 现象

上一轮用 `remove_file` 删除的 11 个文件，在 2026-12-01 00:50:11 **全部重新出现**，且长度都是 **0 字节**。
同时新出现了一个 0 字节的 `src/Directory.Packages.props`。

**为什么这是 P0**：`src/Directory.Packages.props` 只要存在（哪怕是 0 字节），MSBuild 的
`GetDirectoryNameOfFileAbove` 就会在 `src/` 处停下，**整个 `src/` 下的中央包管理静默失效**。
症状是几十个 `CS0234` / `CS0246` / `NU1010` / `NU1015` 报错，出现在你根本没碰过的文件里。
这个事故在前两个会话里已经发生过 3 次。

**根因推断**：这 11 个文件都是 git 跟踪的文件，之前是用「清空内容」的方式删的，在 VS 里还开着编辑器标签页。
工作区重新加载时 VS 把空缓冲区刷回磁盘 → 0 字节文件复活。`remove_file` 的删除没能坚持到下一次加载。

### 当前状态

上个会话结束时（2026-12-01 00:55）已经再次删除了这 11 个文件和一个幽灵 props 文件，
0 字节扫描为 0。但**删除还只在工作区，没有进索引**，`git status` 显示为 ` D`。
如果新会话开始时它们又复活了，重跑下面的命令。

### 执行

把删除写进索引（`git rm -f` 对「工作区已缺失但仍被跟踪」的文件同样有效）：

```powershell
cd D:\Project\Private\JASM

git rm -f `
  src/GIMI-ModManager.Core/AppContext.cs `
  src/GIMI-ModManager.Core/GamesService/Interfaces/IModdableObject.cs `
  src/GIMI-ModManager.Core/GamesService/Interfaces/INameable.cs `
  src/GIMI-ModManager.Core/GamesService/Models/InternalName.cs `
  src/GIMI-ModManager.Core/Helpers/IniConfigHelpers.cs `
  src/GIMI-ModManager.WinUI/Contracts/Services/ILocalSettingsService.cs `
  src/GIMI-ModManager.WinUI/Models/Options/LocalSettingsOptions.cs `
  src/GIMI-ModManager.WinUI/Models/Options/OptionsBase.cs `
  src/GIMI-ModManager.WinUI/Services/LocalSettingsService.cs `
  src/JASM.Tests/TestAppContext.cs `
  src/Tools/JASM.Benchmark/BenchmarkAppContext.cs
```

> 若 `git rm` 报 `pathspec ... did not match any files`，说明这些路径已不在索引里，改用
> `git add -A -- src/` 让工作区的删除进入索引即可。

再删掉未跟踪的幽灵 props 文件（它从未被提交，`git rm` 用不了）：

```powershell
Remove-Item -Force -ErrorAction SilentlyContinue .\src\Directory.Packages.props
```

### 验收（必须无输出）

```powershell
Get-ChildItem -Recurse -File -Include *.cs,*.xaml,*.json,*.props,*.pubxml -Path .\src |
  Where-Object { $_.Length -eq 0 -and $_.FullName -notmatch '\\(obj|bin)\\' } |
  Select-Object -ExpandProperty FullName

Test-Path .\src\Directory.Packages.props          # 期望 False
(Select-String -Path .\Directory.Packages.props -Pattern '<PackageVersion').Count   # 期望 44
```

### 收尾

在 `.gitignore` 末尾追加一行，避免 `session-state/` 进入提交：

```
/session-state/
```

> **如果删完之后文件又复活了**：说明 VS 里还开着这些文件的标签页。关闭所有标签页后重跑一次。
> 这个反复出现的问题值得单独提一个 issue，或至少在 PR 描述里写清楚。

---

## P1 · 验证 Release 配置能编译

这是目前**最大的未知风险**。`App.xaml.cs` 里有两处 `#if DEBUG / #else`，`#else` 分支从未编译过：

| 位置 | DEBUG | Release |
| --- | --- | --- |
| `App.xaml.cs:117-122` | `settingsFolderSuffix = "_Debug"` | `settingsFolderSuffix = string.Empty` |
| `App.xaml.cs:198-202` | `TokensPerPeriod = 1` | `TokensPerPeriod = 5` |

```powershell
cd D:\Project\Private\JASM
dotnet build src\GIMI-ModManager.sln -c Release -p:Platform=x64
```

**期望**：`0 Warning(s)` / `0 Error(s)`。

若报错，最可能的两个点：
1. `LocalSettingsServiceOptions` 的 `FolderSuffix` 是 `required` 或非空校验，`string.Empty` 触发告警 → 看 `src/GIMI-ModManager.Core/Services/LocalSettingsServiceOptions.cs`。
2. 某个只在 Debug 下注册的服务（例如 `InjectServiceLocator` 的调试分支）在 Release 下缺失 → 看 `App.xaml.cs:306` 附近。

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

---

## P4 · 拆分提交

111 个变更路径不能一次提交。按 `session-state/plan.md` §9.5 的建议拆，顺序如下（每步都应能独立构建）：

| # | 提交信息 | 主要内容 |
| --- | --- | --- |
| 1 | `chore(build): adopt central package management` | 根 `Directory.Packages.props`；7 个 csproj 去掉 `Version=` |
| 2 | `fix(build): align publish profiles with net11.0` | 4 个 pubxml；`PublishProfile` 属性；删除空的 `BaseOutputPath` |
| 3 | `ci: ship Elevator.exe in release artifacts` | 2 个 workflow 去掉 `ExcludeElevator` |
| 4 | `docs: add architecture rules to CONTRIBUTING` | `CONTRIBUTING.md`；`docs/architecture.md` 初版 |
| 5 | `refactor(core): replace static service locator with constructor injection` | Stage 1 全部文件；删除 `Core/AppContext.cs` 等 3 个文件 |
| 6 | `refactor(core): break namespace cycles and add layering tests` | Stage 2：`Contracts/Entities/*`、`Contracts/Results/*`、`NetArchTest`、`CoreLayeringTests` |
| 7 | `refactor(winui): move LocalSettingsService to Core and unify options` | Stage 3：`JasmHttpOptions`、`LocalSettingsServiceOptions`、`LocalSettingsServiceTests` |
| 8 | `refactor(core): inject TimeProvider for testable time` | Stage 4：`TimeProvider` 注入、`CacheExpirationTests`、Refresh Mods 按钮 |
| 9 | `refactor(winui): invert window creation behind factories` | T2.6：`IModInstallerWindowFactory`、`IGbModPageWindowFactory`、`WinUiLayeringTests` |
| 10 | `refactor(winui): decouple models from services` | T2.7：`Models/PlaceholderImage.cs`、`Models_MustNot_DependOn_Services_OutsideNotifications` |

每个提交都要带：

```
Co-authored-by: Copilot <223556219+Copilot@users.noreply.github.com>
```

**提交前**：确认 P0 的 `git rm` 已经执行，否则幽灵文件会被当成「内容被清空」提交进去。

**提交后**：`NEXT-SESSION.md` 是临时交接文档，全部做完后可以删掉，不必提交（或者单独提交一个 `docs: add session handoff notes` 也行，二选一）。

---

## 陷阱清单（血泪经验，务必先读）

### 1. 0 字节 `Directory.Packages.props` = 全项目编译失败

MSBuild 的 `GetDirectoryNameOfFileAbove` 从项目目录往上找**第一个** `Directory.Packages.props`。
`src/` 下只要有一个（哪怕 0 字节），`src/` 下所有项目就都用它 → CPM 失效 → 几十个 `CS0234`/`NU1010`。
**看到成片 `CS0246` 而你没改过那些文件时，第一件事就是跑 0 字节扫描。**

### 2. 不要用「清空文件内容」代替删除

`replace_string_in_file` 把文件内容删空，会在磁盘上留下 0 字节文件，而且 VS 标签页一刷新就复活。
删除一律用 `git rm`（跟踪文件）或 `Remove-Item`（未跟踪文件）。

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

---

## 完成判据

全部满足才算收尾完成：

- [ ] P0：0 字节扫描无输出；`src\Directory.Packages.props` 不存在；根 CPM 仍是 44 条
- [ ] P1：`dotnet build -c Release` 0 警告 0 错误；Release 下测试全绿
- [ ] P2：`python Build\Release.py` 跑通；`output\JASM\Elevator.exe` 与 `GIMI-ModManager.WinUI.exe` 都存在；AOT 无 `IL2026`/`IL3050` 警告
- [ ] P3：`--include-transitive` 无同包多版本
- [ ] P4：10 个提交完成；`git status` 干净
- [ ] Debug 配置再跑一次 `dotnet test`，确认 **80/80** 仍全绿

---

## 明确不做的事

| 项目 | 原因 |
| --- | --- |
| Stage 5（拆程序集 / CQRS / 领域事件） | 规模与收益不匹配，`session-state/plan.md` 只记录了触发条件，本轮不执行 |
| 引入 `IMemoryCache` 替换 `ApiGameBananaCache` | 已论证是负收益：需要 `[Obsolete]` 的 `ISystemClock`、丢失 `GetAll<T>`、多一个包，而该缓存没有内存压力（`plan.md` §14） |
| 为 `CharacterModList` 再加一层缓存 | 它已有 `_mods` + `Lock _modsLock` + 双 `FileSystemWatcher`，缓存本来就存在 |
| 把 `Contracts → Entities` 也解掉 | 需要为每个实体再抽一层 DTO，收益远低于成本，已作为 R1 的明确例外记录在 `docs/architecture.md` §1.5 |
| 新增仓库级 `NuGet.config` | `NU1507` 只是本机多源告警，加配置文件会污染所有开发者的环境 |
