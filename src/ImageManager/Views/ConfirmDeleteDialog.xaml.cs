using System.Windows;

namespace ImageManager.Views;

public partial class ConfirmDeleteDialog : Window
{
    public bool Confirmed { get; private set; }

    public ConfirmDeleteDialog(string title, string message, string subMessage)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        SubMessageText.Text = subMessage;
    }

    /// <summary>
    /// Convenience constructor for image deletion.
    /// </summary>
    public ConfirmDeleteDialog(string fileName)
        : this("确认删除", $"确定要删除图片 \"{fileName}\" 吗？", "此操作不可撤销，图片文件将被永久删除。")
    {
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = true;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        Confirmed = false;
        Close();
    }
}
