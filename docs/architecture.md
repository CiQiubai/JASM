# JASM 架构说明

> 本文描述 JASM（Just Another Skin Manager）的**程序集分层、依赖方向、组合根、提权信任边界、更新链路与配置存储**。
> 所有依赖规则都以「可被架构测试验证」的形式书写；新增代码前请先读第 2 章。

## 0. 阅读约定

| 标记 | 含义 |
| --- | --- |
| `[现状]` | 当前 `main` 分支代码的事实，附 `文件:行号` 证据 |
| `[目标]` | 重构完成后应达到的状态（见 `session-state` 之外的路线图任务编号 `T*.*`） |
| `[规则]` | 必须遵守的约束，编号 `R*`，在第 2 章映射到架构测试 |

文档中的行号以 `main` 分支 `64fa4cb` 为基准，并已按 Stage 0/1 落盘后的实际代码刷新；改动相关文件时请同步更新行号。

---

## 1. 分层图与依赖方向

### 1.1 程序集视图

```
                        ┌──────────────────────────────┐
                        │  JASM.ModManager.WinUI       │  WinExe, WinUI 3
                        │  net11.0-windows10.0.22621.0 │  Views / ViewModels / Services
                        └───────┬──────────────┬───────┘
                    引用        │              │  Analyzer 引用（不参与运行时）
                                ▼              ▼
              ┌──────────────────────┐  ┌────────────────────────────┐
              │ JASM.ModManager.Core │  │ JASM.SourceGenerators      │
              │ net11.0（无 UI 依赖）│  │ netstandard2.0, [Inject]   │
              └──────────┬───────────┘  └────────────────────────────┘
                         │ InternalsVisibleTo
                         ▼
      ┌──────────────────┴───────────────────┐
      │ Tools/GenshinGenerator               │
      │ Tools/UpdateGenshinAssets            │
      │ Tools/JASM.Benchmark                 │
      └──────────────────────────────────────┘

      ┌───────────────────────────────────────────────────────────────┐
      │ 独立进程，无任何项目引用（只能通过 Process.Start 启动）        │
      │  · Elevator          net11.0-windows10.0.19041.0, PublishAot  │
      │  · JASM.AutoUpdater  WinUI 3 WinExe                           │
      └───────────────────────────────────────────────────────────────┘

      JASM.Tests (xunit.v3 + MTP) ──→ Core, JASM.SourceGenerators
```

| 项目 | TFM | 角色 | 包数量 |
| --- | --- | --- | --- |
| `JASM.ModManager.WinUI` | `net11.0-windows10.0.22621.0` | 表现层 + 组合根 + 平台适配 | 28 |
| `JASM.ModManager.Core` | `net11.0` | 领域模型 + 应用服务 + 游戏元数据 | 4 |
| `JASM.SourceGenerators` | `netstandard2.0` | Roslyn 增量生成器，产出 `[Inject]` 属性实现 | 1 |
| `Elevator` | `net11.0-windows10.0.19041.0` | 提权代理进程（见第 4 章） | 2 |
| `JASM.AutoUpdater` | `net11.0-windows10.0.22621.0` | 独立更新器（见第 5 章） | 11 |
| `JASM.Tests` | `net11.0` | 单元测试 | 6 |
| `Tools/*` | 混合 | 资产生成 / 基准测试 | — |

**关键约束**：`Core` 必须能在一个没有 `Microsoft.Extensions.Hosting`、没有 WinUI、没有 Windows SDK 的环境里被加载。Stage 1 之后这条约束**已满足**（`Core.csproj` 仅剩 4 个包，且不含 `Microsoft.Extensions.Hosting` / `DependencyInjection`）；命名空间环（1.5）仍待 Stage 2 清理。

### 1.2 Core 内部命名空间分层 `[目标]`

```
                     ┌───────────────┐
                     │  Contracts    │  纯契约：接口 / 结果类型 / 枚举
                     └───────┬───────┘  不依赖任何其他 Core 命名空间
                             │
        ┌────────────────────┼────────────────────┐
        ▼                    ▼                    ▼
  ┌───────────┐       ┌─────────────┐      ┌─────────────┐
  │ Entities  │       │GamesService │      │  Services   │  应用服务
  │ 领域模型  │──────▶│ 游戏元数据  │◀─────│             │
  └─────┬─────┘       └─────────────┘      └──────┬──────┘
        │                                          │
        └──────────────┬───────────────────────────┘
                       ▼
                 ┌───────────┐
                 │  Helpers  │  无状态工具（不得回指 Entities）
                 └───────────┘
```

允许的边（单向，可传递）：

| 从 | 允许指向 |
| --- | --- |
| `Contracts` | 仅 `Contracts.*` |
| `Helpers` | `Contracts`、BCL |
| `Entities` | `Contracts`、`Helpers` |
| `GamesService` | `Contracts`、`Entities`、`Helpers` |
| `Services` | `Contracts`、`Entities`、`GamesService`、`Helpers` |

`Services/GameDiscovery`（游戏自动发现）属于 `Services` 层：它依赖 `GamesService` 的 `SupportedGames` / `GameInfo` 与 `Contracts.Services` 的 `IRegistryReader` / `IGameDiscoveryEnvironment`。因为 `GamesService` 不得反向依赖 `Services`，入口接口 `IGameDiscoveryService` 声明在 `GamesService` 命名空间，实现放在 `Services/GameDiscovery`（与 `ISkinManagerService` 等既有做法一致）。

### 1.3 WinUI 内部命名空间分层 `[目标]`

```
Views ──▶ ViewModels ──▶ Services ──▶ Core
  │            │             │
  └────────────┴─────────────┴──▶ Contracts（WinUI 自己的接口）
Validators ──▶ Contracts       （不得依赖 ViewModels）
Models     ──▶ Contracts       （不得依赖 Services，`Services.Notifications` 除外）
Services/ModHandling ──▶ Contracts / Models（不得依赖 Views / ViewModels）
```

### 1.4 依赖方向规则 `[规则]`

| 编号 | 规则 | 状态 |
| --- | --- | --- |
| **R1** | `Core.Contracts` 不得依赖 `Core.Services`、`Core.GamesService`、`Core.Helpers` | **已遵守**（Stage 2 拆分 `ISkinManagerService.cs`，见 §1.5） |
| **R2** | `Core.Entities` 不得依赖 `Core.GamesService`、`Core.Services` | **已遵守**（Stage 2 迁移 `IModdableObject` 到 `Contracts.Entities`） |
| **R3** | `Core.Helpers` 不得依赖 `Core.Entities` | **已遵守**（Stage 2 把 `IniConfigHelpers` 下沉到 `Entities/Mods/`） |
| **R4** | `Core` 不得依赖 `Microsoft.UI.Xaml`、`Windows.*`、`Microsoft.Extensions.Hosting` | **已遵守**（Stage 1 删除 `AppContext.cs` 后 `Core` 不再引用 Hosting） |
| **R5** | WinUI `ViewModels` 不得依赖 `Views`（导航/对话框走 `INavigationService` / `IDialogService`） | `[现状]` 违反，仅评审约束 |
| **R6** | WinUI `Validators` 不得依赖 `ViewModels`；`Services/ModHandling` 不得依赖 `Views` / `ViewModels`；`Models` 不得依赖 `Services`（`Services.Notifications` 除外） | **已遵守**（Stage 2 引入 `Validators/IPathValidatable.cs`；T2.6 引入 `IModInstallerWindowFactory` / `IGbModPageWindowFactory`；T2.7 引入 `Models/PlaceholderImage.cs`，见 §1.5） |
| **R7** | 任何项目不得引用 `Elevator` / `JASM.AutoUpdater`；只能进程启动 | `[现状]` 遵守 |

### 1.5 依赖违规的处置记录

**Core 三组命名空间环 —— 已在 Stage 2 全部消除**

| 环 | 原证据 | 处置 |
| --- | --- | --- |
| `Contracts → Services` | `Contracts/Services/ISkinManagerService.cs:7` | `SetModStatus` / `GetOptions` → `Contracts/Services/Enums/`；`RefreshResult`（含 `DuplicateMods`）→ `Contracts/Results/RefreshResult.cs`；`ExportProgress` 从 `Services/SkinManagerService.cs` 迁到 `Contracts/Results/ExportProgress.cs` |
| `Entities → GamesService` | `Entities/CharacterModList.cs:3`（仅需 `GamesService.Interfaces.IModdableObject`） | `IModdableObject` 连同其必需的 `InternalName`、`INameable`、`IImageSupport`、`ICategory` 一起迁入 `Contracts/Entities/`，`GamesService` 反向引用 |
| `Helpers → Entities` | `Helpers/IniConfigHelpers.cs:1` | 文件移入 `Entities/Mods/IniConfigHelpers.cs`，命名空间改为 `JASM.ModManager.Core.Entities.Mods`（它本就只被 `Entities.Mods` 消费） |

**契约层内联类型**：`ISkinManagerService.cs` 原有 109 行，接口 + 2 个枚举 + 1 个结构混居。拆分后该文件为 83 行，只剩 3 条 `using` 和 1 个接口声明。

**`GetCategoryFolderPath` 签名调整**：原签名为 `GetCategoryFolderPath(ICategory category)`。`ICategory : INameable`，而 `INameable.InternalName` 是 `{ get; internal init; }`，WinUI 侧无法构造 `ICategory` 实例。改为 `GetCategoryFolderPath(InternalName categoryInternalName)` —— `InternalName` 有公开构造函数且带 `implicit operator string`，调用方改为传 `category.InternalName`，行为不变。

