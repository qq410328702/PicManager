namespace ImageManager.Services;

/// <summary>
/// Abstraction for file dialog operations to enable testability.
/// </summary>
public interface IFileDialogService
{
    /// <summary>
    /// Shows an open file dialog and returns the selected file paths.
    /// Returns null or empty array if the user cancels.
    /// </summary>
    string[]? ShowOpenFileDialog(string title, string filter);
}
