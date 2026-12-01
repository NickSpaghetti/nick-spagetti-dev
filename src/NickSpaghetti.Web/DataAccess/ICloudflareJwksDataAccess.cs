namespace NickSpaghetti.Web.DataAccess;

public interface ICloudflareJwksDataAccess
{
    ValueTask<string> FetchJwksJsonAsync(Uri certsUri, CancellationToken cancellationToken = default);
}