**`GlobalUsings.cs` 折中**：`InternalName` / `INameable` / `IModdableObject` / `ICategory` 是几乎每个 Core 文件都会用到的词汇。为迁移这 4 个类型，`Core`、`WinUI`、`Tools/UpdateGenshinAssets` 各新增一个 `GlobalUsings.cs` 声明 `global using JASM.ModManager.Core.Contracts.Entities;`，避免改动 71 个文件的 `using` 列表。这是刻意的取舍：**词汇类型可以全局可见，但依赖方向仍由架构测试固化**。

**`Contracts ↔ Entities` 互相引用 —— 接受的例外**：`Contracts/Entities/ICharacterModList.cs`、`ISkinMod.cs`、`Contracts/Results/Results.cs`、`Contracts/Services/ISkinManagerService.cs` 仍引用 `Core.Entities`。原因是契约需要把 `CharacterSkinEntry`、`ModFolderChangedArgs`、`SkinModSettingsManager` 这类具体类型放进签名里。R1 只禁止 `Contracts` 向上依赖 `Services` / `GamesService` / `Helpers`，**不禁止** `Contracts → Entities`。若要彻底解耦，需要为每个实体再抽一层 DTO，收益远低于成本，暂不做。

**Core 依赖 Hosting**：`[已消除]` 原先 `AppContext.cs:2,15,22` 引入 `Microsoft.Extensions.Hosting`，使 `Core` 与宿主生命周期耦合。Stage 1 删除该文件后，`Core` 只依赖 `Microsoft.Extensions.Logging.Abstractions`（net11 ref pack 自带），可脱离 Host 被 `new` 出来。

**WinUI 反向依赖**

| 方向 | 文件数 | 状态 |
| --- | --- | --- |
| `ViewModels → Views` | 9 | 待处理（R5） |
| `Views → ViewModels` | 26 | 接受的例外（XAML 绑定需要具体 VM 类型） |
| `Services/ModHandling → Views` / `→ ViewModels` | 2 / 0 → **0 / 0** | **已消除**（T2.6：见下方“ModHandling 解环”） |
| `Services`（其余）→ `Views` / `→ ViewModels` | 1 / 2 | **接受的例外**：`NavigationService`（导航目标本身是页面/VM 类型）、`NavigationViewService`（导航项由 VM 类型推导）、`ActivationService`（需拿到 `ShellPage` 实例）。由 `WinUiLayeringTests` 白名单锁定，新增文件默认禁止。`PageService` 已改为只消费 `Contracts.Services.PageRegistration`（纯 `Type` 数据），不再 import `Views` / `ViewModels`；页面类型与 VM 的引用收敛到组合根 `Composition/PageServiceBuilder.cs` |
| `Models → Services` | 6 → **4** | **部分消除**（T2.7：`ImageHandlerService.StaticPlaceholderImageUri` 下沉为 `Models/PlaceholderImage.Uri`）。剩下 4 个文件只引用 `Services.Notifications`，而 `ModNotification` / `AttentionType` / `NotificationType` 是模型自身被序列化的负载，已列入 R6 白名单 |
| `Validators → ViewModels` | 8 → **0** | **已消除**（R6：抽 `IPathValidatable`） |

`Views ↔ ViewModels` 在 WinUI 里是事实上的双向绑定（XAML 需要具体 VM 类型），因此 **R5 只作为评审约束，不写进架构测试**；架构测试覆盖 R1–R4（Core 侧，`NetArchTest` 反射）与 R6（WinUI 侧，`WinUiLayeringTests` 源码文本扫描）。

#### ModHandling 解环（T2.6，Stage 2 遗留项）

原先 `Services/ModHandling` 下两个服务直接 `new` 页面，构成 `Services → Views` 环：

| 文件 | 原依赖 | 处置 |
| --- | --- | --- |
| `ModInstallerService.cs` | `new ModInstallerPage(...)` + 自己拼 `WindowEx`（Mica 背板、尺寸、`IsAlwaysOnTop` 全部来自 `ModInstallerSettings`） | 抽出 `IModInstallerWindowFactory` / `IModInstallerWindow`（`Services/ModHandling/`），实现在 `Views/ModInstallerWindowFactory.cs`。`InstallMonitor` 只持有 `IModInstallerWindow`（`CloseRequested` / `Closed` / `Close()`），不再知道 `ModInstallerPage` 与 `WindowEx` |
| `ModDragAndDropService.cs` | `new GbModPageWindow(uri, modList.Character)` | 抽出 `IGbModPageWindowFactory` / `IGbModPageWindow`，实现在 `Views/GbModPageWindowFactory.cs`。工厂负责创建窗口并注册到 `IWindowManagerService` |
| `ViewModels/ModInstallerVM.cs:1098` | 声明了 `CloseRequestedArgs`，被 `Views` 与 `Services` 共同引用 | 迁到 `Models/CloseRequestedArgs.cs`（`Models` 同时被两侧依赖，是唯一不产生新环的位置） |

**为什么工厂实现放在 `Views/` 而不是 `Services/`**：`Views → Services` 是允许方向，`Services → Views` 不是。工厂接口在 `Services`，实现只能下沉到 `Views`（或单独的 `Composition/`）。这是依赖倒置的标准用法，也让 `ModInstallerService` 的构造函数从 `(IWindowManagerService, ILocalSettingsService)` 简化为 `(IModInstallerWindowFactory)` —— 页面标题推导、设置读取、窗口样式全部移交给工厂。

**防护**：`JASM.Tests/WinUiLayeringTests.cs` 扫描 `Services/ModHandling/**` 的 `using` 行（断言 0 命中），并对整个 `Services/**` 用 `AcceptedExceptions` 白名单（4 个文件名 + 理由）。新增服务若引入 `Views`/`ViewModels` 会直接红。

#### Models 解 Services 环（T2.7）

`Models` 原本有 6 个文件 `using JASM.ModManager.WinUI.Services`，但其中 3 个（`ModModel`、`CustomControlTemplates/SelectCharacterTemplate`、`Models/ViewModels/CharacterVM` 的 `CharacterVM` 与 `SkinVM`）只是为了拿一张占位图：`ImageHandlerService.StaticPlaceholderImageUri`。一个静态只读 `Uri` 让整个模型层反向依赖服务层，是典型的层次泄漏。

| 处置 | 说明 |
| --- | --- |
| 新增 `Models/PlaceholderImage.cs` | `public static Uri Uri { get; } = new(Path.Combine(AppPathProvider.Default.AssetsDirectory, "ModPanePlaceholder.webp"));` —— 常量归位到它被使用的层，路径来自 `IAppPathProvider`（见 §3.1） |
| `ImageHandlerService.StaticPlaceholderImageUri` | 从「字段初始化」改为「表达式转发」：`=> Models.PlaceholderImage.Uri`。约 20 处 VM 调用点无需改动，`Services → Models` 是允许方向 |
| 3 个 `Models` 文件 | 改用 `PlaceholderImage.Uri`，删除 `using ...WinUI.Services;` |

**剩下 4 个文件**（`CharacterGridItemModel`、`ModModel`、`Notification`、`Settings/ModAttentionSettings`）只引用 `Services.Notifications`。要把它们也挪走，需要连带搬迁 `ModNotification`（58 处引用）以及它依赖的 `ModHandling.ModsRetrievedResult`，收益低于成本，因此**明确列为 R6 白名单**：`Models` 只允许依赖 `Services.Notifications`，其余 `Services.*` 一律禁止。

---

## 2. 允许 / 禁止依赖表（与架构测试一一对应）

架构测试位于 `JASM.Tests/CoreLayeringTests.cs`，使用 `NetArchTest.Rules` 1.3.2（T2.4 引入，仅测试项目引用）。另有 `CoreNamespaces_ContainTypes_SoLayeringRulesAreNotVacuous` 理论测试守护三个命名空间非空，防止规则退化成恒真断言。

WinUI 侧的 R6 由 `JASM.Tests/WinUiLayeringTests.cs` 守护（`JASM.Tests` 不引用 WinUI 程序集，因此改为扫描源码 `using` 行；仓库根从 `AppContext.BaseDirectory` 向上查找 `Directory.Packages.props` + `src/JASM.ModManager.WinUI` 定位，找不到时直接失败而非静默跳过）。

| 规则 | 断言 | 测试方法名 | 失败提示 |
| --- | --- | --- | --- |
| R1 | `Contracts` 命名空间类型不引用 `Core.Services` / `Core.GamesService` / `Core.Helpers` | `CoreLayeringTests.Contracts_MustNot_DependOn_Services_GamesService_Helpers` | `违反 R1：见 docs/architecture.md 第 1.4 节` |
| R2 | `Core.Entities` 不引用 `Core.GamesService` / `Core.Services` | `CoreLayeringTests.Entities_MustNot_DependOn_GamesService` | `违反 R2：见 docs/architecture.md 第 1.4 节` |
| R3 | `Core.Helpers` 不引用 `Core.Entities` | `CoreLayeringTests.Helpers_MustNot_DependOn_Entities` | `违反 R3：见 docs/architecture.md 第 1.4 节` |
| R4 | `Core` 程序集不引用 `Microsoft.UI.Xaml` / `Windows.*` / `Microsoft.Extensions.Hosting` | `CoreLayeringTests.Core_MustNot_DependOn_UiOrHosting` | `违反 R4：见 docs/architecture.md 第 1.4 节` |
| R6 | `Services/ModHandling/**` 不引用 `WinUI.Views` / `WinUI.ViewModels` | `WinUiLayeringTests.ModHandlingServices_MustNot_DependOn_Views_Or_ViewModels` | `违反 R6：…（见 docs/architecture.md 第 1.5 节）` |
| R6 | 其余 `Services/**` 仅白名单内文件可引用 `Views` / `ViewModels` | `WinUiLayeringTests.Services_MustNot_DependOn_Views_Or_ViewModels_OutsideDocumentedExceptions` | 同上 |
| R6 | `Models/**` 只允许引用 `Services.Notifications`，其余 `Services.*` 一律禁止 | `WinUiLayeringTests.Models_MustNot_DependOn_Services_OutsideNotifications` | `违反 R6：Models 下的文件不得依赖 Services（Services.Notifications 除外…）` |

