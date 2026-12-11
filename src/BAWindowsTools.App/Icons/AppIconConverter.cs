using System.Globalization;

using Avalonia.Data.Converters;
using Avalonia.Media;

namespace BAWindowsTools.App.Icons;

/// <summary>
/// 将 ViewModel 暴露的 <see cref="AppIcon"/> 在渲染时转换为矢量几何。
/// </summary>
public sealed class AppIconConverter : IValueConverter
{
    public static readonly AppIconConverter Instance = new();

    public object? Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
        => value is AppIcon icon ? AppIcons.Get(icon) : null;

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}
