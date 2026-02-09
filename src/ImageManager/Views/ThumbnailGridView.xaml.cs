using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ImageManager.ViewModels;

namespace ImageManager.Views;

/// <summary>
/// ThumbnailGridView - displays a virtualized grid of image thumbnails.
/// DataContext is bound to MainViewModel.ThumbnailGrid (ThumbnailGridViewModel).
/// Uses a WrapPanel-based ListBox with VirtualizingPanel properties for
/// smooth scrolling and self-adaptive layout.
/// Supports multi-select via Ctrl+Click (toggle) and Shift+Click (range).
/// (Requirements: 1.1, 1.2, 1.3, 1.4, 1.5, 11.1)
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
    /// Handles mouse clicks on thumbnail items.
    /// - Ctrl+Click: toggle selection of individual item (Requirement 11.1)
    /// - Shift+Click: select range from last selected to clicked item (Requirement 11.1)
    /// - Regular double-click: open preview (existing SelectImage behavior)
    /// </summary>
    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);

        if (ViewModel == null) return;

        // Find the ListBoxItem that was clicked
        var clickedElement = e.OriginalSource as DependencyObject;
        var listBoxItem = FindParent<ListBoxItem>(clickedElement);
        if (listBoxItem == null) return;

        var thumbnailItem = listBoxItem.DataContext as ThumbnailItem;
        if (thumbnailItem == null) return;

        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control))
        {
            // Ctrl+Click: toggle individual selection
            if (ViewModel.ToggleSelectionCommand.CanExecute(thumbnailItem))
            {
                ViewModel.ToggleSelectionCommand.Execute(thumbnailItem);
            }
            e.Handled = true;
        }
        else if (Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            // Shift+Click: range selection
            if (ViewModel.SelectRangeCommand.CanExecute(thumbnailItem))
            {
                ViewModel.SelectRangeCommand.Execute(thumbnailItem);
            }
            e.Handled = true;
        }
    }

    /// <summary>
    /// Handles right-click on a thumbnail item to ensure proper selection for context menu.
    /// - If the right-clicked item is already selected (part of multi-selection), keep current selection
    ///   so the context menu operates on all selected items (Requirement 13.5).
    /// - If the right-clicked item is NOT selected, clear selection and select only that item
    ///   so the context menu operates on just that single item (Requirements 13.1-13.4).
    /// </summary>
    protected override void OnPreviewMouseRightButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseRightButtonDown(e);

        if (ViewModel == null) return;

        // Find the ListBoxItem that was right-clicked
        var clickedElement = e.OriginalSource as DependencyObject;
        var listBoxItem = FindParent<ListBoxItem>(clickedElement);
        if (listBoxItem == null) return;

        var thumbnailItem = listBoxItem.DataContext as ThumbnailItem;
        if (thumbnailItem == null) return;

        // If the right-clicked item is not already selected, make it the sole selection
        if (!thumbnailItem.IsSelected)
        {
            if (ViewModel.ClearSelectionCommand.CanExecute(null))
            {
                ViewModel.ClearSelectionCommand.Execute(null);
            }
            if (ViewModel.ToggleSelectionCommand.CanExecute(thumbnailItem))
            {
                ViewModel.ToggleSelectionCommand.Execute(thumbnailItem);
            }
        }
        // If the item IS already selected, keep the current multi-selection intact
    }

    /// <summary>
    /// Handles double-click on a thumbnail item to trigger image preview.
    /// Only opens preview when no modifier keys are held (regular double-click).
    /// Executes the SelectImageCommand on the ViewModel with the clicked ThumbnailItem.
    /// (Requirement 2.1: click thumbnail to open preview)
    /// </summary>
    protected override void OnMouseDoubleClick(MouseButtonEventArgs e)
    {
        base.OnMouseDoubleClick(e);

        // Don't open preview if modifier keys are held (user is multi-selecting)
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) ||
            Keyboard.Modifiers.HasFlag(ModifierKeys.Shift))
        {
            return;
        }

        if (ViewModel != null &&
            ThumbnailListBox.SelectedItem is ThumbnailItem selectedItem)
        {
            if (ViewModel.SelectImageCommand.CanExecute(selectedItem))
            {
                ViewModel.SelectImageCommand.Execute(selectedItem);
            }
        }
    }

    /// <summary>
    /// Walks up the visual tree to find a parent of the specified type.
    /// </summary>
    private static T? FindParent<T>(DependencyObject? child) where T : DependencyObject
    {
        while (child != null)
        {
            if (child is T parent)
                return parent;
            child = System.Windows.Media.VisualTreeHelper.GetParent(child);
        }
        return null;
    }
}
