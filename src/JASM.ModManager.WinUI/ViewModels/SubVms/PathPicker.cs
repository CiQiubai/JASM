using CommunityToolkit.Mvvm.ComponentModel;
using FluentValidation;
using JASM.ModManager.WinUI.Validators;
using Microsoft.UI.Xaml.Controls;
using System.Collections.ObjectModel;
using Windows.Storage.Pickers;

namespace JASM.ModManager.WinUI.ViewModels.SubVms;

/// <summary>
/// 路径选择器视图模型，维护所选路径、校验器集合及校验消息，并提供文件夹/文件浏览功能。
/// </summary>
public partial class PathPicker : ObservableRecipient, IPathValidatable
{
    /// <summary>
    /// 获取或设置当前选中的路径。
    /// </summary>
    [ObservableProperty]
    public partial string? Path { get; set; } = null;

    /// <summary>
    /// 获取是否已设置非空路径。
    /// </summary>
    public bool PathHasValue => !string.IsNullOrWhiteSpace(Path);

    /// <summary>
    /// 获取或设置路径当前是否有效（不存在错误级别消息）。
    /// </summary>
    [ObservableProperty]
    public partial bool IsValid { get; set; }

    /// <summary>
    /// 获取当前校验产生的消息集合。
    /// </summary>
    public ObservableCollection<InfoMessage> ValidationMessages { get; } = new();

    private readonly List<AbstractValidator<IPathValidatable>> _validators = new();

    /// <summary>
    /// 获取当前已注册的校验器只读集合。
    /// </summary>
    public ReadOnlyCollection<AbstractValidator<IPathValidatable>> Validators => _validators.AsReadOnly();

    /// <summary>
    /// 当 <see cref="IsValid"/> 发生变化时触发。
    /// </summary>
    public event EventHandler? IsValidChanged;

    private void RaiseIsValidChanged()
    {
        IsValidChanged?.Invoke(this, EventArgs.Empty);
    }

    /// <summary>
    /// 使用一组校验器初始化路径选择器。
    /// </summary>
    /// <param name="validators">要注册的校验器。</param>
    public PathPicker(params AbstractValidator<IPathValidatable>[] validators)
    {
        _validators.AddRange(validators);
    }

    /// <summary>
    /// 使用一组校验器初始化路径选择器。
    /// </summary>
    /// <param name="validators">要注册的校验器集合。</param>
    public PathPicker(IEnumerable<AbstractValidator<IPathValidatable>> validators)
    {
        _validators.AddRange(validators);
    }

    /// <summary>
    /// 替换校验器集合并立即重新校验当前路径。
    /// </summary>
    /// <param name="validators">新的校验器集合。</param>
    public void SetValidators(IEnumerable<AbstractValidator<IPathValidatable>> validators)
    {
        _validators.Clear();
        _validators.AddRange(validators);
        Validate();
    }

    /// <summary>
    /// 使用已注册的校验器校验路径，并更新校验消息与有效状态。
    /// </summary>
    /// <param name="pathToSett">可选的待校验路径；传入时会先设置到 <see cref="Path"/>。</param>
    public void Validate(string? pathToSett = null)
    {
        if (pathToSett is not null)
            Path = pathToSett;

        ValidationMessages.Clear();

        // 空路径直接判为无效，避免未选择目录时"保存"按钮仍然可用
        if (string.IsNullOrWhiteSpace(Path))
        {
            SetIsValid(false);
            return;
        }

        foreach (var validator in _validators)
        {
            var result = validator.Validate(this);
            if (!result.IsValid)
            {
                result.Errors.ForEach(error =>
                {
                    var severity = error.Severity switch
                    {
                        Severity.Warning => InfoBarSeverity.Warning,
                        Severity.Info => InfoBarSeverity.Informational,
                        _ => InfoBarSeverity.Error
                    };
                    ValidationMessages.Add(new InfoMessage(error.ErrorMessage, severity));
                });
            }
        }

        // 只有出现错误级别消息时路径才视为无效，警告/信息不影响有效性
        SetIsValid(ValidationMessages.All(message => message.Severity != InfoBarSeverity.Error));
    }

    private void SetIsValid(bool value)
    {
        if (IsValid == value)
            return;

        IsValid = value;
        RaiseIsValidChanged();
    }

    /// <summary>
    /// 打开文件夹选择器让用户选择路径。
    /// </summary>
    /// <param name="window">用于关联选择器对话框的宿主窗口。</param>
    public async Task BrowseFolderPathAsync(WindowEx window)
    {
        var folderPicker = new FolderPicker();
        folderPicker.FileTypeFilter.Add("*");
        // WinUI 3 的拾取器需要显式关联宿主窗口句柄
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        WinRT.Interop.InitializeWithWindow.Initialize(folderPicker, hwnd);

        var folder = await folderPicker.PickSingleFolderAsync();
        Path = folder?.Path;
    }

    /// <summary>
    /// 打开文件选择器让用户选择路径。
    /// </summary>
    /// <param name="window">用于关联选择器对话框的宿主窗口。</param>
    /// <param name="extensionFilter">文件扩展名筛选条件，默认允许所有文件。</param>
    public async Task BrowseFilePathAsync(WindowEx window, string extensionFilter = "*")
    {
        var filePicker = new FileOpenPicker();
        filePicker.FileTypeFilter.Add(extensionFilter);
        // WinUI 3 的拾取器需要显式关联宿主窗口句柄
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window);
        WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);

        var file = await filePicker.PickSingleFileAsync();
        Path = file?.Path;
    }
}

/// <summary>
/// 单条校验提示信息，包含文本与用于 InfoBar 显示的严重级别。
/// </summary>
public readonly struct InfoMessage
{
    /// <summary>
    /// 初始化校验提示信息。
    /// </summary>
    /// <param name="message">提示文本。</param>
    /// <param name="severity">提示级别，默认为信息。</param>
    public InfoMessage(string message, InfoBarSeverity severity = InfoBarSeverity.Informational)
    {
        Message = message ?? string.Empty;
        Severity = severity;
    }

    /// <summary>
    /// 获取提示文本。
    /// </summary>
    public string Message { get; }

    /// <summary>
    /// 获取提示级别。
    /// </summary>
    public InfoBarSeverity Severity { get; }
}