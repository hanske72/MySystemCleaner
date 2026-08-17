using System.Runtime.InteropServices;
using System.Text;
using MySystemCleaner.Models;

namespace MySystemCleaner.Services;

/// Wraps the Windows Update Agent COM API (wuapi.dll) to search for and install driver updates.
public class DriverUpdateService
{
    private readonly Dictionary<string, dynamic> _updateCache = new();
    private dynamic? _session;

    [DllImport("shell32.dll")]
    private static extern bool IsUserAnAdmin();

    public static bool IsRunningAsAdministrator() => IsUserAnAdmin();

    public async Task<List<DriverUpdateItem>> ScanAsync(CancellationToken token = default)
    {
        return await Task.Run(() =>
        {
            _updateCache.Clear();
            var items = new List<DriverUpdateItem>();

            _session = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.Session")!)!;
            dynamic searcher = _session.CreateUpdateSearcher();
            dynamic result = searcher.Search("IsInstalled=0 and Type='Driver' and IsHidden=0");

            int count = result.Updates.Count;
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                dynamic update = result.Updates.Item(i);
                string updateId = (string)update.Identity.UpdateID;

                _updateCache[updateId] = update;
                items.Add(new DriverUpdateItem
                {
                    Title = (string)update.Title,
                    UpdateId = updateId,
                    Publisher = TryGetDriverProvider(update)
                });
            }

            return items;
        }, token);
    }

    private static string? TryGetDriverProvider(dynamic update)
    {
        try { return (string?)update.DriverProvider; }
        catch { return null; }
    }

    public async Task<(int installed, string log)> InstallAsync(IEnumerable<string> updateIds, CancellationToken token = default)
    {
        if (!IsRunningAsAdministrator())
            throw new UnauthorizedAccessException("Installering av driveroppdateringer krever administratorrettigheter.");
        if (_session is null)
            throw new InvalidOperationException("Kjør et s\u00f8k etter driveroppdateringer f\u00f8rst.");

        return await Task.Run(() =>
        {
            dynamic session = _session!;
            dynamic collection = Activator.CreateInstance(Type.GetTypeFromProgID("Microsoft.Update.UpdateColl")!)!;
            foreach (var id in updateIds)
            {
                if (_updateCache.TryGetValue(id, out var update))
                    collection.Add(update);
            }

            var log = new StringBuilder();
            if (collection.Count == 0)
                return (0, "Ingen oppdateringer \u00e5 installere.");

            dynamic downloader = session.CreateUpdateDownloader();
            downloader.Updates = collection;
            downloader.Download();

            dynamic installer = session.CreateUpdateInstaller();
            installer.Updates = collection;
            dynamic installResult = installer.Install();

            int installed = 0;
            for (int i = 0; i < collection.Count; i++)
            {
                dynamic itemResult = installResult.GetUpdateResult(i);
                dynamic update = collection.Item(i);
                int resultCode = (int)itemResult.ResultCode;
                bool ok = resultCode is 2 or 3; // orcSucceeded / orcSucceededWithErrors
                if (ok) installed++;
                log.AppendLine($"{(string)update.Title}: {(ok ? "OK" : "Feilet")}");
            }

            if ((bool)installResult.RebootRequired)
                log.AppendLine("Omstart er n\u00f8dvendig for \u00e5 fullf\u00f8re installasjonen.");

            return (installed, log.ToString());
        }, token);
    }
}
