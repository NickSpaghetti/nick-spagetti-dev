using NickSpaghetti.Web.Configuration;

namespace NickSpaghetti.Web.DataAccess;

public sealed class CloudflareJwksDataAccess(IHttpClientFactory httpClientFactory) : ICloudflareJwksDataAccess
{
    public async ValueTask<string> FetchJwksJsonAsync(Uri certsUri, CancellationToken cancellationToken = default)
    {
        using HttpClient httpClient = httpClientFactory.CreateClient(HttpClientNames.CloudflareJwks);
        return await httpClient.GetStringAsync(certsUri, cancellationToken).ConfigureAwait(false);
    }
}
