using GIMI_ModManager.Core.Contracts.Entities;
using GIMI_ModManager.Core.Contracts.Results;
using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.Entities.Mods.Exceptions;
using GIMI_ModManager.Core.Entities.Mods.Helpers;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using static GIMI_ModManager.WinUI.Helpers.HandlerServiceHelpers;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 模组设置服务：读取/保存模组设置（名称、作者、图片、皮肤覆盖、合并 ini 等）。
/// </summary>
public class ModSettingsService
{
    private readonly ILanguageLocalizer _localizer;
    private readonly ILogger<ModSettingsService> _logger;
    private readonly ISkinManagerService _skinManagerService;
    private readonly Notifications.NotificationManager _notificationManager;

    /// <summary>创建模组设置服务。</summary>
    /// <param name="skinManagerService">模组管理服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="localizer">语言本地化器。</param>
    /// <param name="logger">日志记录器。</param>
    public ModSettingsService(ISkinManagerService skinManagerService,
        Notifications.NotificationManager notificationManager, ILanguageLocalizer localizer,
        ILogger<ModSettingsService> logger)
    {
        _skinManagerService = skinManagerService;
        _notificationManager = notificationManager;
        _localizer = localizer;
        _logger = logger;
    }


    /// <summary>旧接口：设置模组的角色皮肤覆盖。</summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="skinName">要覆盖的皮肤名称。</param>
    /// <returns>操作结果。</returns>
    public async Task<SetSkinOverrideResult> SetCharacterSkinOverrideLegacy(Guid modId,
        string skinName)
    {
        var mod = _skinManagerService.GetModById(modId);

        if (mod is null)
            return new JasmError.ModNotFound(modId);

        var modSettingsResult = await GetSettingsAsync(modId);

        return modSettingsResult switch
        {
            ModSettings settings => await SaveCharacterSkinOverrideAsync(mod, settings, skinName),
            JasmError error => error,
        };
    }

    /// <summary>写入皮肤覆盖设置，失败时弹出通知并返回错误。</summary>
    private async Task<SetSkinOverrideResult> SaveCharacterSkinOverrideAsync(ISkinMod mod, ModSettings settings,
        string skinName)
    {
        var newSettings = settings.DeepCopyWithProperties(characterSkinOverride: NewValue<string?>.Set(skinName));
        try
        {
            await mod.Settings.SaveSettingsAsync(newSettings);
            return new Success();
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to save settings for mod {modName}", mod.Name);

            _notificationManager.ShowNotification($"Failed to save settings for mod {mod.Name}",
                $"An Error Occurred. Reason: {e.Message}",
                TimeSpan.FromSeconds(5));

            return new JasmError.Unexpected(e.Message, e);
        }
    }

