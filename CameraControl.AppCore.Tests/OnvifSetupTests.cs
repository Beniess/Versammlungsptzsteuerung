using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml.Linq;
using CameraControl.AppCore.Control;
using NUnit.Framework;

namespace CameraControl.AppCore.Tests;

[TestFixture]
public sealed class OnvifSetupTests
{
    [Test]
    public void DiscoveryAcceptsOnlyMatchingResponseAndSender()
    {
        const string xml = """
            <s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:a="http://schemas.xmlsoap.org/ws/2004/08/addressing" xmlns:d="http://schemas.xmlsoap.org/ws/2005/04/discovery">
              <s:Header><a:RelatesTo>urn:test</a:RelatesTo></s:Header><s:Body><d:ProbeMatches>
                <d:ProbeMatch><d:XAddrs>http://127.0.0.1:8080/onvif/device_service</d:XAddrs></d:ProbeMatch>
                <d:ProbeMatch><d:XAddrs>http://127.0.0.2/onvif/device_service</d:XAddrs></d:ProbeMatch>
              </d:ProbeMatches></s:Body>
            </s:Envelope>
            """;
        byte[] bytes = Encoding.UTF8.GetBytes(xml);
        var result = OnvifDiscovery.ParseResponse(bytes, IPAddress.Loopback, "urn:test");
        Assert.That(result, Has.Count.EqualTo(1));
        Assert.That(result[0].DeviceService.AbsoluteUri, Is.EqualTo("http://127.0.0.1:8080/onvif/device_service"));
        Assert.That(OnvifDiscovery.ParseResponse(bytes, IPAddress.Loopback, "urn:other"), Is.Empty);
    }

    [Test]
    public void DiscoveryRejectsMalformedAndExternalEntities()
    {
        var bytes = Encoding.UTF8.GetBytes("""<!DOCTYPE x [<!ENTITY x SYSTEM "file:///etc/passwd">]><x>&x;</x>""");
        Assert.That(OnvifDiscovery.ParseResponse(bytes, IPAddress.Loopback, "urn:test"), Is.Empty);
    }

    [Test]
    public async Task DiscoverySendsProbeAndCollectsLoopbackResponse()
    {
        using var responder = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        var target = (IPEndPoint)responder.Client.LocalEndPoint!;
        var serve = Task.Run(async () =>
        {
            var request = await responder.ReceiveAsync();
            var xml = XDocument.Parse(Encoding.UTF8.GetString(request.Buffer));
            XNamespace addressing = "http://schemas.xmlsoap.org/ws/2004/08/addressing";
            string id = xml.Descendants(addressing + "MessageID").Single().Value;
            string response = $"""
                <s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:a="http://schemas.xmlsoap.org/ws/2004/08/addressing" xmlns:d="http://schemas.xmlsoap.org/ws/2005/04/discovery">
                  <s:Header><a:RelatesTo>{id}</a:RelatesTo></s:Header><s:Body><d:ProbeMatches>
                    <d:ProbeMatch><d:Scopes>onvif://www.onvif.org/hardware/Test%20Camera</d:Scopes><d:XAddrs>http://127.0.0.1/onvif/device</d:XAddrs></d:ProbeMatch>
                  </d:ProbeMatches></s:Body>
                </s:Envelope>
                """;
            await responder.SendAsync(Encoding.UTF8.GetBytes(response), request.RemoteEndPoint);
        });
        var found = await OnvifDiscovery.SearchCoreAsync(target, TimeSpan.FromSeconds(1), CancellationToken.None);
        await serve.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.That(found, Has.Count.EqualTo(1));
        Assert.That(found[0].Description, Does.Contain("Test Camera"));
    }

