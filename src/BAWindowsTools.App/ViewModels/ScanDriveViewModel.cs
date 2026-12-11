namespace BAWindowsTools.App.ViewModels;

public sealed class ScanDriveViewModel
{
    public ScanDriveViewModel(string name, string rootPath, string displayText)
    {
        Name = name;
        RootPath = rootPath;
        DisplayText = displayText;
    }

    public string Name { get; }

    public string RootPath { get; }

    public string DisplayText { get; }
}
