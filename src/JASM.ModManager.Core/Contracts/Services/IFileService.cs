namespace JASM.ModManager.Core.Contracts.Services;

/// <summary>
/// 将设置对象以 JSON 形式持久化到磁盘的文件服务抽象。
/// </summary>
public interface IFileService
{
    /// <summary>
    /// 反序列化文件内容。当文件不存在、内容为空或不是合法 JSON 时，返回一个新的 <typeparamref name="T"/> 实例，
    /// 而不是抛出异常。
    /// </summary>
    /// <typeparam name="T">目标类型，必须具有无参构造函数。</typeparam>
    /// <param name="folderPath">文件所在目录。</param>
    /// <param name="fileName">文件名。</param>
    /// <returns>反序列化结果；无法读取时返回默认实例。</returns>
    T Read<T>(string folderPath, string fileName) where T : new();

    /// <summary>
    /// 原子地写入文件。字符串按原样写入（视为已序列化的 JSON），其他值会被序列化，
    /// <c>null</c> 内容则持久化为 JSON 的 <c>null</c> 字面量。
    /// </summary>
    /// <typeparam name="T">待写入内容的类型。</typeparam>
    /// <param name="folderPath">文件所在目录，不存在时会自动创建。</param>
    /// <param name="fileName">文件名。</param>
    /// <param name="content">要写入的内容。</param>
    void Save<T>(string folderPath, string fileName, T content);

    /// <summary>
    /// 删除指定文件；文件不存在时不做任何操作。
    /// </summary>
    /// <param name="folderPath">文件所在目录。</param>
    /// <param name="fileName">文件名。</param>
    void Delete(string folderPath, string fileName);
}