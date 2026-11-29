using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.Notifications;
using System.Collections.ObjectModel;
using NotificationManager = GIMI_ModManager.WinUI.Services.Notifications.NotificationManager;

namespace GIMI_ModManager.WinUI.Models;

public partial class ModModel : ObservableObject, IEquatable<ModModel>
{
    [Inject]
    public partial NotificationManager NotificationManager { get; }

    public Guid Id { get; private init; }
    public IModdableObject Character { get; private init; }
    [ObservableProperty]
    public partial bool IsEnabled { get; set; }
    [ObservableProperty]
    public partial string FolderName { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string FolderPath { get; set; } = string.Empty;


    [ObservableProperty]
    public partial string Name { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string ModUrl { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string ModVersion { get; set; } = string.Empty;
    [ObservableProperty]
    public partial DateTime DateAdded { get; set; }

    [ObservableProperty]
    public partial Uri ImagePath { get; set; } = PlaceholderImagePath;
    [ObservableProperty]
    public partial string Author { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string CharacterSkinOverride { get; set; } = string.Empty;
    [ObservableProperty]
    public partial string? ModIniPath { get; set; } = null;
    [ObservableProperty]
    public partial bool IgnoreMergedIni { get; set; } = true;


    [ObservableProperty]
    public partial ObservableCollection<ModNotification> ModNotifications { get; set; } = new();

    public static Uri PlaceholderImagePath => ImageHandlerService.StaticPlaceholderImageUri;

    public ObservableCollection<SkinModKeySwapModel> SkinModKeySwaps { get; set; } = new();


    private Action<ModModel>? _toggleMod = null;


    /// <summary>
    /// Needed for certain ui components.
    /// </summary>
    public ModModel()
    {
        Id = Guid.Empty;
        Character = null!;
    }


    public static ModModel FromMod(CharacterSkinEntry modEntry)
    {
        return FromMod(modEntry.Mod, modEntry.ModList.Character, modEntry.IsEnabled);
    }

    public static ModModel FromMod(ISkinMod skinMod, IModdableObject character, bool isEnabled)
    {
        var name = skinMod.Name;
        if (!string.IsNullOrWhiteSpace(name))
            name = ModFolderHelpers.GetFolderNameWithoutDisabledPrefix(name);

        var modModel = new ModModel
        {
            Id = skinMod.Id,
            Character = character,
            Name = name,
            FolderName = skinMod.Name,
            FolderPath = skinMod.FullPath,
            IsEnabled = isEnabled
        };

        if (skinMod.Settings.GetSettingsLegacy() is ModSettings settings)
            modModel.WithModSettings(settings);

        if (skinMod.KeySwaps is not null && skinMod.KeySwaps.GetKeySwaps() is KeySwapSection[] keySwaps)
            modModel.SetKeySwaps(keySwaps);


        return modModel;
    }

    public ModModel WithModSettings(ModSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.CustomName))
            Name = settings.CustomName;

        ModUrl = settings.ModUrl?.ToString() ?? string.Empty;
        ModVersion = settings.Version ?? string.Empty;
        ImagePath = settings.ImagePath ?? PlaceholderImagePath;
        Author = settings.Author ?? string.Empty;
        CharacterSkinOverride = settings.CharacterSkinOverride ?? string.Empty;
        DateAdded = settings.DateAdded ?? DateTime.MinValue;
        ModIniPath = settings.MergedIniPath?.LocalPath;
        IgnoreMergedIni = settings.IgnoreMergedIni;
        return this;
    }


    public void SetKeySwaps(IEnumerable<KeySwapSection> keySwaps)
    {
        SkinModKeySwaps.Clear();
        foreach (var keySwapModel in keySwaps)
            SkinModKeySwaps.Add(SkinModKeySwapModel.FromKeySwapSettings(keySwapModel));
    }

    public ModModel WithToggleModDelegate(Action<ModModel> toggleMod)
    {
        _toggleMod = toggleMod;
        return this;
    }

    public override string ToString()
    {
        return "ModModel: " + Name + " (" + Id + ")";
    }


    // Due to some binding issues with datagrids, this is a hacky way to get the toggle button to work.
    [RelayCommand]
    private Task ToggleModAsync()
    {
        if (_toggleMod is not null)
            try
            {
                _toggleMod(this);
            }
            catch (Exception e)
            {
                NotificationManager.ShowNotification($"An error occurred " +
                                                      (IsEnabled ? "disabling" : "enabling") +
                                                      $" the mod: {Name}",
                    e.ToString(), null);
            }

        return Task.CompletedTask;
    }

    public bool Equals(ModModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Id.Equals(other.Id);
    }

    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(null, obj))
            return false;
        if (ReferenceEquals(this, obj))
            return true;
        if (obj.GetType() != GetType())
            return false;
        return Equals((ModModel)obj);
    }

    public override int GetHashCode()
    {
        return Id.GetHashCode();
    }


    public bool SettingsEquals(ModModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;

        return Name == other.Name && ModUrl == other.ModUrl && ModVersion == other.ModVersion &&
               ImagePath == other.ImagePath && Author == other.Author &&
               SkinModKeySwaps.SequenceEqual(other.SkinModKeySwaps, SkinModKeySwapModel.EqualityComparer);
    }
}