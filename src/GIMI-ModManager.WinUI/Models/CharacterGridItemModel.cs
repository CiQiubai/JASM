using CommunityToolkit.Mvvm.ComponentModel;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Services.Notifications;
using System.Collections.ObjectModel;

namespace GIMI_ModManager.WinUI.Models;

public partial class CharacterGridItemModel : ObservableObject, IEquatable<CharacterGridItemModel>,
    IEquatable<IModdableObject>
{
    [ObservableProperty]
    public partial IModdableObject Character { get; set; }
    [ObservableProperty]
    public partial Uri ImageUri { get; set; }

    [ObservableProperty]
    public partial bool IsPinned { get; set; }
    [ObservableProperty]
    public partial bool Warning { get; set; }
    [ObservableProperty]
    public partial bool IsHidden { get; set; }

    [ObservableProperty]
    public partial bool Notification { get; set; }
    [ObservableProperty]
    public partial AttentionType NotificationType { get; set; }

    [ObservableProperty]
    public partial int ModCount { get; set; }

    [ObservableProperty]
    public partial string ModCountString { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasMods { get; set; }
    [ObservableProperty]
    public partial bool HasEnabledMods { get; set; }

    public ObservableCollection<CharacterModItem> Mods { get; } = new();

    public CharacterGridItemModel(IModdableObject character)
    {
        Character = character;
        ImageUri = character.ImageUri ?? ModModel.PlaceholderImagePath;
    }

    public void SetMods(IEnumerable<CharacterModItem> mods)
    {
        Mods.Clear();
        var enabledMods = 0;
        foreach (var mod in mods)
        {
            Mods.Add(mod);
            if (mod.IsEnabled)
                enabledMods++;
        }

        ModCount = Mods.Count;
        HasMods = ModCount > 0;
        HasEnabledMods = enabledMods > 0;

        if (HasEnabledMods)
            ModCountString = enabledMods == ModCount ? enabledMods.ToString() : $"{enabledMods} / {ModCount}";
        else
            ModCountString = ModCount.ToString();
    }

    public bool Equals(CharacterGridItemModel? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Character.Equals(other.Character);
    }

    public bool Equals(IModdableObject? other)
    {
        if (ReferenceEquals(null, other))
            return false;
        if (ReferenceEquals(this, other))
            return true;
        return Character.InternalNameEquals(other.InternalName);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is CharacterGridItemModel other && Equals(other);
    }

    public override int GetHashCode() => Character.GetHashCode();

    public static bool operator ==(CharacterGridItemModel? left, CharacterGridItemModel? right) => Equals(left, right);

    public static bool operator !=(CharacterGridItemModel? left, CharacterGridItemModel? right) => !Equals(left, right);


    public override string ToString()
    {
        return Character.DisplayName;
    }
}

public record CharacterModItem(string Name, bool IsEnabled, DateTime DateAdded);