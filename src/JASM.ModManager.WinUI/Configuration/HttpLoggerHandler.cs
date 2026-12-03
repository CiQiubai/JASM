using Microsoft.Extensions.Logging;
using System.Reflection;

namespace JASM.ModManager.WinUI.Configuration;

/// <summary>
/// HTTP 消息处理器：记录每个请求的调试日志，并对失败响应额外记录信息级别的诊断日志（含 JASM 版本号）。
/// </summary>
public class HttpLoggerHandler(ILogger<HttpLoggerHandler> logger) : DelegatingHandler
{
    private readonly ILogger<HttpLoggerHandler> _logger = logger;

    // 预先取出版本号，避免每次失败响应时重复反射
    private readonly string _version = Assembly.GetExecutingAssembly().GetName().Version!.ToString();

    /// <summary>
    /// 记录请求信息后转发给内部处理器，并根据响应状态码记录不同级别的日志。
    /// </summary>
    /// <param name="request">要发送的 HTTP 请求。</param>
    /// <param name="cancellationToken">取消令牌。</param>
    /// <returns>内部处理器返回的响应。</returns>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        _logger.LogDebug("Sending Request: {METHOD} -> {URI}", request.Method, request.RequestUri);

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);


        if (response.IsSuccessStatusCode)
        {
            _logger.LogDebug("Received Response: {Uri} -> {StatusCode}", request.RequestUri, response.StatusCode);
        }
        else
        {
            // 失败响应附带版本号，便于排查线上问题
            _logger.LogInformation("Non Success Response Received: {METHOD} {Uri} -> {StatusCode}\n\tJASM-version: {Version}",
                request.Method, request.RequestUri, response.StatusCode, _version);
        }

        return response;
    }
}