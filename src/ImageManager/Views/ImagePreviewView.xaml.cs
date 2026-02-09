using System.Windows.Controls;
using System.Windows.Input;
using ImageManager.ViewModels;

namespace ImageManager.Views;

/// <summary>
/// ImagePreviewView - displays full-size image preview with file metadata and tag management.
/// DataContext is bound to MainViewModel.ImagePreview (ImagePreviewViewModel).
/// (Requirements: 2.1, 2.2, 2.3, 3.3, 3.4, 5.1, 5.2)
/// </summary>
public partial class ImagePreviewView : UserControl
{
    public ImagePreviewView()
    {
        InitializeComponent();
    }

    /// <summary>
    /// Gets the ImagePreviewViewModel from the DataContext.
    /// </summary>
    private ImagePreviewViewModel? ViewModel => DataContext as ImagePreviewViewModel;

    /// <summary>
    /// Sets keyboard focus to this control when loaded so that
    /// KeyBinding for Left/Right arrow keys can be captured.
    /// (Requirements 3.3, 3.4)
    /// </summary>
    private void UserControl_Loaded(object sender, System.Windows.RoutedEventArgs e)
    {
        Focusable = true;
        Focus();
    }

    /// <summary>
    /// Handles the Enter key press in the new tag TextBox.
    /// Executes the AddTag command with the entered text and clears the input.
    /// (Requirement 5.1: add tag to image)
    /// </summary>
    private async void NewTagTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            await AddTagFromTextBoxAsync();
        }
    }

    /// <summary>
    /// Handles the Add Tag button click.
    /// Executes the AddTag command with the entered text and clears the input.
    /// (Requirement 5.1: add tag to image)
    /// </summary>
    private async void AddTagButton_Click(object sender, System.Windows.RoutedEventArgs e)
    {
        await AddTagFromTextBoxAsync();
    }

    /// <summary>
    /// Saves the file name when the TextBox loses focus.
    /// </summary>
    private async void FileName_LostFocus(object sender, System.Windows.RoutedEventArgs e)
    {
        if (ViewModel != null && ViewModel.SaveFileNameCommand.CanExecute(null))
        {
            await ViewModel.SaveFileNameCommand.ExecuteAsync(null);
        }
    }

    /// <summary>
    /// Saves the file name when Enter is pressed in the filename TextBox.
    /// </summary>
    private async void FileNameTextBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && ViewModel != null && ViewModel.SaveFileNameCommand.CanExecute(null))
        {
            await ViewModel.SaveFileNameCommand.ExecuteAsync(null);
        }
    }

    /// <summary>
    /// Extracts the tag name from the TextBox, executes the AddTag command,
    /// and clears the TextBox for the next input.
    /// </summary>
    private async Task AddTagFromTextBoxAsync()
    {
        var tagName = NewTagTextBox.Text?.Trim();
        if (string.IsNullOrWhiteSpace(tagName))
            return;

        if (ViewModel != null && ViewModel.AddTagCommand.CanExecute(tagName))
        {
            await ViewModel.AddTagCommand.ExecuteAsync(tagName);
            NewTagTextBox.Text = string.Empty;
            NewTagTextBox.Focus();
        }
    }
}
