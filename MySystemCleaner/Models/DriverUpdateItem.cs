using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MySystemCleaner.Models;

public class DriverUpdateItem : INotifyPropertyChanged
{
    private bool _isSelected = true;
    private string _status = "";

    public required string Title { get; init; }
    public required string UpdateId { get; init; }
    public string? Publisher { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
