using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Models.CustomControlTemplates;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Views;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    // Character Pane

    public IModdableObject ShownModObject { get; private set; } = null!;
    public ICharacter? Character { get; private set; }
    [ObservableProperty]
    public partial ICharacterSkin? SelectedSkin { get; set; }

    [ObservableProperty]
    public partial Uri ShownModImageUri { get; set; } = ImageHandlerService.StaticPlaceholderImageUri;

    [MemberNotNullWhen(true, nameof(Character), nameof(SelectedSkin))]
    public bool IsCharacter => ShownModObject is ICharacter && Character != null && SelectedSkin != null;

    [ObservableProperty]
    public partial bool IsModObjectLoaded { get; set; }

    [ObservableProperty]
    public partial string TrackedModsCount { get; set; } = "~";

    public bool CanChangeInGameSkins => !IsHardBusy && IsCharacter && Character.Skins.Count > 1;
    public ObservableCollection<SelectCharacterTemplate> SelectableInGameSkins { get; } = new();


    private void InitCharacterCard(object parameter)
    {
        var internalName = ParseNavigationArg(parameter);

        var moddableObject = GameService.GetModdableObjectByIdentifier(internalName);

        if (moddableObject == null)
        {
            ErrorNavigateBack();
            return;
        }

        ShownModObject = moddableObject;
        ShownModImageUri = moddableObject.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;


        if (ShownModObject is ICharacter character)
        {
            Character = character;
            var skins = character.Skins.ToArray();
            SelectedSkin = skins.First();
            ShownModImageUri = SelectedSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

            foreach (var characterInGameSkin in skins)
            {
                var skinImage = characterInGameSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;
                SelectableInGameSkins.Add(
                    new SelectCharacterTemplate(characterInGameSkin.DisplayName, characterInGameSkin.InternalName,
                        skinImage.ToString())
                );
            }

            SelectedSkin = skins.First(skinVm => skinVm.IsDefault);

            if (SelectedSkin.ImageUri is not null)
                ShownModImageUri = SelectedSkin.ImageUri;

            //MoveModsFlyoutVM.SetActiveSkin(SelectedInGameSkin);
        }

        var modList = SkinManagerService.GetCharacterModListOrDefault(moddableObject.InternalName);

        if (modList is null)
        {
            ErrorNavigateBack();
            return;
        }

        _modList = modList;
        IsModObjectLoaded = true;
        OnModObjectLoaded?.Invoke(this, EventArgs.Empty);
    }


    [RelayCommand]
    private async Task SelectSkinAsync(SelectCharacterTemplate? characterTemplate)
    {
        if (characterTemplate is null || IsHardBusy)
            return;

        if (ShownModObject is not ICharacter character || SelectedSkin is null)
            return;


        if (SelectedSkin.InternalName.Equals(characterTemplate.InternalName))
            return;

        await CommandWrapperAsync(true, async () =>
        {
            var characterSkin = character.Skins.FirstOrDefault(skin =>
                skin.InternalName.Equals(characterTemplate.InternalName));


            if (characterSkin is null)
            {
                Logger.LogError("Could not find character skin {SkinName} for character {CharacterName}",
                    characterTemplate.DisplayName, ShownModObject.DisplayName);
                NotificationService.ShowNotification("Error while switching character skin.", "",
                    TimeSpan.FromSeconds(5));
                return;
            }

            SelectedSkin = characterSkin;
            ShownModImageUri = SelectedSkin.ImageUri ?? ImageHandlerService.StaticPlaceholderImageUri;

            //MoveModsFlyoutVM.SetActiveSkin(characterSkin);


            foreach (var selectableInGameSkin in SelectableInGameSkins)
                selectableInGameSkin.IsSelected = selectableInGameSkin.InternalName.Equals(
                    characterTemplate.InternalName,
                    StringComparison.OrdinalIgnoreCase);

            ContextMenuVM.ChangeSkin(CreateContext());
            await ModGridVM.OnChangeSkinAsync(CreateContext());
            AutoSelectFirstMod();
        }).ConfigureAwait(false);
    }

    [RelayCommand]
    private void GoToModsOverview()
    {
        NavigationService.NavigateTo(typeof(ModsOverviewVM).FullName!, ShownModObject.InternalName);
    }

    [RelayCommand]
    private void GoToCharacterEditScreen()
    {
        NavigationService.NavigateTo(typeof(CharacterManagerViewModel).FullName!, ShownModObject.InternalName);
    }


    [RelayCommand]
    private void GoBackToGrid()
    {
        var gridLastStack = NavigationService.GetBackStackItems().LastOrDefault();

        if (gridLastStack is not null && gridLastStack.SourcePageType == typeof(CharactersPage))
        {
            NavigationService.GoBack();
            return;
        }

        NavigationService.NavigateTo(typeof(CharactersViewModel).FullName!, ShownModObject.ModCategory);
    }

    private bool CanDisableAllMods => IsNotHardBusy && IsNotSoftBusy && IsNavigationFinished && ModGridVM.ModdableObjectHasAnyMods;

    [RelayCommand(CanExecute = nameof(CanDisableAllMods))]
    private async Task DisableAllModsAsync()
    {
        var gridMods = ModGridVM.GetGridModsBackend();
        var modsToDisable = gridMods.Where(mod => mod.IsEnabled).ToArray();

        if (modsToDisable.Length == 0)
            return;

        var canDisableAllMods = modsToDisable.All(mod => mod.ToggleEnabledCommand.CanExecute(mod));

        if (!canDisableAllMods)
        {
            NotificationService.ShowNotification("Error while disabling mods", "Could not disable all mods.",
                TimeSpan.FromSeconds(5));
            return;
        }

        await CommandWrapperAsync(true, async () =>
        {
            foreach (var mod in modsToDisable)
            {
                await mod.ToggleEnabledCommand.ExecuteAsync(mod);
            }
        }).ConfigureAwait(false);
    }

    private void UpdateTrackedMods() => TrackedModsCount = ModGridVM.TrackedMods.ToString();

    private ModDetailsPageContext CreateContext() => new(ShownModObject, SelectedSkin);
}