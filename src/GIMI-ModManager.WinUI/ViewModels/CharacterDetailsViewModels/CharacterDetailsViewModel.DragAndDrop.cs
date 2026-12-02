using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.Core.Services.GameBanana;
using Microsoft.Extensions.Logging;
using Windows.Storage;

namespace GIMI_ModManager.WinUI.ViewModels.CharacterDetailsViewModels;

public partial class CharacterDetailsViewModel
{
    /// <summary>
    /// 判断拖入的项目是否可作为模组处理：必须为单个文件夹或受支持的压缩包文件。
    /// </summary>
    /// <param name="items">拖入的存储项集合。</param>
    /// <returns>可以处理时返回 <c>true</c>。</returns>
    public bool CanDragDropMod(IReadOnlyList<IStorageItem>? items)
    {
        if (IsHardBusy)
            return false;

        if (items is null || items.Count != 1)
            return false;

        var mod = items.First();

        var isDirectory = Directory.Exists(mod.Path);

        // 文件夹直接视为可安装的模组目录
        if (isDirectory)
            return true;

        if (!File.Exists(mod.Path))
            return false;

        var fileExt = Path.GetExtension(mod.Name);

        // 仅接受受支持的压缩包扩展名
        if (fileExt.IsNullOrEmpty() || !Constants.SupportedArchiveTypes.Contains(fileExt))
            return false;


        return true;
    }

    /// <summary>
    /// 异步处理拖入的模组文件或文件夹，添加成功后排队刷新模组网格。
    /// </summary>
    /// <param name="items">拖入的存储项集合。</param>
    public async Task DragDropModAsync(IReadOnlyList<IStorageItem> items)
    {
        if (!CanDragDropMod(items))
        {
            NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/DragAndDropOperationFailed", "Drag And Drop operation failed"),
                Localizer.GetLocalizedStringOrDefault("/Notifications/TheOperationFailedBecauseTheSelectedItemIsNotAValidModFileOr", "The operation failed because the selected item is not a valid mod file or folder."),
                TimeSpan.FromSeconds(5));
            return;
        }

        await CommandWrapperAsync(true, async () =>
        {
            try
            {
                var installMonitor = await Task.Run(async () =>
                    await ModDragAndDropService.AddStorageItemFoldersAsync(_modList, items).ConfigureAwait(false), CancellationToken);

                // 安装任务完成后排队刷新模组网格，不等待安装本身结束
                if (installMonitor is not null)
                    _ = installMonitor.Task.ContinueWith((task) => ModGridVM.QueueModRefresh(), CancellationToken);
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error while adding storage items.");
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/DragAndDropOperationFailed", "Drag And Drop operation failed"),
                    $"An error occurred while adding the storage items. Reason:\n{e.Message}",
                    TimeSpan.FromSeconds(5));
            }
        }).ConfigureAwait(false);
    }

    /// <summary>
    /// 判断拖入的 URI 是否为有效的 GameBanana 模组链接（绝对 http/https 地址）。
    /// </summary>
    /// <param name="uri">拖入的 URI。</param>
    /// <returns>可以处理时返回 <c>true</c>。</returns>
    public bool CanDragDropModUrl(Uri? uri)
    {
        if (IsHardBusy)
            return false;

        if (uri is null)
            return false;

        if (!uri.IsAbsoluteUri)
            return false;

        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            return false;

        if (!GameBananaUrlHelper.TryGetModIdFromUrl(uri, out _))
            return false;

        return true;
    }

    /// <summary>
    /// 异步处理拖入的 GameBanana 模组链接。
    /// </summary>
    /// <param name="uri">GameBanana 模组链接。</param>
    public async Task DragDropModUrlAsync(Uri uri)
    {
        if (!CanDragDropModUrl(uri))
        {
            NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/DragAndDropOperationFailed", "Drag And Drop operation failed"),
                Localizer.GetLocalizedStringOrDefault("/Notifications/TheOperationFailedBecauseTheSelectedItemIsNotAValidHttpsGame", "The operation failed because the selected item is not a valid https GameBanana mod URL."),
                TimeSpan.FromSeconds(5));
            return;
        }

        await CommandWrapperAsync(true, async () =>
        {
            try
            {
                await ModDragAndDropService.AddModFromUrlAsync(_modList, uri);
            }
            catch (Exception e)
            {
                Logger.LogError(e, "Error opening mod page window");
                NotificationService.ShowNotification(Localizer.GetLocalizedStringOrDefault("/Notifications/ErrorOpeningModPageWindow", "Error opening mod page window"), e.Message, TimeSpan.FromSeconds(10));
            }
        }).ConfigureAwait(false);
    }
}