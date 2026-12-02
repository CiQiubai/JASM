using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using GIMI_ModManager.WinUI.Services.AppManagement;
using Microsoft.UI.Xaml;
using Windows.ApplicationModel.DataTransfer;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;

namespace GIMI_ModManager.WinUI.Services;

/// <summary>
/// 图片处理服务：负责图片选择、下载、剪贴板交互，以及将图片缓存到临时目录。
/// </summary>
public class ImageHandlerService
{
    private readonly string _tmpFolder;

    /// <summary>占位图片的 URI。</summary>
    public Uri PlaceholderImageUri => StaticPlaceholderImageUri;

    /// <summary>占位图片的静态 URI。</summary>
    public static Uri StaticPlaceholderImageUri => Models.PlaceholderImage.Uri;

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWindowManagerService _windowManagerService;

    /// <summary>创建图片处理服务。</summary>
    /// <param name="httpClientFactory">用于下载网络图片的 HttpClient 工厂。</param>
    /// <param name="pathProvider">提供临时目录路径的提供者。</param>
    /// <param name="windowManagerService">窗口管理服务，用于在未显式传入窗口时绑定文件选择器。</param>
    public ImageHandlerService(IHttpClientFactory httpClientFactory, IAppPathProvider pathProvider,
        IWindowManagerService windowManagerService)
    {
        _httpClientFactory = httpClientFactory;
        _windowManagerService = windowManagerService;
        _tmpFolder = Path.Combine(pathProvider.TempDirectory, "Images");
    }

    /// <summary>占位图片的本地文件路径。</summary>
    public string PlaceholderImagePath => StaticPlaceholderImageUri.LocalPath;

    /// <summary>弹出文件选择器让用户选择图片。</summary>
    /// <param name="copyToTmpFolder">是否将选中的图片复制到临时目录。</param>
    /// <param name="window">用于初始化选择器的窗口；为空时使用主窗口。</param>
    /// <returns>选中的图片文件；用户取消时返回 <see langword="null"/>。</returns>
    public async Task<IStorageFile?> PickImageAsync(bool copyToTmpFolder = true, Window? window = null)
    {
        var filePicker = new FileOpenPicker();
        foreach (var supportedImageExtension in Constants.SupportedImageExtensions)
            filePicker.FileTypeFilter.Add(supportedImageExtension);

        filePicker.SuggestedStartLocation = PickerLocationId.PicturesLibrary;
        filePicker.SettingsIdentifier = "PickImage";

        // WinUI 桌面应用中，选择器必须关联到窗口句柄才能正常弹出
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(window ?? _windowManagerService.MainWindow);
        WinRT.Interop.InitializeWithWindow.Initialize(filePicker, hwnd);

        var file = await filePicker.PickSingleFileAsync();

        if (file == null)
            return null;

        if (copyToTmpFolder)
            file = await CopyImageToTmpFolder(file);

        return file;
    }


    /// <summary>下载网络图片并保存到临时目录。</summary>
    /// <param name="url">图片地址，必须为绝对的 https 地址且扩展名受支持。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>下载后的临时文件。</returns>
    public async Task<StorageFile> DownloadImageAsync(Uri url, CancellationToken cancellationToken = default)
    {
        if (url.Scheme != Uri.UriSchemeHttps)
            throw new ArgumentException("Url must be https", nameof(url));

        if (!url.IsAbsoluteUri)
            throw new ArgumentException("Url must be absolute", nameof(url));


        if (!Constants.SupportedImageExtensions.Contains(Path.GetExtension(url.AbsolutePath)))
        {
            var invalidExtension = Path.GetExtension(url.AbsolutePath);

            invalidExtension = string.IsNullOrWhiteSpace(invalidExtension)
                ? "Could determine extension"
                : invalidExtension;

            throw new ArgumentException($"Url must be a valid image url. Invalid extension: {invalidExtension}");
        }

        var tmpFolder = new DirectoryInfo(_tmpFolder);

        // 使用 GUID 命名避免并发下载时文件名冲突
        var tmpFile = Path.Combine(tmpFolder.FullName,
            $"WEB_DOWNLOAD_{Guid.NewGuid():N}{Path.GetExtension(url.ToString())}");


        if (!tmpFolder.Exists)
            tmpFolder.Create();

        var client = _httpClientFactory.CreateClient();

        await using var responseStream = await client.GetStreamAsync(url, cancellationToken).ConfigureAwait(false);

        await using var fileStream = File.Create(tmpFile);
        await responseStream.CopyToAsync(fileStream, cancellationToken).ConfigureAwait(false);

        return await StorageFile.GetFileFromPathAsync(tmpFile);
    }


    /// <summary>将图片复制到系统剪贴板（同时以位图和文件形式提供）。</summary>
    /// <param name="file">要复制的图片文件。</param>
    public static Task CopyImageToClipboardAsync(StorageFile file)
    {
        ArgumentNullException.ThrowIfNull(file, nameof(file));

        var package = new DataPackage
        {
            RequestedOperation = DataPackageOperation.Copy
        };


        var imageStream = RandomAccessStreamReference.CreateFromFile(file);
        package.SetBitmap(imageStream);
        package.SetStorageItems([file]);

        Clipboard.SetContent(package);
        Clipboard.Flush();
        return Task.CompletedTask;
    }

    /// <summary>剪贴板内容检查结果。</summary>
    /// <param name="Result">剪贴板是否包含可用的图片。</param>
    /// <param name="DataPackage">已获取的剪贴板内容，可复用以避免重复读取。</param>
    public record ClipboardContainsImageResult(bool Result, DataPackageView? DataPackage = null);

