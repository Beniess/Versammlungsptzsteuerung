namespace CameraControl.AppCore.Control;

public sealed record CameraSetupResult(Uri StreamAddress, string CameraHost, int? ViscaPort);

public static class CameraSetupWorkflow
{
    public static async Task<CameraSetupResult> VerifyAsync(
        OnvifDevice device,
        OnvifStreamProfile profile,
        Func<Uri, CancellationToken, Task> verifyImage,
        Func<string, CancellationToken, Task<int?>> findViscaPort,
        CancellationToken cancellationToken = default)
    {
        if (!OnvifMediaClient.IsSameDevice(device.DeviceService, profile.Address, "rtsp") ||
            profile.Address.Query.Length != 0 || profile.Address.Fragment.Length != 0)
            throw new InvalidOperationException("Das Videoprofil gehört nicht zum ausgewählten Gerät.");
        cancellationToken.ThrowIfCancellationRequested();
        await verifyImage(profile.Address, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        int? port = await findViscaPort(device.DeviceService.DnsSafeHost, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (port is < 1 or > 65535) throw new InvalidOperationException("Der geprüfte VISCA-Port ist ungültig.");
        return new CameraSetupResult(profile.Address, device.DeviceService.DnsSafeHost, port);
    }
}
