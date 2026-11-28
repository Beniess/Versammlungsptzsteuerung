using CameraControl.AppCore;
using CameraControl.AppCore.Control;
using System.Net.Http;
using System.Net.Sockets;
using System.Xml;

namespace CameraControl_WinUI.ViewModels;

public sealed class SettingsViewModel
{
    private readonly ShellViewModel shell;
    private ConnectionSettings? displayedConnection;
    private bool initialized;
    private readonly Dictionary<string, string> localNames = [];
    private bool credentialEdited;
    private CancellationTokenSource? setupCancellation;
    private string endpointResult = "Nicht geprüft";
    private string protocolResult = "Nicht geprüft";
    private string discoveryResult = "Nicht gesucht";
    private string profileResult = "Nicht geprüft";
    private string imageResult = "Nicht geprüft";
    private string viscaResult = "Nicht geprüft";
    private OnvifDevice? profileDevice;
    public IReadOnlyList<OnvifDevice> Devices { get; private set; } = [];
    public IReadOnlyList<OnvifStreamProfile> Profiles { get; private set; } = [];
    public string DiagnosticReport => $"Kameraeinrichtung\nONVIF: {discoveryResult}\nVideoprofile: {profileResult}\nRTSP-Port: {endpointResult}\nRTSP-Antwort: {protocolResult}\nLivebild: {imageResult}\nVISCA: {viscaResult}\nDer Bericht enthält keine Adresse oder Zugangsdaten.";
    public event EventHandler? Changed;
    public ApplicationServices Services => shell.Services;
    public bool IsBusy { get; private set; }
    public bool CanCancelSetup => setupCancellation is not null;
    public bool IsSavingPreset { get; private set; }
    public bool ConnectionDirty { get; private set; }
    public string Host { get; private set; } = "";
    public double Port { get; private set; } = 5678;
    public string Rtsp { get; private set; } = "";
    public string UserName { get; private set; } = "";
    private string password = "";
    public bool RemoveCredentials { get; private set; }
    public string SelectedId => shell.SelectedPresetId ?? PresetIds.Leser;
    public string Name { get; private set; } = "Leser";
    public bool NameDirty => Services.IsInitialized && Name != Services.Settings.Presets.Single(value => value.Id == SelectedId).Name;
    public long ImageRevision { get; private set; }
    public bool IsHome => SelectedId == PresetIds.Home;
    public bool CanEdit => Services.CanOperate && !IsBusy && !Services.Presets.IsBusy && !Services.IsSavingSelectedPosition && !Services.IsSavingSelectedPhoto;
    public string TargetText => Services.Presets.CurrentDraft?.Settings.Target is { } target
        ? $"Ziel: Pan {target.Pan} · Tilt {target.Tilt} · Zoom {target.Zoom}"
        : IsHome ? "Home verwendet den nativen Kamerabefehl." : "Ziel noch nicht eingerichtet.";
    public string PhotoHelp => IsHome ? "Foto aufnehmen übernimmt nur das Bild in den Entwurf."
        : "Foto aufnehmen übernimmt das Bild und die aktuellen Pan-, Tilt- und Zoomwerte in den Entwurf.";

    public SettingsViewModel(ShellViewModel shell) => this.shell = shell;

