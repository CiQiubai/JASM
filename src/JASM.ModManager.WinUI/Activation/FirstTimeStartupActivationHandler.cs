using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.GamesService;
using JASM.ModManager.Core.Services;
using JASM.ModManager.Core.Services.CommandService;
using JASM.ModManager.Core.Services.GameBanana;
using JASM.ModManager.Core.Services.ModPresetService;
using JASM.ModManager.WinUI.Contracts.Services;
using JASM.ModManager.WinUI.Models.Options;
using JASM.ModManager.WinUI.Models.Settings;
using JASM.ModManager.WinUI.Services.AppManagement;
using JASM.ModManager.WinUI.ViewModels;
using Microsoft.UI.Xaml;

namespace JASM.ModManager.WinUI.Activation;

/// <summary>
/// 类名 <c>FirstTimeStartupActivationHandler</c> 与实际职责不符：它实际上是常规（默认）启动处理器，
/// 负责初始化游戏、皮肤、预设、存档与命令等服务，然后进入角色列表页。
/// </summary>
public class FirstTimeStartupActivationHandler : ActivationHandler<LaunchActivatedEventArgs>
{
    private readonly INavigationService _navigationService;
    private readonly ILocalSettingsService _localSettingsService;
    private readonly ISkinManagerService _skinManagerService;
    private readonly IGameService _gameService;
    private readonly ModPresetService _modPresetService;
    private readonly UserPreferencesService _userPreferencesService;
    private readonly SelectedGameService _selectedGameService;
    private readonly ModArchiveRepository _modArchiveRepository;
    private readonly CommandService _commandService;
    private readonly IAppPathProvider _pathProvider;
    /// <inheritdoc />
    public override string ActivationName { get; } = "RegularStartup";

    /// <summary>
    /// 创建常规启动处理器。
    /// </summary>
    /// <param name="navigationService">导航服务。</param>
    /// <param name="localSettingsService">本地设置服务，用于读取 Mod 管理器选项。</param>
    /// <param name="skinManagerService">皮肤管理服务。</param>
    /// <param name="gameService">游戏数据服务。</param>
    /// <param name="selectedGameService">当前所选游戏服务。</param>
    /// <param name="modPresetService">Mod 预设服务。</param>
    /// <param name="userPreferencesService">用户偏好服务。</param>
    /// <param name="modArchiveRepository">Mod 压缩包缓存仓库。</param>
    /// <param name="commandService">外部命令服务。</param>
    /// <param name="pathProvider">应用路径提供程序。</param>
    public FirstTimeStartupActivationHandler(INavigationService navigationService,
        ILocalSettingsService localSettingsService,
        ISkinManagerService skinManagerService, IGameService gameService, SelectedGameService selectedGameService,
        ModPresetService modPresetService, UserPreferencesService userPreferencesService,
        ModArchiveRepository modArchiveRepository, CommandService commandService, IAppPathProvider pathProvider)
    {
        _navigationService = navigationService;
        _localSettingsService = localSettingsService;
        _skinManagerService = skinManagerService;
        _gameService = gameService;
        _selectedGameService = selectedGameService;
        _modPresetService = modPresetService;
        _userPreferencesService = userPreferencesService;
        _modArchiveRepository = modArchiveRepository;
        _commandService = commandService;
        _pathProvider = pathProvider;
    }

    /// <summary>
    /// 仅当本地设置中已配置 Mods 文件夹与 Gimi 根目录，且两者在磁盘上真实存在时才处理。
    /// </summary>
    /// <param name="args">启动激活参数。</param>
    /// <returns>两个路径均存在时返回 <see langword="true"/>。</returns>
    protected override bool CanHandleInternal(LaunchActivatedEventArgs args)
    {
        // CanHandle 是同步 API，这里同步等待异步读取设置的结果
        var options = Task
            .Run(async () => await _localSettingsService.ReadSettingAsync<ModManagerOptions>(ModManagerOptions.Section))
            .GetAwaiter().GetResult();

        return Directory.Exists(options?.ModsFolderPath) && Directory.Exists(options?.GimiRootFolderPath);
    }

    /// <summary>
    /// 初始化游戏、皮肤、用户偏好、预设、压缩包缓存与命令服务，随后导航到角色列表页。
    /// </summary>
    /// <param name="args">启动激活参数。</param>
    protected override async Task HandleInternalAsync(LaunchActivatedEventArgs args)
    {
        var modManagerOptions =
            await _localSettingsService.ReadSettingAsync<ModManagerOptions>(ModManagerOptions.Section);

        var gameServiceOptions = new InitializationOptions
        {
            AssetsDirectory = _pathProvider.GetGameAssetsDirectory(
                await _selectedGameService.GetSelectedGameAsync()),
            LocalSettingsDirectory = _localSettingsService.ApplicationDataFolder,
            CharacterSkinsAsCharacters = modManagerOptions?.CharacterSkinsAsCharacters ?? false
        };

        // 初始化涉及磁盘扫描与 IO，放到线程池执行以避免阻塞 UI 线程
        await Task.Run(async () =>
        {
            var modArchiveSettings =
                await _localSettingsService.ReadOrCreateSettingAsync<ModArchiveSettings>(ModArchiveSettings.Key);

            await _gameService.InitializeAsync(gameServiceOptions).ConfigureAwait(false);

            await _skinManagerService.InitializeAsync(modManagerOptions!.ModsFolderPath!, null,
                modManagerOptions.GimiRootFolderPath).ConfigureAwait(false);

            // 以下服务相互独立，可并行初始化
            var tasks = new List<Task>
            {
                _userPreferencesService.InitializeAsync(),
                _modPresetService.InitializeAsync(_localSettingsService.ApplicationDataFolder),
                _modArchiveRepository.InitializeAsync(_localSettingsService.ApplicationDataFolder,
                    o => o.MaxDirectorySizeGb = modArchiveSettings.MaxLocalArchiveCacheSizeGb),
                _commandService.InitializeAsync(_localSettingsService.ApplicationDataFolder)
            };

            await Task.WhenAll(tasks).ConfigureAwait(false);
        });


        // 默认进入内部名为 Character 的分类；true 表示清空导航栈
        _navigationService.NavigateTo(typeof(CharactersViewModel).FullName!,
            _gameService.GetCategories().First(c => c.InternalNameEquals("Character")), true);
    }
}