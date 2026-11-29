using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.WinUI.Models;
using Microsoft.Extensions.Logging;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

public partial class KeySwapService
{
    [Inject]
    public partial ILogger<KeySwapService> Logger { get; set; }

    private readonly ISkinManagerService _skinManagerService;
    private readonly Notifications.NotificationManager _notificationManager;

    public KeySwapService(ISkinManagerService skinManagerService,
        Notifications.NotificationManager notificationManager)
    {
        _skinManagerService = skinManagerService;
        _notificationManager = notificationManager;
    }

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
            Logger.LogError(e, "Failed to save key swap configuration for mod {ModName}", skinMod.Name);
            _notificationManager.ShowNotification($"Failed to save key swap configuration for mod {skinMod.Name}",
                $"An error occurred when saving. Reason: {e.Message}", null);
            return new JasmError.Unexpected(e.Message, e);
        }
    }

    public async Task<GetKeySwapsResult> GetKeySwapsAsync(Guid modId)
    {
        var skinMod = _skinManagerService.GetModById(modId);

        if (skinMod is null)
            return new JasmError.ModNotFound(modId);

        if (skinMod.KeySwaps is null)
        {
            Logger.LogDebug("Key swap manager for mod {ModName} is null", skinMod.Name);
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
            Logger.LogError(e, "Failed to read key swap configuration for mod {ModName}", skinMod.Name);
            return new JasmError.Unexpected(e.Message, e);
        }
    }
}