using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace CameraControl.AppCore.Control;

public sealed record OnvifCredentials(string UserName, string Password)
{
    public override string ToString() => "OnvifCredentials { <hidden> }";
}

public sealed record OnvifStreamProfile(string Name, Uri Address);

public sealed class OnvifMediaClient : IDisposable
{
    private static readonly XNamespace Soap = "http://www.w3.org/2003/05/soap-envelope";
    private static readonly XNamespace Device = "http://www.onvif.org/ver10/device/wsdl";
    private static readonly XNamespace Media = "http://www.onvif.org/ver10/media/wsdl";
    private static readonly XNamespace Schema = "http://www.onvif.org/ver10/schema";
    private readonly Uri deviceService;
    private readonly OnvifCredentials? credential;
    private readonly HttpClient client;

    public OnvifMediaClient(Uri deviceService, OnvifCredentials? credential)
    {
        if (!IsSameDevice(deviceService, deviceService, "http", "https"))
            throw new ArgumentException("Die ONVIF-Geräteadresse ist ungültig.", nameof(deviceService));
        this.deviceService = deviceService;
        this.credential = credential;
        var handler = new HttpClientHandler { AllowAutoRedirect = false };
        if (credential is not null)
        {
            var cache = new CredentialCache();
            cache.Add(new Uri(deviceService.GetLeftPart(UriPartial.Authority) + "/"), "Digest",
                new NetworkCredential(credential.UserName, credential.Password));
            handler.Credentials = cache;
        }
        client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(8) };
    }

    internal OnvifMediaClient(Uri deviceService, OnvifCredentials? credential, HttpClient client)
    {
        if (!IsSameDevice(deviceService, deviceService, "http", "https"))
            throw new ArgumentException("Die ONVIF-Geräteadresse ist ungültig.", nameof(deviceService));
        this.deviceService = deviceService;
        this.credential = credential;
        this.client = client;
    }

    public async Task<IReadOnlyList<OnvifStreamProfile>> GetProfilesAsync(CancellationToken cancellationToken = default)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(30));
        cancellationToken = deadline.Token;
        var capabilities = await RequestAsync(deviceService, Device + "GetCapabilities",
            new XElement(Device + "Category", "Media"), cancellationToken).ConfigureAwait(false);
        var address = capabilities.Descendants(Schema + "Media").Elements(Schema + "XAddr").FirstOrDefault()?.Value;
        if (!Uri.TryCreate(address, UriKind.Absolute, out var mediaService) ||
            !IsSameDevice(deviceService, mediaService, "http", "https"))
            throw new InvalidOperationException("Die Kamera meldet keinen verwendbaren ONVIF-Mediendienst auf dem ausgewählten Gerät.");

        var profiles = await RequestAsync(mediaService, Media + "GetProfiles", null, cancellationToken).ConfigureAwait(false);
        var result = new List<OnvifStreamProfile>();
        foreach (var profile in profiles.Descendants(Media + "Profiles").Take(16))
        {
            var token = (string?)profile.Attribute("token");
            if (string.IsNullOrWhiteSpace(token)) continue;
            var name = profile.Element(Schema + "Name")?.Value;
            var response = await RequestAsync(mediaService, Media + "GetStreamUri",
                new object[] {
                    new XElement(Media + "StreamSetup", new XElement(Schema + "Stream", "RTP-Unicast"),
                        new XElement(Schema + "Transport", new XElement(Schema + "Protocol", "RTSP"))),
                    new XElement(Media + "ProfileToken", token)
                }, cancellationToken).ConfigureAwait(false);
            var value = response.Descendants(Schema + "Uri").FirstOrDefault()?.Value;
            if (Uri.TryCreate(value, UriKind.Absolute, out var stream) &&
                IsSameDevice(deviceService, stream, "rtsp") && stream.Query.Length == 0 && stream.Fragment.Length == 0)
                result.Add(new OnvifStreamProfile(string.IsNullOrWhiteSpace(name) ? "Videoprofil" : name, stream));
        }
        return result;
    }

    public static bool IsSameDevice(Uri selected, Uri candidate, params string[] schemes) =>
        candidate.IsAbsoluteUri && schemes.Contains(candidate.Scheme, StringComparer.OrdinalIgnoreCase) &&
        candidate.UserInfo.Length == 0 &&
        string.Equals(selected.DnsSafeHost, candidate.DnsSafeHost, StringComparison.OrdinalIgnoreCase);

    private async Task<XDocument> RequestAsync(Uri endpoint, XName operation, object? content, CancellationToken cancellationToken)
    {
        if (!IsSameDevice(deviceService, endpoint, "http", "https"))
            throw new InvalidOperationException("Ein ONVIF-Dienst verweist auf ein anderes Gerät.");
        var header = new XElement(Soap + "Header");
        if (credential is not null) header.Add(SecurityHeader(credential));
        var envelope = new XDocument(new XElement(Soap + "Envelope", header,
            new XElement(Soap + "Body", new XElement(operation, content))));
        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "application/soap+xml")
        };
        string action = operation.NamespaceName + "/" + operation.LocalName;
        request.Content.Headers.ContentType!.Parameters.Add(new NameValueHeaderValue("action", "\"" + action + "\""));
        request.Headers.TryAddWithoutValidation("SOAPAction", "\"" + action + "\"");
        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            throw new InvalidOperationException("ONVIF-Anmeldung abgelehnt. Prüfe, ob ONVIF aktiviert ist und die Zugangsdaten dafür gelten.");
        if (!response.IsSuccessStatusCode)
            throw new InvalidOperationException("Die ONVIF-Abfrage wurde von der Kamera nicht angenommen. Prüfe ONVIF und die Zugangsdaten.");
        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            Async = true, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 1_000_000
        });
        return await XDocument.LoadAsync(reader, LoadOptions.None, cancellationToken).ConfigureAwait(false);
    }

    private static XElement SecurityHeader(OnvifCredentials value)
    {
        XNamespace wsse = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
        XNamespace wsu = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
        byte[] nonce = RandomNumberGenerator.GetBytes(16);
        string created = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", System.Globalization.CultureInfo.InvariantCulture);
        byte[] digestInput = [.. nonce, .. Encoding.UTF8.GetBytes(created), .. Encoding.UTF8.GetBytes(value.Password)];
        string digest = Convert.ToBase64String(SHA1.HashData(digestInput));
        CryptographicOperations.ZeroMemory(digestInput);
        return new XElement(wsse + "Security", new XAttribute(Soap + "mustUnderstand", "1"), new XElement(wsse + "UsernameToken",
            new XElement(wsse + "Username", value.UserName),
            new XElement(wsse + "Password", new XAttribute("Type", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-username-token-profile-1.0#PasswordDigest"), digest),
            new XElement(wsse + "Nonce", new XAttribute("EncodingType", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary"), Convert.ToBase64String(nonce)),
            new XElement(wsu + "Created", created)));
    }

    public void Dispose() => client.Dispose();
}
