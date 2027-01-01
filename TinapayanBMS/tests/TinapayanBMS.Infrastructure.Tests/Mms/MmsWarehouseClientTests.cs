using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AwesomeAssertions;
using Tinapayan.Shared.Core.Rules;
using Tinapayan.Shared.Core.Services;
using TinapayanBMS.ApplicationCore.Mms;
using TinapayanBMS.Infrastructure.Mms;

namespace TinapayanBMS.Infrastructure.Tests.Mms;

/// <summary>
/// The client against answers written as MMS Server writes them (TinapayanMMS's ProductionDeskWireTests check that side), and
/// against a server with a certificate of its own on a real socket. No database.
/// </summary>
public sealed class MmsWarehouseClientTests : IDisposable
{
    private static readonly Guid Id = new("0b6f6a3e-6f0e-4a53-9a53-0d5a3b1f2c11");

    private readonly JsonViewStateStore _viewState = new(Path.Combine(Path.GetTempPath(), $"tinapayanbms-mms-{Guid.NewGuid():N}.json"));
    private readonly List<(HttpMethod Method, Uri Address, string Key, string? Body)> _asked = [];

    private static CancellationToken Cancellation => TestContext.Current!.Execution.CancellationToken;

    public void Dispose()
    {
        // The view state's file goes with the temp folder.
    }

    [Test]
    public async Task A_requisition_goes_with_the_key_under_its_id_and_comes_back_with_its_lots()
    {
        var client = Client(HttpStatusCode.OK, """
            {"sourceId":"0b6f6a3e-6f0e-4a53-9a53-0d5a3b1f2c11","number":"MRS-2026-0001","status":"PartlyReleased","reason":null,"decidedBy":"Ben Reyes","decidedAt":"2026-12-14T09:00:00",
             "lines":[{"rmsMaterialId":101,"name":"Bread Flour","unit":"g","asked":8000.0,"approved":7000.0,"released":5000.0}],
             "released":[{"releaseLineId":4,"releaseNumber":"MIS-2026-0001","releasedOn":"2026-12-14","rmsMaterialId":101,"name":"Bread Flour","lotNumber":"L1","expiryDate":null,"location":"Warehouse","quantity":5000.0}]}
            """);

        var filed = await client.FileAsync(Id, new MmsRequest(new DateOnly(2026, 12, 14), new DateOnly(2026, 12, 15), "Ana Cruz", null, [new MmsLine(101, "Bread Flour", "g", 8000m)]), Cancellation);

        var (method, address, key, body) = _asked.Should().ContainSingle().Subject;
        (method, address, key).Should().Be((HttpMethod.Put, new Uri($"https://office-pc:5292/api/v1/production/requisitions/{Id}"), "s3cret"));
        body.Should().Contain("\"neededOn\":\"2026-12-15\"").And.Contain("\"rmsMaterialId\":101").And.Contain("\"quantity\":8000");
        (filed.Number, filed.Status, filed.Lines.Single().Approved).Should().Be(("MRS-2026-0001", MmsRequisitionStatus.PartlyReleased, 7000m));
        filed.Released.Single().Should().Be(new MmsLot(4, "MIS-2026-0001", new DateOnly(2026, 12, 14), 101, "Bread Flour", "L1", null, "Warehouse", 5000m));
    }

    [Test]
    public async Task The_stock_is_asked_for_a_day_and_what_s_promised_isn_t_there_for_another()
    {
        var stock = await Client(HttpStatusCode.OK, """[{"rmsMaterialId":101,"name":"Bread Flour","unit":"g","inStock":5000.0,"promised":6000.0}]""").GetStockAsync(new DateOnly(2026, 12, 15), null, Cancellation);

        _asked.Single().Address.PathAndQuery.Should().Be("/api/v1/production/stock?inDateOn=2026-12-15");
        stock.Single().Available.Should().Be(0m);
    }

    [Test]
    public async Task What_MMS_refuses_comes_in_its_own_words()
    {
        var filing = () => Client(HttpStatusCode.UnprocessableEntity, """{"error":"MMS has no item in use for Saffron.","kind":"Rule"}""").CancelAsync(Id, "Revised", Cancellation);

        await filing.Should().ThrowAsync<BusinessRuleException>().WithMessage("MMS has no item in use for Saffron.");
    }

    [Test]
    [Arguments(HttpStatusCode.Unauthorized, "*did not accept this computer's key*")]
    [Arguments(HttpStatusCode.NotFound, "*older than this application*")]
    [Arguments(HttpStatusCode.InternalServerError, "*answered with an error (500)*")]
    public async Task What_s_wrong_with_the_line_says_what_to_check(HttpStatusCode answered, string said)
    {
        var asking = () => Client(answered, "{}").GetStatusAsync(Cancellation);

        await asking.Should().ThrowAsync<MmsUnavailableException>().WithMessage(said);
    }

    [Test]
    public async Task Another_app_there_or_no_address_or_one_without_HTTPS_is_refused_before_the_key_goes_anywhere()
    {
        var anotherApp = () => Client(HttpStatusCode.OK, """{"name":"TinapayanRMS","version":"1","department":""}""").GetStatusAsync(Cancellation);
        await anotherApp.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*is not MMS Server*");
        _asked.Clear();

        var plain = () => Client(HttpStatusCode.OK, "{}", new MmsSettings("http://office-pc:5292", "s3cret")).GetStatusAsync(Cancellation);
        await plain.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*give it as https://*");
        var off = () => Client(HttpStatusCode.OK, "{}", MmsSettings.Off).GetStatusAsync(Cancellation);
        await off.Should().ThrowAsync<MmsUnavailableException>().WithMessage("*is not connected to the warehouse*");
        _asked.Should().BeEmpty();
    }

    [Test]
    public async Task A_certificate_not_accepted_yet_is_shown_one_accepted_gets_through_and_another_is_a_changed_server()
    {
        using var server = new OneCertificateServer("""{"name":"TinapayanMMS","version":"1.0.99","department":"Production"}""");
        new MmsSettings(server.Address, "s3cret").WriteTo(_viewState);
        var client = new MmsWarehouseClient(_viewState);

        var first = () => client.GetStatusAsync(Cancellation);
        var shown = (await first.Should().ThrowAsync<UntrustedMmsException>()).Which;
        (shown.Fingerprint, shown.Changed).Should().Be((server.Fingerprint, false));
        server.KeysSeen.Should().BeEmpty("nothing is sent to a server that is not trusted");

        new MmsSettings(server.Address, "s3cret", server.Fingerprint).WriteTo(_viewState);
        (await client.GetStatusAsync(Cancellation)).Department.Should().Be("Production");
        server.KeysSeen.Should().Equal("s3cret");

        new MmsSettings(server.Address, "s3cret", string.Join(':', Enumerable.Repeat("AB", 32))).WriteTo(_viewState);
        (await first.Should().ThrowAsync<UntrustedMmsException>()).Which.Changed.Should().BeTrue();
    }

    private MmsWarehouseClient Client(HttpStatusCode status, string body, MmsSettings? settings = null)
    {
        (settings ?? new MmsSettings("https://office-pc:5292/", "s3cret", "AB")).WriteTo(_viewState);
        return new MmsWarehouseClient(_viewState, new Answers(async request =>
        {
            _asked.Add((request.Method, request.RequestUri!, request.Headers.GetValues(MmsWarehouseClient.ApiKeyHeader).Single(), request.Content is null ? null : await request.Content.ReadAsStringAsync(Cancellation)));
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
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
                        if (header.StartsWith(MmsWarehouseClient.ApiKeyHeader, StringComparison.OrdinalIgnoreCase))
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
