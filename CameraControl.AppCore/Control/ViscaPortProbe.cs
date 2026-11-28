namespace CameraControl.AppCore.Control;

public static class ViscaPortProbe
{
    public static async Task<int?> FindAsync(string host, IEnumerable<int> ports, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        foreach (int candidate in ports.Where(value => value is >= 1 and <= 65535).Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            deadline.CancelAfter(TimeSpan.FromSeconds(3));
            try
            {
                await using var probe = new CameraSession(TimeSpan.FromSeconds(2));
                await probe.ConnectAsync(new ConnectionSettings(host, candidate, null, null), deadline.Token).ConfigureAwait(false);
                return candidate;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
            catch (CameraOperationException) { }
        }
        return null;
    }
}