    /// <summary>获取指定模组的设置。</summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="forceReload">是否强制重新读取（当前未使用）。</param>
    /// <returns>模组设置，或表示失败的错误结果。</returns>
    public async Task<GetModSettingsResult> GetSettingsAsync(Guid modId,
        bool forceReload = false)
    {
        var mod = _skinManagerService.GetModById(modId);

        // 按 Id 找不到模组属于预期外的状态，调试时中断以便排查
        if (mod is null)
        {
            Debugger.Break();
            _logger.LogDebug("Could not find mod with id {ModId}", modId);
            return new JasmError.ModNotFound(modId);
        }

        try
        {
            return await mod.Settings.ReadSettingsAsync().ConfigureAwait(false);
        }
        catch (ModSettingsNotFoundException e)
        {
            _logger.LogError(e, "Could not find settings file for mod {ModName}", mod.Name);
            _notificationManager.ShowNotification($"Could not find settings file for mod {mod.Name}", "",
                TimeSpan.FromSeconds(5));
            return new JasmError.NotFound($"Could not find settings file for mod {mod.Name}");
        }
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to read settings for mod {modName}", mod.Name);

            _notificationManager.ShowNotification($"Failed to read settings for mod {mod.Name}",
                $"An error occurred. Reason: {e.Message}",
                TimeSpan.FromSeconds(5));

            return new JasmError.Unexpected(e.Message, e);
        }
    }


    /// <summary>根据修改请求保存模组设置，并返回保存后的最新设置。</summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="change">要修改的属性集合。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>保存后的模组设置或错误结果。</returns>
    public async Task<Result<ModSettings>> SaveSettingsAsync(Guid modId, UpdateSettingsRequest change, CancellationToken cancellationToken = default)
    {
        return await CommandWrapperAsync(async () =>
        {
            if (!change.AnyUpdates)
                return Result<ModSettings>.Error(new SimpleNotification("No changes were detected", "Mod settings not updated"));

            var mod = _skinManagerService.GetModById(modId);

            if (mod is null)
                throw new ModNotFoundException(modId);

            var oldModSettings = await mod.Settings.TryReadSettingsAsync(cancellationToken: cancellationToken);

            if (oldModSettings is null)
                throw new ModSettingsNotFoundException(mod);

            // 图片路径指向的文件已不存在时，放弃本次图片修改并提示用户
            if (change.ImagePath.HasValue
                && change.ImagePath.Value.ValueToSet != null
                && change.ImagePath.Value.ValueToSet.IsFile
                && !File.Exists(change.ImagePath.Value.ValueToSet.LocalPath)
               )
            {
                change.ImagePath = null;
                _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/ImagePathNotFound", "Image path not found"),
                    _localizer.GetLocalizedStringOrDefault("/Notifications/WhenSavingModSettingsTheCurrentlySetImageCouldNotBeFound", "When saving mod settings the currently set image could not be found"),
                    TimeSpan.FromSeconds(5));
            }


            // 空字符串统一转为 null；选中占位图则视为清除自定义图片
            var newModSettings = oldModSettings.DeepCopyWithProperties(
                author: change.Author.EmptyStringToNull(),
                modUrl: change.ModUrl,
                imagePath: change.ImagePath != null && change.ImagePath.Value == ImageHandlerService.StaticPlaceholderImageUri
                    ? NewValue<Uri?>.Set(null)
                    : change.ImagePath,
                characterSkinOverride: change.CharacterSkinOverride.EmptyStringToNull(),
                customName: change.CustomName.EmptyStringToNull(),
                description: change.Description.EmptyStringToNull()
            );


            await mod.Settings.SaveSettingsAsync(newModSettings).ConfigureAwait(false);

            _logger.LogInformation("Updated modSettings for mod {ModName} ({ModPath})", mod.GetDisplayName(), mod.FullPath);


            // 重新读取以返回磁盘上的真实状态
            newModSettings = await mod.Settings.TryReadSettingsAsync(useCache: true, cancellationToken: cancellationToken);

            if (newModSettings is null)
                throw new ModSettingsNotFoundException(mod);


            return Result<ModSettings>.Success(newModSettings, new SimpleNotification(
                title: "Mod settings updated",
                message: $"Mod settings have been updated for {mod.GetDisplayName()}",
                null
            ));
        }).ConfigureAwait(false);
    }

    /// <summary>设置模组使用的合并 ini 文件路径，或开启自动识别。</summary>
    /// <param name="modId">模组 Id。</param>
    /// <param name="modIni">ini 文件路径；为空且 <paramref name="autoDetect"/> 为 <see langword="true"/> 时自动识别。</param>
    /// <param name="autoDetect">是否开启自动识别。</param>
    /// <returns>操作结果。</returns>
    public async Task<Result> SetModIniAsync(Guid modId, string modIni, bool autoDetect = false)
    {
        try
        {
            return await InternalSetModIniAsync(modId, modIni, autoDetect).ConfigureAwait(false);
        }
#if DEBUG
        catch (Exception)
        {
            throw;
        }
#else
        catch (Exception e)
        {
            _logger.LogError(e, "Failed to set mod ini for mod {modId}", modId);
            return Result.Error(e);
        }
#endif
    }

    /// <summary>设置合并 ini 的实际逻辑。</summary>
    private async Task<Result> InternalSetModIniAsync(Guid modId, string modIni, bool autoDetect = false)
    {
        var mod = _skinManagerService.GetModById(modId);

        if (mod is null)
            return Result.Error(new SimpleNotification("Could not find mod",
                "An error occured trying to set Mod ini, restarting JASM may help"));

        var modSettings = await mod.Settings.TryReadSettingsAsync().ConfigureAwait(false);

        if (modSettings is null)
            return Result.Error(new SimpleNotification("Could not find mod settings",
                "An error occured trying to set Mod ini, restarting JASM may help"));

        ModSettings? newSettings;
        // 清空路径并开启自动识别
        if (modIni.IsNullOrEmpty() && autoDetect)
        {
            newSettings =
                modSettings.DeepCopyWithProperties(mergedIniPath: NewValue<Uri?>.Set(null),
                    ignoreMergedIni: NewValue<bool>.Set(false));
            await mod.Settings.SaveSettingsAsync(newSettings).ConfigureAwait(false);
            await mod.GetModIniPathAsync().ConfigureAwait(false);
            return Result.Success();
        }


        // 空白字符串表示不使用合并 ini（忽略模组自带的 ini）
        if (modIni.Trim() == string.Empty)
        {
            newSettings =
                modSettings.DeepCopyWithProperties(mergedIniPath: null, ignoreMergedIni: NewValue<bool>.Set(true));

            await mod.Settings.SaveSettingsAsync(newSettings).ConfigureAwait(false);
            return Result.Success();
        }


        // 只接受绝对 file:// 路径
        var modIniUri = Uri.TryCreate(modIni, UriKind.Absolute, out var uriResult) &&
                        (uriResult.Scheme == Uri.UriSchemeFile)
            ? uriResult
            : null;

        if (modIniUri is null)
            return Result.Error(new SimpleNotification("Invalid Mod ini path",
                "An error occured trying to parse the path to the .ini"));

        if (!File.Exists(modIniUri.LocalPath))
            return Result.Error(new SimpleNotification("Mod ini file does not exist",
                $"Could not find file at {modIniUri.LocalPath}"));

        // ini 必须位于模组文件夹内，避免指向任意路径
        if (!SkinModHelpers.IsInModFolder(mod, modIniUri))
            return Result.Error(new SimpleNotification("Mod ini file is not in mod folder",
                $"The mod ini file must be in the mod folder. Mod folder: {mod.FullPath}\nIni path: {modIniUri.LocalPath}"));

        newSettings =
            modSettings.DeepCopyWithProperties(mergedIniPath: NewValue<Uri?>.Set(modIniUri),
                ignoreMergedIni: NewValue<bool>.Set(false));

        await mod.Settings.SaveSettingsAsync(newSettings).ConfigureAwait(false);
        await mod.GetModIniPathAsync().ConfigureAwait(false);
        return Result.Success();
    }


    /// <summary>将空白字符串转换为 <see langword="null"/>。</summary>
    private static string? EmptyStringToNull(string? str) => string.IsNullOrWhiteSpace(str) ? null : str;
}

