using CameraControl.AppCore.Control;
using CameraControl.Visca.Tests;
using NUnit.Framework;

namespace CameraControl.AppCore.Tests;

[TestFixture]
public sealed class ViscaPortProbeTests
{
    [Test]
    public async Task PortIsSelectedOnlyAfterValidPowerResponse()
    {
        using var server = new LoopbackServer();
        Task session = server.Session(async stream =>
        {
            await LoopbackServer.Request(stream, "power-query");
            await LoopbackServer.Send(stream, "power-answer-on");
        });
        var result = await ViscaPortProbe.FindAsync("127.0.0.1", [server.Port]);
        await session;
        Assert.That(result, Is.EqualTo(server.Port));
    }

    [Test]
    public async Task OpenPortWithoutValidViscaResponseIsNotSelected()
    {
        using var server = new LoopbackServer();
        Task session = server.Session(async stream =>
        {
            await LoopbackServer.Request(stream, "power-query");
            await stream.WriteAsync(new byte[] { 0x90, 0x50, 0x7f, 0xff });
        });
        var result = await ViscaPortProbe.FindAsync("127.0.0.1", [server.Port]);
        await session;
        Assert.That(result, Is.Null);
    }

    [Test]
    public void CancellationIsNotReportedAsNoPort()
    {
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        Assert.ThrowsAsync<OperationCanceledException>(async () =>
            await ViscaPortProbe.FindAsync("127.0.0.1", [5678], cancellation.Token));
    }
}
