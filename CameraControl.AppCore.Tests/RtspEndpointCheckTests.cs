using System.Net;
using System.Net.Sockets;
using CameraControl.AppCore.Control;
using NUnit.Framework;

namespace CameraControl.AppCore.Tests;

[TestFixture]
public sealed class RtspEndpointCheckTests
{
    [TestCase("")]
    [TestCase("192.0.2.1")]
    [TestCase("rtsp://user:secret@127.0.0.1/live")]
    public async Task InvalidAddressDoesNotExposeInput(string value)
    {
        var result = await RtspEndpointCheck.CheckAsync(value);
        Assert.That(result.Status, Is.EqualTo(RtspEndpointStatus.InvalidAddress));
        Assert.That(result.Message, Does.Not.Contain("secret"));
    }

    [Test]
    public async Task SecureSchemeIsExplicitlyUnsupported()
    {
        var result = await RtspEndpointCheck.CheckAsync("rtsps://127.0.0.1/live");
        Assert.That(result.Status, Is.EqualTo(RtspEndpointStatus.UnsupportedScheme));
    }

    [Test]
    public async Task OpenPortDoesNotClaimThatVideoWorks()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            var result = await RtspEndpointCheck.CheckAsync($"rtsp://127.0.0.1:{port}/private-path");
            Assert.That(result.Status, Is.EqualTo(RtspEndpointStatus.Reachable));
            Assert.That(result.Message, Does.Contain("noch kein Livebild"));
            Assert.That(result.Message, Does.Not.Contain("private-path"));
        }
        finally { listener.Stop(); }
    }

    [Test]
    public async Task ClosedPortIsReportedAsConnectionFailure()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        var result = await RtspEndpointCheck.CheckAsync($"rtsp://127.0.0.1:{port}/live");
        Assert.That(result.Status, Is.EqualTo(RtspEndpointStatus.ConnectionFailed));
    }

    [Test]
    public void CancellationIsNotReportedAsTimeout()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await RtspEndpointCheck.CheckAsync("rtsp://127.0.0.1/live", cancellation.Token));
    }
}