**依赖白名单（必须保留，勿"顺手清理"）**

| 依赖 | 原因 |
| --- | --- |
| `Core → Microsoft.Extensions.DependencyInjection.Abstractions` | `GameBananaCoreService` 仍持有 `IServiceProvider` 以按需解析 `IApiGameBananaClient`（延迟创建 typed client）；`GetRequiredService<T>` 扩展方法来自 `Microsoft.Extensions.Hosting` 的传递引用 |
| `Core → Microsoft.Extensions.Logging.Abstractions` | `ILogger<T>`；net11 ref pack 自带 |
| `Core → Polly` / `Polly.RateLimiting` 8.9.1 | 弹性管道；显式抬升版本，见附录 A |
| `WinUI → Microsoft.Extensions.Hosting` | 组合根唯一宿主 |
| `WinUI → CommunityToolkit.WinUI.Controls.Primitives` | `SwitchPresenter` 在 5 个 XAML 中使用 |

---

## 3. 组合根（Composition Root）

### 3.1 唯一的容器边界

`JASM.ModManager.WinUI/App.xaml.cs` 是全仓库**唯一**创建 `IServiceProvider` 的地方：

```
App(string[] args)
  └─ Host.CreateApplicationBuilder(HostApplicationBuilderSettings)        :57
       ├─ AddSerilog(...)                                                 :63
       ├─ services.AddSingleton(TimeProvider.System)                       :88
       ├─ services.AddSingleton<AppLifecycleState>()                       :91
       ├─ services.AddSingleton(new LocalSettingsServiceOptions{...})      :101
       ├─ services.AddSingleton<IAppPathProvider>(new AppPathProvider(...)) :110
       ├─ services.AddSingleton/AddTransient<...>                          :80-169
       ├─ services.AddHttpClient<IApiGameBananaClient, ...>                :176
       ├─ services.AddResiliencePipeline("GameBanana", ...)                :189
       ├─ services.AddHttpClient(Options.DefaultName, ...)                 :227
       ├─ services.AddResilienceHandler("JasmDefaultHttpClient", ...)      :234
       ├─ services.AddPages(pages => ...)  × 17 可导航页（VM + Page 成对注册） :250-267
       ├─ services.AddTransient<View/ViewModel>  × 9（Shell / 对话框 / 子 VM）  :270-278
       ├─ services.AddOptions<JasmHttpOptions>().Bind(...)                 :281-284
       ├─ _host = hostBuilder.Build()                                      :288
       ├─ GetRequiredService<IOptions<JasmHttpOptions>>().Value            :292
       └─ InjectServiceLocator.Services = _host.Services                   :294
```

`App` 类持有 `private readonly IHost _host`，所有需要服务的成员（`App_UnhandledException`、激活回调等）都从 `_host.Services.GetRequiredService<T>()` 解析；**没有**任何静态 `IServiceProvider` 字段。

**`[已解决]` 静态路径字段**：原先被多个 Service 直接读取的 `TMP_DIR` / `ROOT_DIR` / `ASSET_DIR` / `GetUniqueTmpFolder()` 已收敛为 `Core/Contracts/Services/IAppPathProvider`（实现在 `Core/Services/AppPathProvider.cs`），在 `:105` 注册为单例。路径在构造时解析一次，Debug 构建的临时目录带 `_Debug` 后缀（与 `LocalSettingsServiceOptions.FolderSuffix` 同一套开关），避免开发实例在关闭时删掉已安装副本的临时文件。

| 成员 | 语义 | 取代的旧写法 |
| --- | --- | --- |
| `RootDirectory` | 程序目录（`AppContext.BaseDirectory`） | `ROOT_DIR` |
| `AssetsDirectory` / `StringsDirectory` | 根目录下的 `Assets` / `Strings` | `ASSET_DIR`；`Localizer` 内联拼接的 strings 路径 |
| `GetGameAssetsDirectory(game)` | `Assets/Games/<game>` | `GameService` 与 `RegularStartupActivationHandler` 各自拼接 |
| `TempDirectory` | 临时根目录，关闭时整体清理 | `TMP_DIR` |
| `CreateTempDirectory()` | 在 `TempDirectory` 下新建唯一子目录，返回 `TempDirectoryScope`（`Dispose` 时递归删除） | `App.GetUniqueTmpFolder()` |
| `LogsDirectory` / `LogFilePath` | `logs` / `logs/log.txt` | Serilog 的相对路径 `"logs\\log.txt"` 与 `NotificationsViewModel` 各自拼接 |

注入方式按类型分两种：`Services/` 与 `Core` 下的类型一律加构造参数（`LifeCycleService`、`AutoUpdaterService`、`ModDragAndDropService`、`Localizer`、`ElevatorService`、`ModInstallation` 等，如 `Localizer` 构造注入 `IStringLocalizerFactory` 与 `IResourceCatalog`）；只有 `Views/` 下由 XAML 激活的 `Page` / `Window` 与由 XAML 直接实例化的 ViewModel 使用 `[Inject] partial` 惰性属性。无法注入的两处——`MainWindow`（由容器延迟创建，构造函数保持无参）与 `Models/PlaceholderImage.cs` 的静态 `Uri`——使用 `AppPathProvider.Default`（同一根目录，不带 Debug 临时后缀）。

临时目录的生命周期可选：`CreateTempDirectory()` 返回 `Core/Contracts/Services/TempDirectoryScope`（包装 `DirectoryInfo` 并隐式转换，转发 `FullName` / `Name` / `Parent` / `Exists`），调用方按需 `using var scratch = pathProvider.CreateTempDirectory();`，`Dispose` 时递归删除。删除是尽力而为的（文件仍被占用时静默跳过，关闭时由 `LifeCycleService` 整体清理兜底），所以安装流程把目录交给异步安装监视器的地方不要提前释放。该类型放在 `Contracts` 而非 `Services`，以满足 §3.1 的 R1 分层约束。

**`[已解决]` 窗口静态状态**：`App.AppTitlebar` 已删除（`TitleBarHelper.ApplySystemThemeToCaptionButtons(ElementTheme)` 改为显式接收主题）；`App.MainWindow` 静态成员也已**彻底移除**——主窗口现在由容器以 `AddSingleton<MainWindow>(_ => new MainWindow())` 延迟创建，`OnLaunched` 激活阶段首次解析并赋给 `App` 的私有字段 `_mainWindow`（在 `App` 构造函数内创建 Window 会让 WinUI 同步重入 `OnLaunched`，此时组合根尚未构建完成），全程序集唯一的对外入口是 `IWindowManagerService.MainWindow`（`WindowManagerService` 构造注入 `MainWindow`，属性类型收窄为 `WindowEx`）。依赖窗口的非 UI 类型改为构造函数注入 `IWindowManagerService`；UI 线程调度不再直接取窗口的 `DispatcherQueue`，统一通过 `Contracts/Services/IUiDispatcher`（实现 `Services/UiDispatcher.cs`，包装主窗口的 `DispatcherQueue`）注入。需要窗口实例本身（`XamlRoot`、文件选择器 `hwnd`、`ContentDialog` 尺寸）的地方同样走 `IWindowManagerService.MainWindow`，`TitleBarHelper.UpdateTitleBar` / `ApplySystemThemeToCaptionButtons` 也改为显式接收窗口参数。

**`[规则]`** 新增代码**不得**重新引入 `App` 上的窗口静态成员：需要窗口句柄、`XamlRoot` 或窗口尺寸时注入 `IWindowManagerService`，需要在 UI 线程调度时注入 `IUiDispatcher`。

关闭协议已经先一步收敛完成：原先的 `OverrideShutdown` / `IsShuttingDown` / `ShutdownComplete` 三个静态 bool 已由 `Core/Services/AppLifecycle/AppLifecycleState` 取代（见 §5.2）。

### 3.2 服务注册分组