/// <summary>按 Id 找不到模组时抛出的异常。</summary>
public class ModNotFoundException(Guid modId) : Exception($"Could not find mod with id {modId}");
/// <summary>
/// 模组设置的修改请求：属性为 <see langword="null"/> 表示不修改，
/// 为 <c>NewValue</c>（可能包含 <see langword="null"/> 值）表示要写入。
/// </summary>
public class UpdateSettingsRequest
{
    /// <summary>是否存在任意修改（反射检查所有属性是否为 <see langword="null"/>）。</summary>
    public bool AnyUpdates =>
        GetType()
            .GetProperties()
            .Where(p => p.CanRead && p.Name != nameof(AnyUpdates))
            .Select(p => p.GetValue(this))
            .Any(value => value is not null);

    /// <summary>作者修改值。</summary>
    public NewValue<string?>? Author { get; set; }

    /// <summary>设置作者（包括设为空值）。</summary>
    public string? SetAuthor
    {
        set => Author = NewValue<string?>.Set(value);
    }

    /// <summary>模组来源地址修改值。</summary>
    public NewValue<Uri?>? ModUrl { get; set; }

    /// <summary>设置模组来源地址（包括设为空值）。</summary>
    public Uri? SetModUrl
    {
        set => ModUrl = NewValue<Uri?>.Set(value);
    }

    /// <summary>预览图修改值。</summary>
    public NewValue<Uri?>? ImagePath { get; set; }

    /// <summary>设置预览图（包括设为空值）。</summary>
    public Uri? SetImagePath
    {
        set => ImagePath = NewValue<Uri?>.Set(value);
    }

    /// <summary>角色皮肤覆盖修改值。</summary>
    public NewValue<string?>? CharacterSkinOverride { get; set; }

    /// <summary>设置角色皮肤覆盖（包括设为空值）。</summary>
    public string? SetCharacterSkinOverride
    {
        set => CharacterSkinOverride = NewValue<string?>.Set(value);
    }

    /// <summary>自定义名称修改值。</summary>
    public NewValue<string?>? CustomName { get; set; }

    /// <summary>设置自定义名称（包括设为空值）。</summary>
    public string? SetCustomName
    {
        set => CustomName = NewValue<string?>.Set(value);
    }

    /// <summary>描述修改值。</summary>
    public NewValue<string?>? Description { get; set; }

    /// <summary>设置描述（包括设为空值）。</summary>
    public string? SetDescription
    {
        set => Description = NewValue<string?>.Set(value);
    }


    // TODO: 之后再做，对当前 PR 来说改动太大
    //public List<string> CreateUpdateLogEntries(ModSettings newModSettings)
    //{
    //    var changeEntries = new List<string>();

    //    if (Author is not null && newModSettings.Author != Author.Value)
    //    {

    //    }

    //    return changeEntries;

    //    string CreateLogEntry(string propertyName,string oldValue, string newValue)
    //    {
    //        return $""
    //    }
    //}
}

