using CommunityToolkit.Mvvm.Input;
using JASM.ModManager.Core.Entities;
using JASM.ModManager.Core.GamesService.Interfaces;
using Microsoft.Extensions.Logging;

namespace JASM.ModManager.WinUI.ViewModels.CharacterGalleryViewModels;

public partial class CharacterGalleryViewModel
{
    /// <summary>
    /// 判断是否可以切换指定模组：未在导航或忙碌中且模组项存在。
    /// </summary>
    private bool CanToggleMod(ModGridItemVm? thisMod)
    {
        return !IsNavigating && !IsBusy && thisMod is not null;
    }

    /// <summary>
    /// 切换指定模组的启用状态。角色多皮肤场景下仅处理当前皮肤对应的模组。
    /// </summary>
    /// <param name="thisMod">要切换的模组网格项。</param>
    // 该方法由 ModModel 的 _toggleMod 委托调用，用于驱动切换按钮。
    [RelayCommand(CanExecute = nameof(CanToggleMod))]
    private async Task ToggleMod(ModGridItemVm thisMod)
    {
        if (IsNavigating)
            return;

        IsBusy = true;
        try
        {
            CharacterSkinEntry thisSkinMod = null!;
            var mods = new List<CharacterSkinEntry>();

            await Task.Run(async () =>
            {
                var allSkinMods = _modList.Mods;
                thisSkinMod = allSkinMods.First(m => m.Id == thisMod.Id);

                // 角色拥有多个皮肤时，仅收集当前选中皮肤下的模组
                if (_moddableObject is ICharacter { Skins.Count: > 1 } character)
                {
                    var selectedSkin = _selectedSkin!;

                    var skinEntries = CharacterSkinService.GetModsForSkinAsync(selectedSkin);


                    await foreach (var skinEntry in skinEntries.ConfigureAwait(false))
                    {
                        var mod = allSkinMods.FirstOrDefault(m => m.Id == skinEntry.Id);
                        if (mod is not null)
                            mods.Add(mod);
                    }
                }
                else
                    mods.AddRange(allSkinMods);
            });


            await ToggleOnlyMod(mods, thisSkinMod);
            await ElevatorService.RefreshGenshinMods();
        }
        catch (Exception e)
        {
            Logger.LogError(e, "Failed to toggle mod");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// 切换目标模组，并在开启单选模式且目标模组由禁用变为启用时，关闭其它模组。
    /// </summary>
    /// <param name="skinEntries">参与切换的模组集合。</param>
    /// <param name="modToEnable">被点击的模组。</param>
    private async Task ToggleOnlyMod(IEnumerable<CharacterSkinEntry> skinEntries, CharacterSkinEntry modToEnable)
    {
        if (IsNavigating)
            return;

        var disableOtherMods = modToEnable.IsEnabled == false;

        foreach (var skinEntry in skinEntries)
        {
            if (skinEntry.Id == modToEnable.Id)
            {
                await SetModIsEnabled(skinEntry, !skinEntry.IsEnabled);
                continue;
            }

            // 仅在开启单选模式且正在启用目标模组时，才禁用其它模组
            if (disableOtherMods && IsSingleSelection)
                await SetModIsEnabled(skinEntry, false);
        }
    }

    /// <summary>
    /// 将指定模组的启用状态设置为目标值，并在状态实际变化后刷新网格项。
    /// </summary>
    /// <param name="skinEntry">要设置的模组。</param>
    /// <param name="setStatus">目标启用状态。</param>
    private async Task SetModIsEnabled(CharacterSkinEntry skinEntry, bool setStatus)
    {
        // TODO: 应更新整个条目而不仅是 IsEnabled 属性

        switch (setStatus)
        {
            case true when !skinEntry.IsEnabled:
                _modList!.EnableMod(skinEntry.Id);
                await UpdateGridItemAsync(skinEntry).ConfigureAwait(false);
                break;
            case false when skinEntry.IsEnabled:
                _modList!.DisableMod(skinEntry.Id);
                await UpdateGridItemAsync(skinEntry).ConfigureAwait(false);
                break;
        }
    }
}