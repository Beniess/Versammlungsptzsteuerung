using System.Net.Sockets;
using System.Text;

namespace CameraControl.AppCore.Control;

public enum RtspProtocolStatus
{
    InvalidAddress,
    UnsupportedScheme,
    AuthenticationRequired,
    AccessDenied,
    PathNotFound,
    Redirected,
    Responding,
    Rejected,
    InvalidResponse,
    ConnectionFailed,
    TimedOut
}

public sealed record RtspProtocolResult(RtspProtocolStatus Status, string Message);

public static class RtspProtocolCheck
{
    public static async Task<RtspProtocolResult> CheckAsync(string? value, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!RtspEndpointCheck.TryGetAddress(value, out var address))
            return new(RtspProtocolStatus.InvalidAddress, "Trage eine vollständige RTSP-Adresse ohne Zugangsdaten ein.");
        if (address!.Scheme != "rtsp")
            return new(RtspProtocolStatus.UnsupportedScheme, "Die Prüfung unterstützt nur rtsp://.");

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        try
        {
            using var client = new TcpClient();
            await client.ConnectAsync(address.DnsSafeHost, address.IsDefaultPort ? 554 : address.Port, deadline.Token).ConfigureAwait(false);
            using var stream = client.GetStream();
            byte[] request = Encoding.ASCII.GetBytes($"DESCRIBE {address.AbsoluteUri} RTSP/1.0\r\nCSeq: 1\r\nAccept: application/sdp\r\n\r\n");
            await stream.WriteAsync(request, deadline.Token).ConfigureAwait(false);
            var line = new byte[1024];
            int length = 0;
            while (length < line.Length && (length == 0 || line[length - 1] != '\n'))
            {
                int count = await stream.ReadAsync(line.AsMemory(length, 1), deadline.Token).ConfigureAwait(false);
                if (count == 0) break;
                length += count;
            }
            if (length == 0 || line[length - 1] != '\n')
                return InvalidResponse();
            string[] parts = Encoding.ASCII.GetString(line, 0, length).Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2 || parts[0] != "RTSP/1.0" ||
                parts[1].Length != 3 || !int.TryParse(parts[1], out int code) || code is < 100 or > 599)
                return InvalidResponse();
            return code switch
            {
                >= 200 and < 300 => new(RtspProtocolStatus.Responding, "Der RTSP-Stream antwortet. Das bestätigt noch kein decodiertes oder angezeigtes Bild."),
                401 => new(RtspProtocolStatus.AuthenticationRequired, "Die Kamera verlangt Zugangsdaten. Die Prüfung hat kein Passwort gesendet; sie sagt nicht, ob gespeicherte Zugangsdaten richtig sind."),
                403 => new(RtspProtocolStatus.AccessDenied, "Die Kamera verweigert den Zugriff. Prüfe die RTSP-Freigabe und die Berechtigungen."),
                404 => new(RtspProtocolStatus.PathNotFound, "Die Kamera meldet den RTSP-Pfad als nicht gefunden. Prüfe den Stream-Pfad im Kamerahandbuch."),
                >= 300 and < 400 => new(RtspProtocolStatus.Redirected, "Der RTSP-Server verlangt eine Weiterleitung. Die Prüfung folgt ihr nicht und sendet keine Zugangsdaten."),
                _ => new(RtspProtocolStatus.Rejected, $"Der RTSP-Server hat die Anfrage mit Status {code} abgelehnt. Prüfe die RTSP-Einstellungen der Kamera.")
            };
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return new(RtspProtocolStatus.TimedOut, "Der RTSP-Server hat nicht rechtzeitig geantwortet. Die Ursache ist nicht eindeutig.");
        }
        catch (SocketException)
        {
            return new(RtspProtocolStatus.ConnectionFailed, "Der RTSP-Server ist nicht erreichbar. Prüfe IP-Adresse, Port und Netzwerk.");
        }
        catch (IOException)
        {
            return new(RtspProtocolStatus.ConnectionFailed, "Die RTSP-Verbindung wurde unterbrochen. Prüfe Kamera und Netzwerk.");
        }
    }

    private static RtspProtocolResult InvalidResponse() =>
        new(RtspProtocolStatus.InvalidResponse, "Der Port hat keine gültige RTSP-Antwort geliefert. Prüfe Port und Kameraeinstellungen.");
}
