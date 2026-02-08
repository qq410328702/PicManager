using Microsoft.Win32;

namespace ImageManager.Services;

/// <summary>
/// Production implementation of IFileDialogService using WPF OpenFileDialog.
/// </summary>
public class FileDialogService : IFileDialogService
{
    public string[]? ShowOpenFileDialog(string title, string filter)
    {
        var dialog = new OpenFileDialog
        {
            Title = title,
            Filter = filter,
            Multiselect = true
        };

        if (dialog.ShowDialog() == true)
        {
            return dialog.FileNames;
        }

        return null;
    }
}
