using Avalonia.Controls;

namespace BAWindowsTools.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Opacity = 0;
        Opened += OnOpened;
    }

    private void OnOpened(object? sender, System.EventArgs e)
    {
        Opened -= OnOpened;
        Opacity = 1;
    }
}
