using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MySystemCleaner.Models;

public enum StartupRecommendation { Keep, SafeToDisable, Review, Unknown }

public class StartupItem : INotifyPropertyChanged
{
    private bool _isSelected;
    private bool _isEnabled;
    private string _status = "";

    public required string Name { get; init; }
    public required string Command { get; init; }
    public required string Scope { get; init; }
    public required StartupRecommendation Recommendation { get; init; }
    public required string RecommendationReason { get; init; }

    // Identifies where this entry's on/off state is stored in the registry.
    public required string RegistryHive { get; init; } // "HKCU" or "HKLM"
    public required string ApprovedSubKeyName { get; init; } // "Run", "Run32" or "StartupFolder"
    public required string ValueName { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public bool IsEnabled
    {
        get => _isEnabled;
        set { _isEnabled = value; OnPropertyChanged(); OnPropertyChanged(nameof(StatusDisplay)); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public string StatusDisplay => IsEnabled ? "Aktivert" : "Deaktivert";

    public string RecommendationDisplay => Recommendation switch
    {
        StartupRecommendation.SafeToDisable => "Trygt å slå av",
        StartupRecommendation.Review => "Vurder selv",
        StartupRecommendation.Keep => "Anbefales beholdt",
        _ => "Ukjent"
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
