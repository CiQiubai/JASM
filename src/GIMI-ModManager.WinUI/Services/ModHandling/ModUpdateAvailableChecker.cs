using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Entities;
using GIMI_ModManager.Core.Entities.Mods.Contract;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.Core.Services.GameBanana;
using GIMI_ModManager.WinUI.Contracts.Services;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.Extensions.Logging;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Diagnostics.CodeAnalysis;
using System.Text.Json.Serialization;
using static GIMI_ModManager.WinUI.Services.ModHandling.ModUpdateAvailableChecker;

namespace GIMI_ModManager.WinUI.Services.ModHandling;

/// <summary>
/// 模组更新检查器：后台线程定时或手动向 GameBanana 查询模组更新，并生成模组通知。
/// </summary>
public sealed class ModUpdateAvailableChecker
{
    private readonly ILanguageLocalizer _localizer;
    private readonly ILogger<ModUpdateAvailableChecker> _logger;
    private readonly ISkinManagerService _skinManagerService;
    private readonly GameBananaService _gameBananaService;
    private readonly NotificationManager _notificationManager;
    private readonly ModNotificationManager _modNotificationManager;
    private readonly ILocalSettingsService _localSettingsService;

    private CancellationTokenSource? _stoppingCancellationTokenSource;
    private CancellationTokenSource? _producerWaitingCancellationTokenSource;

    // 自动检查的间隔（2 小时）与单个模组的最小检查间隔（60 分钟）
    private readonly TimeSpan _waitTime = TimeSpan.FromHours(2);
    private readonly TimeSpan _minWaitTimePerMod = TimeSpan.FromMinutes(60);

    // 待处理检查请求队列，生产者（定时/手动）与消费者（后台检查线程）之间的缓冲
    private readonly BlockingCollection<ModCheckRequest>
        _modCheckRequests = new(new ConcurrentQueue<ModCheckRequest>());

    /// <summary>检查器状态或进度变化时触发。</summary>
    public event EventHandler<UpdateCheckerEvent>? OnUpdateCheckerEvent;
    /// <summary>当前运行状态。</summary>
    public RunningState Status { get; private set; }
    /// <summary>下次自动检查的时间；不启用时为空。</summary>
    public DateTime? NextRunAt { get; private set; }


    /// <summary>是否空闲，可以接收新的检查请求。</summary>
    public bool IsReady => Status is RunningState.Stopped or RunningState.Waiting;

    /// <summary>检查器运行状态。</summary>
    public enum RunningState
    {
        /// <summary>正在检查。</summary>
        Running,
        /// <summary>等待下一次定时检查。</summary>
        Waiting,
        /// <summary>已停止。</summary>
        Stopped,
        /// <summary>发生错误，已无法继续检查。</summary>
        Error
    }

    /// <summary>创建模组更新检查器。</summary>
    /// <param name="skinManagerService">模组管理服务。</param>
    /// <param name="modNotificationManager">模组通知管理器。</param>
    /// <param name="gameBananaService">GameBanana 服务。</param>
    /// <param name="localSettingsService">本地设置服务。</param>
    /// <param name="notificationManager">通知管理器。</param>
    /// <param name="localizer">语言本地化器。</param>
    /// <param name="logger">日志记录器。</param>
    public ModUpdateAvailableChecker(ISkinManagerService skinManagerService,
        ModNotificationManager modNotificationManager, GameBananaService gameBananaService,
        ILocalSettingsService localSettingsService, NotificationManager notificationManager,
        ILanguageLocalizer localizer, ILogger<ModUpdateAvailableChecker> logger)
    {
        _skinManagerService = skinManagerService;
        _modNotificationManager = modNotificationManager;
        _gameBananaService = gameBananaService;
        _localSettingsService = localSettingsService;
        _notificationManager = notificationManager;
        _localizer = localizer;
        _logger = logger;
    }

    /// <summary>启动后台检查线程与定时生产者线程。</summary>
    public Task InitializeAsync()
    {
        _stoppingCancellationTokenSource = new CancellationTokenSource();

        var stoppingToken = _stoppingCancellationTokenSource.Token;


        // 使用 LongRunning 让两个后台循环各自占用独立线程，避免占用线程池
        Task.Factory.StartNew(
            () => CatchAll(() => StartBackgroundChecker(stoppingToken), nameof(StartBackgroundChecker)), stoppingToken,
            TaskCreationOptions.LongRunning, TaskScheduler.Default);

        Task.Factory.StartNew(() => CatchAll(() => AutoCheckerProducer(stoppingToken), nameof(AutoCheckerProducer)),
            stoppingToken,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);

        return Task.CompletedTask;
    }

