using Godot;

namespace Imperium.Prototypes.Diorama;

/// <summary>Data-only world presentation profile: palette, lighting, atmosphere. Geometry comes from asset libraries, not from this resource.</summary>
[GlobalClass]
public partial class VisualProfile : Resource
{
    [Export] public string ProfileId { get; set; } = "historical";

    [ExportGroup("Sun")]
    [Export] public Color SunColor { get; set; } = new(1.0f, 0.93f, 0.8f);
    [Export] public float SunEnergy { get; set; } = 1.35f;
    [Export] public Vector3 SunRotationDegrees { get; set; } = new(-42f, -58f, 0f);

    [ExportGroup("Sky and atmosphere")]
    [Export] public Color SkyTop { get; set; } = new(0.30f, 0.52f, 0.86f);
    [Export] public Color SkyHorizon { get; set; } = new(0.78f, 0.86f, 0.93f);
    [Export] public Color GroundHorizon { get; set; } = new(0.62f, 0.66f, 0.62f);
    [Export] public float AmbientEnergy { get; set; } = 0.9f;
    [Export] public Color FogColor { get; set; } = new(0.74f, 0.82f, 0.9f);
    [Export] public float FogDensity { get; set; } = 0.0035f;
    [Export] public float FogAerialPerspective { get; set; } = 0.55f;
    [Export] public float Saturation { get; set; } = 1.12f;
    [Export] public float Contrast { get; set; } = 1.06f;
    [Export] public float GlowIntensity { get; set; } = 0.35f;

    [ExportGroup("Terrain palette")]
    [Export] public Color Grass { get; set; } = new(0.42f, 0.60f, 0.24f);
    [Export] public Color GrassDry { get; set; } = new(0.62f, 0.64f, 0.30f);
    [Export] public Color Field1 { get; set; } = new(0.80f, 0.70f, 0.32f);
    [Export] public Color Field2 { get; set; } = new(0.50f, 0.64f, 0.26f);
    [Export] public Color Rock { get; set; } = new(0.50f, 0.46f, 0.42f);
    [Export] public Color Sand { get; set; } = new(0.84f, 0.77f, 0.56f);
    [Export] public Color Snow { get; set; } = new(0.94f, 0.95f, 0.97f);
    [Export] public Color WaterShallow { get; set; } = new(0.30f, 0.66f, 0.70f);
    [Export] public Color WaterDeep { get; set; } = new(0.07f, 0.28f, 0.45f);
    [Export] public float SeaLevel { get; set; } = 0.0f;

    [ExportGroup("Architecture and vegetation")]
    [Export] public Color[] WallColors { get; set; } = [];
    [Export] public Color[] RoofColors { get; set; } = [];
    [Export] public Color[] FoliageColors { get; set; } = [];
    [Export] public Color TrunkColor { get; set; } = new(0.36f, 0.25f, 0.16f);
    [Export] public Color StoneColor { get; set; } = new(0.72f, 0.70f, 0.66f);
    [Export] public Color BorderColor { get; set; } = new(0.78f, 0.18f, 0.14f);

    [ExportGroup("Presentation")]
    [Export] public float CloudShadowStrength { get; set; } = 0.22f;
    [Export] public float TerrainPaintiness { get; set; } = 0.55f;
    [Export] public float DofFarDistance { get; set; } = 140f;
    [Export] public float DofFarAmount { get; set; } = 0.05f;
}
