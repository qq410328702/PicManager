using System.Windows;
using ImageManager.Services;

namespace ImageManager.Views;

/// <summary>
/// A centered popup dialog for choosing between Copy and Move import modes.
/// </summary>
public partial class ImportModeDialog : Window
{
    /// <summary>
    /// The import mode selected by the user, or null if cancelled.
    /// </summary>
    public ImportMode? SelectedMode { get; private set; }

    public ImportModeDialog()
    {
        InitializeComponent();
    }

    private void CopyCard_Click(object sender, RoutedEventArgs e)
    {
        SelectedMode = ImportMode.Copy;
        DialogResult = true;
        Close();
    }

    private void MoveCard_Click(object sender, RoutedEventArgs e)
    {
        SelectedMode = ImportMode.Move;
        DialogResult = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        SelectedMode = null;
        DialogResult = false;
        Close();
    }
}
