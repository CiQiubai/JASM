# Contributing Code Changes

Contributions are appreciated. As a mostly single developer of this project there are too many things that I'd like to do. But I don't have time to implement/fix everything and burnout is a thing. There is a lot of code, some good some bad. Newer code is generally of a better quality.

### For smaller Issues and Features

Generally for smaller stuff it is fine to create a PR with the changes.

### For lager Issues and Features

Its preferable to create either an Issue, discussion item or draft PR. This is because it is usually better to discuss these before creating a large PR with many changes. Is is also easier for me as a the code owner to be able to groom larger changes.

### Architecture Rules

Before adding or moving code, read [docs/architecture.md](docs/architecture.md). It describes the layering, the allowed dependency directions and the composition root.

The dependency rules are numbered `R1`–`R7` there. `R1`–`R4` are enforced by `JASM.Tests/CoreLayeringTests` (NetArchTest) and `R6` by `JASM.Tests/WinUiLayeringTests` (source-text scan, because `JASM.Tests` does not reference the WinUI project); `R5` and `R7` are review-only:

- **R1** – `Core.Contracts` must not reference `Core.Services`, `Core.GamesService` or `Core.Helpers`.
- **R2** – `Core.Entities` must not reference `Core.GamesService` or `Core.Services`.
- **R3** – `Core.Helpers` must not reference `Core.Entities`.
- **R4** – `GIMI-ModManager.Core` must not reference WinUI, the Windows SDK or `Microsoft.Extensions.Hosting`.
- **R5** – WinUI `ViewModels` must not reference `Views`; navigate through `INavigationService`.
- **R6** – WinUI `Validators` must not reference `ViewModels` (validate against `IPathValidatable` instead of `PathPicker`), and `Services/ModHandling` must not reference `Views`/`ViewModels`. Windows are created through the factory interfaces (`IModInstallerWindowFactory`, `IGbModPageWindowFactory`) whose implementations live in `Views/`; `Models/CloseRequestedArgs.cs` is the shared result type. `Models` may not reference `Services` either – the only exception is `Services.Notifications`, whose types are the models' own serialized payload. Use `Models/PlaceholderImage.Uri` rather than `ImageHandlerService.StaticPlaceholderImageUri`. The remaining `Services` files that reference `Views`/`ViewModels` are a whitelist in `WinUiLayeringTests.AcceptedExceptions` – do not extend it without a reason in `docs/architecture.md` §1.5.
- **R7** – No project may reference `Elevator` or `JASM.AutoUpdater`; they are separate processes started with `Process.Start`.

When a layering test fails, the assertion message names the rule and points at the section of `docs/architecture.md` that explains it. Fix the `using` directive, not the test.

Three more conventions from the same document:

- Services, ViewModels and `Core` types use constructor injection. `[Inject]` is reserved for `Views/` (and `MainWindow`) because XAML requires a parameterless constructor.
- There is **no static service locator**. Never read services from a static field, ambient container or `InjectServiceLocator` in business code; take them as constructor parameters instead. `GIMI-ModManager.Core` must stay constructible without an `IHost` – `JASM.Tests/CoreServicesConstructionTests` is the regression guard.
- `App.xaml.cs` is the only place that builds the service container. Register new `Core` services in its `// Core Services` block.

Shared vocabulary (`InternalName`, `INameable`, `IModdableObject`, `ICategory`) lives in `Core/Contracts/Entities` and is imported globally through a `GlobalUsings.cs` in each consuming project. Add to that file rather than repeating the `using` in every file.

### Deleting Files