| 分组 | 生命周期 | 代表类型 | 行号 |
| --- | --- | --- | --- |
| Activation | Transient / Singleton | `FirstTimeStartupActivationHandler`、`RegularStartupActivationHandler`、`ActivationService` | 85-88, 117 |
| 导航与窗口 | Singleton | `INavigationService`、`INavigationViewService`、`IWindowManagerService`；`IPageService` 由 `AddPages` 注册（见 §3.2 约定 4） | 115, 118, 120 |
| 通知 | Singleton | `NotificationManager`、`ModNotificationManager` | 121-122 |
| 窗口工厂 | Singleton | `IGbModPageWindowFactory`、`IModInstallerWindowFactory`（T2.6 引入，实现位于 `Views/`） | 123-124 |
| 平台/进程 | Singleton（`ModDragAndDropService` 为 Transient） | `ElevatorService`、`GenshinProcessManager`、`ThreeDMigtoProcessManager`、`LifeCycleService`、`BusyService` | 125-130, 138-139 |
| 生命周期 | Singleton | `AppLifecycleState`（关闭状态机，见 §5.2） | 96 |
| 更新 | Singleton | `UpdateChecker`、`AutoUpdaterService` | 132-133 |
| 时钟 | Singleton | `TimeProvider`（`TimeProvider.System`） | 93 |
| 路径 | Singleton | `IAppPathProvider`（`AppPathProvider`，唯一路径来源，见 §3.1） | 110 |
| 本地化 | Singleton | `ReswStringLocalizerFactory`（同时以 `IStringLocalizerFactory` / `IResourceCatalog` 暴露）、`ILanguageLocalizer`（`Localizer`）、`UidLocalizer` | 154-159 |
| 设置 | Singleton | `LocalSettingsServiceOptions`（实例）、`ILocalSettingsService`、`SelectedGameService`、`IThemeSelectorService` | 106, 113-114, 136 |
| Core 服务 | Singleton | `IFileService`、`IGameService`、`ISkinManagerService`、`ModCrawlerService`、`ModSettingsService`、`ModPresetHandlerService`、`KeySwapService`、`ModPresetService`、`UserPreferencesService`、`ArchiveService`、`ModArchiveRepository`、`GameBananaCoreService`、`CommandService`、`CommandHandlerService` | 143-149, 161-167 |
| 游戏自动发现 | Singleton | `IGameDiscoveryEnvironment`、`IRegistryReader`、`GameInstallationProbe`、`IGameInstallationSource`（`Registry` / `LauncherConfig` / `LauncherLibrary` / `KnownFolder` 四个实现）、`IGameDiscoveryService` | 174-182 |
| HTTP | Singleton / Typed client | `HttpLoggerHandler`、`GameBananaService`、`IApiGameBananaClient` | 169-176 |
| 其他业务 | Singleton | `ModRandomizationService`、`ImageHandlerService`、`CharacterSkinService`、`JsonExporterService` | 126, 135, 140, 286 |
| 配置绑定 | Singleton（`IOptions<T>`） | `JasmHttpOptions` | 281-284 |
| View / ViewModel | **Transient** | 43 个注册：17 个可导航页由 `AddPages` 成对注册（VM + Page），其余 9 个（Shell / 对话框 / 子 VM）单独 `AddTransient` | 250-278 |

**约定**

1. Core 服务一律 `AddSingleton`；View/ViewModel 一律 `AddTransient`（WinUI 导航每次新建页面）。
2. 新增 Core 服务必须在 `App.xaml.cs` 的 `// Core Services` 段落注册，**不得**在 Core 内部 `new` 一个需要 `ILogger` 的类型。
3. 所有 View 都通过容器解析；不允许 `new SettingsPage()` 这类直接构造（例外见 3.3）。
4. 新增**可导航页**必须通过 `services.AddPages(pages => pages.AddPage<VM, Page>())` 注册（`Composition/PageServiceBuilder.cs`）：它同时写入 `PageService` 的映射表和容器，二者不会再出现只登记一半的情况。`PageServiceBuilder` 位于 `Composition/` 而非 `Services/`，因为它引用 `Views` / `ViewModels` 属于组合根职责（R6）。

**本地化链路**：`ReswStringLocalizerFactory`（Core）扫描 `Strings/<culture>/*.resw`（同时接受 `.resx`），通过 `IStringLocalizer` 暴露；`Localizer` 维护 `CurrentLanguage` / `AvailableLanguages`，并在切换语言时设置 `CultureInfo.CurrentUICulture` 后触发 `LanguageChanged`；`UidLocalizer` 订阅 `Uids.Uid` 附加属性，把键值写入目标依赖属性，并在语言变更时重放全部弱引用控件。资源以 `Content` 松散复制，因此部署后新增 `Strings/<culture>/` 目录即可增加语言，无需重新编译。

**当前只维护 `en-us` 与 `zh-cn` 两种语言，默认语言为中文**：

- `ReswStringLocalizerFactory.DefaultLanguageCode` 为 `zh-cn`，解析顺序为 `当前 UI 语言 → zh-cn`；`Localizer.SetLanguage` 遇到不可用的语言时直接回退 `ResourceCatalog.DefaultLanguage`（即 `zh-cn`）。
- 因此新增 UI 字符串时**必须同时**提供 `Strings/en-us/*.resw` 与 `Strings/zh-cn/*.resw` 两条记录，否则会静默落到硬编码的英文兜底值。

**键约定**：`Resources.resw` 中的键按原名使用，其他文件统一加 `/<FileName>/` 前缀（如 `Strings/zh-cn/Errors.resw` 的 `UnhandledExceptionNotificationTitle` → `/Errors/UnhandledExceptionNotificationTitle`）。XAML 侧的一个元素只允许挂**一个** `l:Uids.Uid`（重复会触发 `WMC9997`），该元素上多个可本地化属性用资源键后缀区分：`Uid` 为 `/Stem/Slug` 时，`Text` 取 `Slug.Text`、`Content` 取 `Slug.Content`、`Header` 取 `Slug.Header`（后缀解析见 `ReswStringLocalizerFactory.CreateItem`）。

**新增 UI 文本的落点**：

| 位置 | 写法 |
| --- | --- |
| XAML | `xmlns:l="using:JASM.ModManager.WinUI.Localization"` + `l:Uids.Uid="/Stem/Slug"`，文本写进 `Strings/<culture>/Stem.resw` |
| C# 对话框 / 通知 | `Localizer.GetLocalizedStringOrDefault("/Dialogs/Slug", "English default")`、`"/Notifications/Slug"` |
| C# 含变量的文案 | `Localizer.GetFormattedStringOrDefault("/Dialogs/Slug", "English {0} template", value)`，资源值同样写 `{0}` 占位符 |

带插值的文案不能直接写成 `$"...{x}..."`，否则语序不同的语言无法翻译；改用 `{0}` 占位符模板 + `GetFormattedStringOrDefault`（`LanguageLocalizerExtensions`，内部走 `string.Format`）。

C# 侧通过构造函数注入的 `ILanguageLocalizer` 获取本地化器（`Views/` 下由 XAML 激活的类型用 `[Inject] public partial ILanguageLocalizer Localizer { get; set; }`；`BaseProcessManager<TProcessOptions>` 这类泛型基类由派生类把本地化器等依赖传给基类构造函数）。`CSharpUidCoverageTests` 会校验代码中出现的每个 Uid 在 `en-us` 与 `zh-cn` 下都存在资源。


### 3.3 `[Inject]` 源生成器与 `InjectServiceLocator`

`JASM.SourceGenerators` 为带 `[Inject]` 的 partial 属性生成延迟解析实现，解析源是 `InjectServiceLocator.Services`（由 `App.xaml.cs:294` 赋值）。

```
[Inject] public partial ILogger<X> Logger { get; set; }
   ↓ 生成（InjectEmitter.BuildProperty）
public partial ILogger<X> Logger
{
    get => field ??= InjectServiceLocator.Get<ILogger<X>>();
    set { if (field is null) field = value; }   // 已有实例时忽略外部赋值
}
```

- 可空引用类型生成 `GetOrDefault<T>()`（缺失时返回 `null`），非空生成 `Get<T>()`（缺失时抛异常）。
- `InjectServiceLocator` 未初始化时抛 `InjectServiceLocator.Services has not been initialized. Assign it in the App constructor.`（`InjectAttributeSource.cs:59,67`）——不会静默返回 `null`。
- 生成器还会输出 `partial void OnInjected();` 钩子（`InjectEmitter.cs:31`），在首次解析完成后调用。
- 标有 `[Inject]` 的类型必须是 `partial`，否则报 `JASM0001` / `JASM0002`（`InjectDiagnostics.cs`）。

**为什么存在**：WinUI 3 的 `Page` / `Window` 必须有无参构造函数（XAML 激活），无法全量构造注入。

**`[规则]`**

- `[Inject]` 只用于**必须能无参构造**的类型：`Views/` 下的 `Page` / `Window`（XAML 激活）与由 XAML 直接实例化的 ViewModel。
- `Services/`、`ViewModels/`（非 XAML 实例化）与 `Core` 下的类型一律使用**构造函数注入**，不得再用 `[Inject]` 或 `InjectServiceLocator` 惰性解析；泛型基类（如 `BaseProcessManager<TProcessOptions>`）由派生类把依赖透传给基类构造函数。
- 构造注入的依赖保存为 `private readonly` 字段，命名为 `_camelCase`（如 `_logger`、`_localizer`、`_uiDispatcher`），不暴露为公开属性。
- `Models/` 下的展示模型同样禁止 `[Inject]`（`ModModel` 的 `[Inject] NotificationManager` 已在 Stage 1 移除，连同其唯一的消费者 `WithToggleModDelegate` / `ToggleModCommand` 死代码）。
- 不得通过 `InjectServiceLocator.Services` 在业务代码里手动取服务。

### 3.4 `[已完成]` 静态服务定位器 `Core/AppContext.cs` 的移除（Stage 1）

`Core/AppContext.cs` 曾是一个 43 行的静态服务定位器，**22 处调用，跨 19 个文件**（Core 18 处 + `App.xaml.cs` 4 处）。它是 R1–R4 之外最大的一处依赖倒置违规，也是 `Core` 无法脱离 Host 测试的根因（`JASM.Tests/TestAppContext.cs` 用 `[ModuleInitializer]` 伪造 `IHost` 就是为了绕开它）。

