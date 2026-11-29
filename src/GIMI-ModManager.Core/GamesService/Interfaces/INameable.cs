using GIMI_ModManager.Core.GamesService.Models;

namespace GIMI_ModManager.Core.GamesService.Interfaces;

/// <summary>
/// Base Interface that allows identification by internal name
/// </summary>
public interface INameable : IEquatable<INameable>
{
    /// <summary>
    /// Is displayed to the user.
    /// Can also be customized by user
    /// </summary>
    string DisplayName { get; internal set; }

    /// <summary>
    /// Should not be changed. Is used to identify the object
    /// </summary>
    InternalName InternalName { get; internal init; }

    /// <summary>
    /// InternalName comparison is case-insensitive, use this when comparing different INameable objects
    /// </summary>
    bool InternalNameEquals(string? other) => InternalName.Equals(other);

    /// <inheritdoc cref="InternalNameEquals(string?)"/>
    bool InternalNameEquals(INameable other) => InternalNameEquals(other.InternalName);
}