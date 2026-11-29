using Microsoft.Extensions.Logging;
using System.Reflection;

namespace GIMI_ModManager.WinUI.Configuration;

public partial class HttpLoggerHandler : DelegatingHandler
{
    [Inject]
    public partial ILogger<HttpLoggerHandler> Logger { get; set; }

    private readonly string _version = Assembly.GetExecutingAssembly().GetName().Version!.ToString();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Logger.LogDebug("Sending Request: {METHOD} -> {URI}", request.Method, request.RequestUri);

        var response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);


        if (response.IsSuccessStatusCode)
        {
            Logger.LogDebug("Received Response: {Uri} -> {StatusCode}", request.RequestUri, response.StatusCode);
        }
        else
        {
            Logger.LogInformation("Non Success Response Received: {METHOD} {Uri} -> {StatusCode}\n\tJASM-version: {Version}",
                request.Method, request.RequestUri, response.StatusCode, _version);
        }

        return response;
    }
}