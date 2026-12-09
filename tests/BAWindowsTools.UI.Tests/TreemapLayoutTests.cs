using BAWindowsTools.App.Controls;
using BAWindowsTools.Sdk;

namespace BAWindowsTools.UI.Tests;

public sealed class TreemapLayoutTests
{
    [Fact]
    public void Areas_are_proportional_and_inside_bounds()
    {
        var nodes = new[]
        {
            Node("a", 60),
            Node("b", 30),
            Node("c", 10)
        };

        var tiles = TreemapLayout.Layout(nodes, new LayoutRect(0, 0, 100, 100));

        Assert.Equal(3, tiles.Count);
        Assert.Equal(10000, tiles.Sum(tile => tile.Rect.Width * tile.Rect.Height), 3);

        foreach (var tile in tiles)
        {
            Assert.InRange(tile.Rect.X, 0, 100);
            Assert.InRange(tile.Rect.Y, 0, 100);
            Assert.InRange(tile.Rect.Right, 0, 100);
            Assert.InRange(tile.Rect.Bottom, 0, 100);
            var expectedArea = tile.Node.SizeBytes / 100.0 * 10000;
            Assert.Equal(expectedArea, tile.Rect.Width * tile.Rect.Height, 3);
        }
    }

    [Fact]
    public void Tiles_do_not_overlap()
    {
        var nodes = new[]
        {
            Node("a", 50),
            Node("b", 25),
            Node("c", 15),
            Node("d", 10)
        };

        var tiles = TreemapLayout.Layout(nodes, new LayoutRect(0, 0, 120, 80));

        for (var i = 0; i < tiles.Count; i++)
        {
            for (var j = i + 1; j < tiles.Count; j++)
            {
                var left = tiles[i].Rect;
                var right = tiles[j].Rect;
                var overlapWidth = Math.Max(0, Math.Min(left.Right, right.Right) - Math.Max(left.X, right.X));
                var overlapHeight = Math.Max(0, Math.Min(left.Bottom, right.Bottom) - Math.Max(left.Y, right.Y));
                Assert.True(overlapWidth * overlapHeight < 0.001);
            }
        }
    }

    private static DiskUsageNode Node(string name, long size)
    {
        return new DiskUsageNode
        {
            Name = name,
            FullPath = "/" + name,
            IsDirectory = false,
            SizeBytes = size
        };
    }
}
