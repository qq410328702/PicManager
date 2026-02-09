namespace ImageManager.Services;

/// <summary>
/// Abstraction for dialog operations to enable testability.
/// Provides unified methods for all dialog types used in the application:
/// import mode selection, delete confirmation, import result display, and text input.
/// (Requirements: 9.1, 9.3)
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Shows the import mode selection dialog (Copy or Move).
    /// Returns the selected ImportMode, or null if the user cancels.
    /// </summary>
    Task<ImportMode?> ShowImportModeDialogAsync();

    /// <summary>
    /// Shows a confirmation dialog for deleting an image.
    /// Returns true if the user confirms deletion, false if cancelled.
    /// </summary>
    /// <param name="fileName">The name of the file to be deleted.</param>
    Task<bool> ShowConfirmDeleteDialogAsync(string fileName);

    /// <summary>
    /// Shows a dialog displaying the results of an import operation.
    /// </summary>
    /// <param name="result">The import result containing imported, skipped, and duplicate file info.</param>
    void ShowImportResultDialog(ImportResult result);

    /// <summary>
    /// Shows a Fluent-styled input dialog for text input.
    /// Returns the entered text, or null if the user cancels.
    /// </summary>
    /// <param name="title">The dialog title.</param>
    /// <param name="prompt">The prompt text displayed to the user.</param>
    /// <param name="defaultValue">The default value pre-filled in the input field.</param>
    Task<string?> ShowInputDialogAsync(string title, string prompt, string defaultValue = "");
}
