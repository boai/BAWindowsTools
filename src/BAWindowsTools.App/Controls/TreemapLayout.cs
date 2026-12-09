using BAWindowsTools.Sdk;

namespace BAWindowsTools.App.Controls;

public readonly record struct LayoutRect(double X, double Y, double Width, double Height)
{
    public double Right => X + Width;

    public double Bottom => Y + Height;

    public bool Contains(double x, double y)
        => x >= X && x <= Right && y >= Y && y <= Bottom;
}

public sealed record TreemapTile(DiskUsageNode Node, LayoutRect Rect);

public static class TreemapLayout
{
    public static IReadOnlyList<TreemapTile> Layout(
        IReadOnlyList<DiskUsageNode> nodes,
        LayoutRect bounds)
    {
        var items = nodes
            .Where(node => node.SizeBytes > 0)
            .OrderByDescending(node => node.SizeBytes)
            .ThenBy(node => node.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var tiles = new List<TreemapTile>();
        if (items.Count == 0 || bounds.Width <= 0 || bounds.Height <= 0)
        {
            return tiles;
        }

        LayoutRange(items, 0, items.Count, bounds, tiles);
        return tiles;
    }

    private static void LayoutRange(
        IReadOnlyList<DiskUsageNode> items,
        int start,
        int count,
        LayoutRect rect,
        List<TreemapTile> tiles)
    {
        if (count == 1)
        {
            tiles.Add(new TreemapTile(items[start], rect));
            return;
        }

        var total = 0L;
        for (var i = start; i < start + count; i++)
        {
            total += items[i].SizeBytes;
        }

        var accumulated = 0L;
        var split = start + 1;
        for (var i = start; i < start + count - 1; i++)
        {
            accumulated += items[i].SizeBytes;
            split = i + 1;
            if (accumulated >= total / 2.0)
            {
                break;
            }
        }

        if (split <= start)
        {
            split = start + 1;
        }
        else if (split >= start + count)
        {
            split = start + count - 1;
        }

        var leftSize = 0L;
        for (var i = start; i < split; i++)
        {
            leftSize += items[i].SizeBytes;
        }

        var ratio = total == 0
            ? (double)(split - start) / count
            : (double)leftSize / total;

        if (rect.Width >= rect.Height)
        {
            var leftWidth = rect.Width * ratio;
            LayoutRange(
                items,
                start,
                split - start,
                new LayoutRect(rect.X, rect.Y, leftWidth, rect.Height),
                tiles);
            LayoutRange(
                items,
                split,
                start + count - split,
                new LayoutRect(rect.X + leftWidth, rect.Y, rect.Width - leftWidth, rect.Height),
                tiles);
        }
        else
        {
            var topHeight = rect.Height * ratio;
            LayoutRange(
                items,
                start,
                split - start,
                new LayoutRect(rect.X, rect.Y, rect.Width, topHeight),
                tiles);
            LayoutRange(
                items,
                split,
                start + count - split,
                new LayoutRect(rect.X, rect.Y + topHeight, rect.Width, rect.Height - topHeight),
                tiles);
        }
    }
}