    /// <summary>包装后台循环，捕获所有异常并记录/通知，避免未观察的任务异常。</summary>
    private async Task CatchAll(Func<Task> func, string methodName)
    {
        try
        {
            await func().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            Status = RunningState.Error;
        }
        catch (Exception e)
        {
            _logger.LogError(e, "An error occurred while executing {FuncName}", methodName);
            _notificationManager.ShowNotification(
                $"An error occurred in the mod update background checker",
                $"A fatal error occured in the background checker ({methodName} : {e.HResult}). This means that JASM can no longer check for mod updates in the background or manually. Error: {e}",
                TimeSpan.FromSeconds(20));
            Status = RunningState.Error;
        }
    }


    /// <summary>后台检查循环：从队列取出请求、筛选模组、执行检查。</summary>
    private async Task StartBackgroundChecker(CancellationToken stoppingToken)
    {
        Status = RunningState.Stopped;
        await WaitUntilSkinManagerIsInitialized(stoppingToken).ConfigureAwait(false);

        while (!stoppingToken.IsCancellationRequested)
        {
            var modCheckRequest = GetNextRequest(stoppingToken);


            var modsToCheck = new List<CharacterSkinEntry>();


            if (modCheckRequest.IsCharacterCheck)
            {
                foreach (var character in modCheckRequest.Characters)
                {
                    var mods = _skinManagerService.GetCharacterModList(character).Mods;
                    modsToCheck.AddRange(mods);
                }
            }
            else if (modCheckRequest.IsModIdCheck)
            {
                foreach (var modId in modCheckRequest.ModIds)
                {
                    var mod = _skinManagerService.CharacterModLists
                        .SelectMany(x => x.Mods)
                        .FirstOrDefault(x => x.Id == modId);
                    if (mod is null)
                    {
                        _logger.LogWarning("Failed to find mod with id {ModId}", modId);
                        continue;
                    }

                    modsToCheck.Add(mod);
                }
            }

            // 校验模组（有无来源地址、是否在最小间隔内已检查过），剔除不合格项
            foreach (var skinEntry in modsToCheck.ToArray())
            {
                if (await IsValidForCheckAsync(skinEntry, modCheckRequest.IgnoreLastCheckedTime).ConfigureAwait(false))
                    continue;

                modsToCheck.Remove(skinEntry);
            }


            var requestOperation = new ModCheckOperation(modCheckRequest);
            requestOperation.SetModsToCheck(modsToCheck);


            try
            {
                stoppingToken.ThrowIfCancellationRequested();
                await RunCheckerAsync(requestOperation, stoppingToken).ConfigureAwait(false);
                await FinishedRequestAsync(requestOperation, stoppingToken).ConfigureAwait(false);
            }
            // 取消属于正常退出路径，忽略
            catch (TaskCanceledException)
            {
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception e)
            {
                _logger.LogError(e,
                    "An error occurred while checking for mod updates. Stopping background mod update checker...");
                _notificationManager.ShowNotification(
                    _localizer.GetLocalizedStringOrDefault("/Notifications/AnErrorOccurredWhileCheckingForModUpdates", "An error occurred while checking for mod updates."),
                    _localizer.GetLocalizedStringOrDefault("/Notifications/StoppingBackgroundModUpdateChecker", "Stopping background mod update checker..."),
                    TimeSpan.FromSeconds(20));
                Status = RunningState.Error;
                NextRunAt = null;
                OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status, NextRunAt));
                break;
            }
        }

        _logger.LogDebug("ModUpdateAvailableChecker stopped");
    }

    /// <summary>阻塞等待下一个检查请求，并将状态切换为运行中。</summary>
    private ModCheckRequest GetNextRequest(CancellationToken stoppingToken)
    {
        var check = _modCheckRequests.Take(stoppingToken);
        Status = RunningState.Running;
        OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status)
        {
            ModCheckRequest = check
        });
        return check;
    }

    /// <summary>请求处理完毕后的状态更新：根据设置决定回到“等待”还是“已停止”。</summary>
    private async Task FinishedRequestAsync(ModCheckOperation operation, CancellationToken stoppingToken)
    {
        var settings = await _localSettingsService
            .ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(BackGroundModCheckerSettings.Key)
            .ConfigureAwait(false);

        stoppingToken.ThrowIfCancellationRequested();

        Status = settings.Enabled ? RunningState.Waiting : RunningState.Stopped;

        OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status, NextRunAt)
        {
            ModCheckRequest = operation.ModCheckRequest,
            ModCheckOperation = operation
        });
    }


    /// <summary>对操作中的模组执行更新检查，并在结束时弹出通知。</summary>
    private async Task RunCheckerAsync(ModCheckOperation modCheckOperation, CancellationToken runningCancellationToken)
    {
        if (!modCheckOperation.ModsToCheck.Any())
        {
            // 定时检查时不提示“无模组可检查”，避免打扰用户
            if (!modCheckOperation.ModCheckRequest.ScheduledCheck)
                _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/NoModsToCheckForUpdates", "No mods to check for updates"),
                    $"None of the mods were valid, therefore no check has been performed", TimeSpan.FromSeconds(4));
            return;
        }

        _logger.LogInformation("Checking for mod updates...");
        OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status));

        var stopWatch = Stopwatch.StartNew();
        var anyModsChecked = await CheckForUpdates(modCheckOperation, cancellationToken: runningCancellationToken)
            .ConfigureAwait(false);
        stopWatch.Stop();

        _logger.LogDebug("Finished checking for mod updates in {Elapsed}", stopWatch.Elapsed);

        if (modCheckOperation.ModCheckRequest.IsCharacterCheck &&
            modCheckOperation.ModCheckRequest.Characters.Length == 1)
        {
            _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/FinishedCheckingForModUpdates", "Finished checking for mod updates"),
                $"Finished checking {modCheckOperation.ModsToCheck.Count} mods for updates for" +
                $" {modCheckOperation.ModCheckRequest.Characters.First().DisplayName}",
                TimeSpan.FromSeconds(4));
        }
        else if (anyModsChecked)
        {
            _notificationManager.ShowNotification(_localizer.GetLocalizedStringOrDefault("/Notifications/FinishedCheckingForModUpdates", "Finished checking for mod updates"),
                _localizer.GetLocalizedStringOrDefault("/Notifications/FinishedCheckingForModUpdates", "Finished checking for mod updates"), TimeSpan.FromSeconds(4));
        }
    }

    /// <summary>判断模组是否可以进行更新检查。</summary>
    /// <param name="skinEntry">待检查的模组条目。</param>
    /// <param name="ignoreLastCheckedTime">是否忽略“最小检查间隔”限制。</param>
    /// <returns>可以检查时返回 <see langword="true"/>。</returns>
    private async Task<bool> IsValidForCheckAsync(CharacterSkinEntry skinEntry, bool ignoreLastCheckedTime)
    {
        var skinModSettings = await skinEntry.Mod.Settings.TryReadSettingsAsync().ConfigureAwait(false);

        if (skinModSettings is null)
        {
            _logger.LogWarning("Failed to read mod settings for {ModName}", skinEntry.Mod.FullPath);
            return false;
        }

        if (skinModSettings.ModUrl is null)
        {
            _logger.LogTrace("Mod {ModName} has no mod url set", skinEntry.Mod.FullPath);
            return false;
        }

        // 距上次检查不足最小间隔时跳过，避免频繁请求 GameBanana
        if (skinModSettings.LastChecked is not null && !ignoreLastCheckedTime &&
            skinModSettings.LastChecked > DateTime.Now.Subtract(_minWaitTimePerMod))
        {
            _logger.LogTrace("Skipping update check for {ModName}, last update check was {lastUpdate}",
                skinEntry.Mod.FullPath, skinModSettings.LastChecked);
            return false;
        }

        return true;
    }

    /// <summary>
    /// 并发检查模组更新：始终保持固定数量的 API 请求在途，完成一个就补一个。
    /// </summary>
    /// <returns>是否真的检查了至少一个模组。</returns>
    private async Task<bool> CheckForUpdates(ModCheckOperation modCheckOperation,
        CancellationToken cancellationToken = default)
    {
        var modEntries = modCheckOperation.ModsToCheck;


        var runningTasks = new List<Task<ModsRetrievedResult>>();
        var queuedMods = new Queue<CharacterSkinEntry>(modEntries);
        var taskToMod = new Dictionary<Task<ModsRetrievedResult>, CharacterSkinEntry>();


        await DeQueueApiTasksAsync(modCheckOperation, queuedMods, runningTasks, taskToMod, cancellationToken)
            .ConfigureAwait(false);

        if (runningTasks.Count == 0)
        {
            _logger.LogDebug("No mods to check for updates");
            return false;
        }


        while (runningTasks.Count != 0)
        {
            var finishedTask = await Task.WhenAny(runningTasks).ConfigureAwait(false);
            runningTasks.Remove(finishedTask);
            var characterSkinEntry = taskToMod[finishedTask];
            try
            {
                var result = await finishedTask.ConfigureAwait(false);
                await characterSkinEntry.Mod.Settings.SetLastCheckedTimeAsync(DateTime.Now).ConfigureAwait(false);
                if (result.AnyNewMods)
                {
                    await AddModNotifications(characterSkinEntry, result).ConfigureAwait(false);
                    _logger.LogInformation("New or updated mods are available for {ModName}", characterSkinEntry.Mod.Name);
                }
            }
            // 单个模组失败不影响其他模组的检查
            catch (InvalidGameBananaUrlException e)
            {
                _logger.LogDebug(e, "Invalid GameBanana url for {ModName}", characterSkinEntry.Mod.FullPath);
            }
            catch (Exception e)
            {
                _logger.LogError(e, "An error occurred while checking for mod update for {ModName}",
                    characterSkinEntry.Mod.FullPath);
            }

            cancellationToken.ThrowIfCancellationRequested();
            await DeQueueApiTasksAsync(modCheckOperation, queuedMods, runningTasks, taskToMod, cancellationToken)
                .ConfigureAwait(false);
        }

        modCheckOperation.RequestFinished();
        return true;
    }

    /// <summary>把队列中的模组转为 API 请求，直到在途请求数达到上限。</summary>
    private async Task DeQueueApiTasksAsync(ModCheckOperation modCheckOperation,
        Queue<CharacterSkinEntry> queuedMods, List<Task<ModsRetrievedResult>> runningTasks,
        Dictionary<Task<ModsRetrievedResult>, CharacterSkinEntry> taskToMod, CancellationToken cancellationToken)
    {
        // 同时最多 20 个请求，避免对 GameBanana 造成过大压力
        const int maxQueueSize = 20;

        while (runningTasks.Count < maxQueueSize)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (queuedMods.Count == 0)
                break;

            var characterSkinEntry = queuedMods.Dequeue();

            var modSettings = await characterSkinEntry.Mod.Settings
                .ReadSettingsAsync(useCache: true, cancellationToken: cancellationToken).ConfigureAwait(false);

            if (modSettings.ModUrl is null)
                continue;

            var ignoreCache = modCheckOperation.ModCheckRequest.IgnoreLastCheckedTime;

            var fetchTask = _gameBananaService.GetAvailableModFiles(characterSkinEntry.Id, ignoreCache: ignoreCache,
                cancellationToken);

            runningTasks.Add(fetchTask);
            taskToMod.Add(fetchTask, characterSkinEntry);
        }
    }

    /// <summary>为检测到更新的模组添加一条常驻模组通知。</summary>
    private Task AddModNotifications(CharacterSkinEntry characterSkinEntry, ModsRetrievedResult result)
    {
        var modSettingsResult = characterSkinEntry.Mod.Settings.GetSettingsLegacy();

        if (modSettingsResult is not ModSettings modSettings)
            throw new InvalidOperationException("Failed to get mod settings");

        var modNotification = new ModNotification()
        {
            AttentionType = AttentionType.UpdateAvailable,
            CharacterInternalName = characterSkinEntry.ModList.Character.InternalName.Id,
            ModId = characterSkinEntry.Mod.Id,
            ModCustomName = modSettings.CustomName ?? characterSkinEntry.Mod.Name,
            ModFolderName = characterSkinEntry.Mod.Name,
            Message = _localizer.GetFormattedStringOrDefault("/Notifications/NewOrUpdatedModsAvailable",
                "New or updated mods are available for {0}", characterSkinEntry.Mod.GetNameWithoutDisabledPrefix()),
            ModsRetrievedResult = result
        };

        return _modNotificationManager.AddModNotification(modNotification, persistent: true);
    }

    /// <summary>立即请求一次检查；未指定请求时检查全部模组。</summary>
    /// <param name="checkRequest">检查请求，可为空。</param>
    public void CheckNow(ModCheckRequest? checkRequest = null)
    {
        if (checkRequest is null)
        {
            _modCheckRequests.Add(
                ModCheckRequest.ForModId(
                    _skinManagerService.CharacterModLists.SelectMany(chm => chm.Mods.Select(ske => ske.Mod.Id))));
            return;
        }

        _modCheckRequests.Add(checkRequest);
    }

    /// <summary>取消并停止后台检查线程与定时生产者。</summary>
    public void CancelAndStop()
    {
        _stoppingCancellationTokenSource?.Cancel();
        _stoppingCancellationTokenSource = null;
        _producerWaitingCancellationTokenSource?.Cancel();
        _producerWaitingCancellationTokenSource = null;
    }

    /// <summary>关闭自动检查（写入设置并重置定时生产者）。</summary>
    public async Task DisableAutoCheckerAsync()
    {
        var settings = await _localSettingsService
            .ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(BackGroundModCheckerSettings.Key)
            .ConfigureAwait(false);
        settings.Enabled = false;
        await _localSettingsService.SaveSettingAsync(BackGroundModCheckerSettings.Key, settings).ConfigureAwait(false);

        _logger.LogInformation("Disabled background mod update checker");
        ResetProducer();
        Status = RunningState.Stopped;
        NextRunAt = null;
        OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status, NextRunAt));
    }

    /// <summary>开启自动检查（写入设置并重置定时生产者）。</summary>
    public async Task EnableAutoCheckerAsync()
    {
        var settings = await _localSettingsService
            .ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(BackGroundModCheckerSettings.Key)
            .ConfigureAwait(false);
        settings.Enabled = true;
        await _localSettingsService.SaveSettingAsync(BackGroundModCheckerSettings.Key, settings).ConfigureAwait(false);

        _logger.LogInformation("Enabled background mod update checker");
        ResetProducer();
    }


    /// <summary>定时生产者：按固定间隔向队列提交一次全量检查请求。</summary>
    private async Task AutoCheckerProducer(CancellationToken stoppingToken)
    {
        _producerWaitingCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
        await WaitUntilSkinManagerIsInitialized(stoppingToken).ConfigureAwait(false);

        while (!stoppingToken.IsCancellationRequested && Status != RunningState.Error)
        {
            var settings = await _localSettingsService
                .ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(BackGroundModCheckerSettings.Key)
                .ConfigureAwait(false);

            stoppingToken.ThrowIfCancellationRequested();

            // 自动检查关闭时每 4 秒轮询一次设置，以便及时响应开启操作
            while (!settings.Enabled)
            {
                NextRunAt = null;
                await Task.Delay(TimeSpan.FromSeconds(4), stoppingToken).ConfigureAwait(false);
                settings = await _localSettingsService
                    .ReadOrCreateSettingAsync<BackGroundModCheckerSettings>(BackGroundModCheckerSettings.Key)
                    .ConfigureAwait(false);
            }

            var check = ModCheckRequest.ForModId(
                _skinManagerService.CharacterModLists.SelectMany(chm => chm.Mods.Select(ske => ske.Mod.Id)));
            check.ScheduledCheck = true;

            if (Status == RunningState.Error)
                break;

            _modCheckRequests.Add(check,
                stoppingToken);

            NextRunAt = DateTime.Now + _waitTime;
            OnUpdateCheckerEvent?.Invoke(this, new UpdateCheckerEvent(Status, NextRunAt));
            try
            {
                await Task.Delay(_waitTime, _producerWaitingCancellationTokenSource.Token).ConfigureAwait(false);
            }
            catch (TaskCanceledException)
            {
            }
        }

        _logger.LogDebug("AutoCheckerProducer stopped");
    }

    /// <summary>重启定时生产者的等待计时（取消旧的延时）。</summary>
    private void ResetProducer()
    {
        var oldCt = _producerWaitingCancellationTokenSource;
        oldCt?.Cancel();
        _producerWaitingCancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(
            _stoppingCancellationTokenSource?.Token ?? CancellationToken.None);
        oldCt?.Dispose();
    }

    /// <summary>每秒轮询一次，直到模组管理器完成初始化。</summary>
    private async Task WaitUntilSkinManagerIsInitialized(CancellationToken stoppingToken)
    {
        while (!_skinManagerService.IsInitialized)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken).ConfigureAwait(false);
        }
    }
}

