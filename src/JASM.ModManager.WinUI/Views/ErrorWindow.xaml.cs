using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml;

namespace JASM.ModManager.WinUI.Views;

/// <summary>
/// 未处理异常时弹出的错误窗口，展示异常消息与堆栈。
/// </summary>
public sealed partial class ErrorWindow : WindowEx
{
    /// <summary>
    /// 错误窗口的视图模型，包含格式化后的异常信息。
    /// </summary>
    public ErrorWindowViewModel ViewModel { get; }


    /// <summary>
    /// 初始化错误窗口，并让窗口随主窗口关闭而关闭。
    /// </summary>
    /// <param name="exception">需要展示的异常。</param>
    /// <param name="onErrorWindowClose">窗口关闭后执行的回调。</param>
    /// <param name="mainWindow">应用主窗口；它关闭时一并关闭错误窗口，为 <see langword="null"/> 时不联动。</param>
    public ErrorWindow(Exception exception, Action onErrorWindowClose, WindowEx? mainWindow)
    {
        // 主窗口关闭时同步关闭错误窗口，避免遗留后台窗口；启动早期主窗口可能尚未创建
        if (mainWindow is not null)
            mainWindow.Closed += (sender, args) => Close();

        Closed += (sender, args) => onErrorWindowClose();

        InitializeComponent();
        ViewModel = new ErrorWindowViewModel(exception);
    }
}

/// <summary>
/// 错误窗口的视图模型，从异常中提取消息与堆栈并隐藏用户名等敏感信息。
/// </summary>
public partial class ErrorWindowViewModel : ObservableRecipient
{
    /// <summary>
    /// 根据异常构造视图模型，并同步填充内部异常相关内容。
    /// </summary>
    /// <param name="exception">需要展示的异常。</param>
    public ErrorWindowViewModel(Exception exception)
    {
        ExceptionMessage = StripUsername(exception.Message);
        ExceptionStackTrace = StripUsername(exception?.ToString() ?? "No stack trace available");
        HasInnerException = exception?.InnerException != null ? Visibility.Visible : Visibility.Collapsed;
        InnerExceptionMessage = StripUsername(exception?.InnerException?.Message ?? "No inner exception available");
        InnerExceptionStackTrace =
            StripUsername(exception?.InnerException?.ToString() ?? "No inner stack trace available");
    }

    /// <summary>
    /// 异常消息（已脱敏）。
    /// </summary>
    [ObservableProperty]
    public partial string ExceptionMessage { get; set; }

    /// <summary>
    /// 异常完整堆栈（已脱敏）。
    /// </summary>
    [ObservableProperty]
    public partial string ExceptionStackTrace { get; set; }

    /// <summary>
    /// 内部异常区域的可见性。
    /// </summary>
    [ObservableProperty]
    public partial Visibility HasInnerException { get; set; }

    /// <summary>
    /// 内部异常消息（已脱敏）。
    /// </summary>
    [ObservableProperty]
    public partial string InnerExceptionMessage { get; set; }

    /// <summary>
    /// 内部异常完整堆栈（已脱敏）。
    /// </summary>
    [ObservableProperty]
    public partial string InnerExceptionStackTrace { get; set; }


    /// <summary>
    /// 将文本中的当前 Windows 用户名替换为占位符，避免把用户信息暴露在错误报告中。
    /// </summary>
    /// <param name="string">待脱敏的文本。</param>
    /// <returns>脱敏后的文本。</returns>
    private string StripUsername(string @string)
    {
        // WindowsIdentity 返回的形式为 DOMAIN\UserName，这里只取用户名部分
        var userName = System.Security.Principal.WindowsIdentity.GetCurrent().Name;

        if (userName.Contains("\\"))
        {
            var name = userName.Split('\\').LastOrDefault();

            if (name != null)
                userName = name;
        }


        return @string.Replace(userName, "<username>", StringComparison.CurrentCultureIgnoreCase);
    }
}