using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace BAWindowsTools.App.Controls;

/// <summary>
/// 文件扫描雷达动画：旋转扫描扇区、脉冲节点与中心放大镜。
/// </summary>
public sealed class ScanRadarControl : Control
{
    public static readonly StyledProperty<bool> IsActiveProperty =
        AvaloniaProperty.Register<ScanRadarControl, bool>(nameof(IsActive), defaultValue: true);

    private static readonly TimeSpan TickInterval = TimeSpan.FromMilliseconds(33);

    private readonly DispatcherTimer _timer = new() { Interval = TickInterval };

    private double _angle;
    private bool _attached;

    public ScanRadarControl()
    {
        _timer.Tick += OnTick;
    }

    static ScanRadarControl()
    {
        AffectsRender<ScanRadarControl>(IsActiveProperty);
    }

    public bool IsActive
    {
        get => GetValue(IsActiveProperty);
        set => SetValue(IsActiveProperty, value);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _attached = true;
        UpdateTimer();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _attached = false;
        _timer.Stop();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsActiveProperty)
        {
            UpdateTimer();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var size = Bounds.Size;
        if (size.Width < 40 || size.Height < 40)
        {
            return;
        }

        var center = new Point(size.Width / 2, size.Height / 2);
        var radius = Math.Max(12, (Math.Min(size.Width, size.Height) / 2) - 10);
        var dark = ActualThemeVariant == ThemeVariant.Dark;
        var accent = dark
            ? Color.FromRgb(0x2D, 0xD4, 0xBF)
            : Color.FromRgb(0x0F, 0x76, 0x6E);

        context.DrawEllipse(new SolidColorBrush(accent, 0.06), null, center, radius, radius);

        for (var ring = 1; ring <= 3; ring++)
        {
            var ringRadius = radius * ring / 3;
            context.DrawEllipse(
                null,
                new Pen(new SolidColorBrush(accent, ring == 3 ? 0.30 : 0.16), 1),
                center,
                ringRadius,
                ringRadius);
        }

        for (var index = 0; index < 12; index++)
        {
            var dotAngle = index * 30d;
            var distance = AngularDistance(dotAngle, _angle);
            var alpha = distance < 70 ? 0.75 : 0.22;
            var dot = Polar(center, radius * 0.78, dotAngle);
            context.DrawEllipse(
                new SolidColorBrush(accent, alpha),
                null,
                dot,
                distance < 70 ? 2.6 : 1.8,
                distance < 70 ? 2.6 : 1.8);
        }

        const double sweep = 52;
        var geometry = new StreamGeometry();
        using (var stream = geometry.Open())
        {
            stream.BeginFigure(center, isFilled: true);
            const int steps = 20;
            for (var step = 0; step <= steps; step++)
            {
                var angle = _angle + (sweep * step / steps);
                stream.LineTo(Polar(center, radius, angle));
            }

            stream.EndFigure(isClosed: true);
        }

        context.DrawGeometry(new SolidColorBrush(accent, 0.10), null, geometry);
        context.DrawLine(
            new Pen(new SolidColorBrush(accent, 0.75), 1.5),
            center,
            Polar(center, radius, _angle));

        context.DrawEllipse(
            new SolidColorBrush(accent, 0.12),
            new Pen(new SolidColorBrush(accent, 0.42), 1),
            center,
            26,
            26);

        var lensCenter = new Point(center.X - 3, center.Y - 3);
        var lensPen = new Pen(new SolidColorBrush(accent, 0.95), 2.2);
        context.DrawEllipse(null, lensPen, lensCenter, 9, 9);
        context.DrawLine(
            new Pen(new SolidColorBrush(accent, 0.95), 2.6),
            new Point(lensCenter.X + 6.5, lensCenter.Y + 6.5),
            new Point(lensCenter.X + 15, lensCenter.Y + 15));
    }

    private void OnTick(object? sender, EventArgs e)
    {
        _angle = (_angle + 5) % 360;
        InvalidateVisual();
    }

    private void UpdateTimer()
    {
        if (_attached && IsActive)
        {
            _timer.Start();
        }
        else
        {
            _timer.Stop();
        }
    }

    private static double AngularDistance(double first, double second)
    {
        var difference = Math.Abs((first - second + 540) % 360 - 180);
        return difference;
    }

    private static Point Polar(Point center, double radius, double degrees)
    {
        var radians = degrees * Math.PI / 180;
        return new Point(
            center.X + (Math.Cos(radians) * radius),
            center.Y + (Math.Sin(radians) * radius));
    }
}
