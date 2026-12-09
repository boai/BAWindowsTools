using Avalonia.Controls;

using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.App.Views;

public partial class DiskView : UserControl
{
    public DiskView()
    {
        InitializeComponent();
    }

    private void OnTreemapNodeSelected(DiskUsageNode node)
    {
        if (DataContext is DiskPageViewModel viewModel)
        {
            _ = viewModel.OpenNodeAsync(node);
        }
    }
}
