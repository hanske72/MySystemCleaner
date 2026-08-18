using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using MySystemCleaner.Models;
using MySystemCleaner.Services;

namespace MySystemCleaner;

public partial class MainWindow : Window
{
    private readonly CleanupService _cleanupService = new();
    private readonly AppUpdateService _appUpdateService = new();
    private readonly DriverUpdateService _driverUpdateService = new();
    private readonly StartupManagerService _startupService = new();

    public ObservableCollection<CleanupCategory> CleanupCategories { get; } = [];
    public ObservableCollection<AppUpdateItem> AppUpdates { get; } = [];
    public ObservableCollection<DriverUpdateItem> DriverUpdates { get; } = [];
    public ObservableCollection<StartupItem> StartupItems { get; } = [];

    public MainWindow()
    {
        InitializeComponent();
        DataContext = this;

        foreach (var category in _cleanupService.GetCategories())
            CleanupCategories.Add(category);

        UpdateAdminBanner();
    }

    private void UpdateAdminBanner()
    {
        bool isAdmin = DriverUpdateService.IsRunningAsAdministrator();
        AdminBanner.Visibility = isAdmin ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Log(string message) => LogBox.AppendText(message.TrimEnd() + Environment.NewLine);

    private void SetBusy(bool busy)
    {
        Progress.IsIndeterminate = busy;
        ScanCleanupButton.IsEnabled = !busy;
        CleanButton.IsEnabled = !busy;
        ScanAppUpdatesButton.IsEnabled = !busy;
        InstallAppUpdatesButton.IsEnabled = !busy;
        ScanDriverUpdatesButton.IsEnabled = !busy;
        InstallDriverUpdatesButton.IsEnabled = !busy;
        ScanStartupButton.IsEnabled = !busy;
        DisableStartupButton.IsEnabled = !busy;
        EnableStartupButton.IsEnabled = !busy;
        RestartAsAdminButton.IsEnabled = !busy;
    }

    private void RestartAsAdminButton_Click(object sender, RoutedEventArgs e)
    {
        string? exePath = Environment.ProcessPath;
        if (string.IsNullOrEmpty(exePath))
            return;

        try
        {
            Process.Start(new ProcessStartInfo(exePath) { UseShellExecute = true, Verb = "runas" });
            Application.Current.Shutdown();
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // User cancelled the UAC prompt.
        }
    }

    // --- Cleanup tab ---

    private async void ScanCleanupButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        Log("Søker etter filer å rydde...");
        try
        {
            await _cleanupService.ScanAsync(CleanupCategories);
            long total = CleanupCategories.Sum(c => c.SizeBytes);
            CleanupTotalText.Text = $"Total: {CleanupCategory.FormatSize(total)}";
            Log("Søk fullført.");
        }
        catch (Exception ex)
        {
            Log($"Feil under søk: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void CleanButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        Log("Rydder valgte kategorier...");
        try
        {
            var (files, bytes) = await _cleanupService.CleanAsync(CleanupCategories);
            long total = CleanupCategories.Sum(c => c.SizeBytes);
            CleanupTotalText.Text = $"Total: {CleanupCategory.FormatSize(total)}";
            Log($"Ferdig. Slettet {files} filer, frigjorde {CleanupCategory.FormatSize(bytes)}.");
        }
        catch (Exception ex)
        {
            Log($"Feil under rydding: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    // --- Program updates tab ---

    private async void ScanAppUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        Log("Søker etter programoppdateringer via winget...");
        try
        {
            AppUpdates.Clear();
            var updates = await _appUpdateService.ScanAsync();
            foreach (var update in updates)
                AppUpdates.Add(update);
            Log($"Fant {updates.Count} tilgjengelige oppdateringer.");
        }
        catch (Exception ex)
        {
            Log($"Feil under søk: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void InstallAppUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = AppUpdates.Where(u => u.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        SetBusy(true);
        try
        {
            foreach (var update in selected)
            {
                update.Status = "Oppdaterer...";
                Log($"Oppdaterer {update.Name}...");
                bool ok = await _appUpdateService.UpgradeAsync(update, Log);
                update.Status = ok ? "Oppdatert" : "Feilet";
            }
        }
        catch (Exception ex)
        {
            Log($"Feil under oppdatering: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    // --- Driver updates tab ---

    private async void ScanDriverUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        Log("Søker etter driveroppdateringer via Windows Update...");
        try
        {
            DriverUpdates.Clear();
            var updates = await _driverUpdateService.ScanAsync();
            foreach (var update in updates)
                DriverUpdates.Add(update);
            Log($"Fant {updates.Count} driveroppdateringer.");
        }
        catch (Exception ex)
        {
            Log($"Feil under søk: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void InstallDriverUpdatesButton_Click(object sender, RoutedEventArgs e)
    {
        var selected = DriverUpdates.Where(u => u.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        if (!DriverUpdateService.IsRunningAsAdministrator())
        {
            Log("Installering av drivere krever administratorrettigheter. Klikk \"Start på nytt som administrator\".");
            return;
        }

        SetBusy(true);
        Log("Installerer valgte driveroppdateringer...");
        try
        {
            foreach (var update in selected)
                update.Status = "Installerer...";

            var (installed, log) = await _driverUpdateService.InstallAsync(selected.Select(u => u.UpdateId));
            Log(log);
            Log($"Installerte {installed} av {selected.Count} driveroppdateringer.");

            foreach (var update in selected)
                update.Status = "Ferdig";
        }
        catch (Exception ex)
        {
            Log($"Feil under installasjon: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    // --- Startup tab ---

    private async void ScanStartupButton_Click(object sender, RoutedEventArgs e)
    {
        SetBusy(true);
        Log("Søker etter oppstartsprogrammer...");
        try
        {
            StartupItems.Clear();
            var items = await _startupService.ScanAsync();
            foreach (var item in items)
                StartupItems.Add(item);
            Log($"Fant {items.Count} oppstartsprogrammer.");
        }
        catch (Exception ex)
        {
            Log($"Feil under søk: {ex.Message}");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void DisableStartupButton_Click(object sender, RoutedEventArgs e) => await ToggleSelectedStartupItems(false);

    private async void EnableStartupButton_Click(object sender, RoutedEventArgs e) => await ToggleSelectedStartupItems(true);

    private async Task ToggleSelectedStartupItems(bool enable)
    {
        var selected = StartupItems.Where(i => i.IsSelected).ToList();
        if (selected.Count == 0)
            return;

        SetBusy(true);
        try
        {
            foreach (var item in selected)
            {
                try
                {
                    await _startupService.SetEnabledAsync(item, enable);
                    item.IsEnabled = enable;
                    item.Status = enable ? "Aktivert" : "Deaktivert";
                }
                catch (UnauthorizedAccessException)
                {
                    item.Status = "Krever admin";
                    Log($"{item.Name}: krever administratorrettigheter for å endre (omfang: {item.Scope}).");
                }
                catch (Exception ex)
                {
                    item.Status = "Feilet";
                    Log($"{item.Name}: {ex.Message}");
                }
            }
            Log(enable ? $"Slo på {selected.Count} oppstartsprogram(mer)." : $"Slo av {selected.Count} oppstartsprogram(mer).");
        }
        finally
        {
            SetBusy(false);
        }
    }
}