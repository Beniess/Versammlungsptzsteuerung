using System.Net;
using System.Net.Sockets;
using System.Text;
using CameraControl.AppCore.Control;
using NUnit.Framework;

namespace CameraControl.AppCore.Tests;

[TestFixture]
public sealed class RtspProtocolCheckTests
{
    [TestCase(200, RtspProtocolStatus.Responding)]
    [TestCase(401, RtspProtocolStatus.AuthenticationRequired)]
    [TestCase(403, RtspProtocolStatus.AccessDenied)]
    [TestCase(404, RtspProtocolStatus.PathNotFound)]
    [TestCase(302, RtspProtocolStatus.Redirected)]
    [TestCase(500, RtspProtocolStatus.Rejected)]
    public async Task MapsRtspResponsesWithoutSendingCredentials(int code, RtspProtocolStatus expected)
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try
        {
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            string? request = null;
            var serve = Task.Run(async () =>
            {
                using var peer = await server.AcceptTcpClientAsync();
                using var stream = peer.GetStream();
                var bytes = new List<byte>();
                var single = new byte[1];
                while (bytes.Count < 4096)
                {
                    if (await stream.ReadAsync(single) == 0) break;
                    bytes.Add(single[0]);
                    if (bytes.Count >= 4 && bytes.TakeLast(4).SequenceEqual(new byte[] { 13, 10, 13, 10 })) break;
                }
                request = Encoding.ASCII.GetString(bytes.ToArray());
                await stream.WriteAsync(Encoding.ASCII.GetBytes($"RTSP/1.0 {code} Test\r\nCSeq: 1\r\nLocation: rtsp://127.0.0.2/other\r\n\r\n"));
            });
            var result = await RtspProtocolCheck.CheckAsync($"rtsp://127.0.0.1:{port}/private-path?token=example");
            await serve.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(result.Status, Is.EqualTo(expected));
            Assert.That(request, Does.StartWith("DESCRIBE "));
            Assert.That(request, Does.Not.Contain("Authorization:"));
            Assert.That(result.Message, Does.Not.Contain("example"));
            Assert.That(result.Message, Does.Not.Contain("private-path"));
            if (code == 200) Assert.That(result.Message, Does.Contain("noch kein"));
        }
        finally { server.Stop(); }
    }

    [Test]
    public async Task InvalidAndCredentialBearingAddressesAreRejected()
    {
        var result = await RtspProtocolCheck.CheckAsync("rtsp://user:secret@127.0.0.1/live");
        Assert.That(result.Status, Is.EqualTo(RtspProtocolStatus.InvalidAddress));
        Assert.That(result.Message, Does.Not.Contain("secret"));
        Assert.That((await RtspProtocolCheck.CheckAsync("rtsps://127.0.0.1/live")).Status,
            Is.EqualTo(RtspProtocolStatus.UnsupportedScheme));
    }

    [Test]
    public void CancellationIsNotReportedAsTimeout()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.CatchAsync<OperationCanceledException>(async () =>
            await RtspProtocolCheck.CheckAsync("rtsp://127.0.0.1/live", cancellation.Token));
    }

    [Test]
    public async Task CancellationWhileWaitingForReplyStopsTheCheck()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try
        {
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            using var cancellation = new CancellationTokenSource();
            var check = RtspProtocolCheck.CheckAsync($"rtsp://127.0.0.1:{port}/live", cancellation.Token);
            using var connection = await server.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(5));
            cancellation.Cancel();
            Assert.CatchAsync<OperationCanceledException>(async () => await check);
        }
        finally { server.Stop(); }
    }

    [Test]
    public async Task HttpResponseDoesNotCountAsRtsp()
    {
        var server = new TcpListener(IPAddress.Loopback, 0);
        server.Start();
        try
        {
            int port = ((IPEndPoint)server.LocalEndpoint).Port;
            var serve = Task.Run(async () =>
            {
                using var connection = await server.AcceptTcpClientAsync();
                using var stream = connection.GetStream();
                if (await stream.ReadAsync(new byte[1024]) == 0) throw new IOException("Keine Anfrage empfangen.");
                await stream.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\n\r\n"));
            });
            var result = await RtspProtocolCheck.CheckAsync($"rtsp://127.0.0.1:{port}/live");
            await serve.WaitAsync(TimeSpan.FromSeconds(5));
            Assert.That(result.Status, Is.EqualTo(RtspProtocolStatus.InvalidResponse));
        }
        finally { server.Stop(); }
    }
}
