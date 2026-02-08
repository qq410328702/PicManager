using System.IO;
using System.Windows;
using ImageManager.Helpers;
using ImageManager.Services;
using ImageManager.ViewModels;
using Wpf.Ui.Controls;

namespace ImageManager.Views;

public partial class MainWindow : FluentWindow
{
    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
    }

    private async void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel vm)
        {
            vm.AskImportMode = ShowImportModeDialogAsync;
            vm.ShowImportResult = ShowImportResultFeedback;
            vm.ImagePreview.ConfirmDeleteCallback = ConfirmDeleteAsync;
            await vm.InitializeAsync();
        }
    }

    private Task<ImportMode?> ShowImportModeDialogAsync()
    {
        var dialog = new ImportModeDialog { Owner = this };
        dialog.ShowDialog();
        return Task.FromResult(dialog.SelectedMode);
    }

    private Task<bool> ConfirmDeleteAsync(string fileName)
    {
        var dialog = new ConfirmDeleteDialog(fileName) { Owner = this };
        dialog.ShowDialog();
        return Task.FromResult(dialog.Confirmed);
    }

    private void ShowImportResultFeedback(ImportResult result)
    {
        var imported = result.ImportedImages.Count;
        var duplicates = result.DuplicateFiles.Count;
        var skipped = result.SkippedFiles.Count;

        // Only show feedback if there's something noteworthy
        if (duplicates == 0 && skipped == 0 && imported > 0)
            return; // All succeeded, no need to bother the user

        var lines = new System.Collections.Generic.List<string>();

        if (imported > 0)
            lines.Add($"成功导入 {imported} 张图片");

        if (duplicates > 0)
        {
            var names = string.Join("\n", result.DuplicateFiles.Select(System.IO.Path.GetFileName));
            lines.Add($"跳过 {duplicates} 张重复图片：\n{names}");
        }

        if (skipped > 0)
        {
            var names = string.Join("\n", result.SkippedFiles.Select(System.IO.Path.GetFileName));
            lines.Add($"跳过 {skipped} 个不支持的文件：\n{names}");
        }

        if (imported == 0 && duplicates > 0 && skipped == 0)
            lines.Insert(0, "所有文件均已存在，未导入新图片。");

        var message = string.Join("\n\n", lines);
        var dialog = new ImportResultDialog(message) { Owner = this };
        dialog.ShowDialog();
    }

    private void MainWindow_DragEnter(object sender, DragEventArgs e)
    {
        if (e.Data.GetDataPresent(DataFormats.FileDrop))
        {
            var files = e.Data.GetData(DataFormats.FileDrop) as string[];
            if (files != null && files.Any(f => File.Exists(f) && ImageFormatHelper.IsSupportedFormat(f)))
                e.Effects = DragDropEffects.Copy;
            else
                e.Effects = DragDropEffects.None;
        }
        else
        {
            e.Effects = DragDropEffects.None;
        }
        e.Handled = true;
    }

    private async void MainWindow_Drop(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(DataFormats.FileDrop))
            return;
        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
        if (files == null || files.Length == 0)
            return;
        var filePaths = files.Where(f => File.Exists(f)).ToList();
        if (filePaths.Count == 0)
            return;
        if (DataContext is MainViewModel viewModel)
            await viewModel.ImportDroppedFilesAsync(filePaths);
    }
}
