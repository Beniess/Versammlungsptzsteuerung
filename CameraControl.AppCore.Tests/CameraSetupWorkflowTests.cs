using CameraControl.AppCore.Control;
using NUnit.Framework;

namespace CameraControl.AppCore.Tests;

[TestFixture]
public sealed class CameraSetupWorkflowTests
{
    private static readonly OnvifDevice Device = new(new Uri("http://127.0.0.1/onvif/device"), "camera");
    private static readonly OnvifStreamProfile Profile = new("main", new Uri("rtsp://127.0.0.1/live"));

    [Test]
    public async Task VerifiedImageAndViscaProduceCandidate()
    {
        bool imageVerified = false;
        var result = await CameraSetupWorkflow.VerifyAsync(Device, Profile,
            (address, _) => { Assert.That(address, Is.EqualTo(Profile.Address)); imageVerified = true; return Task.CompletedTask; },
            (host, _) => { Assert.That(imageVerified, Is.True); Assert.That(host, Is.EqualTo("127.0.0.1")); return Task.FromResult<int?>(5678); });
        Assert.That(result.StreamAddress, Is.EqualTo(Profile.Address));
        Assert.That(result.ViscaPort, Is.EqualTo(5678));
    }

    [Test]
    public void FailedImageDoesNotProbeViscaOrProduceCandidate()
    {
        bool probed = false;
        Assert.ThrowsAsync<InvalidOperationException>(async () => await CameraSetupWorkflow.VerifyAsync(Device, Profile,
            (_, _) => throw new InvalidOperationException("no image"),
            (_, _) => { probed = true; return Task.FromResult<int?>(5678); }));
        Assert.That(probed, Is.False);
    }

    [Test]
    public async Task VerifiedImageDoesNotInventViscaPort()
    {
        var result = await CameraSetupWorkflow.VerifyAsync(Device, Profile,
            (_, _) => Task.CompletedTask, (_, _) => Task.FromResult<int?>(null));
        Assert.That(result.StreamAddress, Is.EqualTo(Profile.Address));
        Assert.That(result.ViscaPort, Is.Null);
    }

    [Test]
    public void ForeignStreamIsRejectedBeforeSendingCredentials()
    {
        bool tested = false;
        var foreign = new OnvifStreamProfile("other", new Uri("rtsp://127.0.0.2/live"));
        Assert.ThrowsAsync<InvalidOperationException>(async () => await CameraSetupWorkflow.VerifyAsync(Device, foreign,
            (_, _) => { tested = true; return Task.CompletedTask; }, (_, _) => Task.FromResult<int?>(null)));
        Assert.That(tested, Is.False);
    }

    [Test]
    public void CancellationAfterImagePreventsCandidate()
    {
        using var cancellation = new CancellationTokenSource();
        bool probed = false;
        Assert.ThrowsAsync<OperationCanceledException>(async () => await CameraSetupWorkflow.VerifyAsync(Device, Profile,
            (_, _) => { cancellation.Cancel(); return Task.CompletedTask; },
            (_, _) => { probed = true; return Task.FromResult<int?>(5678); }, cancellation.Token));
        Assert.That(probed, Is.False);
    }
}