/// <summary>无返回值的操作结果。</summary>
public record Result : IResult
{
    private Result<Success> _result = Result<Success>.Success(new Success());

    /// <summary>是否成功。</summary>
    public bool IsSuccess => _result.IsSuccess;
    /// <summary>是否失败。</summary>
    public bool IsError => _result.IsError;
    /// <summary>失败时的异常。</summary>
    public Exception? Exception => _result.Exception;
    /// <summary>错误信息。</summary>
    public string? ErrorMessage => _result.ErrorMessage;
    /// <summary>附带的通知。</summary>
    public SimpleNotification? Notification => _result.Notification;

    /// <summary>是否携带通知。</summary>
    [MemberNotNullWhen(true, nameof(Notification))]
    public bool HasNotification => Notification is not null;

    /// <summary>创建成功结果。</summary>
    public static Result Success() => new();

    /// <summary>创建带通知的成功结果。</summary>
    public static Result Success(SimpleNotification notification)
    {
        var result = new Result
        {
            _result = Result<Success>.Success(new Success(), notification)
        };
        return result;
    }

    /// <summary>根据异常创建错误结果。</summary>
    public static Result Error(Exception exception)
    {
        var result = new Result
        {
            _result = Result<Success>.Error(exception)
        };
        return result;
    }

    /// <summary>根据通知创建错误结果。</summary>
    public static Result Error(SimpleNotification notification) => new()
    {
        _result = Result<Success>.Error(notification)
    };
}

/// <summary>带返回值的操作结果。</summary>
/// <typeparam name="T">返回值类型。</typeparam>
public record Result<T> : IResult
{
    /// <summary>返回值，仅在成功时非空。</summary>
    public T? Value { get; init; }

    /// <summary>是否成功。</summary>
    [MemberNotNullWhen(true, nameof(Value))]
    public bool IsSuccess { get; private init; }

    /// <summary>是否失败。</summary>
    public bool IsError { get; init; }

    /// <summary>失败时的异常。</summary>
    public Exception? Exception { get; init; }

    private readonly string? _errorMessage;

    /// <summary>错误信息；未显式设置时回退到异常的 Message。</summary>
    public string? ErrorMessage
    {
        get
        {
            if (_errorMessage is null && Exception is not null)
                return Exception.Message;

            return _errorMessage;
        }
        init => _errorMessage = value;
    }

    /// <summary>附带的通知。</summary>
    public SimpleNotification? Notification { get; init; }

    /// <summary>是否携带通知。</summary>
    [MemberNotNullWhen(true, nameof(Notification))]
    public bool HasNotification => Notification is not null;

    /// <summary>创建带通知的成功结果。</summary>
    public static Result<T> Success(T value, SimpleNotification notification) =>
        new()
        {
            Value = value,
            IsSuccess = true,
            Notification = notification
        };

    /// <summary>创建成功结果。</summary>
    public static Result<T> Success(T value) =>
        new()
        {
            Value = value,
            IsSuccess = true
        };

    /// <summary>根据异常创建错误结果，并生成默认错误通知。</summary>
    public static Result<T> Error(Exception exception) => new()
    {
        IsError = true,
        Exception = exception,
        Notification = new SimpleNotification("An Error Occurred", exception.Message, TimeSpan.FromSeconds(5))
    };

    /// <summary>根据错误文本创建错误结果，并生成默认错误通知。</summary>
    public static Result<T> Error(string errorMessage) => new()
    {
        IsError = true,
        ErrorMessage = errorMessage,
        Notification = new SimpleNotification("An Error Occurred", errorMessage, TimeSpan.FromSeconds(5))
    };

    /// <summary>根据异常和自定义通知创建错误结果。</summary>
    public static Result<T> Error(Exception exception, SimpleNotification? notification)
    {
        return new Result<T>
        {
            IsError = true,
            Exception = exception,
            Notification = notification
        };
    }

    /// <summary>根据通知创建错误结果。</summary>
    public static Result<T> Error(SimpleNotification notification)
    {
        return new Result<T>
        {
            IsError = true,
            Notification = notification
        };
    }
}

/// <summary>操作结果的公共接口。</summary>
public interface IResult
{
    /// <summary>是否成功。</summary>
    public bool IsSuccess { get; }
    /// <summary>是否失败。</summary>
    public bool IsError { get; }
    /// <summary>失败时的异常。</summary>
    public Exception? Exception { get; }
    /// <summary>错误信息。</summary>
    public string? ErrorMessage { get; }
    /// <summary>附带的通知。</summary>
    public SimpleNotification? Notification { get; }
    /// <summary>是否携带通知。</summary>
    public bool HasNotification { get; }
}