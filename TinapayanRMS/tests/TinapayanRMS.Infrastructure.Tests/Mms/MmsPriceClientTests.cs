using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using TinapayanRMS.ApplicationCore.Mms;
using TinapayanRMS.Infrastructure.Mms;

namespace TinapayanRMS.Infrastructure.Tests.Mms;

/// <summary>
/// The client against answers written as MMS Server writes them (TinapayanMMS's PriceListWireTests check that side), and
/// against a server with a certificate of its own on a real socket. No database.
/// </summary>
public sealed class MmsPriceClientTests : IDisposable
{
    private readonly JsonViewStateStore _viewState = new(Path.Combine(Path.GetTempPath(), $"tinapayanrms-mms-{Guid.NewGuid():N}.json"));
    private readonly List<(HttpMethod Method, Uri Address, string Key)> _asked = [];

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    public void Dispose()
    {
        // The view state's file goes with the temp folder.
    }

    [Test]
    public async Task The_items_are_asked_for_with_the_key_and_come_with_their_suppliers_prices()
    {
        var items = await Client(HttpStatusCode.OK, """
            [{"id":5,"code":"F-1","name":"Flour, Swan","category":"Flour","unit":"kg",
              "suppliers":[{"supplierId":7,"supplier":"Mill","supplierCode":null,"pack":"bag","packFactor":25.0,"price":1180.0,"vatRate":12.0,"pricedOn":"2026-12-12"}],
              "netWeight":{"value":360.0000,"unit":"g"},"length":null}]
            """).GetItemsAsync(Cancellation);

        var (method, address, key) = _asked.Should().ContainSingle().Subject;
        (method, address, key).Should().Be((HttpMethod.Get, new Uri("https://office-pc:5292/api/v1/prices/items"), "s3cret"));
        (items.Single().Name, items.Single().Unit).Should().Be(("Flour, Swan", "kg"));
        (items.Single().NetWeight, items.Single().Length).Should().Be((new MmsMeasure(360m, "g"), null));
        items.Single().Suppliers.Should().Equal(new MmsSupplierPrice(7, "Mill", null, "bag", 25m, 1180m, 12m, new DateOnly(2026, 12, 12)));
    }

    [Test]
    public async Task A_key_made_for_another_app_and_an_older_server_are_said()
    {
        var another = () => Client(HttpStatusCode.Unauthorized, """{"error":"This key is another app's: it doesn't open this.","kind":"NotSignedIn"}""").GetItemsAsync(Cancellation);
        var older = () => Client(HttpStatusCode.NotFound, "").GetItemsAsync(Cancellation);

        await another.Should().ThrowAsync<MmsUnavailableException>().WithMessage("This key is another app's*");
        await older.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*update TinapayanMMS on its PC first*");
    }
    [Test]
    public async Task Another_app_there_or_no_address_or_one_without_HTTPS_is_refused_before_the_key_goes_anywhere()
    {
        var anotherApp = () => Client(HttpStatusCode.OK, """{"name":"TinapayanRMS","version":"1"}""").GetStatusAsync(Cancellation);
        await anotherApp.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*isn't MMS Server*");
        _asked.Clear();

        var plain = () => Client(HttpStatusCode.OK, "{}", new MmsSettings("http://office-pc:5292", "s3cret")).GetStatusAsync(Cancellation);
        await plain.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*give it as https://*");
        var off = () => Client(HttpStatusCode.OK, "{}", MmsSettings.Off).GetStatusAsync(Cancellation);
        await off.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*isn't connected to TinapayanMMS*");
        _asked.Should().BeEmpty();
    }

    [Test]
    public async Task A_certificate_not_accepted_yet_is_shown_one_accepted_gets_through_and_another_is_a_changed_server()
    {
        using var server = new OneCertificateServer("""{"name":"TinapayanMMS","version":"1.0.99"}""");
        new MmsSettings(server.Address, "s3cret").WriteTo(_viewState);
        var client = new MmsPriceClient(_viewState);

        var first = () => client.GetStatusAsync(Cancellation);
        var shown = (await first.Should().ThrowAsync<UntrustedMmsException>()).Which;
        (shown.Fingerprint, shown.Changed).Should().Be((server.Fingerprint, false));
        server.KeysSeen.Should().BeEmpty("nothing is sent to a server that isn't trusted");

        new MmsSettings(server.Address, "s3cret", server.Fingerprint).WriteTo(_viewState);
        (await client.GetStatusAsync(Cancellation)).Version.Should().Be("1.0.99");
        server.KeysSeen.Should().Equal("s3cret");

        new MmsSettings(server.Address, "s3cret", string.Join(':', Enumerable.Repeat("AB", 32))).WriteTo(_viewState);
        (await first.Should().ThrowAsync<UntrustedMmsException>()).Which.Changed.Should().BeTrue();
    }

    private MmsPriceClient Client(HttpStatusCode status, string body, MmsSettings? settings = null)
    {
        (settings ?? new MmsSettings("https://office-pc:5292/", "s3cret", "AB")).WriteTo(_viewState);
        return new MmsPriceClient(_viewState, new Answers(request =>
        {
            _asked.Add((request.Method, request.RequestUri!, request.Headers.GetValues(MmsPriceClient.ApiKeyHeader).Single()));
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") });
        }));
    }

    private sealed class Answers(Func<HttpRequestMessage, Task<HttpResponseMessage>> answer) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => answer(request);
    }

    /// <summary>HTTPS on 127.0.0.1 with a certificate nobody signed, as MMS Server's, giving every request one answer.</summary>
    private sealed class OneCertificateServer : IDisposable
    {
        private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
        private readonly X509Certificate2 _certificate;
        private readonly CancellationTokenSource _stopping = new();

        public OneCertificateServer(string body)
        {
            using var key = RSA.Create(2048);
            using var made = new CertificateRequest("CN=office-pc", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1)
                .CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(1));

            // Windows' TLS takes a key from a store or a file, not one made in memory.
            _certificate = X509CertificateLoader.LoadPkcs12(made.Export(X509ContentType.Pfx), null);
            _listener.Start();
            _ = ServeAsync(body);
        }

        public string Address => $"https://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";

        public string Fingerprint => FingerprintRules.Of(_certificate.RawData);

        public List<string> KeysSeen { get; } = [];

        private async Task ServeAsync(string body)
        {
            while (!_stopping.IsCancellationRequested)
            {
                try
                {
                    using var caller = await _listener.AcceptTcpClientAsync(_stopping.Token);
                    await using var line = new SslStream(caller.GetStream());
                    await line.AuthenticateAsServerAsync(_certificate);
                    using var reader = new StreamReader(line);
                    while (await reader.ReadLineAsync(_stopping.Token) is { Length: > 0 } header)
                    {
                        if (header.StartsWith(MmsPriceClient.ApiKeyHeader, StringComparison.OrdinalIgnoreCase))
                        {
                            KeysSeen.Add(header.Split(':')[1].Trim());
                        }
                    }

                    await line.WriteAsync(Encoding.UTF8.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}"), _stopping.Token);
                    await line.FlushAsync(_stopping.Token);
                }
                catch (Exception ex) when (ex is IOException or System.Security.Authentication.AuthenticationException or OperationCanceledException or ObjectDisposedException or SocketException)
                {
                    // The client hung up on a certificate it doesn't trust, or the test is over.
                }
            }
        }

        public void Dispose()
        {
            _stopping.Cancel();
            _listener.Dispose();
            _certificate.Dispose();
            _stopping.Dispose();
        }
    }
}
