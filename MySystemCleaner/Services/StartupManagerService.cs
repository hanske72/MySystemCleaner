using System.IO;
using Microsoft.Win32;
using MySystemCleaner.Models;

namespace MySystemCleaner.Services;

/// Reads/toggles autostart entries the same way Windows itself does (Task Manager's Startup tab),
/// via the registry Run keys and the StartupApproved "enabled" flags, so entries are never deleted.
public class StartupManagerService
{
    public async Task<List<StartupItem>> ScanAsync(CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            var items = new List<StartupItem>();

            AddRunKeyItems(items, RegistryHive.CurrentUser, RegistryView.Default, "HKCU", "Run", "Denne brukeren");
            AddRunKeyItems(items, RegistryHive.LocalMachine, RegistryView.Registry64, "HKLM", "Run", "Alle brukere");
            AddRunKeyItems(items, RegistryHive.LocalMachine, RegistryView.Registry32, "HKLM", "Run32", "Alle brukere");

            AddStartupFolderItems(items, Environment.GetFolderPath(Environment.SpecialFolder.Startup), "HKCU", "Denne brukeren");
            AddStartupFolderItems(items, Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup), "HKLM", "Alle brukere");

            return items;
        }, token);
    }

    public async Task SetEnabledAsync(StartupItem item, bool enabled, CancellationToken token = default)
    {
        await Task.Run(() =>
        {
            var hive = item.RegistryHive == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
            var view = item.RegistryHive == "HKLM" ? RegistryView.Registry64 : RegistryView.Default;

            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var approvedKey = baseKey.CreateSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + item.ApprovedSubKeyName, writable: true)
                ?? throw new InvalidOperationException("Fant ikke StartupApproved-nøkkelen.");

            byte[] data = approvedKey.GetValue(item.ValueName) as byte[] ?? new byte[12];
            if (data.Length < 12)
                Array.Resize(ref data, 12);
            data[0] = enabled ? (byte)0x02 : (byte)0x03;

            approvedKey.SetValue(item.ValueName, data, RegistryValueKind.Binary);
        }, token);
    }

    private static void AddRunKeyItems(List<StartupItem> items, RegistryHive hive, RegistryView view, string hiveTag, string approvedSubKeyName, string scope)
    {
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var runKey = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run");
        if (runKey is null)
            return;

        foreach (var valueName in runKey.GetValueNames())
        {
            if (string.IsNullOrEmpty(valueName))
                continue;

            string command = runKey.GetValue(valueName)?.ToString() ?? "";
            bool enabled = IsApproved(hive, hiveTag, approvedSubKeyName, valueName);
            var (rec, reason) = Classify(valueName, command);

            items.Add(new StartupItem
            {
                Name = valueName,
                Command = command,
                Scope = scope,
                Recommendation = rec,
                RecommendationReason = reason,
                RegistryHive = hiveTag,
                ApprovedSubKeyName = approvedSubKeyName,
                ValueName = valueName,
                IsEnabled = enabled
            });
        }
    }

    private static void AddStartupFolderItems(List<StartupItem> items, string folderPath, string hiveTag, string scope)
    {
        if (!Directory.Exists(folderPath))
            return;

        var hive = hiveTag == "HKLM" ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;

        foreach (var file in Directory.EnumerateFiles(folderPath))
        {
            string fileName = Path.GetFileName(file);
            if (fileName.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                continue;

            string command = ResolveShortcutTarget(file) ?? file;
            bool enabled = IsApproved(hive, hiveTag, "StartupFolder", fileName);
            var (rec, reason) = Classify(Path.GetFileNameWithoutExtension(file), command);

            items.Add(new StartupItem
            {
                Name = Path.GetFileNameWithoutExtension(file),
                Command = command,
                Scope = scope,
                Recommendation = rec,
                RecommendationReason = reason,
                RegistryHive = hiveTag,
                ApprovedSubKeyName = "StartupFolder",
                ValueName = fileName,
                IsEnabled = enabled
            });
        }
    }

    private static string? ResolveShortcutTarget(string path)
    {
        if (!path.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase))
            return null;

        try
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
            dynamic shortcut = shell.CreateShortcut(path);
            return (string)shortcut.TargetPath;
        }
        catch
        {
            return null;
        }
    }

    private static bool IsApproved(RegistryHive hive, string hiveTag, string approvedSubKeyName, string valueName)
    {
        var view = hiveTag == "HKLM" ? RegistryView.Registry64 : RegistryView.Default;
        using var baseKey = RegistryKey.OpenBaseKey(hive, view);
        using var approvedKey = baseKey.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\" + approvedSubKeyName);

        // Absence of a StartupApproved entry means Windows treats the item as enabled.
        if (approvedKey?.GetValue(valueName) is byte[] data && data.Length > 0)
            return data[0] % 2 == 0;
        return true;
    }

    private static readonly (string Keyword, StartupRecommendation Rec, string Reason)[] Rules =
    [
        ("onedrive", StartupRecommendation.Review, "Skylagringssynkronisering – behold hvis du bruker OneDrive aktivt."),
        ("dropbox", StartupRecommendation.Review, "Skylagringssynkronisering – behold hvis du bruker Dropbox aktivt."),
        ("teams", StartupRecommendation.SafeToDisable, "Bruker mye minne i bakgrunnen; åpne manuelt ved behov."),
        ("skype", StartupRecommendation.Review, "Kun nødvendig for øyeblikkelige innkommende samtaler."),
        ("spotify", StartupRecommendation.SafeToDisable, "Musikkavspiller trenger ikke kjøre ved oppstart."),
        ("discord", StartupRecommendation.SafeToDisable, "Kan åpnes manuelt når du skal chatte/spille."),
        ("steam", StartupRecommendation.Review, "Nyttig for venneliste/nedlastinger, ellers kan den startes manuelt."),
        ("zoom", StartupRecommendation.SafeToDisable, "Starter raskt manuelt ved behov for møter."),
        ("anydesk", StartupRecommendation.Review, "Kun nødvendig hvis du mottar eksterne tilkoblinger uanmeldt."),
        ("logi", StartupRecommendation.Review, "Nødvendig for tilpassede mus-/tastaturknapper hvis du bruker dem."),
        ("nvidia", StartupRecommendation.Review, "GeForce Experience/overlay – skjermkortet fungerer uten, men du mister opptak/overlay."),
        ("realtek", StartupRecommendation.SafeToDisable, "Kun et lydkontrollpanel i systemstatusfeltet; lyden fungerer uten det."),
        ("google update", StartupRecommendation.SafeToDisable, "Bakgrunnssjekk for oppdateringer; skjer uansett når Chrome åpnes."),
        ("googleupdate", StartupRecommendation.SafeToDisable, "Bakgrunnssjekk for oppdateringer; skjer uansett når Chrome åpnes."),
        ("adobe", StartupRecommendation.SafeToDisable, "Oppdateringssjekk for Adobe-programvare; kan sjekkes manuelt."),
        ("itunes", StartupRecommendation.Review, "Kun nødvendig for automatisk gjenkjenning av tilkoblet iPhone/iPad."),
        ("quicktime", StartupRecommendation.SafeToDisable, "Sjelden nødvendig med mindre du aktivt bruker QuickTime."),
        ("jusched", StartupRecommendation.SafeToDisable, "Java-oppdateringsplanlegger, sjelden nødvendig."),
        ("java", StartupRecommendation.SafeToDisable, "Java-oppdateringsplanlegger, sjelden nødvendig."),
        ("bonjour", StartupRecommendation.Review, "Nettverksoppdagelse for enkelte Apple-tjenester."),
        ("hp smart", StartupRecommendation.SafeToDisable, "Skriververktøy i systemstatusfeltet; utskrift fungerer uten."),
        ("canon", StartupRecommendation.SafeToDisable, "Skriververktøy i systemstatusfeltet; utskrift fungerer uten."),
        ("epson", StartupRecommendation.SafeToDisable, "Skriververktøy i systemstatusfeltet; utskrift fungerer uten."),
        ("brother", StartupRecommendation.SafeToDisable, "Skriververktøy i systemstatusfeltet; utskrift fungerer uten."),
        ("asus", StartupRecommendation.SafeToDisable, "Produsentverktøy, sjelden nødvendig ved oppstart."),
        ("dell", StartupRecommendation.SafeToDisable, "Produsentverktøy, sjelden nødvendig ved oppstart."),
        ("lenovo", StartupRecommendation.SafeToDisable, "Produsentverktøy, sjelden nødvendig ved oppstart."),
        ("cortana", StartupRecommendation.SafeToDisable, "Foreldet Windows-assistent."),
        ("protonvpn", StartupRecommendation.Review, "Kun nødvendig hvis du vil ha VPN tilkoblet automatisk."),
        ("proton vpn", StartupRecommendation.Review, "Kun nødvendig hvis du vil ha VPN tilkoblet automatisk."),
        ("pritunl", StartupRecommendation.Review, "Kun nødvendig hvis du vil ha VPN tilkoblet automatisk."),
        ("zerotier", StartupRecommendation.Review, "Kun nødvendig hvis du er avhengig av ZeroTier-nettverket kontinuerlig."),
        ("securityhealth", StartupRecommendation.Keep, "Viser sikkerhetsstatus fra Windows Sikkerhet – anbefales beholdt."),
        ("windows security", StartupRecommendation.Keep, "Viser sikkerhetsstatus fra Windows Sikkerhet – anbefales beholdt."),
        ("waves", StartupRecommendation.SafeToDisable, "Lydforsterkningsverktøy i systemstatusfeltet."),
        ("corsair", StartupRecommendation.Review, "Nødvendig for RGB/makro-tilpasning på gaming-utstyr hvis du bruker det."),
        ("razer", StartupRecommendation.Review, "Nødvendig for RGB/makro-tilpasning på gaming-utstyr hvis du bruker det."),
        ("logitech g hub", StartupRecommendation.Review, "Nødvendig for RGB/makro-tilpasning hvis du bruker det."),
        ("vncserver", StartupRecommendation.Review, "Fjernaksess-server; behold hvis du kobler til denne PC-en eksternt."),
        ("chrome remote desktop", StartupRecommendation.Review, "Fjernaksess-tjeneste; behold hvis du bruker den."),
    ];

    private static (StartupRecommendation, string) Classify(string name, string command)
    {
        string haystack = (name + " " + command).ToLowerInvariant();

        foreach (var rule in Rules)
        {
            if (haystack.Contains(rule.Keyword))
                return (rule.Rec, rule.Reason);
        }

        return (StartupRecommendation.Unknown, "Ukjent program – vurder selv om dette trengs ved oppstart.");
    }
}
