using System.Diagnostics;
using MySystemCleaner.Models;

namespace MySystemCleaner.Services;

public class AppUpdateService
{
    public async Task<List<AppUpdateItem>> ScanAsync(CancellationToken token = default)
    {
        string output = await RunWingetAsync("upgrade --accept-source-agreements", token);
        return ParseUpgradeTable(output);
    }

    public async Task<bool> UpgradeAsync(AppUpdateItem item, Action<string> log, CancellationToken token = default)
    {
        string args = $"upgrade --id \"{item.Id}\" --exact --silent --accept-package-agreements --accept-source-agreements";
        string output = await RunWingetAsync(args, token);
        log(output.Trim());
        return output.Contains("Successfully installed", StringComparison.OrdinalIgnoreCase);
    }

    private static async Task<string> RunWingetAsync(string arguments, CancellationToken token)
    {
        var psi = new ProcessStartInfo("winget", arguments)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        using var process = Process.Start(psi) ?? throw new InvalidOperationException("Kunne ikke starte winget.");
        string stdout = await process.StandardOutput.ReadToEndAsync(token);
        string stderr = await process.StandardError.ReadToEndAsync(token);
        await process.WaitForExitAsync(token);
        return string.IsNullOrWhiteSpace(stdout) ? stderr : stdout;
    }

    private static List<AppUpdateItem> ParseUpgradeTable(string output)
    {
        var items = new List<AppUpdateItem>();
        var lines = output.Replace("\r\n", "\n").Split('\n');

        int headerIndex = Array.FindIndex(lines, l =>
            l.Contains("Name", StringComparison.Ordinal) &&
            l.Contains("Id", StringComparison.Ordinal) &&
            l.Contains("Version", StringComparison.Ordinal));

        if (headerIndex < 0 || headerIndex + 2 >= lines.Length)
            return items;

        string header = lines[headerIndex];
        int nameCol = header.IndexOf("Name", StringComparison.Ordinal);
        int idCol = header.IndexOf("Id", StringComparison.Ordinal);
        int versionCol = header.IndexOf("Version", StringComparison.Ordinal);
        int availableCol = header.IndexOf("Available", StringComparison.Ordinal);
        int sourceCol = header.IndexOf("Source", StringComparison.Ordinal);

        for (int i = headerIndex + 2; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("No installed package", StringComparison.OrdinalIgnoreCase))
                break;

            string Slice(int start, int end) =>
                start >= line.Length ? "" : line[start..Math.Min(end, line.Length)].Trim();

            string name = Slice(nameCol, idCol);
            string id = Slice(idCol, versionCol);
            string version = Slice(versionCol, availableCol);
            string available = sourceCol > 0 ? Slice(availableCol, sourceCol) : Slice(availableCol, line.Length);
            string source = sourceCol > 0 ? Slice(sourceCol, line.Length) : "";

            if (string.IsNullOrWhiteSpace(id))
                continue;

            items.Add(new AppUpdateItem
            {
                Name = name,
                Id = id,
                CurrentVersion = version,
                AvailableVersion = available,
                Source = source
            });
        }

        return items;
    }
}
