using JASM.ModManager.Core.Contracts.Results;
using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Entities.Mods.Contract;
using JASM.ModManager.WinUI.Models;
using Microsoft.Extensions.Logging;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>按键切换服务：读取与保存模组的热键切换（KeySwap）配置。</summary>
public class KeySwapService
{
    private readonly ILogger<KeySwapService> _logger;
    private readonly ISkinManagerService _skinManagerService;
    private readonly Notifications.NotificationManager _notificationManager;

    /// <summary>创建按键切换服务。</summary>
    /// <param name="skinManagerService">模组管理服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="logger">日志记录器。</param>
    public KeySwapService(ISkinManagerService skinManagerService,
        Notifications.NotificationManager notificationManager, ILogger<KeySwapService> logger)
    {
        _skinManagerService = skinManagerService;
        _notificationManager = notificationManager;
        _logger = logger;
    }

    /// <summary>将界面模型中的热键切换配置保存到模组。</summary>
    /// <param name="modModel">包含待保存配置的模组模型。</param>
    /// <returns>保存结果；失败时返回对应错误。</returns>
    public async Task<SaveKeySwapsResult> SaveKeySwapsAsync(ModModel modModel)
    {
        var skinMod = _skinManagerService.GetModById(modModel.Id);

        if (skinMod is null)
            return new JasmError.ModNotFound(modModel.Id);


        if (skinMod.KeySwaps is null)
            return new JasmError.NotFound("Key swap configuration not loaded");

        var keySwapSections = new List<KeySwapSection>(modModel.SkinModKeySwaps.Count);

        foreach (var modModelSkinModKeySwap in modModel.SkinModKeySwaps)
        {
            // 变体数量无法解析时用 -1 标记，最终转为 null
            var variants = int.TryParse(modModelSkinModKeySwap.VariationsCount, out var variantsCount)
                ? variantsCount
                : -1;

            var keySwapSection = new KeySwapSection()
            {
                SectionName = modModelSkinModKeySwap.SectionKey,
                ForwardKey = modModelSkinModKeySwap.ForwardHotkey,
                BackwardKey = modModelSkinModKeySwap.BackwardHotkey,
                Variants = variants == -1 ? null : variants,
                Type = modModelSkinModKeySwap.Type ?? "Unknown"
            };

            keySwapSections.Add(keySwapSection);
        }


        try
        {
            await skinMod.KeySwaps.SaveKeySwapConfiguration(keySwapSections).ConfigureAwait(false);
            return new Success();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save key swap configuration for mod {ModName}", skinMod.Name);
            _notificationManager.ShowNotification($"Failed to save key swap configuration for mod {skinMod.Name}",
                $"An error occurred when saving. Reason: {e.Message}", null);
            return new JasmError.Unexpected(e.Message, e);
        }
    }

    /// <summary>获取指定模组的热键切换配置；未加载时会先读取配置文件。</summary>
    /// <param name="modId">模组标识。</param>
    /// <returns>热键切换配置或错误信息。</returns>
    public async Task<GetKeySwapsResult> GetKeySwapsAsync(Guid modId)
    {
        var skinMod = _skinManagerService.GetModById(modId);

        if (skinMod is null)
            return new JasmError.ModNotFound(modId);

        if (skinMod.KeySwaps is null)
        {
            _logger.LogDebug("Key swap manager for mod {ModName} is null", skinMod.Name);
            return new JasmError.NotFound("Key swap configuration not loaded");
        }


        var getResult = skinMod.KeySwaps.GetKeySwaps();

        if (getResult is KeySwapSection[] keySwaps)
            return keySwaps;

        try
        {
            await skinMod.KeySwaps.ReadKeySwapConfiguration().ConfigureAwait(false);
            return skinMod.KeySwaps.GetKeySwaps() switch
            {
                KeySwapSection[] swaps => swaps,
                JasmError error => error,
            };
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to read key swap configuration for mod {ModName}", skinMod.Name);
            return new JasmError.Unexpected(e.Message, e);
        }
    }
}