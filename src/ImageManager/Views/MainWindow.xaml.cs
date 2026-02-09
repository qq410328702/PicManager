using System.IO;
using System.Windows;
using ImageManager.Helpers;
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
            await vm.InitializeAsync();
        }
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
