using System.Windows;
using Wpf.Ui.Controls;

namespace ImageManager.Views;

/// <summary>
/// A Fluent Design styled input dialog that supports custom title, prompt, and default value.
/// Uses wpfui's FluentWindow as the base class for consistent Fluent Design styling.
/// (Requirements: 1.1, 1.2, 1.3)
/// </summary>
public partial class FluentInputDialog : FluentWindow
{
    /// <summary>
    /// The text entered by the user when they click "确定", or null if cancelled.
    /// </summary>
    public string? ResultText { get; private set; }

    /// <summary>
    /// The title passed to the dialog constructor, stored for testability.
    /// </summary>
    public string DialogTitle { get; }

    /// <summary>
    /// The prompt text passed to the dialog constructor, stored for testability.
    /// </summary>
    public string Prompt { get; }

    /// <summary>
    /// The default value passed to the dialog constructor, stored for testability.
    /// </summary>
    public string DefaultValue { get; }

    /// <summary>
    /// Creates a new FluentInputDialog with the specified title, prompt, and default value.
    /// </summary>
    /// <param name="title">The dialog title displayed at the top.</param>
    /// <param name="prompt">The prompt text describing what input is expected.</param>
    /// <param name="defaultValue">The default value pre-filled in the input field.</param>
    public FluentInputDialog(string title, string prompt, string defaultValue = "")
    {
        DialogTitle = title;
        Prompt = prompt;
        DefaultValue = defaultValue;

        InitializeComponent();

        TitleText.Text = title;
        PromptText.Text = prompt;
        InputBox.Text = defaultValue;
    }

    private void ConfirmButton_Click(object sender, RoutedEventArgs e)
    {
        ResultText = InputBox.Text;
        Close();
    }

    private void CancelButton_Click(object sender, RoutedEventArgs e)
    {
        ResultText = null;
        Close();
    }
}
