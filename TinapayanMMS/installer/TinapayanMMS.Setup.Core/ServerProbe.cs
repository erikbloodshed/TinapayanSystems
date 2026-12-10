using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;

namespace TinapayanMMS.Setup.Core;

/// <summary>
/// Checks the MMS Server at an address (docs/adr/0030): its <c>/status</c> over HTTPS, which anyone may read, gives its
/// version, and the connection its certificate, whose fingerprint setup shows for comparing with Settings → Server's.
/// Nothing is sent but the request, so the certificate is taken as it is: whether it's trusted is the person's to say,
/// by its fingerprint (docs/adr/0003). One the app on this PC trusts already must be that one.
/// </summary>
public static class ServerProbe
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(6);

    /// <param name="address">The address, as <see cref="ServerAddressRules.TryNormalize"/> made it.</param>
    /// <param name="trusted">A fingerprint the app trusts already: a server with another certificate isn't taken.</param>
    public static async Task<ServerCheck> CheckAsync(string address, string? trusted, CancellationToken ct)
    {
        string? fingerprint = null;
        using var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = (_, certificate, _, _) =>
            {
                fingerprint = certificate is null ? null : FingerprintRules.Of(certificate.GetRawCertData());
                return fingerprint is not null && (trusted is null || FingerprintRules.Same(trusted, fingerprint));
            },
        };
        using var client = new HttpClient(handler) { Timeout = Timeout };
        try
        {
            using var response = await client.GetAsync(new Uri(new Uri(address), "/status"), ct).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                return ServerCheck.Failed(address, $"Something at {address} answered, but not as MMS Server does.");
            }

            var status = Read(await response.Content.ReadAsByteArrayAsync().ConfigureAwait(false));
            return status?.App == "TinapayanMMS" && fingerprint is not null
                ? new ServerCheck(address, ServerCheck.NameIn(address), status.Version, fingerprint, null)
                : ServerCheck.Failed(address, $"Something at {address} answered, but it isn't MMS Server.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return ServerCheck.Failed(address, NoAnswer(address));
        }
        catch (HttpRequestException) when (trusted is not null && fingerprint is not null && !FingerprintRules.Same(trusted, fingerprint))
        {
            return ServerCheck.Failed(address,
                $"The server at {address} has another certificate than the one this PC trusts ({trusted}). Compare it with Settings → Server's on the server's PC.");
        }
        catch (HttpRequestException)
        {
            return ServerCheck.Failed(address, NoAnswer(address));
        }
    }

    private static string NoAnswer(string address) =>
        $"No MMS Server answered at {address}. Check the server's PC is on, MMS Server is running there, and both PCs' networks are Private in Windows' settings.";

    private static StatusAnswer? Read(byte[] json)
    {
        try
        {
            using var stream = new MemoryStream(json);
            return new DataContractJsonSerializer(typeof(StatusAnswer)).ReadObject(stream) as StatusAnswer;
        }
        catch (SerializationException)
        {
            return null;
        }
    }

    /// <summary>MMS Server's <c>/status</c> (ServerStatus, in UseCases): which app, its version, its wire's version.</summary>
    [DataContract]
    private sealed class StatusAnswer
    {
        [DataMember(Name = "app")]
        public string? App { get; set; }

        [DataMember(Name = "version")]
        public string? Version { get; set; }

        [DataMember(Name = "apiVersion")]
        public int ApiVersion { get; set; }
    }
}
