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

            // Older builds created zero-byte placeholder files, and an interrupted write can
            // leave truncated content behind. Deserialize throws on both, so treat them as
            // "no settings yet" instead of crashing the caller.
            if (string.IsNullOrWhiteSpace(json))
                return new T();

            try
            {
                return JsonSerializer.Deserialize<T>(json, Json.Options) ?? new T();
            }
            catch (JsonException)
            {
                return new T();
            }
        }
    }

    public void Save<T>(string folderPath, string fileName, T content)
    {
        if (!Directory.Exists(folderPath))
        {
            Directory.CreateDirectory(folderPath);
        }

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
                // Write to a sibling temp file and swap it in, so a write that is interrupted
                // can never truncate the existing settings file to zero bytes.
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