/// <summary>后台模组检查器设置。</summary>
public class BackGroundModCheckerSettings
{
    /// <summary>本地设置键名（不参与序列化）。</summary>
    [JsonIgnore]
    public const string Key = "BackGroundModCheckerSettings";
    /// <summary>是否启用后台自动检查，默认开启。</summary>
    public bool Enabled { get; set; } = true;
}

/// <summary>检查器事件参数。</summary>
public class UpdateCheckerEvent : EventArgs
{
    /// <summary>当前运行状态。</summary>
    public RunningState State { get; }
    /// <summary>下次自动检查时间。</summary>
    public DateTime? NextRunAt { get; }
    /// <summary>相关的检查请求。</summary>
    public ModCheckRequest? ModCheckRequest { get; init; }
    /// <summary>相关的检查操作。</summary>
    public ModCheckOperation? ModCheckOperation { get; init; }

    /// <summary>创建事件参数。</summary>
    public UpdateCheckerEvent(RunningState state, DateTime? nextRunAt = null)
    {
        State = state;
        NextRunAt = nextRunAt;
    }
}

/// <summary>一次模组检查请求的执行上下文。</summary>
public class ModCheckOperation
{
    /// <summary>操作 Id（与请求 Id 相同）。</summary>
    public Guid Id => ModCheckRequest.Id;
    /// <summary>对应的检查请求。</summary>
    public ModCheckRequest ModCheckRequest { get; }

