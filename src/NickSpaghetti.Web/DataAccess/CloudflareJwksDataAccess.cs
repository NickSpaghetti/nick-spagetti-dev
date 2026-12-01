namespace NickSpaghetti.Web.DataAccess;

public interface ICloudflareJwksDataAccess
{
    ValueTask<string> FetchJwksJsonAsync(Uri certsUri, CancellationToken cancellationToken = default);
}

public sealed class CloudflareJwksDataAccess(IHttpClientFactory httpClientFactory) : ICloudflareJwksDataAccess
{
    public async ValueTask<string> FetchJwksJsonAsync(Uri certsUri, CancellationToken cancellationToken = default)
    {
        using HttpClient httpClient = httpClientFactory.CreateClient("cf-jwks");
        return await httpClient.GetStringAsync(certsUri, cancellationToken).ConfigureAwait(false);
    }
}