    [Test]
    public void CancelledDiscoveryDoesNotTurnIntoNoResults()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () =>
            await OnvifDiscovery.SearchCoreAsync(new IPEndPoint(IPAddress.Loopback, 3702), TimeSpan.FromSeconds(1), cancellation.Token));
    }

    [Test]
    public async Task MediaProfilesAreReadWithoutSendingCleartextPassword()
    {
        var handler = new SoapHandler();
        using var client = new OnvifMediaClient(new Uri("http://127.0.0.1/onvif/device"),
            new OnvifCredentials("test-user", "secret-password"), new HttpClient(handler));
        var profiles = await client.GetProfilesAsync();
        Assert.That(profiles, Has.Count.EqualTo(1));
        Assert.That(profiles[0].Name, Is.EqualTo("Main"));
        Assert.That(profiles[0].Address.ToString(), Is.EqualTo("rtsp://127.0.0.1:8554/main"));
        Assert.That(handler.Requests, Has.Count.EqualTo(3));
        Assert.That(handler.Requests.All(value => !value.Contains("secret-password", StringComparison.Ordinal)), Is.True);
        Assert.That(handler.Requests.All(value => value.Contains("PasswordDigest", StringComparison.Ordinal)), Is.True);
        Assert.That(handler.Actions, Does.Contain("http://www.onvif.org/ver10/device/wsdl/GetCapabilities"));
        Assert.That(handler.Actions, Does.Contain("http://www.onvif.org/ver10/media/wsdl/GetStreamUri"));
    }

    [Test]
    public void ForeignMediaEndpointIsNeverContacted()
    {
        var handler = new SoapHandler { ForeignMedia = true };
        using var client = new OnvifMediaClient(new Uri("http://127.0.0.1/onvif/device"),
            new OnvifCredentials("test-user", "secret-password"), new HttpClient(handler));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await client.GetProfilesAsync());
        Assert.That(handler.Requests, Has.Count.EqualTo(1));
    }

    [Test]
    public async Task ForeignAndCredentialBearingStreamsAreIgnored()
    {
        var handler = new SoapHandler { Stream = "rtsp://user:secret@127.0.0.1/live" };
        using var client = new OnvifMediaClient(new Uri("http://127.0.0.1/onvif/device"), null, new HttpClient(handler));
        Assert.That(await client.GetProfilesAsync(), Is.Empty);
        handler.Stream = "rtsp://127.0.0.2/live";
        Assert.That(await client.GetProfilesAsync(), Is.Empty);
        handler.Stream = "rtsp://127.0.0.1/live?token=secret";
        Assert.That(await client.GetProfilesAsync(), Is.Empty);
    }

    [Test]
    public async Task HttpRedirectIsNotFollowed()
    {
        var source = new TcpListener(IPAddress.Loopback, 0);
        var other = new TcpListener(IPAddress.Loopback, 0);
        source.Start();
        other.Start();
        try
        {
            int sourcePort = ((IPEndPoint)source.LocalEndpoint).Port;
            int otherPort = ((IPEndPoint)other.LocalEndpoint).Port;
            var serve = Task.Run(async () =>
            {
                using var connection = await source.AcceptTcpClientAsync();
                using var stream = connection.GetStream();
                var buffer = new byte[4096];
                if (await stream.ReadAsync(buffer) == 0) throw new IOException("Der lokale Client hat keine Anfrage gesendet.");
                var response = Encoding.ASCII.GetBytes($"HTTP/1.1 302 Found\r\nLocation: http://127.0.0.1:{otherPort}/other\r\nContent-Length: 0\r\nConnection: close\r\n\r\n");
                await stream.WriteAsync(response);
            });
            using var client = new OnvifMediaClient(new Uri($"http://127.0.0.1:{sourcePort}/onvif/device"),
                new OnvifCredentials("user", "secret"));
            Assert.ThrowsAsync<InvalidOperationException>(async () => await client.GetProfilesAsync());
            await serve.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(other.Pending(), Is.False);
        }
        finally { source.Stop(); other.Stop(); }
    }

    private sealed class SoapHandler : HttpMessageHandler
    {
        public readonly List<string> Requests = [];
        public readonly List<string> Actions = [];
        public bool ForeignMedia { get; set; }
        public string Stream { get; set; } = "rtsp://127.0.0.1:8554/main";

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string body = await request.Content!.ReadAsStringAsync(cancellationToken);
            Requests.Add(body);
            Actions.Add(request.Content.Headers.ContentType!.Parameters.Single(value => value.Name == "action").Value!.Trim('"'));
            string value = body.Contains("GetCapabilities", StringComparison.Ordinal)
                ? $"<tt:Media><tt:XAddr>http://{(ForeignMedia ? "127.0.0.2" : "127.0.0.1")}/onvif/media</tt:XAddr></tt:Media>"
                : body.Contains("GetProfiles", StringComparison.Ordinal)
                    ? "<trt:Profiles token=\"one\"><tt:Name>Main</tt:Name></trt:Profiles>"
                    : $"<tt:Uri>{Stream}</tt:Uri>";
            string response = $"""<s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:tt="http://www.onvif.org/ver10/schema" xmlns:trt="http://www.onvif.org/ver10/media/wsdl"><s:Body>{value}</s:Body></s:Envelope>""";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response, Encoding.UTF8, "application/soap+xml") };
        }
    }
}