    /// <summary>请求完成时间；为空表示尚未完成。</summary>
    public DateTime? RequestFinishedAt { get; private set; }


    private List<CharacterSkinEntry> _modsToCheck = new();

    /// <summary>本次实际需要检查的模组。</summary>
    public IReadOnlyList<CharacterSkinEntry> ModsToCheck => _modsToCheck.AsReadOnly();


    /// <summary>基于检查请求创建操作。</summary>
    public ModCheckOperation(ModCheckRequest request)
    {
        ModCheckRequest = request;
    }

    /// <summary>设置待检查模组；重复设置或已完成时会抛出异常。</summary>
    public void SetModsToCheck(IEnumerable<CharacterSkinEntry> mods)
    {
        if (_modsToCheck.Any() || RequestFinishedAt is not null)
            throw new InvalidOperationException("Request is already finished");
        _modsToCheck = new List<CharacterSkinEntry>(mods);
    }

    /// <summary>标记请求已完成。</summary>
    public void RequestFinished()
    {
        if (RequestFinishedAt is not null)
            throw new InvalidOperationException("Request is already finished");
        RequestFinishedAt = DateTime.Now;
    }
}

/// <summary>模组检查请求：按角色或按模组 Id 指定检查范围。</summary>
public class ModCheckRequest
{
    /// <summary>请求 Id。</summary>
    public Guid Id { get; } = Guid.NewGuid();
    /// <summary>请求创建时间。</summary>
    public DateTime RequestedAt { get; } = DateTime.Now;
    /// <summary>按角色检查时的目标角色。</summary>
    public IModdableObject[]? Characters { get; private init; }
    /// <summary>按 Id 检查时的目标模组 Id。</summary>
    public Guid[]? ModIds { get; private init; }
    /// <summary>是否忽略上次检查时间限制。</summary>
    public bool IgnoreLastCheckedTime { get; private set; }

