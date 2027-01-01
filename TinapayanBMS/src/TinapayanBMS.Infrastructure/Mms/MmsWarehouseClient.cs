using System.Net;
using System.Net.Security;
using System.Text.Json;
using Tinapayan.Shared.Core.Interfaces;
using Tinapayan.Shared.Core.Rules;
using TinapayanBMS.ApplicationCore.Mms;

namespace TinapayanBMS.Infrastructure.Mms;

/// <summary>
/// MMS Server over HTTPS, at the address, with the key and by the certificate this PC's settings give at the time of each call
/// (MmsSettings). Its certificate is its own, signed by nobody, so it's trusted by its fingerprint alone, accepted once in
/// Settings. Each call has a connection of its own: there are a few a day, and what one was shown is then never another's.
/// </summary>
/// <param name="viewState">Where the settings are kept.</param>
/// <param name="answers">A stand-in for the network, in a test; null for the real one.</param>
public sealed class MmsWarehouseClient(IViewStateStore viewState, HttpMessageHandler? answers = null) : IMmsWarehouse
{
    public const string ApiKeyHeader = "X-Api-Key";

    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);

    private static readonly JsonSerializerOptions Json = JsonSerializerOptions.Web;

    public async Task<MmsStatus> GetStatusAsync(CancellationToken cancellationToken)
    {
        var status = await AskAsync<MmsStatus>(HttpMethod.Get, "status", null, cancellationToken);
        return status.Name == MmsStatus.AppName
            ? status
            : throw new MmsUnavailableException("What answered there is not MMS Server. Check the address in Settings: MMS Server's is on port 5292.");
    }

    public Task<IReadOnlyList<MmsStock>> GetStockAsync(DateOnly inDateOn, Guid? besides, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<MmsStock>>(HttpMethod.Get, $"stock?inDateOn={inDateOn:yyyy-MM-dd}{(besides is { } own ? $"&besides={own}" : string.Empty)}", null, cancellationToken);

    public Task<MmsRequisition> FileAsync(Guid id, MmsRequest request, CancellationToken cancellationToken) =>
        AskAsync<MmsRequisition>(HttpMethod.Put, $"requisitions/{id}", request, cancellationToken);

    public Task<MmsRequisition> GetAsync(Guid id, CancellationToken cancellationToken) =>
        AskAsync<MmsRequisition>(HttpMethod.Get, $"requisitions/{id}", null, cancellationToken);

    public Task<MmsRequisition> CancelAsync(Guid id, string reason, CancellationToken cancellationToken) =>
        AskAsync<MmsRequisition>(HttpMethod.Post, $"requisitions/{id}/cancel", new MmsCancel(reason), cancellationToken);

    public async Task ReturnAsync(Guid id, MmsReturn missing, CancellationToken cancellationToken)
    {
        using var answer = await SendAsync(HttpMethod.Put, $"returns/{id}", missing, cancellationToken);
    }

    private async Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
        where T : class
    {
        using var answer = await SendAsync(method, path, body, cancellationToken);
        try
        {
            return await answer.Content.ReadFromJsonAsync<T>(Json, cancellationToken) ?? throw new JsonException("The answer was empty.");
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            throw new MmsUnavailableException("What answered there is not MMS Server, or it is a version this one does not know. Check the address in Settings, and update both.", ex);
        }
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        var settings = MmsSettings.ReadFrom(viewState);
        if (!settings.IsOn)
        {
            throw new MmsUnavailableException("This computer is not connected to the warehouse. Give MMS Server's address and key in Settings → MMS Server.");
        }

        // HTTPS alone: the key goes with every call. It's "can't be reached", not a refusal, as MMS hasn't said no to anything.
        if (!Uri.TryCreate(settings.Address!.Trim().TrimEnd('/') + "/", UriKind.Absolute, out var server) || server.Scheme != Uri.UriSchemeHttps)
        {
            throw new MmsUnavailableException($"\"{settings.Address}\" is not MMS Server's address. In Settings, give it as https://, its computer's name, and :5292.");
        }

        string? shown = null;
        using var http = answers is not null ? new HttpClient(answers, disposeHandler: false) : new HttpClient(Pinned(settings.Fingerprint, seen => shown = seen));
        using var request = new HttpRequestMessage(method, new Uri(server, "api/v1/production/" + path));
        request.Headers.Add(ApiKeyHeader, settings.Key ?? string.Empty);
        if (body is not null)
        {
            request.Content = JsonContent.Create(body, body.GetType(), options: Json);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(Timeout);
        HttpResponseMessage answer;
        try
        {
            answer = await http.SendAsync(request, timeout.Token);
        }
        catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MmsUnavailableException($"MMS Server at {settings.Address} did not answer in time. Try again.", ex);
        }
        catch (HttpRequestException) when (shown is not null && !FingerprintRules.Same(settings.Fingerprint, shown))
        {
            throw new UntrustedMmsException(shown, settings.Fingerprint is not null);
        }
        catch (HttpRequestException ex)
        {
            throw new MmsUnavailableException($"Could not reach MMS Server at {settings.Address}. Check that its computer is on, and the address in Settings → MMS Server.", ex);
        }

        if (answer.IsSuccessStatusCode)
        {
            return answer;
        }

        using (answer)
        {
            throw await RefusalOfAsync(answer, settings.Address, cancellationToken);
        }
    }

    private static SocketsHttpHandler Pinned(string? trusted, Action<string> seen) => new()
    {
        SslOptions = new SslClientAuthenticationOptions
        {
            RemoteCertificateValidationCallback = (_, certificate, _, _) =>
            {
                var shown = certificate is null ? string.Empty : FingerprintRules.Of(certificate.GetRawCertData());
                seen(shown);
                return FingerprintRules.Same(trusted, shown);
            },
        },
    };

    private static async Task<Exception> RefusalOfAsync(HttpResponseMessage answer, string address, CancellationToken cancellationToken)
    {
        MmsError? error = null;
        try
        {
            error = await answer.Content.ReadFromJsonAsync<MmsError>(Json, cancellationToken);
        }
        catch (Exception ex) when (ex is JsonException or NotSupportedException)
        {
            // Not one of MMS's own answers: said by its status below.
        }

        return answer.StatusCode switch
        {
            HttpStatusCode.UnprocessableEntity or HttpStatusCode.Conflict or HttpStatusCode.Forbidden when error is not null => new BusinessRuleException(error.Error),
            HttpStatusCode.Unauthorized => new MmsUnavailableException(
                "MMS Server did not accept this computer's key. Check it in Settings → MMS Server, or make another in TinapayanMMS's Settings → Connected Applications."),
            HttpStatusCode.NotFound => new MmsUnavailableException("MMS Server is older than this application: update TinapayanMMS on its computer first."),
            _ => new MmsUnavailableException($"MMS Server at {address} answered with an error ({(int)answer.StatusCode}). Its log says more."),
        };
    }
}
