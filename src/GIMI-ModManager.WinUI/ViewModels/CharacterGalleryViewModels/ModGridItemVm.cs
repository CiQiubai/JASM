using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.GamesService.Interfaces;
using GIMI_ModManager.WinUI.Helpers;
using GIMI_ModManager.WinUI.Models;
using GIMI_ModManager.WinUI.Services;
using GIMI_ModManager.WinUI.Services.ModHandling;
using GIMI_ModManager.WinUI.Services.Notifications;
using Microsoft.UI.Xaml;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterGalleryViewModels
{
    /// <summary>
    /// 角色画廊网格中单个模组卡片的视图模型，提供显示信息、启用状态以及相关命令。
    /// </summary>
    public partial class ModGridItemVm : ObservableObject
    {
    [Inject]
    public partial ILanguageLocalizer Localizer { get; set; }

        /// <summary>
        /// 获取或设置图片处理服务（依赖注入）。
        /// </summary>
        [Inject]
        public partial ImageHandlerService ImageHandlerService { get; set; }

        /// <summary>
        /// 获取或设置模组设置服务（依赖注入）。
        /// </summary>
        [Inject]
        public partial ModSettingsService ModSettingsService { get; set; }

        /// <summary>
        /// 获取或设置通知管理器（依赖注入）。
        /// </summary>
        [Inject]
        public partial NotificationManager NotificationManager { get; set; }

        private readonly ModModel _modModel;
        private Uri? _originalImagePath;

        /// <summary>
        /// 获取模组 ID。
        /// </summary>
        public Guid Id => _modModel.Id;

        /// <summary>
        /// 获取模组所属的可改装对象。
        /// </summary>
        public IModdableObject Character => _modModel.Character;

        /// <summary>
        /// 获取模组显示名称。
        /// </summary>
        public string Name => _modModel.Name;

        /// <summary>
        /// 获取模组作者。
        /// </summary>
        public string Author => _modModel.Author;

        /// <summary>
        /// 获取模组添加时间。
        /// </summary>
        public DateTime DateAdded => _modModel.DateAdded;

        /// <summary>
        /// 获取用于显示的添加日期文本。
        /// </summary>
        public string DateAddedView => $"Added to JASM on: {DateAdded}";

        /// <summary>
        /// 获取从添加到当前时刻经过的时间。
        /// </summary>
        public TimeSpan TimeSinceAdded => DateTime.Now - DateAdded;

        /// <summary>
        /// 获取格式化后的“距今时间”文本。
        /// </summary>
        public string TimeSinceFormated => FormaterHelpers.FormatTimeSinceAdded(TimeSinceAdded);

        /// <summary>
        /// 获取模组图片路径。
        /// </summary>
        public Uri ImagePath => _modModel.ImagePath;

        /// <summary>
        /// 获取模组来源链接；未设置时返回 <c>null</c>。
        /// </summary>
        public Uri? ModUrl => string.IsNullOrWhiteSpace(_modModel.ModUrl) ? null : new Uri(_modModel.ModUrl);

        /// <summary>
        /// 获取是否存在模组来源链接。
        /// </summary>
        public bool HasModUrl => ModUrl is not null;

        /// <summary>
        /// 获取显示自定义名称与文件夹名的工具提示文本。
        /// </summary>
        public string NameTooltip => $"Custom Name: {Name}\nFolder Name: {FolderName}";

        /// <summary>
        /// 获取切换按钮的文本（启用时显示 Disable，禁用时显示 Enable）。
        /// </summary>
        public string ButtonText => _modModel.IsEnabled ? "Disable" : "Enable";

        /// <summary>
        /// 获取或设置模组文件夹名称，变更时同步刷新工具提示。
        /// </summary>
        public string FolderName
        {
            get => _modModel.FolderName;
            set
            {
                _modModel.FolderName = value;
                OnPropertyChanged(nameof(NameTooltip));
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// 获取或设置模组文件夹路径，变更时同步刷新工具提示。
        /// </summary>
        public string FolderPath
        {
            get => _modModel.FolderPath;
            set
            {
                _modModel.FolderPath = value;
                OnPropertyChanged(nameof(NameTooltip));
                OnPropertyChanged();
            }
        }

        /// <summary>
        /// 获取切换按钮样式：启用时使用强调按钮样式，否则使用默认按钮样式。
        /// </summary>
        public Style? ButtonStyle => _modModel.IsEnabled
            ? (Style)Application.Current.Resources["AccentButtonStyle"]
            : (Style)Application.Current.Resources["DefaultButtonStyle"];

        /// <summary>
        /// 获取或设置模组是否已启用，变更时刷新按钮文本与样式。
        /// </summary>
        public bool IsEnabled
        {
            get => _modModel.IsEnabled;
            set
            {
                _modModel.IsEnabled = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(ButtonText));
                OnPropertyChanged(nameof(ButtonStyle));
            }
        }

        /// <summary>
        /// 获取当前图片是否与最近一次保存的图片不同，即是否可以保存。
        /// </summary>
        public bool CanSaveImage => ImagePath != _originalImagePath;

        /// <summary>
        /// 初始化模组网格项视图模型。
        /// </summary>
        /// <param name="modModel">底层模组模型。</param>
        /// <param name="toggleModCommand">切换启用状态的命令。</param>
        /// <param name="openModFolderCommand">打开模组文件夹的命令。</param>
        /// <param name="openModUrlCommand">打开模组链接的命令。</param>
        /// <param name="deleteModCommand">删除模组的命令。</param>
        public ModGridItemVm(
            ModModel modModel,
            IAsyncRelayCommand toggleModCommand,
            IAsyncRelayCommand openModFolderCommand,
            IAsyncRelayCommand openModUrlCommand,
            IAsyncRelayCommand deleteModCommand
        )
        {
            _modModel = modModel;
            _originalImagePath = modModel.ImagePath;
            ToggleModCommand = toggleModCommand;
            OpenModFolderCommand = openModFolderCommand;
            OpenModUrlCommand = openModUrlCommand;
            DeleteModCommand = deleteModCommand;
        }


        /// <summary>
        /// 获取切换启用状态的命令。
        /// </summary>
        public IAsyncRelayCommand ToggleModCommand { get; }

        /// <summary>
        /// 获取打开模组文件夹的命令。
        /// </summary>
        public IAsyncRelayCommand OpenModFolderCommand { get; }

        /// <summary>
        /// 获取打开模组链接的命令。
        /// </summary>
        public IAsyncRelayCommand OpenModUrlCommand { get; }

        /// <summary>
        /// 获取删除模组的命令。
        /// </summary>
        public IAsyncRelayCommand DeleteModCommand { get; }

        /// <summary>
        /// 获取从剪贴板粘贴图片作为模组图片的命令。
        /// </summary>
        public IAsyncRelayCommand PasteImageFromClipboardCommand => new AsyncRelayCommand(async () =>
        {
            var imageHandlerService = ImageHandlerService;

            var clipboardHasValidImageResult = await imageHandlerService.ClipboardContainsImageAsync();
            if (!clipboardHasValidImageResult.Result)
            {
                return;
            }

            var imagePath = await imageHandlerService.GetImageFromClipboardAsync(clipboardHasValidImageResult.DataPackage);
            if (imagePath == null)
            {
                return;
            }

            _modModel.ImagePath = imagePath;
            OnPropertyChanged(nameof(ImagePath));
            OnPropertyChanged(nameof(CanSaveImage));
        });

        public IRelayCommand ClearImageCommand => new RelayCommand(() =>
        {
            _modModel.ImagePath = global::GIMI_ModManager.WinUI.Services.ImageHandlerService.StaticPlaceholderImageUri;
            OnPropertyChanged(nameof(ImagePath));
            OnPropertyChanged(nameof(CanSaveImage));
        });

        public IAsyncRelayCommand SaveImageCommand => new AsyncRelayCommand(async () =>
        {
            var modSettingsService = ModSettingsService;
            var notificationService = NotificationManager;

            try
            {
                var updateRequest = new UpdateSettingsRequest
                {
                    SetImagePath = ImagePath
                };

                var result = await modSettingsService.SaveSettingsAsync(Id, updateRequest);

                if (result?.Notification is not null)
                    notificationService.ShowNotification(result.Notification);

                _originalImagePath = ImagePath;
                OnPropertyChanged(nameof(CanSaveImage));
            }
            catch (Exception e)
            {
                notificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/FailedToSaveImage", "Failed to save image"), e.Message, null);
            }
        },
        () => CanSaveImage);
    }
}