    /// <summary>检查剪贴板中是否包含图片（位图或受支持扩展名的文件）。</summary>
    /// <returns>检查结果及剪贴板内容。</returns>
    public async Task<ClipboardContainsImageResult> ClipboardContainsImageAsync()
    {
        var package = Clipboard.GetContent();
        if (package is null)
            return new ClipboardContainsImageResult(false, package);

        if (package.Contains(StandardDataFormats.Bitmap))
            return new ClipboardContainsImageResult(true, package);


        if (!package.Contains(StandardDataFormats.StorageItems))
            return new ClipboardContainsImageResult(false, package);

        var storageItems = await package.GetStorageItemsAsync();

        var containsValidFileExtension =
            storageItems.Any(item => Constants.SupportedImageExtensions.Contains(Path.GetExtension(item.Name), StringComparer.OrdinalIgnoreCase));

        return new ClipboardContainsImageResult(containsValidFileExtension, package);
    }

    /// <summary>从剪贴板获取图片并复制到临时目录。</summary>
    /// <param name="clipboardContent">已获取的剪贴板内容；为空时自行读取。</param>
    /// <returns>临时图片文件的 URI；剪贴板无可用图片时返回 <see langword="null"/>。</returns>
    public async Task<Uri?> GetImageFromClipboardAsync(DataPackageView? clipboardContent = null)
    {
        // 如果剪贴板内容已经获取过，则直接重用
        // 先调用 Clipboard.GetContent() 再调用两次 GetStorageItemsAsync() 会抛出 COMException，至少看起来是这样
        // 重用已获取的剪贴板内容，避免重复调用引发 COMException

        var package = clipboardContent ?? await ClipboardContainsImageAsync() switch
        {
            (true, { } dataPackage) => dataPackage,
            _ => null
        };


        if (package is null)
            return null;

        if (package.Contains(StandardDataFormats.StorageItems))
        {
            var storageItems = await package.GetStorageItemsAsync();

            var imageFile = storageItems.FirstOrDefault(item =>
                Constants.SupportedImageExtensions.Contains(Path.GetExtension(item.Name), StringComparer.OrdinalIgnoreCase));

            if (imageFile is null || !File.Exists(imageFile.Path))
                return null;

            var copiedImage = await CopyImageToTmpFolder(await StorageFile.GetFileFromPathAsync(imageFile.Path))
                .ConfigureAwait(false);

            return new Uri(copiedImage.Path);
        }

        if (!package.Contains(StandardDataFormats.Bitmap))
            return null;

        var imageStream = await package.GetBitmapAsync();
        var availableFormats = package.AvailableFormats;

        var fileExtension = Constants.SupportedImageExtensions.FirstOrDefault(supportedFormat =>
            availableFormats.Any(availableFormat =>
                availableFormat.TrimStart('.')
                    .Equals(supportedFormat.TrimStart('.'), StringComparison.OrdinalIgnoreCase)));

        if (fileExtension is null)
            return null;

        using var stream = await imageStream.OpenReadAsync();

        var tmpFile = await CopyStreamToTmpFolder(stream.AsStreamForRead(), fileExtension);

        return new Uri(tmpFile.Path);
    }

    private async Task<StorageFile> CopyStreamToTmpFolder(Stream stream, string extensionWithDot)
    {
        var tmpFolder = new DirectoryInfo(_tmpFolder);

        if (!tmpFolder.Exists)
            tmpFolder.Create();

        var tmpFile = Path.Combine(tmpFolder.FullName,
            $"STREAM_DOWNLOAD_{Guid.NewGuid():N}{extensionWithDot}");

        await using var fileStream = File.Create(tmpFile);
        await stream.CopyToAsync(fileStream);

        return await StorageFile.GetFileFromPathAsync(tmpFile);
    }

    private async Task<StorageFile> CopyImageToTmpFolder(StorageFile file)
    {
        var tmpFolder = new DirectoryInfo(_tmpFolder);

        if (!tmpFolder.Exists)
            tmpFolder.Create();

        var tmpFile = new FileInfo(Path.Combine(tmpFolder.FullName, file.Name));
        if (tmpFile.Exists)
            tmpFile.Delete();

        var tmpImage = await file.CopyAsync(await StorageFolder.GetFolderFromPathAsync(tmpFolder.FullName));
        var extension = tmpImage.FileType;

        var newFileName = $"{Path.GetFileNameWithoutExtension(tmpImage.Name)}_{Guid.NewGuid()}{extension}";

        await tmpImage.RenameAsync(newFileName);

        return tmpImage;
    }

    /// <summary>将指定 URI 指向的图片复制到临时目录；支持 https 下载与本地文件。</summary>
    /// <param name="uri">图片的 URI。</param>
    /// <returns>临时图片文件；URI 为空或不受支持时返回 <see langword="null"/>。</returns>
    public async Task<StorageFile?> CopyImageToTmpFolder(Uri? uri)
    {
        if (uri is null)
            return null;

        if (uri.Scheme == Uri.UriSchemeHttps && uri.IsAbsoluteUri)
        {
            return await DownloadImageAsync(uri).ConfigureAwait(false);
        }

        if (uri.Scheme == Uri.UriSchemeFile)
        {
            var file = await StorageFile.GetFileFromPathAsync(uri.LocalPath);
            return await CopyImageToTmpFolder(file).ConfigureAwait(false);
        }

        return null;
    }
}