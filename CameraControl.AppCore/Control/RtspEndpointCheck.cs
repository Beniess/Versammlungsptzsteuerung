using System.Net;
using System.Net.Sockets;

namespace CameraControl.AppCore.Control;

public enum RtspEndpointStatus
{
    InvalidAddress,
    UnsupportedScheme,
    NameNotResolved,
    ConnectionFailed,
    TimedOut,
    Reachable
}

public sealed record RtspEndpointResult(RtspEndpointStatus Status, string Message);

public static class RtspEndpointCheck
{
    public static bool TryGetAddress(string? value, out Uri? address)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out address) ||
            string.IsNullOrWhiteSpace(address.Host) || address.UserInfo.Length != 0)
        {
            address = null;
            return false;
        }
        return true;
    }

    public static async Task<RtspEndpointResult> CheckAsync(string? value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!TryGetAddress(value, out var address))
            return new(RtspEndpointStatus.InvalidAddress,
                "Trage eine vollständige RTSP-Adresse ohne Zugangsdaten ein, zum Beispiel rtsp://kamera:554/pfad.");
        if (address!.Scheme != "rtsp")
            return new(RtspEndpointStatus.UnsupportedScheme,
                "Die Vorschau unterstützt nur rtsp://; rtsps:// und andere Adressen werden nicht unterstützt.");

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(5));
        IPAddress[] addresses;
        try
        {
            addresses = await Dns.GetHostAddressesAsync(address.DnsSafeHost, timeout.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TimeoutResult();
        }
        catch (SocketException)
        {
            return new(RtspEndpointStatus.NameNotResolved,
                "Der Kameraname konnte nicht aufgelöst werden. Prüfe den Namen oder verwende die IP-Adresse der Kamera.");
        }

        if (addresses.Length == 0)
            return new(RtspEndpointStatus.NameNotResolved,
                "Der Kameraname konnte nicht aufgelöst werden. Prüfe den Namen oder verwende die IP-Adresse der Kamera.");

        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(addresses, address.IsDefaultPort ? 554 : address.Port, timeout.Token).ConfigureAwait(false);
            return new(RtspEndpointStatus.Reachable,
                "Der RTSP-TCP-Port ist erreichbar. Das bestätigt noch kein Livebild: Prüfe Stream-Pfad und Zugangsdaten und öffne die Vorschau.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return TimeoutResult();
        }
        catch (SocketException)
        {
            return new(RtspEndpointStatus.ConnectionFailed,
                "Der RTSP-TCP-Port ist nicht erreichbar. Prüfe IP-Adresse, RTSP-Port, Netzwerk und ob RTSP an der Kamera aktiviert ist.");
        }
    }

    private static RtspEndpointResult TimeoutResult() =>
        new(RtspEndpointStatus.TimedOut,
            "Die RTSP-Prüfung hat zu lange gedauert. Prüfe Netzwerk, IP-Adresse und RTSP-Port; die Ursache ist nicht eindeutig.");
}