**现状**：`Core/AppContext.cs`、`JASM.Tests/TestAppContext.cs`、`Tools/JASM.Benchmark/BenchmarkAppContext.cs` 均已删除；`rg "AppContext\." src` 只剩 `System.AppContext.BaseDirectory` / `GetData`。`CoreServicesConstructionTests.CoreServices_CanBeConstructedWithoutHost` 是这条约束的回归守卫——它只用 `ILoggerFactory` 就 `new` 出全部 Core 服务。

四类改造方式（新增代码请照此选择）：

| 组 | 场景 | 采用的注入形式 |
| --- | --- | --- |
| **A** | 已注册进 DI 的服务 | 构造函数参数 `ILogger<T>`；若自身创建子对象（`GameService`、`SkinManagerService`）则收 `ILoggerFactory` |
| **B** | 由父对象 `new` 出来的实体 | 可选参数 `ILogger<T>? logger = null`，缺省回落到 `NullLogger<T>.Instance`；静态工厂（`SkinMod.CreateModAsync`）走可选 `ILoggerFactory?` |
| **C** | `static class`（`ArchiveExtractor`、`MapperHelpers`） | 可选参数 `ILogger? logger = null` + `logger?.Log*`，保持静态 API（规则 R7） |
| **D** | 组合根自身（`App`） | 持有 `IHost` 字段，从 `_host.Services` 解析 |

> `[规则]` 新增 Core 类型时**不得**引入任何静态可变的服务引用；需要日志就按 A/B/C 三选一。若某个类型实在拿不到 logger，宁可传 `null` 也不要回到定位器。

### 3.5 HTTP 与弹性管道

| 客户端 | 配置 |
| --- | --- |
| `IApiGameBananaClient`（命名客户端） | `SocketsHttpHandler { PooledConnectionLifetime = 10min, ConnectTimeout = 15s }` + `SetHandlerLifetime(Infinite)`（工厂默认 2 分钟会先回收处理器，使连接复用策略失效）+ `HttpLoggerHandler`；`AddResiliencePipeline`：`TokenBucketRateLimiter`（`TokenLimit=5`、`QueueLimit=20`、`TokensPerPeriod=1`（DEBUG）/`5`（RELEASE）、1s 补充）+ 线性重试（8 次，200ms 基数，抖动；仅重试异常，不重试 429/5xx 状态码） |
| 默认客户端 | `AddResilienceHandler("JasmDefaultHttpClient")`：指数退避重试 ×3（`HttpRetryStrategyOptions` 默认已覆盖 408/429/5xx） |

Serilog 侧对 `System.Net.Http.HttpClient` 单独设 `MinimumLevel.Override = Warning`，并过滤 `RateLimiterRejectedException`，避免限流噪声刷屏。

> 调试时偶见的 `System.IO.IOException in System.Net.Sockets.dll` 是**首次异常通知**：对端重置连接时 `SocketsHttpHandler` 先抛 `IOException` 再包装为 `HttpRequestException`，由重试兜底，不是未处理异常。

> `OnPipelineDisposed` 只在 `ServiceProvider` 被释放时触发；应用未释放 host，故该回调不会执行。

> `HealthCheckAsync` 与 `DownloadModAsync` 直接使用 `HttpClient`，**不经过**弹性管道（健康检查无需节流，下载重试会导致整包重传）。

---

## 4. Elevator 信任边界与命令协议

### 4.1 为什么需要它

游戏以**管理员权限**运行时，Windows 的 UIPI（User Interface Privilege Isolation）会阻止低完整性级别进程向其窗口注入按键。JASM 需要触发 3DMigoto 的 **F10 刷新**（让 mod 变更生效），因此必须有一个**提权进程**代为按键。六款受支持游戏（原神、星铁、鸣潮、绝区零、崩坏3、终末地）都有同样的问题。

`Elevator.exe` 就是这个代理：JASM 以普通权限运行，通过命名管道请求 Elevator 按键。

### 4.2 进程与信任边界

```
 普通权限                                  │ 高完整性（UAC 提权）
 ──────────────────────────────────────────┼──────────────────────────────
  JASM - Just Another Skin Manager.exe      │   Elevator.exe
    │  ElevatorService.StartElevator()      │     Program.Main(args)
    │  Process.Start{ Verb="runas",         │       arg[0] = 当前用户名
    │    WindowStyle=Hidden,                │       NamedPipeServerStream("MyPipess")
    │    ArgumentList={ Environment.UserName } }  └─ 循环读命令
    │                                        │
    └── NamedPipeClientStream("MyPipess") ──▶│  0 [进程名] → RefreshMods(processName)
                                             │   -1 → 退出
                                             │   -2 → 存活探测
```

| 边界 | 说明 |
| --- | --- |
| 启动方式 | `Process.Start` + `Verb = "runas"`（触发 UAC），`WindowStyle = Hidden`，唯一参数是**当前用户名** |
| 管道名 | `MyPipess`（`ElevatorService.ElevatorPipeName` / `Program.cs:59`） |
| 管道 ACL | `new NTAccount(userName).Translate(SecurityIdentifier)` → `PipeAccessRule(sid, FullControl, Allow)`；**只**给启动参数里那个用户的 SID（`Program.cs:48-55`） |
| 管道方向 | `PipeDirection.In`（服务端只读），`Message` 传输模式，最大实例数 1 |
| 消息方向 | **单向、无应答**。载荷是纯文本命令号，不接受任何路径/命令行参数 |

**这是本仓库安全敏感度最高的一段代码**。任何扩展都必须维持三条不变量：

1. **Elevator 不接受任何"执行任意东西"的输入**——只认三个固定命令号；`0` 后面允许跟一个**进程名**，但必须在 Elevator 内的固定白名单里（见 4.3），客户端无法传入任意字符串。
2. **管道 ACL 永远绑定启动时传入的用户 SID**，不做 `Everyone` / `Authenticated Users` 兜底。
3. **Elevator 不做文件 I/O、不做网络、不读配置**——它只会找窗口、按键。

### 4.3 命令协议

| 命令 | 语义 | Elevator 行为 | 应答 |
| --- | --- | --- | --- |
| `0` | 刷新 mod（兼容旧客户端，等价于 `0 GenshinImpact`） | 见下 | 无 |
| `0 <进程名>` | 刷新指定游戏的 mod | 白名单校验 → 找 `<进程名>` 进程 → `SetForegroundWindow` → `KeyDown(F10)` → 100ms → `KeyUp(F10)` → 100ms | 无 |
| `-1` | 退出 | `Environment.Exit(0)` | 无 |
| `-2` | 存活探测 | `break`（不做事，仅用于确认管道可写） | 无 |
| 其他 / 非白名单进程名 | — | `Console.Error.WriteLine("Unknown command: ...")`，继续循环 | 无 |

`0 <进程名>` 的进程名白名单是固定编译期常量（`Program.cs` 的 `AllowedProcessNames`，`OrdinalIgnoreCase`）：
`GenshinImpact`、`StarRail`、`Client-Win64-Shipping`、`ZenlessZoneZero`、`BH3`、`Endfield`。
客户端侧的进程名来自资产数据：`Assets\Games\<游戏>\game.json` 的 `GameProcessName`，由 `ElevatorService` 在发送前读取，因此新增游戏只需加数据，不需要改 Elevator。

`RefreshMods(processName)` 前置条件：**必须恰好有一个**同名进程；0 个或多个都会返回错误。鸣潮的 `Client-Win64-Shipping` 是通用 UE 进程名，这条「恰好一个」校验尤其重要。Elevator 使用 `H.InputSimulator` 合成按键，而非 `SendInput` P/Invoke。

**`[现状]` 客户端是「发射后不管」**：`ElevatorService.RefreshMods()`（`ElevatorService.cs`）在 `_elevatorProcess` 为空或已退出时**只记一条 `LogDebug` 并返回**，调用方无从得知刷新未发生；发送后固定 `Task.Delay(500)` 做去抖。若当前游戏的 `game.json` 缺少 `GameProcessName`，则记一条 `LogWarning` 并放弃发送。**9 处直接调用点**（另有 3 处 `ElevatorService` 内部自调用、1 处经 `ShellViewModel` 的间接入口，共 13 处）全部依赖这个语义。

### 4.4 退出码

| 退出码 | 含义 |
| --- | --- |
| `0` | 正常结束 |
| `1` | 未处理异常 |
| `2` | 参数非法（缺用户名） |

### 4.5 已知弱点与加固建议

| 弱点 | 证据 | 建议 |
| --- | --- | --- |
| 收到命令后打印 `GetImpersonationUserName()` 但**未与启动参数里的 `userName` 比对** | `Program.cs:72` | 两者不一致立即退出，防止管道被同机其他用户抢先连接 |
| 管道名固定 `MyPipess`，无随机后缀 | `Program.cs:59` | 由 JASM 生成随机管道名作为启动参数传入（需同步改协议） |
| 客户端在 Elevator 未运行时静默返回 | `ElevatorService.cs:126-130` | 至少上报一次可见状态，避免「以为刷新了实际没有」 |
| 启动失败只记录状态 | `ElevatorService.cs:42-59`（`Elevator.exe not found` → `InitializingFailed`） | 已足够；但 UI 需给出可操作提示（`SettingsViewModel.cs:424-483` 已有对话框） |

**`[规则]` 不要**把 Elevator 扩成通用命令通道（例如"提权删除文件""提权写注册表"）。需要提权的新需求应新开一个用途单一的 AOT 小程序，而不是扩大既有攻击面。

