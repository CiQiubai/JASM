// 与 GIMI-ModManager.Core/GlobalUsings.cs 保持一致：游戏元数据契约词汇在整个 WinUI 层中
// 广泛使用，它们位于 Contracts.Entities。参见 docs/architecture.md §2（R1）。
global using GIMI_ModManager.Core.Contracts.Entities;

// ILocalSettingsService / SettingScope 已移动到 Core，以便设置存储在无需宿主的情况下
// 也能测试。全局导入该命名空间可避免约 20 个使用方额外添加 using。
global using GIMI_ModManager.Core.Contracts.Services;
