using System.Globalization;
using System.Net;
using System.Text.Json;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Sms;

namespace TinapayanBMS.Infrastructure.Sms;

/// <summary>
/// TinapayanSMS's Sales Order API over HTTP, at the address and with the key this PC's settings give at the time of each
/// call (SmsSettings), as RmsRecipeClient is TinapayanRMS's. What goes wrong is put in words the screen can show: SMS not
/// running or not reachable, too slow, refusing the key, or not the Sales Order API at all (SmsUnavailableException); a
/// request SMS refuses, in SMS's own words (BusinessRuleException).
/// </summary>
public sealed class SmsOrderClient(HttpClient http, IViewStateStore viewState) : ISmsOrderSource
{
    public const string ApiKeyHeader = "X-Api-Key";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public async Task<SmsStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        // Another app's API answers /status too, TinapayanRMS's on the next port among them.
        var status = await GetAsync<SmsStatus>("status", cancellationToken);
        return status.App == SmsStatus.AppName
            ? status
            : throw new SmsUnavailableException(
                $"What answered at {SmsSettings.ReadFrom(viewState).Address} is {(string.IsNullOrWhiteSpace(status.App) ? "another application" : status.App)}, not TinapayanSMS's Sales Order API. Check the address in Settings: TinapayanSMS's is on port 5291.");
    }

    public Task<SmsOrder?> GetOrderAsync(string number, CancellationToken cancellationToken) =>
        SendAsync<SmsOrder>("sales-orders/" + Uri.EscapeDataString(number), notFoundIsNull: true, cancellationToken);

    public Task<SmsOrderPage> GetChangedSinceAsync(DateTime? since, int limit, CancellationToken cancellationToken) =>
        GetAsync<SmsOrderPage>(
            since is { } at
                ? string.Create(CultureInfo.InvariantCulture, $"sales-orders?limit={limit}&since={Uri.EscapeDataString(at.ToString("O", CultureInfo.InvariantCulture))}")
                : string.Create(CultureInfo.InvariantCulture, $"sales-orders?limit={limit}"),
            cancellationToken);

    private async Task<T> GetAsync<T>(string path, CancellationToken cancellationToken)
        where T : class =>
        await SendAsync<T>(path, notFoundIsNull: false, cancellationToken)
        ?? throw new InvalidOperationException("Only a call that allows it answers nothing.");

    /// <summary>What SMS answers at <paramref name="path"/>; with <paramref name="notFoundIsNull"/>, null for a 404.</summary>
    private async Task<T?> SendAsync<T>(string path, bool notFoundIsNull, CancellationToken cancellationToken)
        where T : class
    {
        var settings = SmsSettings.ReadFrom(viewState);
        var address = settings.Address ?? string.Empty;
        if (!Uri.TryCreate(address.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var baseUri) || baseUri.Scheme is not ("http" or "https"))
        {
            throw new BusinessRuleException(
                $"\"{address}\" is not a web address. In Settings, give TinapayanSMS's as http://, its computer's name or address, and :5291.");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, new Uri(baseUri, "api/v1/" + path));
        if (!string.IsNullOrEmpty(settings.Key))
        {
            request.Headers.Add(ApiKeyHeader, settings.Key);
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
            throw new SmsUnavailableException($"TinapayanSMS at {address} did not answer in time. Try again.", ex);
        }
        catch (HttpRequestException ex)
        {
            throw new SmsUnavailableException(
                $"Could not reach TinapayanSMS at {address}. Check that its Sales Order API is running on that computer, and the address in Settings.", ex);
        }

        using (response)
        {
            if (notFoundIsNull && response.StatusCode == HttpStatusCode.NotFound)
            {
                return null;
            }

            if (response.StatusCode == HttpStatusCode.BadRequest && await ErrorOf(response, cancellationToken) is { } refusal)
            {
                throw new BusinessRuleException(refusal);
            }

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                throw new SmsUnavailableException(
                    "TinapayanSMS did not accept this computer: check the Sales Order API key in Settings, and that one is set in its salesorderapi.json.");
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new SmsUnavailableException($"TinapayanSMS at {address} answered with an error ({(int)response.StatusCode}). Its log says more.");
            }

            try
            {
                return await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken)
                    ?? throw new JsonException("The answer was empty.");
            }
            catch (Exception ex) when (ex is JsonException or NotSupportedException)
            {
                throw new SmsUnavailableException($"What answered at {address} is not TinapayanSMS's Sales Order API. Check the address in Settings.", ex);
            }
        }
    }

    /// <summary>SMS's own message for a refusal, or null when the body isn't one.</summary>
    private static async Task<string?> ErrorOf(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        try
        {
            return (await response.Content.ReadFromJsonAsync<SmsError>(Json, cancellationToken))?.Error;
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            return null;
        }
    }
}
