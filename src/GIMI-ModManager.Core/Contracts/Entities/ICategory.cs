namespace GIMI_ModManager.Core.Contracts.Entities;

public interface ICategory : INameable, IEquatable<ICategory>
{
    public string DisplayNamePlural { get; internal set; }
    ModCategory ModCategory { get; init; }
    public Type ModdableObjectType { get; }
}

public enum ModCategory
{
    Character,
    NPC,
    Object,
    Ui,
    Gliders,
    Weapons,
    Custom
}
