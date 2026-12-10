using System.Globalization;

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

using BAWindowsTools.App.ViewModels;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.App.Controls;

public sealed class TreemapControl : Control
{
    public static readonly StyledProperty<IReadOnlyList<DiskUsageNode>?> ItemsProperty =
        AvaloniaProperty.Register<TreemapControl, IReadOnlyList<DiskUsageNode>?>(nameof(Items));

    private static readonly SolidColorBrush[] Palette =
    [
        new(Color.FromRgb(0x0F, 0x76, 0x6E)),
        new(Color.FromRgb(0x03, 0x69, 0xA1)),
        new(Color.FromRgb(0xB4, 0x53, 0x09)),
        new(Color.FromRgb(0x6D, 0x28, 0xD9)),
        new(Color.FromRgb(0xB9, 0x1C, 0x1C)),
        new(Color.FromRgb(0x0E, 0x74, 0x90)),
        new(Color.FromRgb(0x4D, 0x7C, 0x0F)),
        new(Color.FromRgb(0x47, 0x55, 0x69))
    ];

    private readonly Cursor _pointerCursor = new(StandardCursorType.Hand);

    private IReadOnlyList<TreemapTile> _tiles = [];
    private int _hoverIndex = -1;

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
            _hoverIndex = -1;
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

        var hoverPen = new Pen(new SolidColorBrush(Color.FromArgb(220, 255, 255, 255)), 2);

        for (var index = 0; index < _tiles.Count; index++)
        {
            var tile = _tiles[index];
            var outer = new Rect(tile.Rect.X, tile.Rect.Y, tile.Rect.Width, tile.Rect.Height);
            if (outer.Width <= 0 || outer.Height <= 0)
            {
                continue;
            }

            var rect = new Rect(
                outer.X + 1.5,
                outer.Y + 1.5,
                Math.Max(0, outer.Width - 3),
                Math.Max(0, outer.Height - 3));
            if (rect.Width <= 1 || rect.Height <= 1)
            {
                continue;
            }

            var brush = Palette[index % Palette.Length];
            context.DrawRectangle(brush, null, rect, 6, 6, default);

            if (index == _hoverIndex)
            {
                context.DrawRectangle(null, hoverPen, rect, 6, 6, default);
            }

            if (rect.Width > 84 && rect.Height > 30)
            {
                DrawTileLabel(context, rect, tile.Node);
            }
        }
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        var position = e.GetPosition(this);
        var index = FindTileIndex(position.X, position.Y);
        if (index == _hoverIndex)
        {
            return;
        }

        _hoverIndex = index;
        Cursor = index >= 0 ? _pointerCursor : Cursor.Default;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);

        if (_hoverIndex >= 0)
        {
            _hoverIndex = -1;
            Cursor = Cursor.Default;
            InvalidateVisual();
        }
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);

        var position = e.GetPosition(this);
        var index = FindTileIndex(position.X, position.Y);
        if (index < 0)
        {
            return;
        }

        NodeSelected?.Invoke(_tiles[index].Node);
        e.Handled = true;
    }

    private void DrawTileLabel(DrawingContext context, Rect rect, DiskUsageNode node)
    {
        var name = new FormattedText(
            node.Name,
            CultureInfo.CurrentCulture,
            FlowDirection.LeftToRight,
            new Typeface(FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold),
            12.5,
            Brushes.White)
        {
            MaxTextWidth = Math.Max(1, rect.Width - 14),
            MaxTextHeight = Math.Max(1, rect.Height - 8),
            Trimming = TextTrimming.CharacterEllipsis
        };
        context.DrawText(name, new Point(rect.X + 7, rect.Y + 5));

        if (rect.Height > 50)
        {
            var size = new FormattedText(
                ByteFormatter.Format(node.SizeBytes),
                CultureInfo.CurrentCulture,
                FlowDirection.LeftToRight,
                Typeface.Default,
                10.5,
                new SolidColorBrush(Color.FromArgb(190, 255, 255, 255)))
            {
                MaxTextWidth = Math.Max(1, rect.Width - 14),
                MaxTextHeight = 18,
                Trimming = TextTrimming.CharacterEllipsis
            };
            context.DrawText(size, new Point(rect.X + 7, rect.Y + 24));
        }
    }

    private int FindTileIndex(double x, double y)
    {
        for (var index = 0; index < _tiles.Count; index++)
        {
            if (_tiles[index].Rect.Contains(x, y))
            {
                return index;
            }
        }

        return -1;
    }

}
