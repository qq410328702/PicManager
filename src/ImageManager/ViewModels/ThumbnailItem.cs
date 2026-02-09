using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;

namespace ImageManager.ViewModels;

/// <summary>
/// Represents a single thumbnail item in the grid.
/// Extends ObservableObject so Thumbnail can be set asynchronously and notify the UI.
/// </summary>
/// <summary>
/// Represents a single thumbnail item in the grid.
/// Extends ObservableObject so Thumbnail can be set asynchronously and notify the UI.
/// </summary>
public partial class ThumbnailItem : ObservableObject
{
    public int ImageId { get; set; }
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public long FileSize { get; set; }
    public DateTime ImportedAt { get; set; }

    [ObservableProperty]
    private BitmapImage? thumbnail;

    [ObservableProperty]
    private bool isSelected;
}

