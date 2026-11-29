using GIMI_ModManager.Core.Contracts.Services;
using GIMI_ModManager.Core.Helpers;
using System.Text;
using System.Text.Json;

namespace GIMI_ModManager.Core.Services;

public class FileService : IFileService
{
    private readonly Lock _fileLock = new();

    public T Read<T>(string folderPath, string fileName) where T : new()
    {
        var path = Path.Combine(folderPath, fileName);
        if (!File.Exists(path))
            return new T();

        lock (_fileLock)
        {
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<T>(json, Json.Options) ?? new T();
        }
    }

    public void Save<T>(string folderPath, string fileName, T content, bool serializeContent = true)
    {
        if (!Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }


        var fileContent = serializeContent
            ? JsonSerializer.Serialize(content, Json.Options)
            : content?.ToString();

        lock (_fileLock)
        {
            File.WriteAllText(Path.Combine(folderPath, fileName), fileContent, Encoding.UTF8);
        }
    }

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