    public void Refresh()
    {
        if (!Services.IsInitialized) { Changed?.Invoke(this, EventArgs.Empty); return; }
        if (!initialized || !ConnectionDirty && displayedConnection != Services.Settings.Connection)
        {
            displayedConnection = Services.Settings.Connection;
            Host = displayedConnection.Host ?? "";
            Port = displayedConnection.ViscaPort;
            Rtsp = displayedConnection.RtspUrl ?? "";
        }
        var savedName = Services.Settings.Presets.Single(value => value.Id == SelectedId).Name;
        Name = localNames.TryGetValue(SelectedId, out var localName) ? localName : savedName;
        initialized = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetConnection(string host, double port, string rtsp)
    {
        if (Host != host || Port != port) viscaResult = "Nicht geprüft";
        if (Rtsp != rtsp) { endpointResult = "Nicht geprüft"; protocolResult = "Nicht geprüft"; imageResult = "Nicht geprüft"; }
        Host = host; Port = port; Rtsp = rtsp; ConnectionDirty = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetCredential(string user, string secret, bool remove)
    {
        if (UserName != user || password != secret || RemoveCredentials != remove) imageResult = "Nicht geprüft";
        UserName = user; password = secret; RemoveCredentials = remove; credentialEdited = true;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void SetName(string name)
    {
        Name = name;
        if (!Services.IsInitialized || IsHome) return;
        localNames[SelectedId] = name;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    public void Select(string id)
    {
        if (!shell.CanSelectPreset || IsBusy) return;
        shell.SelectPreset(id);
        ImageRevision++;
        Refresh();
    }

    public async Task LoadCredentialUserAsync()
    {
        if (credentialEdited || !Services.HasCredentialStore || !Services.IsInitialized) return;
        await shell.RunAsync(async () =>
        {
            var credential = await Services.ReadRtspCredentialAsync();
            if (!credentialEdited) UserName = credential?.UserName ?? "";
        });
        Refresh();
    }

    public Task CheckConnectionAsync() => RunSetupAsync(async token =>
    {
        try { await Services.CheckConnectionAsync(BuildConnection(), token); }
        catch { viscaResult = "Nicht bestätigt"; throw; }
        viscaResult = "Antwort bestätigt";
        shell.ShowMessage("Steuerung geprüft. Das Livebild wurde nicht geprüft. Speichern und verbinden übernimmt die Daten.");
    });

    public Task CheckVideoEndpointAsync() => RunSetupAsync(async token =>
    {
        if (RtspEndpointCheck.TryGetAddress(Rtsp, out var address))
            Services.ValidatePreviewEndpoint(address!);
        var result = await RtspEndpointCheck.CheckAsync(Rtsp, token);
        endpointResult = result.Status switch
        {
            RtspEndpointStatus.InvalidAddress => "Adresse ungültig",
            RtspEndpointStatus.UnsupportedScheme => "Protokoll nicht unterstützt",
            RtspEndpointStatus.NameNotResolved => "Name nicht aufgelöst",
            RtspEndpointStatus.ConnectionFailed => "Port nicht erreichbar",
            RtspEndpointStatus.TimedOut => "Zeitüberschreitung",
            RtspEndpointStatus.Reachable => "TCP-Port erreichbar, Bild nicht bestätigt",
            _ => "Nicht geprüft"
        };
        protocolResult = "Nicht geprüft";
        if (result.Status != RtspEndpointStatus.Reachable)
        {
            shell.ShowMessage("Prüfung der eingegebenen Livebild-Adresse (nicht gespeichert): " + result.Message, true);
            return;
        }
        var protocol = await CheckVideoProtocolCoreAsync(token);
        shell.ShowMessage("Prüfung der eingegebenen Livebild-Adresse (nicht gespeichert): " + result.Message + " " + protocol.Message,
            protocol.Status != RtspProtocolStatus.Responding);
    });

    public Task CheckVideoProtocolAsync() => RunSetupAsync(async token =>
    {
        if (RtspEndpointCheck.TryGetAddress(Rtsp, out var address))
            Services.ValidatePreviewEndpoint(address!);
        var result = await CheckVideoProtocolCoreAsync(token);
        shell.ShowMessage("RTSP-Prüfung der Eingabe (ohne Passwort, nicht gespeichert): " + result.Message,
            result.Status != RtspProtocolStatus.Responding);
    });

    private async Task<RtspProtocolResult> CheckVideoProtocolCoreAsync(CancellationToken token)
    {
        var result = await RtspProtocolCheck.CheckAsync(Rtsp, token);
        protocolResult = result.Status switch
        {
            RtspProtocolStatus.InvalidAddress => "Adresse ungültig",
            RtspProtocolStatus.UnsupportedScheme => "Protokoll nicht unterstützt",
            RtspProtocolStatus.AuthenticationRequired => "Anmeldung erforderlich",
            RtspProtocolStatus.AccessDenied => "Zugriff verweigert",
            RtspProtocolStatus.PathNotFound => "Pfad nicht gefunden",
            RtspProtocolStatus.Redirected => "Weiterleitung nicht verfolgt",
            RtspProtocolStatus.Responding => "RTSP antwortet, Bild nicht bestätigt",
            RtspProtocolStatus.Rejected => "Anfrage abgelehnt",
            RtspProtocolStatus.InvalidResponse => "Keine gültige RTSP-Antwort",
            RtspProtocolStatus.ConnectionFailed => "Verbindung fehlgeschlagen",
            RtspProtocolStatus.TimedOut => "Zeitüberschreitung",
            _ => "Nicht geprüft"
        };
        return result;
    }

    public Task SearchCamerasAsync() => RunSetupAsync(async token =>
    {
        if (Services.IsQa) throw new InvalidOperationException("Im QA-Modus ist die Netzwerksuche deaktiviert.");
        Devices = [];
        Profiles = [];
        profileResult = "Nicht geprüft";
        discoveryResult = "Suche läuft";
        Refresh();
        try { Devices = await OnvifDiscovery.SearchAsync(token); }
        catch { discoveryResult = token.IsCancellationRequested ? "Abgebrochen" : "Fehlgeschlagen"; throw; }
        discoveryResult = Devices.Count == 0 ? "Keine Geräte gefunden" : $"{Devices.Count} Gerät(e) gefunden";
        shell.ShowMessage(Devices.Count == 0
            ? "Keine ONVIF-Kamera gefunden. Prüfe, ob ONVIF aktiviert ist und sich PC und Kamera im selben Netzwerk befinden. Du kannst die Adresse auch manuell eintragen."
            : "Wähle die richtige Kamera und anschließend „Videoprofile laden“.");
    });

    public Task ReadProfilesAsync(OnvifDevice? device) => RunSetupAsync(async token =>
    {
        if (device is null || !Devices.Contains(device)) throw new InvalidOperationException("Wähle zuerst eine gefundene Kamera.");
        ValidateSetupCredentials();
        Profiles = [];
        profileDevice = null;
        profileResult = "Abfrage läuft";
        Refresh();
        using var client = new OnvifMediaClient(device.DeviceService,
            string.IsNullOrEmpty(password) ? null : new OnvifCredentials(UserName, password));
        try { Profiles = await client.GetProfilesAsync(token); }
        catch { profileResult = token.IsCancellationRequested ? "Abgebrochen" : "Abfrage fehlgeschlagen"; throw; }
        profileDevice = device;
        profileResult = Profiles.Count == 0 ? "Keine passenden Profile" : $"{Profiles.Count} passende(s) Profil(e)";
        shell.ShowMessage(Profiles.Count == 0
            ? "Keine passende RTSP-Adresse gefunden. Automatisch werden nur Adressen ohne Zugangsdaten und ohne Fragezeichen übernommen. Prüfe ONVIF und Kamerahandbuch oder richte das Livebild manuell ein."
            : "Wähle ein Videoprofil und starte „Bild prüfen und übernehmen“.");
    });

    public Task TestProfileAsync(OnvifDevice? device, OnvifStreamProfile? profile) => RunSetupAsync(async token =>
    {
        if (device is null || !Devices.Contains(device) || device != profileDevice || profile is null || !Profiles.Contains(profile) ||
            !OnvifMediaClient.IsSameDevice(device.DeviceService, profile.Address, "rtsp"))
            throw new InvalidOperationException("Wähle zuerst eine Kamera und ein zugehöriges Videoprofil.");
        ValidateSetupCredentials();
        if (Services.Settings.Connection.CredentialTarget is not null && string.IsNullOrEmpty(password) && !RemoveCredentials)
            throw new InvalidOperationException("Für die neue Kamera das Passwort erneut eingeben oder „Gespeicherte Zugangsdaten entfernen“ auswählen.");
        imageResult = "Prüfung läuft";
        int? preferred = double.IsFinite(Port) && Port == Math.Truncate(Port) && Port is >= 1 and <= 65535 ? (int)Port : null;
        CameraSetupResult result;
        try
        {
            result = await CameraSetupWorkflow.VerifyAsync(device, profile, async (address, ct) =>
            {
                await Services.TestPreviewAsync(address,
                    string.IsNullOrEmpty(password) ? null : new RtspCredential(UserName, password), ct);
                imageResult = "Bild angezeigt";
            }, (host, ct) => Services.FindViscaPortAsync(host, preferred ?? 5678, ct), token);
        }
        catch
        {
            if (imageResult != "Bild angezeigt") imageResult = token.IsCancellationRequested ? "Abgebrochen" : "Kein Bild bestätigt";
            throw;
        }
        Rtsp = result.StreamAddress.AbsoluteUri;
        endpointResult = "Nicht geprüft";
        protocolResult = "Nicht geprüft";
        if (result.ViscaPort is not null)
        {
            Host = result.CameraHost;
            Port = result.ViscaPort.Value;
        }
        viscaResult = result.ViscaPort is not null ? "Antwort bestätigt" : "Nicht bestätigt";
        ConnectionDirty = true;
        shell.ShowMessage(result.ViscaPort is not null
            ? "Bild und VISCA-Antwort geprüft. Die Werte stehen in den Eingabefeldern; mit „Speichern und verbinden“ übernehmen."
            : "Das Bild wurde geprüft. Der VISCA-Port konnte nicht bestätigt werden oder eine Steuerung ist bereits verbunden; Host und Port bleiben unverändert. Prüfe sie vor dem Speichern.");
    });

    public Task TestManualVideoAsync() => RunSetupAsync(async token =>
    {
        if (!RtspEndpointCheck.TryGetAddress(Rtsp, out var address) || address!.Scheme != "rtsp")
            throw new InvalidOperationException("Trage eine vollständige rtsp://-Adresse ohne Zugangsdaten ein. rtsps:// wird nicht unterstützt.");
        ValidateSetupCredentials();
        RtspCredential? credential = null;
        if (!string.IsNullOrEmpty(password))
        {
            credential = new RtspCredential(UserName, password);
        }
        else if (!RemoveCredentials && Services.Settings.Connection.CredentialTarget is not null)
        {
            if (!RtspEndpointCheck.TryGetAddress(Services.Settings.Connection.RtspUrl, out var saved) ||
                !string.Equals(saved!.DnsSafeHost, address.DnsSafeHost, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Für eine andere Kamera das Passwort erneut eingeben oder gespeicherte Zugangsdaten entfernen.");
            credential = await Services.ReadRtspCredentialAsync(token);
            if (credential is null) throw new InvalidOperationException("Die gespeicherten Zugangsdaten sind nicht verfügbar.");
        }
        imageResult = "Prüfung läuft";
        try { await Services.TestPreviewAsync(address, credential, token); }
        catch { imageResult = token.IsCancellationRequested ? "Abgebrochen" : "Kein Bild bestätigt"; throw; }
        imageResult = "Bild angezeigt";
        shell.ShowMessage("Ein Bild der eingegebenen Adresse wurde angezeigt. Die Prüfung hat nichts gespeichert.");
    });

    public void CancelSetup() => setupCancellation?.Cancel();

    public void ClearProfiles()
    {
        profileDevice = null;
        Profiles = [];
        profileResult = "Nicht geprüft";
        Refresh();
    }

    private void ValidateSetupCredentials()
    {
        if (RemoveCredentials && !string.IsNullOrEmpty(password))
            throw new InvalidOperationException("Entferne entweder das neue Passwort oder deaktiviere „Gespeicherte Zugangsdaten entfernen“.");
        if (!string.IsNullOrEmpty(password) && string.IsNullOrWhiteSpace(UserName))
            throw new InvalidOperationException("Zum Passwort gehört auch ein Benutzername.");
    }

    private Task RunSetupAsync(Func<CancellationToken, Task> action) => RunAsync(async () =>
    {
        using var cancellation = CancellationTokenSource.CreateLinkedTokenSource(Services.LifetimeToken);
        setupCancellation = cancellation;
        Refresh();
        try { await action(cancellation.Token); }
        catch (OperationCanceledException) when (!cancellation.IsCancellationRequested)
        { throw new TimeoutException("Die Kamerasuche hat zu lange gedauert."); }
        catch (Exception error) when (error is HttpRequestException or SocketException or XmlException)
        { throw new InvalidOperationException("Die Kameraabfrage ist fehlgeschlagen. Prüfe Netzwerk, ONVIF und Zugangsdaten."); }
        finally { setupCancellation = null; Refresh(); }
    });

    public Task SaveConnectionAsync() => RunAsync(async () =>
    {
        await Services.SaveConnectionWithCredentialsAsync(BuildConnection(), credentialEdited ? UserName : null,
            credentialEdited ? password : null, RemoveCredentials, Services.LifetimeToken);
        ConnectionDirty = false;
        credentialEdited = false;
        password = "";
        RemoveCredentials = false;
        shell.ShowMessage(Services.ConnectionWarning ?? "Verbindungsdaten gespeichert. Verbinden übernimmt die neue Steuerungsverbindung.");
    });

    public Task ReconnectAsync() => RunAsync(() => Services.ConnectAsync(Services.Settings.Connection, Services.LifetimeToken));

    public Task SaveAndConnectAsync() => RunAsync(async () =>
    {
        await Services.SaveConnectionWithCredentialsAsync(BuildConnection(), credentialEdited ? UserName : null,
            credentialEdited ? password : null, RemoveCredentials, Services.LifetimeToken);
        ConnectionDirty = false;
        credentialEdited = false;
        password = "";
        RemoveCredentials = false;
        await Services.ConnectAsync(Services.Settings.Connection, Services.LifetimeToken);
        shell.ShowMessage(Services.ConnectionWarning ?? "Verbindungsdaten gespeichert.");
    });
    public Task TakePositionAsync() => RunDraftAsync(() => Services.TakePositionAsync(Services.LifetimeToken));
    public Task CapturePhotoAsync() => RunDraftAsync(() => Services.CapturePhotoAsync(Services.LifetimeToken));

    public async Task SavePresetAsync()
    {
        IsSavingPreset = true;
        try
        {
            await RunDraftAsync(async () =>
            {
                if (IsHome) return;
                var id = SelectedId;
                Services.Presets.Rename(Name);
                await Services.SavePresetAsync(Services.LifetimeToken);
                localNames.Remove(id);
                shell.ShowMessage("Name gespeichert.");
            });
        }
        finally { IsSavingPreset = false; Refresh(); }
    }

    public void CancelPreset()
    {
        try { Services.Presets.Cancel(); localNames.Remove(SelectedId); ImageRevision++; Refresh(); }
        catch (InvalidOperationException error) { shell.ShowMessage(error.Message, true); }
    }

    public Task ResetAsync() => RunDraftAsync(() => Services.ResetSettingsAsync(Services.LifetimeToken));

    private async Task RunDraftAsync(Func<Task> action)
    {
        await RunAsync(action);
        ImageRevision++;
        Refresh();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy) return;
        IsBusy = true;
        Refresh();
        try { await shell.RunAsync(action); }
        finally { IsBusy = false; Refresh(); }
    }

    private ConnectionSettings BuildConnection()
    {
        if (!double.IsFinite(Port) || Port != Math.Truncate(Port) || Port is < 1 or > 65535)
            throw new ArgumentException("Der VISCA-Port muss eine ganze Zahl zwischen 1 und 65535 sein.");
        return new ConnectionSettings(string.IsNullOrWhiteSpace(Host) ? null : Host.Trim(), (int)Port,
            string.IsNullOrWhiteSpace(Rtsp) ? null : Rtsp.Trim(), Services.Settings.Connection.CredentialTarget);
    }
}
