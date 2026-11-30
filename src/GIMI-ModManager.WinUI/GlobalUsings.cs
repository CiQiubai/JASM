// Mirrors GIMI-ModManager.Core/GlobalUsings.cs: the game-metadata contract vocabulary is used
// throughout the WinUI layer and lives in Contracts.Entities. See docs/architecture.md §2 (R1).
global using GIMI_ModManager.Core.Contracts.Entities;

// ILocalSettingsService / SettingScope moved to Core so the settings store is testable without a
// host. Importing the namespace globally keeps the ~20 consumers from needing an extra using.
global using GIMI_ModManager.Core.Contracts.Services;
