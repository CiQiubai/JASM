namespace GIMI_ModManager.WinUI
{
    /// <summary>
    /// 应用程序入口点：初始化 WinRT COM 封装，并在 STA 线程上启动 WinUI 3 应用宿主。
    /// </summary>
    internal static class Program
    {
        /// <summary>
        /// 初始化 COM 封装后启动 XAML 应用，并在当前线程上安装 DispatcherQueue 同步上下文，最后创建 <see cref="App"/>。
        /// </summary>
        /// <param name="args">传递给应用的命令行参数。</param>
        [global::System.STAThreadAttribute]
        static void Main(string[] args)
        {
            global::WinRT.ComWrappersSupport.InitializeComWrappers();
            global::Microsoft.UI.Xaml.Application.Start((p) =>
            {
                var context = new global::Microsoft.UI.Dispatching.DispatcherQueueSynchronizationContext(global::Microsoft.UI.Dispatching.DispatcherQueue.GetForCurrentThread());
                global::System.Threading.SynchronizationContext.SetSynchronizationContext(context);

                new App(args);
            });
        }
    }
}
