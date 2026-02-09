using System.IO;
using System.Windows;
using ImageManager.Views;

namespace ImageManager.Services;

/// <summary>
/// Production implementation of IDialogService that shows WPF dialogs.
/// Migrated from MainWindow.xaml.cs callback-based dialog logic.
/// (Requirements: 9.1, 9.3)
/// </summary>
public class DialogService : IDialogService
{
    private readonly Window _owner;

    /// <summary>
    /// Creates a new DialogService with the specified owner window.
    /// All dialogs will be shown as children of this window.
    /// </summary>
    /// <param name="owner">The owner window for all dialogs.</param>
    public DialogService(Window owner)
    {
        _owner = owner;
    }

    /// <inheritdoc />
    public Task<ImportMode?> ShowImportModeDialogAsync()
    {
        var dialog = new ImportModeDialog { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.SelectedMode);
    }

    /// <inheritdoc />
    public Task<bool> ShowConfirmDeleteDialogAsync(string fileName)
    {
        var dialog = new ConfirmDeleteDialog(fileName) { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.Confirmed);
    }

    /// <inheritdoc />
    public void ShowImportResultDialog(ImportResult result)
    {
        var imported = result.ImportedImages.Count;
        var duplicates = result.DuplicateFiles.Count;
        var skipped = result.SkippedFiles.Count;

        // Only show feedback if there's something noteworthy
        if (duplicates == 0 && skipped == 0 && imported > 0)
            return; // All succeeded, no need to bother the user

        var lines = new List<string>();

        if (imported > 0)
            lines.Add($"成功导入 {imported} 张图片");

        if (duplicates > 0)
        {
            var names = string.Join("\n", result.DuplicateFiles.Select(Path.GetFileName));
            lines.Add($"跳过 {duplicates} 张重复图片：\n{names}");
        }

        if (skipped > 0)
        {
            var names = string.Join("\n", result.SkippedFiles.Select(Path.GetFileName));
            lines.Add($"跳过 {skipped} 个不支持的文件：\n{names}");
        }

        if (imported == 0 && duplicates > 0 && skipped == 0)
            lines.Insert(0, "所有文件均已存在，未导入新图片。");

        var message = string.Join("\n\n", lines);
        var dialog = new ImportResultDialog(message) { Owner = _owner };
        dialog.ShowDialog();
    }

    /// <inheritdoc />
    public Task<string?> ShowInputDialogAsync(string title, string prompt, string defaultValue = "")
    {
        var dialog = new FluentInputDialog(title, prompt, defaultValue) { Owner = _owner };
        dialog.ShowDialog();
        return Task.FromResult(dialog.ResultText);
    }
}
