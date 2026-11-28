namespace WebMan.Hub;

/// <summary>Fixed 9-entry palette for the shared canvas (index 0 = empty cell, never drawn).</summary>
public static class CanvasColors
{
    public const int Size = 32;
    public static readonly string[] Hex =
    {
        "#000000", // 0 = empty
        "#000000", "#ffffff", "#d32f2f", "#f57c00", "#f9a825", "#388e3c", "#1e88e5", "#7b1fa2",
    };
}
