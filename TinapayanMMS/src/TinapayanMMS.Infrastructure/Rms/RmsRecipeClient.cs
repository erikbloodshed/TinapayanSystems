using System.Net;
using System.Text.Json;
using TinapayanMMS.ApplicationCore.Interfaces;
using TinapayanMMS.ApplicationCore.Rms;
using TinapayanMMS.ApplicationCore.Rules;

namespace TinapayanMMS.Infrastructure.Rms;

/// <summary>
/// TinapayanRMS's Recipe API over HTTP (docs/adr/0020), at the address and with the key in Settings → TinapayanRMS. What
/// goes wrong comes back as a refusal in words, as TinapayanBMS's RmsRecipeClient has them.
/// </summary>
public sealed class RmsRecipeClient(HttpClient http, IRmsSettingsRepository settings) : IRmsRecipeSource
{
    public const string ApiKeyHeader = "X-Api-Key";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken) => GetAsync<RmsStatus>("status", cancellationToken);

    public Task<IReadOnlyList<RmsMaterial>> GetMaterialsAsync(CancellationToken cancellationToken) =>
        GetAsync<IReadOnlyList<RmsMaterial>>("materials", cancellationToken);

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
    {
        var stored = await settings.GetAsync(cancellationToken);
        var address = stored.Address;
        if (!Uri.TryCreate(address.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https"))
        {
            throw new BusinessRuleException(
                $"\"{address}\" isn't a web address. In Settings → TinapayanRMS, give its Recipe API's as http://, its PC's name or address, and :5290.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "api/v1/" + path));
        if (!string.IsNullOrEmpty(stored.ApiKey))
        {
            request.Headers.Add(ApiKeyHeader, stored.ApiKey);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new BusinessRuleException($"TinapayanRMS at {address} didn't answer in time. Try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new BusinessRuleException(
                $"Couldn't reach TinapayanRMS at {address}. Check that its Recipe API is running on that PC, and the address in Settings → TinapayanRMS.", ex);
        }

        using (response)
        {
            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new BusinessRuleException("TinapayanRMS didn't accept the key. Check the Recipe API key in Settings → TinapayanRMS.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new BusinessRuleException($"TinapayanRMS at {address} answered with an error ({(int)response.StatusCode}). Its log says more.");
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new JsonException("The answer was empty.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                throw new BusinessRuleException($"What answered at {address} isn't TinapayanRMS's Recipe API. Check the address in Settings → TinapayanRMS.", ex);
            }
        }
    }
}
