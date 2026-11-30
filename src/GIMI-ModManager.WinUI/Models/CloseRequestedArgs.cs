namespace GIMI_ModManager.WinUI.Models;

/// <summary>
/// Result of a modal window/page that the user can close, produced by the page and consumed by the
/// <c>InstallMonitor</c> in the service layer. It lives in <c>Models</c> rather than next to a ViewModel
/// so that <c>Services</c> can consume it without depending on <c>ViewModels</c>.
/// </summary>
public class CloseRequestedArgs : EventArgs
{
    public CloseReasons CloseReason { get; }
    public Exception? Exception { get; }

    public CloseRequestedArgs(CloseReasons closeReason, Exception? exception = null)
    {
        CloseReason = closeReason;
        Exception = exception;
    }


    public enum CloseReasons
    {
        Canceled,
        Success,
        Error
    }
}
