using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CameraControl.AppCore.Control;

public sealed record OnvifDevice(Uri DeviceService, string Description);

public static class OnvifDiscovery
{
    private static readonly IPEndPoint Multicast = new(IPAddress.Parse("239.255.255.250"), 3702);

    public static Task<IReadOnlyList<OnvifDevice>> SearchAsync(CancellationToken cancellationToken = default) =>
        SearchCoreAsync(Multicast, TimeSpan.FromSeconds(4), cancellationToken);

    internal static async Task<IReadOnlyList<OnvifDevice>> SearchCoreAsync(IPEndPoint target, TimeSpan duration, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(duration);
        using var socket = new UdpClient(AddressFamily.InterNetwork);
        socket.Client.Bind(new IPEndPoint(IPAddress.Any, 0));
        var id = "urn:uuid:" + Guid.NewGuid();
        var request = Encoding.UTF8.GetBytes($"""
            <s:Envelope xmlns:s="http://www.w3.org/2003/05/soap-envelope" xmlns:a="http://schemas.xmlsoap.org/ws/2004/08/addressing" xmlns:d="http://schemas.xmlsoap.org/ws/2005/04/discovery" xmlns:dn="http://www.onvif.org/ver10/network/wsdl">
              <s:Header><a:MessageID>{id}</a:MessageID><a:To>urn:schemas-xmlsoap-org:ws:2005:04:discovery</a:To><a:Action>http://schemas.xmlsoap.org/ws/2005/04/discovery/Probe</a:Action></s:Header>
              <s:Body><d:Probe><d:Types>dn:NetworkVideoTransmitter</d:Types></d:Probe></s:Body>
            </s:Envelope>
            """);
        await socket.SendAsync(request, target, deadline.Token).ConfigureAwait(false);
        var devices = new Dictionary<string, OnvifDevice>(StringComparer.OrdinalIgnoreCase);
        try
        {
            while (devices.Count < 50)
            {
                var response = await socket.ReceiveAsync(deadline.Token).ConfigureAwait(false);
                foreach (var device in ParseResponse(response.Buffer, response.RemoteEndPoint.Address, id))
                    devices.TryAdd(device.DeviceService.AbsoluteUri, device);
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { }
        return devices.Values.OrderBy(value => value.Description, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    public static IReadOnlyList<OnvifDevice> ParseResponse(byte[] bytes, IPAddress sender, string requestId)
    {
        if (bytes.Length > 65507) return [];
        XDocument document;
        try
        {
            using var stream = new MemoryStream(bytes, writable: false);
            using var reader = XmlReader.Create(stream, new XmlReaderSettings
            {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 65507
            });
            document = XDocument.Load(reader);
        }
        catch (XmlException) { return []; }
        XNamespace address = "http://schemas.xmlsoap.org/ws/2004/08/addressing";
        XNamespace discovery = "http://schemas.xmlsoap.org/ws/2005/04/discovery";
        if (!document.Descendants(address + "RelatesTo").Any(value => value.Value.Trim() == requestId)) return [];
        var result = new List<OnvifDevice>();
        foreach (var match in document.Descendants(discovery + "ProbeMatch"))
        {
            foreach (var candidate in (match.Element(discovery + "XAddrs")?.Value ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                if (!Uri.TryCreate(candidate, UriKind.Absolute, out var uri) ||
                    uri.Scheme is not ("http" or "https") || uri.UserInfo.Length != 0 ||
                    !IPAddress.TryParse(uri.DnsSafeHost, out var ip) || !ip.Equals(sender)) continue;
                var scope = (match.Element(discovery + "Scopes")?.Value ?? "")
                    .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
                    .FirstOrDefault(value => value.StartsWith("onvif://www.onvif.org/hardware/", StringComparison.OrdinalIgnoreCase));
                var model = scope is null ? "" : Uri.UnescapeDataString(scope["onvif://www.onvif.org/hardware/".Length..]);
                model = new string(model.Where(character => !char.IsControl(character)).Take(80).ToArray());
                string label = string.IsNullOrWhiteSpace(model) ? "ONVIF-Gerät" : model;
                result.Add(new OnvifDevice(uri, $"{label} – {sender} (ONVIF-Port {uri.Port})"));
                break;
            }
        }
        return result;
    }
}
