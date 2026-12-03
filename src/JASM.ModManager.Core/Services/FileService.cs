using JASM.ModManager.Core.Contracts.Services;
using JASM.ModManager.Core.Helpers;
using System.Text;
using System.Text.Json;

namespace JASM.ModManager.Core.Services;

/// <summary>
/// <see cref="IFileService"/> 的默认实现：使用 System.Text.Json 序列化，
/// 并通过“先写临时文件再替换”的方式保证写入的原子性。
/// </summary>
public class FileService : IFileService
{
    // 保护文件读、写、删操作的进程内互斥锁，避免同一实例被并发访问时相互干扰。
    private readonly Lock _fileLock = new();

    /// <summary>
    /// 读取并反序列化指定文件；文件缺失、为空或内容损坏时返回新的 <typeparamref name="T"/> 实例。
    /// </summary>
    public T Read<T>(string folderPath, string fileName) where T : new()
    {
        var path = Path.Combine(folderPath, fileName);
        if (!File.Exists(path))
            return new T(); // 文件尚不存在，视为还没有任何设置。

        lock (_fileLock)
        {
            var json = File.ReadAllText(path);

            // 旧版本会创建 0 字节的占位文件，写入中断也可能留下被截断的内容。
            // 这两种情况下反序列化都会抛异常，因此统一按“尚无设置”处理，避免调用方崩溃。
            if (string.IsNullOrWhiteSpace(json))
                return new T();

            try
            {
                return JsonSerializer.Deserialize<T>(json, Json.Options) ?? new T();
            }
            catch (JsonException)
            {
                // 内容不是合法 JSON：同样按“尚无设置”处理，而不是把异常抛给调用方。
                return new T();
            }
        }
    }

    /// <summary>
    /// 原子地保存内容：先写入同目录的临时文件，再替换目标文件，避免写入中断把原文件截断为 0 字节。
    /// </summary>
    public void Save<T>(string folderPath, string fileName, T content)
    {
        // 目录不存在时先创建，保证后续写入有落点。
        if (!Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }

        // 字符串视为已序列化好的 JSON 直接写入；null 与空白字符串统一写成 JSON 的 null 字面量。
        var fileContent = content switch
        {
            null => "null",
            string s when string.IsNullOrWhiteSpace(s) => "null",
            string s => s,
            _ => JsonSerializer.Serialize(content, Json.Options)
        };

        var path = Path.Combine(folderPath, fileName);
        var tempPath = Path.Combine(folderPath, $".{fileName}.{Guid.NewGuid():N}.tmp");

        lock (_fileLock)
        {
            try
            {
                // 先写同目录下的临时文件，再整体替换目标文件；
                // 这样即使写入过程中断，也不会把已有的设置文件截断成 0 字节。
                File.WriteAllText(tempPath, fileContent, Encoding.UTF8);
                File.Move(tempPath, path, overwrite: true);
            }
            finally
            {
                if (File.Exists(tempPath))
                    File.Delete(tempPath);
            }
        }
    }

    /// <summary>
    /// 删除指定文件；文件不存在时直接返回。
    /// </summary>
    public void Delete(string folderPath, string fileName)
    {
        if (!File.Exists(Path.Combine(folderPath, fileName)))
            return;

        lock (_fileLock)
        {
            File.Delete(Path.Combine(folderPath, fileName));
        }
    }
}