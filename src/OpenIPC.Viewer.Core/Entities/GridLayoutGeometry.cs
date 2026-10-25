namespace OpenIPC.Viewer.Core.Entities;

// Converts the persisted grid-size preset into its visual dimensions. GridSize
// stays backward-compatible with existing databases and config files; preset 2
// is the four-camera portrait layout, while the other presets remain square.
public readonly record struct GridLayoutGeometry(int Columns, int Rows)
{
    public int Capacity => Columns * Rows;

    public static GridLayoutGeometry FromGridSize(int gridSize) =>
        gridSize == 2
            ? new GridLayoutGeometry(1, 4)
            : new GridLayoutGeometry(gridSize, gridSize);
}