> **`[现状]` 多游戏刷新**（`0 <进程名>`）不违反上一条：它只是把「刷新」这一固定用途参数化，进程名在 Elevator 侧按编译期白名单校验，既不执行命令、也不接受路径，攻击面与单游戏版本等价。新增游戏只需在 `AllowedProcessNames` 里加一行 + 资产 `game.json` 填 `GameProcessName`。

---

## 5. 更新链路：三进程关系

### 5.1 发布产物布局

`Build/Release.py` 生成 `output/` 并打包成 `JASM_v{version}.7z`：

```
output/
├─ JASM/
│   ├─ JASM - Just Another Skin Manager.exe      ← 主程序（publish 输出）
│   ├─ Elevator.exe                              ← 由 Release.py 单独 publish 后 copy 进来
│   ├─ Assets/  logs/  ...
│   └─ JASM - Auto Updater_New/                  ← 更新器的"新版本"暂存目录
│       └─ JASM - Auto Updater.exe
├─ README.txt
└─ CHANGELOG.txt
```

- Elevator 构建开关：`Release.py:22` `ExcludeElevator = "ExcludeElevator" in sys.argv`；构建命令 `dotnet publish src/Elevator/Elevator.csproj /p:PublishProfile=FolderProfile.pubxml -c Release`（`:46-52`），产物 `src/Elevator/bin/Release/Publish/Elevator.exe`（`:9`）在 `:80-84` 复制。
- **`[现状]` 不一致**：`.github/workflows/dotnet-desktop.yml:44` 与 `dotnet-desktop-self-contained.yml` 都传 `ExcludeElevator`，导致 **CI 产物没有 `Elevator.exe`**，而本地 `python Build/Release.py` 默认包含它。缺失时 `ElevatorService.Initialize()` 会把状态置为 `InitializingFailed`，9 处直接 `RefreshGenshinMods()` 调用点全部失效（游戏运行中的 mod 同步静默失败）。
- **`[目标]`**：CI 与本地一致，产物必须含 `Elevator.exe`；`JASM.AutoUpdater/MainPageVM.cs:365` 的 `doNotDeleteFiles` 已把 `Elevator.exe` 列为保留文件，说明这是设计意图。

### 5.2 自更新时序

```
①  UpdateChecker.CheckForUpdateAsync()                    UpdateChecker.cs:134
       GET https://api.github.com/repos/Jorixon/JASM/releases?per_page=2
       过滤 PreRelease → 与 CurrentVersion 比较

②  AutoUpdaterService.UpdateAutoUpdater()                 发现新版本后
       把 JASM - Auto Updater_New/ 的内容替换 JASM - Auto Updater/
       （保留 Elevator.exe / WebView2 用户数据 / logs）
       整个替换过程持有 AppLifecycleState 临界区，关闭流程会等它完成（上限 10s）

③  AutoUpdaterService.StartSelfUpdateProcess()            AutoUpdaterService.cs:86
       Process.GetProcessesByName("JASM - Auto Updater.exe") 已存在 → JasmError.Conflict
       Process.Start{ FileName = "JASM - Auto Updater/JASM - Auto Updater.exe",
                      Arguments = 当前版本号, UseShellExecute = true }
       返回 Success，不自己 Exit：退出由 SettingsViewModel.UpdateJasmAsync()
       → LifeCycleService.ShutdownAsync() 统一触发

④  JASM - Auto Updater.exe <当前版本>                     App.xaml.cs:66-68
       Environment.GetCommandLineArgs()[1] → new MainPage(version)
       下载 7z → 解压覆盖 → 跳过 Elevator.exe 等保留文件

⑤  重启主程序                                             MainPageVM.cs:505
       Process.Start("JASM - Just Another Skin Manager.exe")
```

**主程序退出协调**：`Core/Services/AppLifecycle/AppLifecycleState` 是唯一的关闭状态源，阶段单向推进 `Running → ShuttingDown → Completed`（清理不可逆，不允许回退），`TryEnterShutdown()` 用 `Interlocked.CompareExchange` 保证只有第一个调用者拿到关闭权。

- 不可中断的操作（替换自动更新器）用 `EnterCriticalSection()` 持有临界区；`LifeCycleService.ShutdownAsync()` 通过 `WaitForCriticalSectionsAsync()` 等它退出（上限 10s）再开始清理，取代了原先 `App.OverrideShutdown` + 100ms 轮询。
- 清理只执行一次：`LifeCycleService.CleanupAsync()` 在锁内缓存同一个 `Task`，重启回退路径重复调用不会跑第二遍。
- **所有退出都走 `LifeCycleService`**：`ShutdownAsync()`（清理后退出，唯一入口）、`ExitWithoutCleanup()`（让位给已运行实例 / `--help`，不删共享临时目录）。两者都幂等，看门狗 30s 后 `Environment.Exit(1)` 兜底。只有两个例外：`App_UnhandledException` 连开 4 个错误窗口后的 `Environment.Exit(1)`（此时进程状态已不可信），以及独立进程 `JASM - Auto Updater.exe` 自己的 `Application.Current.Exit()`。`App` 上不再有任何关闭标志。

**`[规则]`** 更新器**不得**修改 `Elevator.exe`（它由 `Release.py` 单独产出，与主程序版本号无关），也不得删除 `logs/` 与 WebView2 用户数据目录。

### 5.3 三进程职责划分

| 进程 | 权限 | 生命周期 | 谁启动 |
| --- | --- | --- | --- |
| 主程序 | 普通用户 | 用户会话 | 用户 / 更新器 |
| `Elevator.exe` | **管理员** | 随主程序窗口关闭而终止（`MainWindow.Closed` 时 kill） | 主程序 `Process.Start{ Verb="runas" }` |
| `JASM - Auto Updater.exe` | 普通用户 | 独立窗口，更新完成后自退 | 主程序 `Process.Start` |

三者之间**没有共享内存、没有 COM、没有引用**，只通过「命名管道 / 命令行参数 / 文件系统」交互。这是刻意设计：任何一个进程崩溃都不应带走另一个。

---

## 6. 配置与设置存储清单

### 6.1 总表

| # | 存储 | 位置 | 读写方 | 作用域 | 格式 |
| --- | --- | --- | --- | --- | --- |
| 1 | `appsettings.json` | 程序目录（`CopyToOutputDirectory=Always`） | Serilog（`ReadFrom.Configuration`）+ `IOptions<JasmHttpOptions>` | 进程 | JSON，`Serilog:MinimumLevel` + `Jasm:Http` |
| 2 | `LocalAppSettings[_Debug].json` | `%LocalAppData%\JASM\` | `LocalSettingsService` | 应用（跨游戏） | `Dictionary<string,string>` |
| 3 | `LocalSettings.json` | `%LocalAppData%\JASM\ApplicationData_<Game>[_Debug]\` | `LocalSettingsService` | 游戏 | `Dictionary<string,string>` |
| 4 | `game.json` | `%LocalAppData%\JASM\` | `SelectedGameService` | 应用 | `SelectedGameModel` |
| 5 | `GameService.json` | `ApplicationData_<Game>[_Debug]\` | `GameSettingsManager` | 游戏 | `GameServiceRoot`（自定义角色/覆盖图） |
| 6 | `Presets\` | `ApplicationData_<Game>[_Debug]\` | `ModPresetService` | 游戏 | 每预设一个 JSON |
| 7 | `ModDownloads\` | `ApplicationData_<Game>[_Debug]\` | `ModArchiveRepository` | 游戏 | 压缩包 |
| 8 | `commands.json` | `ApplicationData_<Game>[_Debug]\` | `CommandService` | 游戏 | JSON |
| 9 | `.JASM_ModConfig.json` | 每个 mod 文件夹内 | `SkinMod` / `SkinModSettingsManager` | mod | JSON |
| 10 | `d3dx_user.ini` | 3DMigoto 根目录 | `UserPreferencesService` / `SkinManagerService` | 3DMigoto | INI（**外部程序也读写**） |
| 11 | `logs\log.txt` | 程序目录 | Serilog `WriteTo.File` | 进程 | 文本 |

常量来源：`Core/Helpers/Constants.cs:10,13`（`.JASM_ModConfig.json`、`d3dx_user.ini`）、`Core/Services/LocalSettingsService.cs:9-11`、`Services/AppManagement/SelectedGameService.cs:17,22`、`GamesService/GameSettingsManager.cs:23`。

### 6.2 `appsettings.json`

```json
{
  "Serilog": {
    "MinimumLevel": {
      "Default": "Information",
      "Override": { "Microsoft": "Warning" }
    }
  },
  "Jasm": {
    "Http": { "MaxRetryAttempts": 3, "RetryDelayMilliseconds": 500 }
  }
}
```

**`[已完成]`（T3.1–T3.3）**

| 改动 | 位置 |
| --- | --- |
| 删除死注册 `services.Configure<LocalSettingsOptions>(...)` 与 `LocalSettingsOptions.cs` | `App.xaml.cs`、`Models/Options/` |
| `Models/Options/OptionsBase.cs` 里那个与 `Microsoft.Extensions.Options.IOptions<T>` **同名**的自定义 `interface IOptions` 重命名为 `ISettingsModel` | `Models/Options/ISettingsModel.cs` |
| `appsettings.json` 新增真实配置节 `Jasm:Http` | `appsettings.json` |
| `AddOptions<JasmHttpOptions>().Bind(...).ValidateDataAnnotations().ValidateOnStart()`，并在 `_host.Build()` 后**主动读取一次** `IOptions<JasmHttpOptions>.Value` 触发校验 | `App.xaml.cs:281-292` |
| 默认 `HttpClient` 的重试次数与延迟不再硬编码，改从 `IOptions<JasmHttpOptions>` 读取 | `App.xaml.cs:227-245` |

> `_host.Start()` 从未被调用，而 `ValidateOnStart()` 的校验器只在 Host 启动时执行。所以组合根在 `Build()` 之后显式读取一次 options，把“配置写错”变成启动即失败，而不是第一次 HTTP 请求时才报。

`Serilog:MinimumLevel` 从字符串升级为对象形式，新增 `Override.Microsoft = Warning`，以过滤 `Microsoft.Extensions.*` 的框架日志。

### 6.3 三层作用域与 `#if DEBUG` 隔离

