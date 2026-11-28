using CameraControl.AppCore;
using CameraControl.AppCore.Presets;
using NUnit.Framework;
#if HAS_APPLICATION_SERVICES
using CameraControl_WinUI;
#endif

namespace CameraControl.WinUI.Tests;

[TestFixture, Category("QaScope"), NonParallelizable]
public sealed class QaScopeTests
{
#if HAS_APPLICATION_SERVICES
    private static string NewDirectory() => Path.Combine(Path.GetTempPath(), "CameraControl-WinUI-Scope-QA", Guid.NewGuid().ToString("N"));

    [Test]
    public async Task ProductionScopeDoesNotComeFromAnEnvironmentFlag()
    {
        var previous = Environment.GetEnvironmentVariable("CAMERA_CONTROL_QA_MODE");
        Environment.SetEnvironmentVariable("CAMERA_CONTROL_QA_MODE", "1");
        try
        {
            await using var services = await ApplicationServices.CreateAsync(NewDirectory(), readOnly: true);
            Assert.That(services.IsQa, Is.False);
        }
        finally { Environment.SetEnvironmentVariable("CAMERA_CONTROL_QA_MODE", previous); }
    }

    [Test]
    public async Task ExplicitQaScopeRejectsRemoteRtspBeforeOpeningThePlayer()
    {
        var directory = NewDirectory();
        try
        {
            await using var services = await ApplicationServices.CreateAsync(directory, readOnly: false, isQa: true);
            await services.SaveConnectionAsync(new ConnectionSettings(null, 5678, "rtsp://192.0.2.1/fixture", null));
            var opened = false;
            services.ConfigurePreview(new NoPhoto(), _ => { opened = true; return Task.CompletedTask; }, () => ValueTask.CompletedTask);
            Assert.ThrowsAsync<InvalidOperationException>(() => services.OpenPreviewAsync());
            Assert.That(opened, Is.False);
            Assert.That(services.IsQa, Is.True);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [TestCase("rtsp://127.0.0.1:15554/fixture")]
    [TestCase("rtsp://localhost:15554/fixture")]
    public async Task ExplicitQaScopeAllowsLocalRtsp(string url)
    {
        await using var services = await ApplicationServices.CreateAsync(NewDirectory(), readOnly: true, isQa: true);
        Assert.DoesNotThrow(() => services.ValidatePreviewEndpoint(new Uri(url)));
    }

    [Test]
    public async Task CandidateTestPassesCredentialsWithoutSavingSettings()
    {
        var directory = NewDirectory();
        try
        {
            await using var services = await ApplicationServices.CreateAsync(directory, readOnly: false, isQa: true);
            var before = services.Settings.Connection;
            var address = new Uri("rtsp://127.0.0.1/live");
            var credential = new RtspCredential("user", "secret");
            Uri? receivedAddress = null;
            RtspCredential? receivedCredential = null;
            services.ConfigurePreview(new NoPhoto(), _ => Task.CompletedTask, () => ValueTask.CompletedTask,
                (url, credentials, _) =>
                {
                    receivedAddress = url;
                    receivedCredential = credentials;
                    return Task.CompletedTask;
                });
            await services.TestPreviewAsync(address, credential);
            Assert.That(receivedAddress, Is.EqualTo(address));
            Assert.That(receivedCredential, Is.EqualTo(credential));
            Assert.That(services.Settings.Connection, Is.EqualTo(before));
            Assert.That(File.Exists(Path.Combine(directory, "settings.json")), Is.False);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    [Test]
    public async Task CandidateTestRejectsRemoteAddressInQaBeforePassingCredentials()
    {
        var directory = NewDirectory();
        try
        {
            await using var services = await ApplicationServices.CreateAsync(directory, readOnly: false, isQa: true);
            bool opened = false;
            services.ConfigurePreview(new NoPhoto(), _ => Task.CompletedTask, () => ValueTask.CompletedTask,
                (_, _, _) => { opened = true; return Task.CompletedTask; });
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await services.TestPreviewAsync(new Uri("rtsp://192.0.2.1/live"), new RtspCredential("user", "secret")));
            Assert.That(opened, Is.False);
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    private sealed class NoPhoto : IPositionPhotoSource
    {
        public Task OpenAndWaitForFrameAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<byte[]> CaptureValidatedPngAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
#endif
}
