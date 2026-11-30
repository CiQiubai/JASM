namespace GIMI_ModManager.WinUI.Models.Options;

/// <summary>
/// Marker for the persisted settings models that carry their own settings-store key.
/// Deliberately not named <c>IOptions</c>: that name collides with
/// <c>Microsoft.Extensions.Options.IOptions&lt;T&gt;</c> used by the host.
/// </summary>
public interface ISettingsModel
{
    public string Key { get; }
}
