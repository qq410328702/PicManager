using System.Windows;

namespace ImageManager.Views;

public partial class ImportResultDialog : Window
{
    public ImportResultDialog(string message)
    {
        InitializeComponent();
        MessageText.Text = message;
    }

    private void OkButton_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