    /// <summary>是否为定时自动检查。</summary>
    public bool ScheduledCheck { get; set; }


    /// <summary>是否按角色检查。</summary>
    [MemberNotNullWhen(true, nameof(Characters))]
    public bool IsCharacterCheck => Characters is not null;

    /// <summary>是否按模组 Id 检查。</summary>
    [MemberNotNullWhen(true, nameof(ModIds))]
    public bool IsModIdCheck => ModIds is not null;

    private ModCheckRequest()
    {
    }

    /// <summary>创建针对指定角色的检查请求。</summary>
    public static ModCheckRequest ForCharacter(IModdableObject character)
    {
        return new ModCheckRequest()
        {
            Characters = new[] { character }
        };
    }

    /// <summary>创建针对单个模组 Id 的检查请求。</summary>
    public static ModCheckRequest ForModId(Guid modId)
    {
        return new ModCheckRequest()
        {
            ModIds = new[] { modId }
        };
    }

    /// <summary>创建针对多个模组 Id 的检查请求。</summary>
    public static ModCheckRequest ForModId(IEnumerable<Guid> modIds)
    {
        return new ModCheckRequest()
        {
            ModIds = modIds.ToArray()
        };
    }

    /// <summary>设置是否忽略上次检查时间限制。</summary>
    public ModCheckRequest WithIgnoreLastChecked(bool ignoreMinimumWaitTime = true)
    {
        IgnoreLastCheckedTime = ignoreMinimumWaitTime;
        return this;
    }
}