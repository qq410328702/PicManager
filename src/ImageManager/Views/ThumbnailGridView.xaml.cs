using System.Windows.Controls;
using System.Windows.Input;
using ImageManager.ViewModels;

namespace ImageManager.Views;

/// <summary>
/// ThumbnailGridView - displays a virtualized grid of image thumbnails.
/// DataContext is bound to MainViewModel.ThumbnailGrid (ThumbnailGridViewModel).
/// Uses a WrapPanel-based ListBox with VirtualizingPanel properties for
/// smooth scrolling and self-adaptive layout.
/// (Requirements: 1.1, 1.2, 1.3, 1.4, 1.5)
/// </summary>
public partial class ThumbnailGridView : UserControl
{
    public ThumbnailGridView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Gets the ThumbnailGridViewModel from the DataContext.
    /// </summary>
    private ThumbnailGridViewModel? ViewModel => DataContext as ThumbnailGridViewModel;

    /// <summary>
    /// Handles double-click on a thumbnail item to trigger image preview.
    /// Executes the SelectImageCommand on the ViewModel with the clicked ThumbnailItem.
    /// (Requirement 2.1: click thumbnail to open preview)
    /// </summary>
    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        base.OnMouseDoubleClick(e);

        if (ViewModel != null &&
            ThumbnailListBox.SelectedItem is ThumbnailItem selectedItem)
        {
            if (ViewModel.SelectImageCommand.CanExecute(selectedItem))
            {
                ViewModel.SelectImageCommand.Execute(selectedItem);
            }
        }
    }
}