```
应用作用域（跨游戏共享）
  %LocalAppData%\JASM\LocalAppSettings.json          ← Debug: LocalAppSettings_Debug.json
  %LocalAppData%\JASM\game.json

游戏作用域（按选中游戏切换）
  %LocalAppData%\JASM\ApplicationData_Genshin[_Debug]\
      LocalSettings.json   GameService.json   commands.json
      Presets\   ModDownloads\   CustomImages\

mod 作用域
  <mod 目录>\.JASM_ModConfig.json

3DMigoto 作用域（外部程序共同拥有）
  <3DMigoto 根>\d3dx_user.ini
```

- 游戏名来自 `SelectedGameService`：`Genshin` / `Honkai` / `WuWa` / `ZZZ` / `Honkai3` / `Endfield`；文件夹名为 `ApplicationData_<Game>`，切换时调用 `ILocalSettingsService.SetApplicationDataFolderName`。合法取值由 `SupportedGames` 枚举唯一决定（`SelectedGameService` 与 `SettingsViewModel.Games` 都是枚举驱动，`IsValidGame` 走 `Enum.TryParse` + `Enum.IsDefined`），**枚举名即持久化键与资产目录名**，新增游戏时必须同时满足：枚举项、`Assets\Games\<枚举名>` 目录、`game.json` 的 `GameShortName` 与枚举名一致。
- 首次启动会把旧的无后缀 `ApplicationData` 迁移为 `ApplicationData_Genshin`（`SelectedGameService.cs:57-61`）。
- `#if DEBUG` 只影响**应用作用域文件名**与**游戏作用域文件夹名**，因此 Debug 与 Release 构建的配置互不干扰。这个开关现在**只存在于组合根**：`App.xaml.cs:98-106` 把 `_Debug` 作为 `LocalSettingsServiceOptions.FolderSuffix` 传入，`LocalSettingsService` 内部不再有任何编译期分支。

### 6.4 设置存储的处置记录（Stage 3）

| 原问题 | 处置 |
| --- | --- |
| `LocalSettingsService` 绕过已注册的 `IFileService`，直接用 `Directory.CreateDirectory` / `File.Create` | **已修**：`FileService.Read` 对缺失文件返回 `new T()`、`FileService.Save` 内部已建目录，因此这两次 `File.Create(...).Dispose()` 是多余的，直接删除 |
| `#if DEBUG` 路径拼接散落在构造函数里，难以测试 | **已修**：改为 `LocalSettingsServiceOptions.FolderSuffix`，`#if DEBUG` 收敛到组合根 |
| `LocalSettingsService` 位于 WinUI 项目，`JASM.Tests` 无法引用，因此**无法测试** | **已修**：整体下沉到 `Core/Services/`，并由 `Core/Contracts/Services/ILocalSettingsService.cs` 暴露契约 |
| 设置类无校验（`ValidateDataAnnotations` / `ValidateOnStart` 均未使用） | **已修**：`JasmHttpOptions` 接入完整校验链，启动即校验 |
| 五套并行的配置存储（见 6.1 的 #2/#3/#5/#9/#10），无统一抽象 | **未处理**：收敛它们需要领域建模（每种存储的键空间/生命周期不同），收益低于风险，明确不做 |

覆盖 `LocalSettingsService` 的测试见 `JASM.Tests/LocalSettingsServiceTests.cs`（12 个用例，使用临时目录，绝不触碰真实用户目录）。

### 6.5 时间：`TimeProvider` 约定（Stage 4 / T4.1）

`TimeProvider` 在组合根注册为单例（`App.xaml.cs:93`），规则按**文件所在目录**划分：

| 目录 | 规则 |
| --- | --- |
| `Core/Services/**`、`Core/Entities/**` 的服务类 | **必须**通过构造参数拿 `TimeProvider`，禁止 `DateTime.Now` / `DateTime.UtcNow` / `Task.Delay(ms)` |
| `**/Models/**`、`**/JsonModels/**` 的 DTO | 允许保留 `DateTime.Now` 作为属性初始值；调用方（服务）总是会覆盖它 |

已迁移的服务：`ApiGameBananaClient`（3 处 `Task.Delay` + 1 处日志时间戳）、`ApiGameBananaCache` / `CacheEntry`（过期判定改为 `DateTimeOffset` + 注入时钟）、`GameBananaCoreService`、`SkinModSettingsManager`、`ModPresetService`、`SkinManagerService`（导出目录名 + Debug 重复 ID 检查的轮询间隔）。

```csharp
// Core：默认值让老调用点无需改动，DI 会注入已注册的实例
public SkinManagerService(IGameService gameService, ModCrawlerService modCrawlerService,
    ILoggerFactory loggerFactory, TimeProvider? timeProvider = null)
{
    _timeProvider = timeProvider ?? TimeProvider.System;
}
```

验证方式：`JASM.Tests/CacheExpirationTests.cs` 用一个 15 行的 `ManualTimeProvider`（只覆写 `GetUtcNow()`）推进时钟，**不 sleep** 就断言了缓存命中与过期。`Core` 通过 `InternalsVisibleTo` 向 `JASM.Tests` 暴露 `internal` 的缓存类型。

### 6.6 缓存：现存的三个缓存与它们的失效路径（Stage 4 / T4.2–T4.4）

`[结论]` 项目**已有**三层缓存，Stage 4 曾计划的「新增 mod 扫描缓存 + `IMemoryCache`」经核实**前提不成立**，故未实施。下表是现存缓存与它们各自的失效来源，新增代码请复用，不要再叠一层。

| 缓存 | 位置 | 失效来源 |
| --- | --- | --- |
| GameBanana API 响应（10 分钟 TTL） | `ApiGameBananaCache`（`ConcurrentDictionary` + 注入 `TimeProvider`） | TTL 到期；`ClearExpiredEntries()` 在每次 `Get`/`Set` 前顺带清理 |
| mod 索引（目录 → mod 条目） | `CharacterModList._mods`（`List<CharacterSkinEntry>` + `Lock`） | ① 每角色两个 `FileSystemWatcher`：`_watcher`（增/删/改名）、`_selfWatcher`（角色文件夹本身被建/删）；② `SkinManagerService.RefreshModsAsync()` 无条件与磁盘对账 |
| 单个 mod 的元数据 | `SkinModSettingsManager._settings`（`mod.json` 反序列化结果） | `SkinMod.ClearCache()` → `Settings.ClearSettings()`，由 `RefreshModsAsync()` 对每个已跟踪 mod 调用；`FileSystemWatcher` 新建的 mod 走 `SkinMod.CreateModAsync` 全新解析 |

失效入口的完整闭环：

| 场景 | 由谁处理 |
| --- | --- |
| 用户在资源管理器里增删 mod 文件夹 | ① 两个 `FileSystemWatcher` → `TrackMod` / `UnTrackMod` → `ModsChanged` 事件 → `ModGridVM` 排队刷新 |
| 用户点刷新 / 切换角色页 | ② `ModGridVM.InitModsAsync` → `RefreshModsAsync(character)` |
| 用户点 Settings 里的 **Refresh Mods** | ② `SettingsViewModel.RefreshModsAsync` → `RefreshModsAsync()`（全角色，非破坏性） |
| 用户点 Settings 里的 Reorganize Mods | 先移动文件夹，再 `RefreshModsAsync()` |
| 修改 mods 根目录 / GIMI 根目录 | `SettingsViewModel.SaveSettings` → `RestartAppAsync()`，**进程重启**，不存在陈旧缓存 |
| 切换游戏 | `SelectedGameService.SetSelectedGame` 后同样要求重启 |

**为什么没有引入 `IMemoryCache`**：现存 `ApiGameBananaCache` 只有约 100 行、已被 `CacheExpirationTests` 覆盖、且过期判定直接吃注入的 `TimeProvider`。换成 `IMemoryCache` 需要新增一个包、把时钟换成 `MemoryCacheOptions.Clock`（`ISystemClock`，在 .NET 8+ 已被标记为过时），并失去 `GetAll<T>` —— 净收益为负。**如果将来确实需要内存压力驱逐或 `GetOrCreateAsync` 防击穿，再引入；引入时把 `TimeProvider` 适配成 `ISystemClock` 并保留现有测试。**

**为什么没有引入 `IModCacheInvalidator`**：`RefreshModsAsync()` 本身就是「无条件丢弃内存索引并从磁盘重建」，任何额外的 `InvalidateAll()` 都只是它的同义词。加一个只有 `InvalidateAll()` 的接口属于投机性抽象，与 Stage 3 删除 `LocalSettingsOptions` 的判据一致。

## 7. 游戏自动发现（Game Discovery）

首次启动页与设置页都能「自动检测」当前游戏的安装目录与 3Dmigoto 导入器目录。整条链路**只读**：不写注册表、不改 `game.json`、不自动保存设置，探测失败时手动选择路径的旧流程完全不变。

