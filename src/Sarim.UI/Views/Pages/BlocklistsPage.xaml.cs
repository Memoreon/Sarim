using System.Windows;
using System.Windows.Controls;
using Sarim.UI.ViewModels;

namespace Sarim.UI.Views.Pages;

public partial class BlocklistsPage : Page
{
    /// <summary>Below this window width the groups pane narrows and Rename / Delete become icon-only.</summary>
    private const double CompactWindowWidth = 1050;
    private bool? _compact;

    public BlocklistsPage(BlocklistsViewModel viewModel)
    {
        DataContext = viewModel;
        InitializeComponent();
        SizeChanged += (_, _) => UpdateDensity();
        Loaded += (_, _) => UpdateDensity();
    }

    private void UpdateDensity()
    {
        var width = Window.GetWindow(this)?.ActualWidth ?? ActualWidth;
        var compact = width > 0 && width < CompactWindowWidth;
        if (_compact == compact) return;
        _compact = compact;

        GroupsColumn.MaxWidth = compact ? 220 : 300;
        foreach (var (button, key, minWidth) in new[] { (RenameButton, "Common.Rename", 96.0), (DeleteButton, "Common.Delete", 88.0) })
        {
            if (compact)
            {
                button.Content = null; // icon only; the tooltip and automation name keep the label
                button.MinWidth = 0;
            }
            else
            {
                button.SetResourceReference(ContentProperty, key);
                button.MinWidth = minWidth;
            }
        }
    }
}
