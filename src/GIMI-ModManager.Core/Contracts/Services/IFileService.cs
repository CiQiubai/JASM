namespace GIMI_ModManager.Core.Contracts.Services;

public interface IFileService
{
    /// <summary>
    /// Deserializes the file, returning a new <typeparamref name="T"/> when it is missing,
    /// empty, or does not contain valid JSON.
    /// </summary>
    T Read<T>(string folderPath, string fileName) where T : new();

    /// <summary>
    /// Writes the file atomically. Strings are written verbatim (already serialized JSON),
    /// other values are serialized, and a null content is persisted as the JSON null literal.
    /// </summary>
    void Save<T>(string folderPath, string fileName, T content);

    void Delete(string folderPath, string fileName);
}