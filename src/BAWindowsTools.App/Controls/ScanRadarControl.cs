using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace BAWindowsTools.App.Controls;

/// <summary>
/// 扫描雷达动画：旋转扇区与拖尾、刻度环、节点光晕、轨道光点与中心放大镜。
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
        IsHitTestVisible = false;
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
            ? Color.FromRgb(0x3D, 0xDC, 0x7A)
            : Color.FromRgb(0x0E, 0x8A, 0x43);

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

        // 外圈缓慢旋转的刻度。
        for (var index = 0; index < 24; index++)
        {
            var tickAngle = (_angle * 0.25) + (index * 15);
            var inner = Polar(center, radius * 0.93, tickAngle);
            var outer = Polar(center, radius * 0.99, tickAngle);
            context.DrawLine(
                new Pen(new SolidColorBrush(accent, index % 2 == 0 ? 0.30 : 0.14), 1),
                inner,
                outer);
        }

        // 拖尾：在主扇区后面叠三层逐渐变淡的扇区。
        for (var layer = 3; layer >= 1; layer--)
        {
            DrawSweep(context, center, radius, _angle - (layer * 7), accent, 0.035 * layer);
        }

        DrawSweep(context, center, radius, _angle, accent, 0.15);

        // 扫描线：外层柔光 + 内层亮线。
        var lineEnd = Polar(center, radius, _angle);
        context.DrawLine(
            new Pen(new SolidColorBrush(accent, 0.22), 5),
            center,
            lineEnd);
        context.DrawLine(
            new Pen(new SolidColorBrush(accent, 0.9), 1.6),
            center,
            lineEnd);

        for (var index = 0; index < 12; index++)
        {
            var dotAngle = index * 30d;
            var distance = AngularDistance(dotAngle, _angle);
            var highlighted = distance < 70;
            var dot = Polar(center, radius * 0.78, dotAngle);

            if (highlighted)
            {
                context.DrawEllipse(
                    new SolidColorBrush(accent, 0.14),
                    null,
                    dot,
                    5.4,
                    5.4);
            }

            context.DrawEllipse(
                new SolidColorBrush(accent, highlighted ? 0.9 : 0.22),
                null,
                dot,
                highlighted ? 2.7 : 1.8,
                highlighted ? 2.7 : 1.8);
        }

        // 反向旋转的轨道光点。
        var orbit = Polar(center, radius * 0.86, -(_angle * 1.7));
        context.DrawEllipse(new SolidColorBrush(accent, 0.16), null, orbit, 5, 5);
        context.DrawEllipse(new SolidColorBrush(accent, 0.95), null, orbit, 2.2, 2.2);

        context.DrawEllipse(
            new SolidColorBrush(accent, 0.10),
            new Pen(new SolidColorBrush(accent, 0.42), 1),
            center,
            26,
            26);

        var lensCenter = new Point(center.X - 3, center.Y - 3);
        var lensPen = new Pen(new SolidColorBrush(accent, 0.95), 2.2);
        context.DrawEllipse(new SolidColorBrush(accent, 0.08), lensPen, lensCenter, 9, 9);
        context.DrawLine(
            new Pen(new SolidColorBrush(accent, 0.95), 2.6),
            new Point(lensCenter.X + 6.5, lensCenter.Y + 6.5),
            new Point(lensCenter.X + 15, lensCenter.Y + 15));
    }

    private static void DrawSweep(
        DrawingContext context,
        Point center,
        double radius,
        double startAngle,
        Color accent,
        double alpha)
    {
        const double sweep = 52;
        const int steps = 16;

        var geometry = new StreamGeometry();
        using (var stream = geometry.Open())
        {
            stream.BeginFigure(center, isFilled: true);
            for (var step = 0; step <= steps; step++)
            {
                var angle = startAngle + (sweep * step / steps);
                stream.LineTo(Polar(center, radius, angle));
            }

            stream.EndFigure(isClosed: true);
        }

        context.DrawGeometry(new SolidColorBrush(accent, alpha), null, geometry);
    }

    private void OnTick(object? sender, EventArgs e)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        if (TopLevel.GetTopLevel(this) is WindowBase window && !window.IsActive)
        {
            return;
        }

        _angle = (_angle + 4) % 360;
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
        var difference = Math.Abs(((first - second + 540) % 360) - 180);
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
