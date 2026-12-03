# 贡献代码

欢迎提交贡献。本项目基本由单人维护，想做的事情远多于能做的事情，所以难免有照顾不到的地方，代码里也良莠并存（较新的代码质量通常更好）。

### 小型问题与功能

一般来说，小改动直接提 PR 即可。

### 较大的问题与功能

建议先开 Issue、Discussion 或草稿 PR。较大的改动先讨论，比直接提交一个巨大的 PR 更省事，也方便维护者拆分与规划。

### 架构规则

新增或移动代码之前，请先阅读 [docs/architecture.md](docs/architecture.md)。该文档描述了分层、允许的依赖方向以及组合根。

依赖规则在其中编号为 `R1`–`R7`。`R1`–`R4` 由 `JASM.Tests/CoreLayeringTests`（NetArchTest）守护，`R6` 由 `JASM.Tests/WinUiLayeringTests`（源码文本扫描，因为 `JASM.Tests` 不引用 WinUI 项目）守护；`R5` 与 `R7` 只能靠人工评审：

- **R1** – `Core.Contracts` 不得引用 `Core.Services`、`Core.GamesService` 或 `Core.Helpers`。
- **R2** – `Core.Entities` 不得引用 `Core.GamesService` 或 `Core.Services`。
- **R3** – `Core.Helpers` 不得引用 `Core.Entities`。
- **R4** – `JASM.ModManager.Core` 不得引用 WinUI、Windows SDK 或 `Microsoft.Extensions.Hosting`。
- **R5** – WinUI 的 `ViewModels` 不得引用 `Views`；页面跳转通过 `INavigationService` 完成。
- **R6** – WinUI 的 `Validators` 不得引用 `ViewModels`（应针对 `IPathValidatable` 校验，而不是 `PathPicker`），并且 `Services/ModHandling` 不得引用 `Views`/`ViewModels`。窗口通过工厂接口创建（`IModInstallerWindowFactory`、`IGbModPageWindowFactory`，实现位于 `Views/`），`Models/CloseRequestedArgs.cs` 是共享的结果类型。`Models` 同样不得引用 `Services`，唯一例外是 `Services.Notifications`——其类型本身就是模型序列化后的载荷。请使用 `Models/PlaceholderImage.Uri` 而不是 `ImageHandlerService.StaticPlaceholderImageUri`。仍引用 `Views`/`ViewModels` 的其余 `Services` 文件列在 `WinUiLayeringTests.AcceptedExceptions` 白名单中，若没有 `docs/architecture.md` §1.5 中记录的理由，不要扩充该白名单。
- **R7** – 任何项目都不得引用 `Elevator` 或 `JASM.AutoUpdater`；它们是独立进程，通过 `Process.Start` 启动。

分层测试失败时，断言消息会指出违反的规则以及 `docs/architecture.md` 中对应的章节。请修改 `using` 指令，而不是修改测试。

同一文档中还有三条约定：

- 服务、ViewModel 与 `Core` 类型一律使用构造函数注入。`[Inject]` 只保留给 `Views/`（以及 `MainWindow`），因为 XAML 要求存在无参构造函数。注入的依赖保存为 `private readonly` 字段，命名为 `_camelCase`，不要暴露为公开属性。
- **不存在静态服务定位器**。业务代码中永远不要从静态字段、环境容器或 `InjectServiceLocator` 取服务，改为通过构造函数参数传入。`JASM.ModManager.Core` 必须能在没有 `IHost` 的情况下构造——`JASM.Tests/CoreServicesConstructionTests` 是这条规则的回归保护。
- `App.xaml.cs` 是唯一构建服务容器的位置。新增的 `Core` 服务注册到其中的 `// Core Services` 区块。

共享词汇（`InternalName`、`INameable`、`IModdableObject`、`ICategory`）位于 `Core/Contracts/Entities`，并通过各使用项目中的 `GlobalUsings.cs` 全局引入。请往该文件里添加，而不是在每个文件里重复 `using`。

### 删除文件

请真正删除文件（git `rm` 或 IDE 的删除功能）。**不要**用编辑器把文件内容清空来"删除"：那会留下一个零字节文件，它仍会被当作空的编译单元，而 `src/` 下任意位置出现零字节的 `Directory.Packages.props` 会静默关闭其下所有项目的集中包管理，症状是你从未改动过的文件里涌现大量 `CS0234`/`NU1015` 错误。若已发生，运行：

