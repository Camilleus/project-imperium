using Godot;

namespace Imperium.Client;

/// <summary>Provisional "grand historical diorama" palette: muted pigments, parchment, dark wood. Presentation only.</summary>
public static class Palette
{
    public static readonly Color Table = new(0.13f, 0.10f, 0.08f);
    public static readonly Color Sea = new(0.27f, 0.39f, 0.30f);
    public static readonly Color SeaShallow = new(0.36f, 0.50f, 0.36f);
    public static readonly Color Parchment = new(0.93f, 0.87f, 0.73f);
    public static readonly Color Ink = new(0.20f, 0.14f, 0.09f);
    public static readonly Color Gold = new(0.97f, 0.80f, 0.32f);
    public static readonly Color River = new(0.33f, 0.55f, 0.70f);
    public static readonly Color PanelFill = new(0.17f, 0.13f, 0.10f, 0.97f);

    private static readonly Color[] Countries =
    {
        new(0.78f, 0.60f, 0.30f), new(0.46f, 0.62f, 0.42f), new(0.71f, 0.38f, 0.33f), new(0.40f, 0.52f, 0.69f),
        new(0.62f, 0.46f, 0.64f), new(0.80f, 0.72f, 0.40f), new(0.36f, 0.60f, 0.60f), new(0.66f, 0.52f, 0.40f),
    };

    public static Color Country(int id) => Countries[(id - 1) % Countries.Length].Lerp(new Color(0.5f, 0.5f, 0.5f), id > Countries.Length ? 0.25f : 0f);

    public static Color Terrain(string terrain, Color baseColor) => terrain switch
    {
        "plains" => baseColor.Lerp(new Color(0.95f, 0.88f, 0.58f), 0.14f),
        "hills" => baseColor.Lerp(new Color(0.60f, 0.50f, 0.32f), 0.18f),
        "forest" => baseColor.Lerp(new Color(0.20f, 0.36f, 0.20f), 0.30f),
        "mountains" => baseColor.Lerp(new Color(0.52f, 0.50f, 0.50f), 0.36f),
        "steppe" => baseColor.Lerp(new Color(0.80f, 0.72f, 0.42f), 0.22f),
        _ => baseColor,
    };
}
