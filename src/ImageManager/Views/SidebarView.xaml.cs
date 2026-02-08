using System.Windows;
using System.Windows.Controls;
using ImageManager.Models;
using ImageManager.ViewModels;

namespace ImageManager.Views;

/// <summary>
/// SidebarView - contains the category folder list and tag list.
/// DataContext is bound to MainViewModel.Sidebar (SidebarViewModel).
/// (Requirements: 4.1, 4.2, 4.3, 4.4, 4.6, 5.3, 5.4, 8.2)
/// </summary>
public partial class SidebarView : UserControl
{
    public SidebarView()
    {
        InitializeComponent();
        CategoryListBox.Loaded += (_, _) => AttachCategoryContextMenus();
        CategoryListBox.ItemContainerGenerator.StatusChanged += (_, _) => AttachCategoryContextMenus();
    }

    /// <summary>
    /// Attaches context menus to category ListBoxItems programmatically
    /// to avoid WPF UI's XAML component connector casting MenuItem to Button.
    /// </summary>
    private void AttachCategoryContextMenus()
    {
        foreach (var item in CategoryListBox.Items)
        {
            if (CategoryListBox.ItemContainerGenerator.ContainerFromItem(item) is ListBoxItem container
                && container.ContextMenu == null)
            {
                var menu = new ContextMenu();

                var newItem = new MenuItem { Header = "➕ 新建分类" };
                newItem.Click += NewCategory_Click;
                menu.Items.Add(newItem);

                menu.Items.Add(new Separator());

                var renameItem = new MenuItem { Header = "✏️ 重命名" };
                renameItem.Click += RenameCategory_Click;
                menu.Items.Add(renameItem);

                var deleteItem = new MenuItem { Header = "🗑️ 删除" };
                deleteItem.Click += DeleteCategory_Click;
                menu.Items.Add(deleteItem);

                container.ContextMenu = menu;
            }
        }
    }

    /// <summary>
    /// Gets the SidebarViewModel from the DataContext.
    /// </summary>
    private SidebarViewModel? ViewModel => DataContext as SidebarViewModel;

    /// <summary>
    /// Handles the "全部图片" click. Sets SelectedCategory to null so that
    /// all images are displayed in the thumbnail grid (Requirement 4.6).
    /// Also clears the category ListBox selection to provide visual feedback.
    /// </summary>
    private void AllImages_Click(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.SelectedCategory = null;
            CategoryListBox.SelectedItem = null;
            AllImagesItem.IsSelected = true;
        }
    }

    /// <summary>
    /// When a category is selected in the ListBox, deselect the "全部图片" item
    /// to provide clear visual feedback about the current selection state.
    /// </summary>
    private void CategoryListBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CategoryListBox.SelectedItem != null)
        {
            AllImagesItem.IsSelected = false;
        }
    }

    /// <summary>
    /// Handles the "新建分类" context menu click. Executes the AddCategory command (Requirement 4.1).
    /// </summary>
    private async void NewCategory_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null && ViewModel.AddCategoryCommand.CanExecute(null))
        {
            await ViewModel.AddCategoryCommand.ExecuteAsync(null);
        }
    }

    /// <summary>
    /// Handles the "重命名" context menu click on a category item.
    /// Shows a simple input dialog for the new name and executes the RenameCategory command (Requirement 4.2).
    /// </summary>
    private async void RenameCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem &&
            menuItem.DataContext is Category category &&
            ViewModel != null)
        {
            var newName = ShowInputDialog("重命名分类", "请输入新的分类名称：", category.Name);
            if (newName != null && !string.IsNullOrWhiteSpace(newName))
            {
                category.Name = newName.Trim();
                if (ViewModel.RenameCategoryCommand.CanExecute(category))
                {
                    await ViewModel.RenameCategoryCommand.ExecuteAsync(category);
                }
            }
        }
    }

    /// <summary>
    /// Handles the "删除" context menu click on a category item.
    /// Confirms deletion and executes the DeleteCategory command (Requirement 4.3).
    /// </summary>
    private async void DeleteCategory_Click(object sender, RoutedEventArgs e)
    {
        if (sender is MenuItem menuItem &&
            menuItem.DataContext is Category category &&
            ViewModel != null)
        {
            var dialog = new ConfirmDeleteDialog(
                "删除分类",
                $"确定要删除分类 \"{category.Name}\" 吗？",
                "分类下的图片不会被删除。")
            {
                Owner = Window.GetWindow(this)
            };
            dialog.ShowDialog();

            if (dialog.Confirmed)
            {
                if (ViewModel.DeleteCategoryCommand.CanExecute(category))
                {
                    await ViewModel.DeleteCategoryCommand.ExecuteAsync(category);
                }
            }
        }
    }

    /// <summary>
    /// Handles the clear tag filter button click.
    /// Sets SelectedTag to null to remove tag filtering (Requirement 5.3).
    /// </summary>
    private void ClearTagFilter_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel != null)
        {
            ViewModel.SelectedTag = null;
            TagListBox.SelectedItem = null;
        }
    }

    /// <summary>
    /// Shows a simple input dialog window with a TextBox for user input.
    /// Returns the entered text, or null if the user cancelled.
    /// </summary>
    private static string? ShowInputDialog(string title, string prompt, string defaultValue)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 350,
            Height = 160,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            ResizeMode = ResizeMode.NoResize,
            Owner = Application.Current.MainWindow
        };

        var panel = new StackPanel { Margin = new Thickness(16) };

        var label = new TextBlock
        {
            Text = prompt,
            Margin = new Thickness(0, 0, 0, 8)
        };
        panel.Children.Add(label);

        var textBox = new TextBox
        {
            Text = defaultValue,
            Padding = new Thickness(6, 4, 6, 4)
        };
        textBox.SelectAll();
        panel.Children.Add(textBox);

        var buttonPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 12, 0, 0)
        };

        string? result = null;

        var okButton = new Button
        {
            Content = "确定",
            Width = 75,
            IsDefault = true,
            Margin = new Thickness(0, 0, 8, 0)
        };
        okButton.Click += (s, e) =>
        {
            result = textBox.Text;
            dialog.DialogResult = true;
        };
        buttonPanel.Children.Add(okButton);

        var cancelButton = new Button
        {
            Content = "取消",
            Width = 75,
            IsCancel = true
        };
        buttonPanel.Children.Add(cancelButton);

        panel.Children.Add(buttonPanel);
        dialog.Content = panel;

        textBox.Focus();

        return dialog.ShowDialog() == true ? result : null;
    }
}
