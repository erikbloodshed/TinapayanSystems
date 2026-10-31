using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using TinapayanPreweigh.ApplicationCore.Interfaces;
using TinapayanPreweigh.ApplicationCore.Rms;
using TinapayanPreweigh.ApplicationCore.Rules;

namespace TinapayanPreweigh.Infrastructure.Rms;

/// <summary>
/// TinapayanRMS's Recipe API over HTTP, at the address and with the key this PC's settings give at the time of each call.
/// What goes wrong is put in words the screen can show: RMS not running or not reachable, too slow, refusing the key, or
/// not the Recipe API at all (RmsUnavailableException); a request RMS refuses, in RMS's own words (BusinessRuleException).
/// </summary>
public sealed class RmsRecipeClient(HttpClient http, ISettingsStore settings) : IRmsRecipeSource
{
    public const string ApiKeyHeader = "X-Api-Key";

    /// <summary>How long a call may take. Every product's recipe is read and worked out at once, which takes a moment.</summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public Task<RmsStatus> GetStatusAsync(CancellationToken cancellationToken) =>
        SendAsync<RmsStatus>(HttpMethod.Get, "status", null, cancellationToken);

    public Task<IReadOnlyList<RmsIngredient>> GetIngredientsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsIngredient>>(HttpMethod.Get, "ingredients", null, cancellationToken);

    public Task<IReadOnlyList<RmsCategory>> GetCategoriesAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsCategory>>(HttpMethod.Get, "categories", null, cancellationToken);

    public Task<IReadOnlyList<RmsMaterial>> GetMaterialsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsMaterial>>(HttpMethod.Get, "materials", null, cancellationToken);

    public Task<IReadOnlyList<RmsMixDetail>> GetMixDetailsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsMixDetail>>(HttpMethod.Get, "mixes/details", null, cancellationToken);

    public Task<IReadOnlyList<RmsProduct>> GetProductsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsProduct>>(HttpMethod.Get, "products", null, cancellationToken);

    public Task<IReadOnlyList<RmsBomLine>> GetBomsAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsBomLine>>(HttpMethod.Get, "boms", null, cancellationToken);

    public Task<IReadOnlyList<RmsProductRecipe>> GetProductRecipesAsync(CancellationToken cancellationToken) =>
        SendAsync<IReadOnlyList<RmsProductRecipe>>(HttpMethod.Get, "products/recipes", null, cancellationToken);

    private async Task<T> SendAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var (address, key) = settings.LoadRms();
        if (!Uri.TryCreate(address.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https"))
        {
            throw new BusinessRuleException(
                $"\"{address}\" isn't a web address. In Settings, give TinapayanRMS's as http://, its PC's name or address, and :5290.");
        }

        using var request = new HttpRequestMessage(method, new Uri(baseUri, "api/v1/" + path));
        if (!string.IsNullOrEmpty(key))
        {
            request.Headers.Add(ApiKeyHeader, key);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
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
            throw new RmsUnavailableException($"TinapayanRMS at {address} didn't answer in time. Try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new RmsUnavailableException(
                $"Couldn't reach TinapayanRMS at {address}. Check that its Recipe API is running on that PC, and the address in Settings.", ex);
        }

        using (response)
        {
            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.NotFound
                && await ErrorOf(response, cancellationToken) is { } refusal)
            {
                throw new BusinessRuleException(refusal);
            }

            if (response.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new RmsUnavailableException("TinapayanRMS didn't accept the key. Check the Recipe API key in Settings.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new RmsUnavailableException($"TinapayanRMS at {address} answered with an error ({(int)response.StatusCode}). Its log says more.");
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken)
                    ?? throw new JsonException("The answer was empty.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                throw new RmsUnavailableException($"What answered at {address} isn't TinapayanRMS's Recipe API. Check the address in Settings.", ex);
            }
        }
    }

    /// <summary>RMS's own message for a refusal, or null when the body isn't one (a 404 from something else at the address).</summary>
    private static async Task<string?> ErrorOf(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<RmsError>(Json, cancellationToken))?.Error;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
