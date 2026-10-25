using OpenIPC.Viewer.Core.Entities;

namespace OpenIPC.Viewer.Core.Tests.Entities;

public sealed class GridLayoutGeometryTests
{
    [Theory]
    [InlineData(1, 1, 1, 1)]
    [InlineData(2, 1, 4, 4)]
    [InlineData(3, 3, 3, 9)]
    [InlineData(4, 4, 4, 16)]
    [InlineData(5, 5, 5, 25)]
    public void FromGridSize_MapsPersistedPresetToVisualGeometry(
        int gridSize, int columns, int rows, int capacity)
    {
        var geometry = GridLayoutGeometry.FromGridSize(gridSize);

        Assert.Equal(columns, geometry.Columns);
        Assert.Equal(rows, geometry.Rows);
        Assert.Equal(capacity, geometry.Capacity);
    }
}
