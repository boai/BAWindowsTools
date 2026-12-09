using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using BAWindowsTools.Sdk;

namespace BAWindowsTools.App.Controls;

public sealed class TreemapControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<DiskUsageNode>?> ItemsProperty =
        AvaloniaProperty.Register<TreemapControl, IReadOnlyList<DiskUsageNode>?>(nameof(Items));

    private static readonly SolidColorBrush[] Palette =
    [
        new(Color.FromRgb(0x2D, 0x6C, 0xDF)),
        new(Color.FromRgb(0x27, 0xA5, 0x7A)),
        new(Color.FromRgb(0xD9, 0x7A, 0x2B)),
        new(Color.FromRgb(0x8E, 0x5B, 0xC9)),
        new(Color.FromRgb(0xC7, 0x4A, 0x4A)),
        new(Color.FromRgb(0x2B, 0x9A, 0xB8)),
        new(Color.FromRgb(0x9A, 0x8A, 0x2B)),
        new(Color.FromRgb(0x5B, 0x7A, 0x9A))
    ];

    private IReadOnlyList<TreemapTile> _tiles = [];

    public event Action<DiskUsageNode>? NodeSelected;

    public IReadOnlyList<DiskUsageNode>? Items
    {
        get => GetValue(ItemsProperty);
        set => SetValue(ItemsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == ItemsProperty)
        {
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);

        var bounds = new Rect(Bounds.Size);
        if (bounds.Width <= 0 || bounds.Height <= 0)
        {
            return;
        }

        _tiles = TreemapLayout.Layout(
            Items ?? [],
            new LayoutRect(0, 0, bounds.Width, bounds.Height));

        var borderPen = new Pen(new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)), 1);

        for (var index = 0; index < _tiles.Count; index++)
        {
            var tile = _tiles[index];
            var rect = new Rect(tile.Rect.X, tile.Rect.Y, tile.Rect.Width, tile.Rect.Height);
            if (rect.Width <= 0 || rect.Height <= 0)
            {
                continue;
            }

            var brush = Palette[index % Palette.Length];
            context.FillRectangle(brush, rect);
            context.DrawRectangle(borderPen, rect);

            if (rect.Width > 80 && rect.Height > 26)
            {
                var text = new FormattedText(
                    tile.Node.Name,
                    CultureInfo.CurrentCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    12,
                    Brushes.White)
                {
                    MaxTextWidth = Math.Max(1, rect.Width - 8),
                    MaxTextHeight = Math.Max(1, rect.Height - 6),
                    Trimming = TextTrimming.CharacterEllipsis
                };

                context.DrawText(text, new Point(rect.X + 4, rect.Y + 3));
            }
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var position = e.GetPosition(this);
        var tile = _tiles.FirstOrDefault(candidate =>
            candidate.Rect.Contains(position.X, position.Y));

        if (tile is not null)
        {
            NodeSelected?.Invoke(tile.Node);
            e.Handled = true;
        }
    }
}
