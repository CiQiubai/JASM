using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using GIMI_ModManager.Core.Services.GameBanana.Models;
using GIMI_ModManager.WinUI.Helpers;

namespace GIMI_ModManager.WinUI.ViewModels.ModPageViewModels;

/// <summary>
/// 模组详情页中单个可下载文件的视图模型，暴露文件信息、下载/安装状态与相关命令。
/// </summary>
public partial class ModFileInfoVm : ObservableObject
{
    private readonly ModFileInfo _modFileInfo;

    /// <summary>
    /// 获取所属模组 ID。
    /// </summary>
    public string ModId => _modFileInfo.ModId;

    /// <summary>
    /// 获取文件 ID。
    /// </summary>
    public string FileId => _modFileInfo.FileId;

    /// <summary>
    /// 获取文件名。
    /// </summary>
    public string FileName => _modFileInfo.FileName;

    /// <summary>
    /// 获取文件添加时间。
    /// </summary>
    public DateTime DateAdded => _modFileInfo.DateAdded;

    /// <summary>
    /// 获取用于工具提示显示的添加时间文本。
    /// </summary>
    public string DateAddedTooltipFormat => $"Submitted: {DateAdded}";

    /// <summary>
    /// 获取从添加到当前时刻经过的时间。
    /// </summary>
    public TimeSpan Age => DateTime.Now - DateAdded;

    /// <summary>
    /// 获取格式化后的“距今时间”文本。
    /// </summary>
    public string AgeFormated => FormaterHelpers.FormatTimeSinceAdded(Age);

    /// <summary>
    /// 获取文件描述。
    /// </summary>
    public string Description => _modFileInfo.Description;

    /// <summary>
    /// 获取文件的 MD5 校验值。
    /// </summary>
    public string Md5Hash => _modFileInfo.Md5Checksum;

    /// <summary>
    /// 获取或设置该文件是否为新增文件。
    /// </summary>
    [ObservableProperty]
    public partial bool IsNew { get; set; }

    /// <summary>
    /// 获取或设置当前是否正在忙碌（下载或安装中）。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(InstallCommand))]
    [NotifyPropertyChangedFor(nameof(IsNotBusy))]
    public partial bool IsBusy { get; set; }

    /// <summary>
    /// 获取是否不在忙碌状态。
    /// </summary>
    public bool IsNotBusy => !IsBusy;

    /// <summary>
    /// 获取或设置当前安装状态。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DownloadCommand), nameof(InstallCommand))]
    [NotifyPropertyChangedFor(nameof(ShowDownloadButton), nameof(ShowInstallButton))]
    public partial InstallStatus Status { get; set; } = InstallStatus.NotStarted;

    /// <summary>
    /// 获取或设置下载进度百分比。
    /// </summary>
    [ObservableProperty]
    public partial int DownloadProgress { get; set; }

    /// <summary>
    /// 获取或设置已下载的压缩包文件；为空表示尚未下载。
    /// </summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(InstallCommand), nameof(DownloadCommand))]
    public partial FileInfo? ArchiveFile { get; set; }

    /// <summary>
    /// 获取用于向 <see cref="DownloadProgress"/> 汇报进度的进度对象。
    /// </summary>
    public IProgress<int> Progress { get; }

    /// <summary>
    /// 获取是否应显示下载按钮。
    /// </summary>
    public bool ShowDownloadButton => Status is InstallStatus.NotStarted or InstallStatus.Downloading;

    /// <summary>
    /// 获取是否应显示安装按钮。
    /// </summary>
    public bool ShowInstallButton =>
        Status is InstallStatus.Downloaded or InstallStatus.Installing or InstallStatus.Installed;

    /// <summary>
    /// 初始化文件信息视图模型。
    /// </summary>
    /// <param name="modFileInfo">底层文件信息模型。</param>
    /// <param name="downloadCommand">下载命令。</param>
    /// <param name="installCommand">安装命令。</param>
    public ModFileInfoVm(ModFileInfo modFileInfo,
        IAsyncRelayCommand downloadCommand, IAsyncRelayCommand installCommand)
    {
        _modFileInfo = modFileInfo;
        DownloadCommand = downloadCommand;
        InstallCommand = installCommand;
        Progress = new Progress<int>(i => DownloadProgress = i);
    }

    /// <summary>
    /// 获取下载命令。
    /// </summary>
    public IAsyncRelayCommand DownloadCommand { get; }

    /// <summary>
    /// 获取安装命令。
    /// </summary>
    public IAsyncRelayCommand InstallCommand { get; }

    /// <summary>
    /// 文件的安装状态。
    /// </summary>
    public enum InstallStatus
    {
        /// <summary>尚未开始。</summary>
        NotStarted,

        /// <summary>正在从 GameBanana 下载。</summary>
        Downloading,

        /// <summary>已从 GameBanana 下载完成。</summary>
        Downloaded,

        /// <summary>正在安装到游戏，模组安装窗口已打开。</summary>
        Installing,

        /// <summary>已安装到游戏。</summary>
        Installed
    }
}