Delete files for real (git `rm` / your IDE's delete). Never "delete" a file by emptying it in an editor: that leaves a zero-byte file behind which still compiles as an empty translation unit, and a zero-byte `Directory.Packages.props` anywhere under `src/` silently disables central package management for every project below it. The symptom is a wave of `CS0234`/`NU1015` errors in files you never touched. If that happens, run:

```powershell
Get-ChildItem -Recurse -File -Include *.cs,*.xaml,*.json,*.props -Path .\src |
  Where-Object { $_.Length -eq 0 -and $_.FullName -notmatch '\\(obj|bin)\\' } |
  Select-Object -ExpandProperty FullName
```

An emptied file can come back: if the buffer is still open in an editor, reloading the workspace flushes the empty content to disk again. Close the tab, delete the file with `git rm`, and re-run the scan to confirm it stays gone.

### Settings and Configuration

- Runtime configuration comes from `appsettings.json` through `Microsoft.Extensions.Options`. Bind it with `services.AddOptions<T>().Bind(configuration.GetSection(...)).ValidateDataAnnotations().ValidateOnStart()`, then consume `IOptions<T>`. `JasmHttpOptions` is the reference implementation.
- Do not read `IConfiguration` directly and do not hard-code tunables that belong in `appsettings.json`.
- The user settings store (`ILocalSettingsService`) lives in `Core/Contracts/Services` with its implementation in `Core/Services`. Anything that touches the file system goes through `IFileService`; a `Core` service must never call `File.*` or `Directory.*` directly, because that makes it untestable from `JASM.Tests`.
- Build-specific behaviour (for example the `_Debug` settings-folder suffix) belongs in the composition root as an option value, not as `#if DEBUG` inside a service.
- The interface in `WinUI/Models/Options/ISettingsModel.cs` is JASM's own settings marker. Do not name it `IOptions` – it collides with `Microsoft.Extensions.Options.IOptions<T>`.

### Time

`TimeProvider` is registered as a singleton. Services under `Core/Services` and `Core/Entities` must take it as a constructor parameter instead of calling `DateTime.Now`, `DateTime.UtcNow` or `Task.Delay(milliseconds)`; use `timeProvider.GetLocalNow()`, `timeProvider.GetUtcNow()` and `Task.Delay(delay, timeProvider, ct)`. DTOs under `*/Models` and `*/JsonModels` may keep `DateTime.Now` as a property initial value, because the owning service always overwrites it.

This is what makes time-dependent behaviour testable without sleeping – see `JASM.Tests/CacheExpirationTests.cs` for the fake-clock pattern.

### Caching

JASM already has three caches; reuse them instead of adding a fourth (see `docs/architecture.md` section 6.6):

| What | Where | How it is invalidated |
| --- | --- | --- |
| GameBanana API responses | `ApiGameBananaCache` | TTL, clock from `TimeProvider` |
| The mod index (folder → mod entry) | `CharacterModList._mods` | Per-character `FileSystemWatcher` plus `RefreshModsAsync()` |
| One mod's `mod.json` | `SkinModSettingsManager._settings` | `SkinMod.ClearCache()`, called by `RefreshModsAsync()` |

If you need to pick up external changes, call `ISkinManagerService.RefreshModsAsync()` – it already discards the in-memory index and rebuilds it from disk, so an extra `InvalidateAll()`-style abstraction would only be a synonym. Changing the mods root folder or switching games restarts the process, so there is nothing to invalidate there.

### Package Versions

Package versions are centralised in [Directory.Packages.props](Directory.Packages.props) at the repository root. To add a package:

1. Add `<PackageVersion Include="..." Version="..." />` to `Directory.Packages.props`.
2. Add a **version-less** `<PackageReference Include="..." />` to the project file.
3. Run `dotnet list src\GIMI-ModManager.sln package --include-transitive` and confirm each package resolves to a single version.

Never add a `Version` attribute to a `PackageReference` – it is an error under central package management. Transitive pins that intentionally lift a lower requirement (for example `Polly.*`) carry an inline comment explaining why they must stay.

### Pull Request Process

This repo always squash and merge commits. Therefore, intermediary commits aren't that important. [Release please](https://github.com/googleapis/release-please-action) is used to automate releases and changelog. Also see [Conventional commits](https://www.conventionalcommits.org/en/v1.0.0/)

1. Do test things locally first
2. Create PR, add relevant description.
3. Make sure github tests succeed (some may have to be manually run by code owners)
4. Code owners will do a code review.
5. Depending on whether the commits use convention commits format, the code owner may modify the commit header and body when merging the PR. Alternatively you can write the changelog entries in the PR description or title.
