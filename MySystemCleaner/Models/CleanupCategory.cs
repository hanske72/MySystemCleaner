using System.ComponentModel;
using System.Runtime.CompilerServices;

namespace MySystemCleaner.Models;

public class CleanupCategory : INotifyPropertyChanged
{
    private bool _isSelected = true;
    private long _sizeBytes;
    private string _status = "";

    public required string Name { get; init; }
    public required string Description { get; init; }
    public required string[] Paths { get; init; }

    // Recycle Bin has no file-system path and is cleaned via a shell API instead.
    public bool IsRecycleBin { get; init; }

    public bool IsSelected
    {
        get => _isSelected;
        set { _isSelected = value; OnPropertyChanged(); }
    }

    public long SizeBytes
    {
        get => _sizeBytes;
        set { _sizeBytes = value; OnPropertyChanged(); OnPropertyChanged(nameof(SizeDisplay)); }
    }

    public string Status
    {
        get => _status;
        set { _status = value; OnPropertyChanged(); }
    }

    public string SizeDisplay => FormatSize(SizeBytes);

    public static string FormatSize(long bytes)
    {
        string[] units = ["B", "KB", "MB", "GB", "TB"];
        double size = bytes;
        int unit = 0;
        while (size >= 1024 && unit < units.Length - 1)
        {
            size /= 1024;
            unit++;
        }
        return $"{size:0.##} {units[unit]}";
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