### 7.1 数据流

```
GameInfo.GameDiscovery（来自 game.json）
        │
        ├─ ConfiguredPathInstallationSource  （已保存的导入器根，权重 1000）
        ├─ RegistryInstallationSource        （卸载项 + 显式键值，权重 300）
        ├─ LauncherConfigInstallationSource  （HoYoPlay gamedata.dat / Kuro kr_starter_game.json，权重 280）
        ├─ LauncherLibraryInstallationSource （Steam 库（含 AppID）/ Epic 清单，权重 250）
        └─ KnownFolderInstallationSource     （常见目录 + HoYoPlay/GRYPHLINK games + XXMI Launcher，权重 100）
                        │
                        ▼
        GameInstallationProbe：有界深度找 exe / 导入器根 / Mods
                        ▼
        GameDiscoveryService：校验 → 打分 → 去重 → 合并 → 单条 GameDiscoveryResult
```

打分 = 来源权重 + 命中导入器 50 + 命中 `Mods` 25 − 安装路径深度；同分时取路径更短者。单次探测上限 20 秒（`GameDiscoveryService.DiscoveryTimeout`），并在 `SemaphoreSlim(1,1)` 下串行执行，避免多个页面同时扫描磁盘。

### 7.2 `game.json` 的 `GameDiscovery` 节点

节点可选，缺省时 `GameDiscoveryOptions.Create` 用既有字段推导默认值（`GameProcessName` → 可执行文件名，`GameName` / `GameShortName` → 安装目录名与卸载项匹配片段，`GameModelImporter*` → 导入器目录与可执行文件名）。**新增游戏只需补数据，不需要改代码。**

| 字段 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| `ExecutableNames` | `string[]` | `["<GameProcessName>.exe"]` | 用于确认安装根目录（如原神同时列 `GenshinImpact.exe` 与 `YuanShen.exe`） |
| `InstallFolderNames` | `string[]` | `[GameName, GameShortName]` | 安装目录可能的文件夹名；应包含启动器的真实目录名（如 `Genshin Impact Game`、`Star Rail Games`、`EndField Game`） |
| `ImporterFolderNames` | `string[]` | `[GameModelImporterShortName, GameModelImporterName]` | 导入器目录可能的文件夹名（如 `GIMI`、`SRMI`） |
| `ModsFolderName` | `string` | `Mods` | 导入器根下的模组目录名 |
| `ExecutableSearchDepth` | `int` | `4` | 安装根下查找 exe 的最大深度，钳制在 1–12 |
| `SteamAppIds` | `int[]` | 空 | Steam AppID，直接读 `steamapps/appmanifest_<id>.acf` 的 `installdir` 定位安装目录（只保留正数） |
| `UninstallDisplayNamePatterns` | `string[]` | `[GameName, GameShortName]` | 注册表卸载项 `DisplayName` 的匹配片段（子串、忽略大小写） |
| `RegistryValues` | `object[]` | 空 | 显式键值补充，元素为 `{ Hive: "HKCU"\|"HKLM", Key, Value }` |

注意事项：

- `Client-Win64-Shipping.exe` 这类通用 UE 可执行文件名必须配合 `InstallFolderNames` 使用，否则会误判其它 UE 游戏（`WuWa` 因此把 `ExecutableSearchDepth` 单独设为 6）。
- 目录遍历跳过重解析点（联接点/符号链接），并受 `GameInstallationProbe.DefaultDirectoryBudget`（2000 个目录）限制，避免误指向磁盘根时长时间扫描。
- 注册表读取封装在 `IRegistryReader` 后面，只吞掉 `SecurityException` / `UnauthorizedAccessException` 等可预期异常；`Microsoft.Win32.Registry` 随 `net11.0` 引用包提供，**没有**新增 NuGet 包。
- `LauncherConfigInstallationSource` 只读取 `%APPDATA%\Cognosphere\HYP\**\gamedata.dat` 与 `%APPDATA%\KRLauncher\**\kr_starter_game.json` 中白名单属性（`installPath` / `persistentInstallPath` / `path` / `gamePath`），遍历深度 4、目录预算 500；文件残留的失效路径会被后续可执行文件校验丢弃。
- 探测结果只填空字段；已有路径时先弹确认对话框，确认后才覆盖，且**不会**自动保存（仍需用户点「更新」）。

---

## 附录 A：包管理与版本策略

**`[现状]`**：已引入中央包管理（CPM）。仓库根目录的 `Directory.Packages.props` 收录 **47 条 `PackageVersion`**，9 个项目共 **55 处 `PackageReference`（全部无 `Version` 属性）**。已核实：**无版本冲突、无过期包**（`--include-transitive` 下 134 个包 ID 全部只有一个版本；`--outdated` 9 个项目均无更新）。

| 事项 | 说明 |
| --- | --- |
| `ManagePackageVersionsCentrally=true` | 版本只在仓库根的 `Directory.Packages.props` 出现 |
| `CentralPackageTransitivePinningEnabled=true` | 统一传递依赖版本 |
| **必须显式 pin** `Polly.Extensions` / `Polly.RateLimiting` = `8.9.1` | `Microsoft.Extensions.Resilience 11.0.1` 要求 `8.4.2`，此处主动抬升；删掉显式引用会**静默降级** |
| `Microsoft.Windows.SDK.BuildTools` 统一为 `10.0.28000.2957` | WinUI 传递依赖是 `10.0.26100.4654`，唯一真实漂移 |
| 传递 pin：`Microsoft.Extensions.Logging` / `.DependencyInjection` / `.DependencyModel` = `11.0.0` | 这三个包没有顶层引用，`CentralPackageTransitivePinningEnabled` 无法自动抬升：`BenchmarkDotNet → Microsoft.Diagnostics.NETCore.Client` 会落回 `6.0.0`，`Microsoft.Testing.Extensions.CodeCoverage` 会落回 `10.0.10`。显式 pin 后全仓只剩 `11.0.0`（`Label="Transitive pins"`） |
| 已删除的冗余包（Stage 1） | `Core.csproj` 的 `Microsoft.Extensions.DependencyInjection`（随 `AppContext.cs` 一起移除，`Core` 仅剩 `FuzzySharp` / `Polly` / `Polly.RateLimiting` / `SharpCompress`）；待评估：`WinUI.csproj` 的 `Microsoft.Extensions.Http`（经 Resilience 传递） |
| 新增包（Stage 3） | `Microsoft.Extensions.Options.DataAnnotations` `11.0.0`（`WinUI`）——`ValidateDataAnnotations()` 的所在程序集，`Microsoft.Extensions.Hosting` 不传递它 |
| 已确认**不可**删除 | `CommunityToolkit.WinUI.Controls.Primitives`（`SwitchPresenter` 用于 5 个 XAML）、`CommunityToolkit.WinUI.Controls.Sizers`（`GridSplitter` 用于 `GbModPageWindow.xaml:225`、`ModUpdateAvailableWindow.xaml:246`）、`Serilog.Expressions`（`ExpressionTemplate`）、`CommunityToolkit.WinUI.UI.Controls.DataGrid`（53 处使用） |

**新增包的流程**：先在 `Directory.Packages.props` 加版本 → 再在目标 csproj 加无 `Version` 的 `PackageReference` → 运行 `dotnet list src/JASM.ModManager.sln package --include-transitive` 确认每个包只有一个版本。

## 附录 B：构建、测试与发布

```powershell
# 构建（必须带 Platform，否则 WinUI 项目报错）
dotnet build src\JASM.ModManager.sln -c Debug -p:Platform=x64

# 测试（xunit.v3 + Microsoft.Testing.Platform）
dotnet test src\JASM.ModManager.sln

# 包一致性检查
dotnet list src\JASM.ModManager.sln package --include-transitive

# 发布（产出 output\ 与 JASM_v{version}.7z，默认包含 Elevator.exe）
python Build\Release.py                 # 框架依赖
python Build\Release.py SelfContained   # 自包含（不构建 AutoUpdater）
```

`Build/Release.py` 可以直接在本机跑：`7z` 先在 `PATH` 里找，找不到再查 `C:\Program Files\7-Zip\7z.exe`（官方安装包不加 `PATH`）。完全没有 `7z` 时，它会在把产物铺到 `output\` 之后正常退出（压缩与 `GITHUB_ENV` 导出只发生在 CI）。`output\` 与根目录的 `JASM_v*.7z` / `SelfContained_JASM_v*.7z` 已加入 `.gitignore`，不要提交。

> `dotnet publish` 和 `copytree(dirs_exist_ok=True)` 都不清理目标目录。交替跑两个 pubxml 会叠加文件，
> 想得到可信的文件数就先删 `bin\Release\Publish\` 与 `output\`。

**发布配置现状**：`PublishProfile` 已统一指向实际存在的 `FolderProfile.pubxml`，4 个 pubxml 的 `TargetFramework` 均已对齐 `net11.0-windows10.0.22621.0`（`Elevator` 为 `10.0.19041.0`）。

## 附录 C：术语

| 术语 | 含义 |
| --- | --- |
| 3DMigoto | 游戏内 mod 注入器；`d3dx_user.ini` 是其变量存储，**F10** 触发重载 |
| `IModdableObject` | 可挂载 mod 的对象抽象（角色 / NPC / 武器…） |
| `InternalName` | 对象在 3DMigoto 与 mod 目录名中的稳定标识 |
| Elevator | 提权代理进程，见第 4 章 |
| 组合根 | 唯一创建并配置 `IServiceProvider` 的位置（`App.xaml.cs`） |