```powershell
Get-ChildItem -Recurse -File -Include *.cs,*.xaml,*.json,*.props -Path .\src |
  Where-Object { $_.Length -eq 0 -and $_.FullName -notmatch '\\(obj|bin)\\' } |
  Select-Object -ExpandProperty FullName
```

被清空的文件可能会"复活"：如果编辑器里还开着该缓冲区，重新加载工作区会把空内容再次刷回磁盘。请关闭标签页、用 `git rm` 删除，然后重跑上面的扫描确认它没有回来。

### 设置与配置

- 运行期配置来自 `appsettings.json`，通过 `Microsoft.Extensions.Options` 读取。使用 `services.AddOptions<T>().Bind(configuration.GetSection(...)).ValidateDataAnnotations().ValidateOnStart()` 绑定，然后消费 `IOptions<T>`。`JasmHttpOptions` 是参考实现。
- 不要直接读 `IConfiguration`，也不要把本应放在 `appsettings.json` 的可调项硬编码在代码里。
- 用户设置存储（`ILocalSettingsService`）的接口在 `Core/Contracts/Services`，实现在 `Core/Services`。任何触碰文件系统的操作都要经过 `IFileService`；`Core` 服务绝不能直接调用 `File.*` 或 `Directory.*`，否则在 `JASM.Tests` 中无法测试。
- 构建相关的行为（例如调试版的设置目录后缀）应作为选项值放在组合根中，而不是写成服务内部的 `#if DEBUG`。
- `WinUI/Models/Options/ISettingsModel.cs` 是 JASM 自己的设置标记接口。不要把它命名为 `IOptions`，那会与 `Microsoft.Extensions.Options.IOptions<T>` 冲突。

### 时间

`TimeProvider` 以单例注册。`Core/Services` 与 `Core/Entities` 下的服务必须通过构造函数参数接收它，而不是调用 `DateTime.Now`、`DateTime.UtcNow` 或 `Task.Delay(milliseconds)`；请改用 `timeProvider.GetLocalNow()`、`timeProvider.GetUtcNow()` 与 `Task.Delay(delay, timeProvider, ct)`。`*/Models`、`*/JsonModels` 下的 DTO 可以把 `DateTime.Now` 保留为属性初始值，因为其所属服务总会覆盖它。

这样时间相关行为无需真实等待即可测试——参见 `JASM.Tests/CacheExpirationTests.cs` 中的假时钟写法。

### 缓存

JASM 已有三处缓存，请复用而不是再加第四处（见 `docs/architecture.md` 第 6.6 节）：

| 缓存内容 | 位置 | 失效方式 |
| --- | --- | --- |
| GameBanana API 响应 | `ApiGameBananaCache` | TTL，时钟来自 `TimeProvider` |
| mod 索引（目录 → mod 条目） | `CharacterModList._mods` | 每个角色的 `FileSystemWatcher` 加 `RefreshModsAsync()` |
| 单个 mod 的 `mod.json` | `SkinModSettingsManager._settings` | `SkinMod.ClearCache()`，由 `RefreshModsAsync()` 调用 |

如果需要感知外部改动，调用 `ISkinManagerService.RefreshModsAsync()`——它已经会丢弃内存中的索引并从磁盘重建，再加一层 `InvalidateAll()` 之类的抽象只是换个名字。修改 mod 根目录或切换游戏会重启进程，因此那里没有需要失效的内容。

### 包版本

包版本统一在仓库根目录的 [Directory.Packages.props](Directory.Packages.props) 中管理。新增包的步骤：

1. 在 `Directory.Packages.props` 中添加 `<PackageVersion Include="..." Version="..." />`。
2. 在项目文件中添加**不带版本**的 `<PackageReference Include="..." />`。
3. 运行 `dotnet list src\JASM.ModManager.sln package --include-transitive`，确认每个包只解析出一个版本。

永远不要给 `PackageReference` 添加 `Version` 属性——在集中包管理下这是错误。那些为了抬高较低版本要求而有意添加的传递固定项（例如 `Polly.*`）带有行内注释说明为何必须保留。

### 拉取请求流程

本仓库始终使用 squash and merge，因此中间提交并不重要。[Release please](https://github.com/googleapis/release-please-action) 用于自动化发布与变更日志，另请参考 [Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/)。

1. 先在本地自行验证。
2. 创建 PR，并补充相关说明。
3. 确保 GitHub 上的检查通过（部分检查可能需要维护者手动触发）。
4. 维护者进行代码评审。
5. 视提交是否符合约定式提交格式，维护者在合并 PR 时可能会修改提交标题与正文；你也可以把变更日志条目写在 PR 描述或标题里。
