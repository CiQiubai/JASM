using System.Text.Json;

namespace JASM.ModManager.Core.Helpers;

/// <summary>
/// 项目内统一的 JSON 序列化入口，集中封装 <see cref="JsonSerializer"/> 的公共配置，
/// 避免各处自行创建 <see cref="JsonSerializerOptions"/> 导致读写行为不一致。
/// </summary>
public static class Json
{
    /// <summary>
    /// 全局共享的序列化选项：缩进输出与不区分大小写的读取，行为与旧的 Newtonsoft.Json 默认值保持一致。
    /// 该实例会被多处并发复用，请在初始化后保持只读，不要在运行时修改其属性。
    /// </summary>
    public static JsonSerializerOptions Options { get; } = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 将 JSON 字符串反序列化为指定类型。
    /// </summary>
    /// <typeparam name="T">目标类型。</typeparam>
    /// <param name="value">待反序列化的 JSON 文本。</param>
    /// <returns>反序列化结果；当 JSON 为 <c>null</c> 字面量时返回 <c>null</c>。</returns>
    public static T? ToObject<T>(string value)
    {
        return JsonSerializer.Deserialize<T>(value, Options);
    }

    /// <summary>
    /// 将对象序列化为 JSON 字符串。
    /// </summary>
    /// <param name="value">待序列化的对象。</param>
    /// <returns>按 <see cref="Options"/> 格式化后的 JSON 文本。</returns>
    public static string Stringify(object value)
    {
        return JsonSerializer.Serialize(value, Options);
    }
}