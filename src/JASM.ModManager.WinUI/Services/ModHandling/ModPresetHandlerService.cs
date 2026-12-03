using JASM.ModManager.Core.Helpers;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.Core.Services.ModPresetService.Models;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;

namespace JASM.ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 模组预设处理服务：应用预设、保存/应用当前模组偏好，并在需要时自动刷新 3Dmigoto。
/// </summary>
public sealed class ModPresetHandlerService(
    ModPresetService modPresetService,
    UserPreferencesService preferencesService,
    NotificationManager notificationManager,
    ElevatorService elevatorService,
    ILocalSettingsService localSettingsService,
    ILanguageLocalizer localizer,
    ILogger<ModPresetHandlerService> logger)
{
    private readonly ILanguageLocalizer _localizer = localizer;
    private readonly ILogger<ModPresetHandlerService> _logger = logger;
    private readonly ModPresetService _modPresetService = modPresetService;
    private readonly UserPreferencesService _userPreferencesService = preferencesService;
    private readonly NotificationManager _notificationManager = notificationManager;
    private readonly ElevatorService _elevatorService = elevatorService;
    private readonly ILocalSettingsService _localSettingsService = localSettingsService;


    /// <summary>获取全部模组预设，按索引排序。</summary>
    public Task<IEnumerable<ModPreset>> GetModPresetsAsync()
        => Task.FromResult(_modPresetService.GetPresets().OrderBy(p => p.Index).AsEnumerable());

    /// <summary>应用指定名称的模组预设。</summary>
    /// <param name="presetName">预设名称。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>操作结果；Release 下异常会转换为错误结果。</returns>
    public async Task<Result> ApplyModPresetAsync(string presetName, CancellationToken cancellationToken = default)
    {
        try
        {
            return await InternalModPresetAsync(presetName, cancellationToken).ConfigureAwait(false);
        }
#if DEBUG
        // 调试时直接抛出，便于定位问题
        catch (Exception)
        {
            throw;
        }
#else
        catch (Exception e)
        {
            _logger.LogError(e, "An error occured when applying preset {PresetName}", presetName);
            return Result.Error(new SimpleNotification("Failed to apply preset", e.Message, null));
        }
#endif
    }


    /// <summary>应用预设的实际逻辑：应用预设、写入模组偏好，并在条件允许时自动同步 3Dmigoto。</summary>
    /// <param name="presetName">预设名称。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<Result> InternalModPresetAsync(string presetName, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(presetName, nameof(presetName));
        await _modPresetService.ApplyPresetAsync(presetName, cancellationToken: cancellationToken)
            .ConfigureAwait(false);
        var preferencesResult = await _userPreferencesService
            .SetModPreferencesAsync(cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        if (!preferencesResult)
        {
            _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/CouldNotWriteModPreferencesTo3DmigotoUserIni", "Could not write mod preferences to 3Dmigoto user .ini"),
                _localizer.GetLocalizedStringOrDefault("/Notifications/SeeLogsForDetails", "See logs for details"), null);
        }


        var modPreset = _modPresetService.GetPreset(presetName);


        var simpleNotification = new SimpleNotification
        (
            "Mod preset applied",
            $"Mod preset {modPreset.Name} applied successfully",
            TimeSpan.FromSeconds(5)
        );


        if (await CanAutoSyncAsync().ConfigureAwait(false))
        {
            await _elevatorService.RefreshGenshinMods().ConfigureAwait(false);
            if (modPreset.Mods.Count == 0)
                return Result.Success(simpleNotification);

            // 等待游戏加载完模组后再写入偏好，否则可能被覆盖
            await Task.Delay(5000, cancellationToken).ConfigureAwait(false);
            await _userPreferencesService.SetModPreferencesAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }


        if (await CanAutoSyncAsync().ConfigureAwait(false))
        {
            // 刷新并等待 3Dmigoto 的 user.ini 发生变化后再写入偏好
            //await ElevatorService.RefreshGenshinMods().ConfigureAwait(false); // Wait and check for changes timout 5 seconds
            //await Task.Delay(5000).ConfigureAwait(false);
            await _elevatorService.RefreshAndWaitForUserIniChangesAsync().ConfigureAwait(false);
            await Task.Delay(1000, cancellationToken).ConfigureAwait(false);
            await _userPreferencesService.SetModPreferencesAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }


        if (await CanAutoSyncAsync().ConfigureAwait(false))
        {
            // 最后再刷新一次，使游戏内实际生效的模组与预设一致
            await Task.Delay(2000, cancellationToken).ConfigureAwait(false);
            await _elevatorService.RefreshGenshinMods().ConfigureAwait(false);
        }


        return Result.Success(simpleNotification);
    }


    /// <summary>判断是否可以自动同步：用户开启自动同步且 3Dmigoto（电梯服务）正在运行。</summary>
    private async Task<bool> CanAutoSyncAsync()
    {
        var autoSync = await _localSettingsService.ReadOrCreateSettingAsync<ModPresetSettings>(ModPresetSettings.Key)
            .ConfigureAwait(false);

        return _elevatorService.CheckStatus() == ElevatorStatus.Running && autoSync.AutoSyncMods;
    }

    /// <summary>把当前已启用模组的偏好保存到 user.ini。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>操作结果；Release 下异常会转换为错误结果。</returns>
    public async Task<Result> SaveActiveModPreferencesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await InternalSaveActivePreferencesAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        }
#if DEBUG
        catch (Exception)
        {
            throw;
        }
#else
        catch (Exception e)
        {
            _logger.LogError(e, "An error occured when saving active preferences");
            return Result.Error(new SimpleNotification("Failed to save active preferences", e.Message, null));
        }
#endif
    }

    /// <summary>保存当前偏好的实际逻辑。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<Result> InternalSaveActivePreferencesAsync(CancellationToken cancellationToken)
    {
        await _userPreferencesService.SaveModPreferencesAsync().ConfigureAwait(false);

        return Result.Success(new SimpleNotification("Active preferences saved",
            $"Preferences stored in {Constants.UserIniFileName} have been saved for enabled mods",
            TimeSpan.FromSeconds(5)));
    }

    /// <summary>把已保存的模组偏好写入 3Dmigoto 的 user.ini。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>操作结果；Release 下异常会转换为错误结果。</returns>
    public async Task<Result> ApplyActiveModPreferencesAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            return await InternalApplyActivePreferencesAsync(cancellationToken: cancellationToken)
                .ConfigureAwait(false);
        }
#if DEBUG
        catch (Exception)
        {
            throw;
        }
#else
        catch (Exception e)
        {
            _logger.LogError(e, "An error occured when applying active preferences");
            return Result.Error(new SimpleNotification("Failed to apply saved preferences", e.Message, null));
        }
#endif
    }

    /// <summary>应用已保存偏好的实际逻辑。</summary>
    /// <param name="cancellationToken">取消令牌。</param>
    private async Task<Result> InternalApplyActivePreferencesAsync(CancellationToken cancellationToken)
    {
        await _userPreferencesService.SetModPreferencesAsync(cancellationToken: cancellationToken)
            .ConfigureAwait(false);

        return Result.Success(new SimpleNotification("Saved preferences applied",
            $"Mod preferences written to 3DMigoto {Constants.UserIniFileName}",
            TimeSpan.FromSeconds(5)));
    }
}