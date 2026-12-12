using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Godot;

namespace Imperium.Prototypes.Diorama;

/// <summary>Builds the whole prototype scene from a <see cref="VisualProfile"/>. Contains no simulation data: positions are stand-ins for what a snapshot would provide.</summary>
public partial class Diorama : Node3D
{
    private const int Grid = 200;

    private readonly TerrainModel _terrain = new();
    private readonly RandomNumberGenerator _rng = new() { Seed = 1234 };
    private VisualProfile _profile = null!;
    private ImageTexture _noise = null!;
    private CameraRig _rig = null!;
    private Label _hud = null!;
    private ShaderMaterial _terrainMat = null!;
    private CameraAttributesPractical _attrs = null!;
    private readonly List<Node3D> _scaleWithDistance = new();
    private readonly List<(Node3D Node, float Speed, Vector3 Axis)> _spinners = new();
    private readonly List<(Node3D Node, float Phase, float BaseY)> _bobbers = new();
    private Label3D _townLabel = null!;
    private string[] _args = [];

    public override void _Ready()
    {
        _args = OS.GetCmdlineUserArgs();
        string profileName = Arg("profile") ?? "historical";
        string path = profileName == "beyond" ? "res://profiles/beyond_the_walls_probe.tres" : "res://profiles/historical.tres";
        _profile = GD.Load<VisualProfile>(path);

        var n = new FastNoiseLite { Seed = 3, Frequency = 0.02f, FractalOctaves = 3, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth };
        _noise = ImageTexture.CreateFromImage(n.GetSeamlessImage(512, 512, false, false, 0.15f, false));

        BuildEnvironmentAndLight(out Godot.Environment env, out CameraAttributesPractical attrs);
        BuildTerrain();
        BuildWater();
        BuildRoadsAndBorder();
        BuildVegetation();
        BuildSettlement();
        BuildCastle();
        BuildHarbour();
        BuildPopulation();
        BuildSmoke();

        _rig = new CameraRig { Name = "CameraRig" };
        AddChild(_rig);
        _attrs = attrs;
        _rig.Init(_terrain.Height, env, attrs);
        _rig.Set(new Vector3(0, 3, 20), 170f, -22f);

        BuildHud();
        PrintInventory();

        string? shot = Arg("shot");
        if (shot is not null)
        {
            _ = RunShot(shot);
        }
        else if (HasFlag("bench"))
        {
            _ = RunBench();
        }
    }

    private void PrintInventory()
    {
        var counts = new SortedDictionary<string, int>();
        int emitters = 0;
        foreach (Node child in GetChildren())
        {
            if (child is MultiMeshInstance3D mmi)
            {
                string key = mmi.Name.ToString().StartsWith("Houses", StringComparison.Ordinal) ? "Houses" : mmi.Name.ToString();
                counts[key] = counts.GetValueOrDefault(key) + mmi.Multimesh.InstanceCount;
            }
            else if (child is GpuParticles3D)
            {
                emitters++;
            }
        }
        GD.Print("INVENTORY " + string.Join(" ", counts) + $" emitters={emitters}");
    }

    private string? Arg(string key)
    {
        string prefix = $"--{key}=";
        foreach (string a in _args)
        {
            if (a.StartsWith(prefix, StringComparison.Ordinal))
            {
                return a[prefix.Length..];
            }
        }
        return null;
    }

    private bool HasFlag(string key) => Array.IndexOf(_args, $"--{key}") >= 0;

    private void BuildEnvironmentAndLight(out Godot.Environment env, out CameraAttributesPractical attrs)
    {
        var sun = new DirectionalLight3D
        {
            Name = "Sun",
            LightColor = _profile.SunColor,
            LightEnergy = _profile.SunEnergy,
            RotationDegrees = _profile.SunRotationDegrees,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 320f,
            ShadowBlur = 1.4f,
            ShadowNormalBias = 1.2f,
        };
        AddChild(sun);

        var skyMat = new ProceduralSkyMaterial
        {
            SkyTopColor = _profile.SkyTop,
            SkyHorizonColor = _profile.SkyHorizon,
            GroundHorizonColor = _profile.GroundHorizon,
            GroundBottomColor = _profile.GroundHorizon.Darkened(0.4f),
            SkyCurve = 0.18f,
            SunAngleMax = 25f,
        };
        env = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = skyMat },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = _profile.AmbientEnergy,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Aces,
            TonemapExposure = 1.0f,
            SsaoEnabled = true,
            SsaoRadius = 2.2f,
            SsaoIntensity = 2.2f,
            GlowEnabled = true,
            GlowIntensity = _profile.GlowIntensity,
            GlowBloom = 0.05f,
            GlowHdrThreshold = 1.1f,
            FogEnabled = true,
            FogLightColor = _profile.FogColor,
            FogDensity = _profile.FogDensity,
            FogAerialPerspective = _profile.FogAerialPerspective,
            FogSkyAffect = 0.35f,
            AdjustmentEnabled = true,
            AdjustmentSaturation = _profile.Saturation,
            AdjustmentContrast = _profile.Contrast,
        };
        attrs = new CameraAttributesPractical
        {
            DofBlurFarEnabled = true,
            DofBlurFarDistance = _profile.DofFarDistance,
            DofBlurFarTransition = 120f,
            DofBlurAmount = _profile.DofFarAmount,
        };
    }

    private void BuildTerrain()
    {
        int n = Grid;
        float step = TerrainModel.Half * 2f / n;
        var verts = new Vector3[(n + 1) * (n + 1)];
        var norms = new Vector3[verts.Length];
        var cols = new Color[verts.Length];
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                float x = -TerrainModel.Half + i * step, z = -TerrainModel.Half + j * step;
                int k = j * (n + 1) + i;
                verts[k] = new Vector3(x, _terrain.Height(x, z), z);
                norms[k] = _terrain.Normal(x, z);
                cols[k] = new Color(_terrain.Farm(x, z), _terrain.Forest(x, z), _terrain.Dirt(x, z), 1f);
            }
        }

        var idx = new int[n * n * 6];
        int t = 0;
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + (n + 1), d = c + 1;
                idx[t++] = a; idx[t++] = b; idx[t++] = c;
                idx[t++] = b; idx[t++] = d; idx[t++] = c;
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Normal] = norms;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Index] = idx;
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        _terrainMat = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/terrain.gdshader") };
        _terrainMat.SetShaderParameter("grass", _profile.Grass);
        _terrainMat.SetShaderParameter("grass_dry", _profile.GrassDry);
        _terrainMat.SetShaderParameter("field1", _profile.Field1);
        _terrainMat.SetShaderParameter("field2", _profile.Field2);
        _terrainMat.SetShaderParameter("rock", _profile.Rock);
        _terrainMat.SetShaderParameter("sand", _profile.Sand);
        _terrainMat.SetShaderParameter("snow", _profile.Snow);
        _terrainMat.SetShaderParameter("sea_level", _profile.SeaLevel);
        _terrainMat.SetShaderParameter("paintiness", _profile.TerrainPaintiness);
        _terrainMat.SetShaderParameter("cloud_strength", _profile.CloudShadowStrength);
        _terrainMat.SetShaderParameter("noise_tex", _noise);
        _terrainMat.SetShaderParameter("territory_center", new Vector2(0f, -5f));
        _terrainMat.SetShaderParameter("territory_radius", 78f);
        _terrainMat.SetShaderParameter("territory_focus", 0.0f);

        AddChild(new MeshInstance3D { Name = "Terrain", Mesh = mesh, MaterialOverride = _terrainMat });
    }

    private ShaderMaterial WaterMaterial()
    {
        var m = new ShaderMaterial { Shader = GD.Load<Shader>("res://shaders/water.gdshader") };
        m.SetShaderParameter("shallow", _profile.WaterShallow);
        m.SetShaderParameter("deep", _profile.WaterDeep);
        m.SetShaderParameter("noise_tex", _noise);
        return m;
    }

    private void BuildWater()
    {
        int n = 240;
        float size = TerrainModel.Half * 6f;
        float step = size / n;
        var verts = new Vector3[(n + 1) * (n + 1)];
        var cols = new Color[verts.Length];
        for (int j = 0; j <= n; j++)
        {
            for (int i = 0; i <= n; i++)
            {
                float x = -size / 2 + i * step, z = -size / 2 + j * step;
                float depth = Mathf.Clamp((_profile.SeaLevel - _terrain.Height(x, z) + 0.15f) / 9f, 0f, 1f);
                verts[j * (n + 1) + i] = new Vector3(x, _profile.SeaLevel, z);
                cols[j * (n + 1) + i] = new Color(depth, 0f, 0f, 1f);
            }
        }

        var idx = new List<int>();
        for (int j = 0; j < n; j++)
        {
            for (int i = 0; i < n; i++)
            {
                int a = j * (n + 1) + i, b = a + 1, c = a + (n + 1), d = c + 1;
                idx.AddRange(new[] { a, b, c, b, d, c });
            }
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts;
        arrays[(int)Mesh.ArrayType.Color] = cols;
        arrays[(int)Mesh.ArrayType.Normal] = new Vector3[verts.Length];
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        Array.Fill((Vector3[])arrays[(int)Mesh.ArrayType.Normal], Vector3.Up);
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        AddChild(new MeshInstance3D { Name = "Sea", Mesh = mesh, MaterialOverride = WaterMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });

        // river ribbon follows the carved bed
        var rb = new List<Vector3>();
        var rc = new List<Color>();
        var ri = new List<int>();
        List<Vector2> pts = _terrain.River;
        for (int i = 0; i < pts.Count; i++)
        {
            Vector2 dir = (pts[Math.Min(i + 1, pts.Count - 1)] - pts[Math.Max(i - 1, 0)]).Normalized();
            Vector2 side = new(-dir.Y, dir.X);
            float y = _terrain.Height(pts[i].X, pts[i].Y) + 0.42f;
            if (y < _profile.SeaLevel + 0.05f)
            {
                y = _profile.SeaLevel + 0.05f;
            }
            float w = 2.8f + 0.5f * Mathf.Sin(i * 0.7f);
            rb.Add(new Vector3(pts[i].X + side.X * w, y, pts[i].Y + side.Y * w));
            rb.Add(new Vector3(pts[i].X - side.X * w, y, pts[i].Y - side.Y * w));
            rc.Add(new Color(0.18f, 1f, 0f));
            rc.Add(new Color(0.18f, 1f, 0f));
            if (i < pts.Count - 1)
            {
                int a = i * 2;
                ri.AddRange(new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 });
            }
        }

        var ra = new Godot.Collections.Array();
        ra.Resize((int)Mesh.ArrayType.Max);
        ra[(int)Mesh.ArrayType.Vertex] = rb.ToArray();
        ra[(int)Mesh.ArrayType.Color] = rc.ToArray();
        ra[(int)Mesh.ArrayType.Normal] = new Vector3[rb.Count];
        Array.Fill((Vector3[])ra[(int)Mesh.ArrayType.Normal], Vector3.Up);
        ra[(int)Mesh.ArrayType.Index] = ri.ToArray();
        var rm = new ArrayMesh();
        rm.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, ra);
        AddChild(new MeshInstance3D { Name = "River", Mesh = rm, MaterialOverride = WaterMaterial(), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private MeshInstance3D Ribbon(string name, List<Vector2> pts, float width, float lift, Color color, bool unshaded = false, float dash = 0f)
    {
        var verts = new List<Vector3>();
        var cols = new List<Color>();
        var norms = new List<Vector3>();
        var idx = new List<int>();
        int seg = 0;
        for (int i = 0; i < pts.Count - 1; i++)
        {
            Vector2 a = pts[i], b = pts[i + 1];
            if (dash > 0f && (i / (int)dash) % 2 == 1)
            {
                continue;
            }

            Vector2 d = (b - a).Normalized();
            Vector2 s = new(-d.Y, d.X);
            Vector2 d0 = i > 0 ? (pts[i + 1] - pts[i - 1]).Normalized() : d;
            Vector2 d1 = i + 2 < pts.Count ? (pts[i + 2] - pts[i]).Normalized() : d;
            Vector2 s0 = new(-d0.Y, d0.X), s1 = new(-d1.Y, d1.X);
            Vector2[] corners = { a + s0 * width, a - s0 * width, b + s1 * width, b - s1 * width };
            for (int c = 0; c < 4; c++)
            {
                // sample the terrain at several points across each corner so the ribbon does not clip into slopes
                float y = _terrain.Height(corners[c].X, corners[c].Y) + lift;
                verts.Add(new Vector3(corners[c].X, y, corners[c].Y));
                norms.Add(Vector3.Up);
                cols.Add(color);
            }
            int o = seg * 4;
            idx.AddRange(new[] { o, o + 1, o + 2, o + 1, o + 3, o + 2 });
            seg++;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = verts.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = norms.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = cols.ToArray();
        arrays[(int)Mesh.ArrayType.Index] = idx.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 1f };
        if (unshaded)
        {
            mat.ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded;
            mat.NoDepthTest = false;
        }
        var mi = new MeshInstance3D { Name = name, Mesh = mesh, MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(mi);
        return mi;
    }

    private void BuildRoadsAndBorder()
    {
        Color dirt = new(0.66f, 0.55f, 0.40f);
        Ribbon("RoadEast", _terrain.RoadEast, 1.1f, 0.06f, dirt);
        Ribbon("RoadWest", _terrain.RoadWest, 1.0f, 0.06f, dirt);
        Ribbon("RoadSouth", _terrain.RoadSouth, 1.0f, 0.06f, dirt);

        // political border: thin dashed ribbon, readable at strategic distance, scaled by camera distance
        MeshInstance3D border = Ribbon("Border", _terrain.Border, 0.55f, 0.35f, _profile.BorderColor, unshaded: true, dash: 3f);
        border.VisibilityRangeEnd = 0f;
        _scaleWithDistance.Add(border);
    }

    private (MultiMeshInstance3D Node, MultiMesh Mm) MakeMulti(string name, Mesh mesh, int count, float visEnd = 0f)
    {
        var mm = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = count };
        var mat = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f, MetallicSpecular = 0.2f };
        var node = new MultiMeshInstance3D { Name = name, Multimesh = mm, MaterialOverride = mat };
        if (visEnd > 0f)
        {
            node.VisibilityRangeEnd = visEnd;
            node.VisibilityRangeEndMargin = 12f;
            node.VisibilityRangeFadeMode = GeometryInstance3D.VisibilityRangeFadeModeEnum.Self;
        }
        AddChild(node);
        return (node, mm);
    }

    private void BuildVegetation()
    {
        var pine = new MeshBuilder();
        pine.Cylinder(new Vector3(0, 0, 0), 5, 0.22f, 1.2f, _profile.TrunkColor);
        pine.Cone(new Vector3(0, 0.7f, 0), 7, 1.35f, 1.7f, Colors.White, smooth: true);
        pine.Cone(new Vector3(0, 1.8f, 0), 7, 1.05f, 1.6f, Colors.White.Darkened(0.05f), smooth: true);
        pine.Cone(new Vector3(0, 2.8f, 0), 7, 0.72f, 1.5f, Colors.White.Lightened(0.05f), smooth: true);

        var oak = new MeshBuilder();
        oak.Cylinder(new Vector3(0, 0, 0), 5, 0.26f, 1.5f, _profile.TrunkColor);
        oak.Blob(new Vector3(0, 2.3f, 0), new Vector3(1.5f, 1.3f, 1.5f), Colors.White, 8, 5, 0.12f, 5);
        oak.Blob(new Vector3(0.6f, 1.9f, 0.3f), new Vector3(1.0f, 0.9f, 1.0f), Colors.White.Darkened(0.1f), 7, 4, 0.1f, 6);
        oak.Blob(new Vector3(-0.5f, 2.9f, -0.2f), new Vector3(0.9f, 0.8f, 0.9f), Colors.White.Lightened(0.1f), 7, 4, 0.1f, 7);

        var pines = new List<Transform3D>();
        var pineCols = new List<Color>();
        var oaks = new List<Transform3D>();
        var oakCols = new List<Color>();
        const float spacing = 2.1f;
        for (float x = -TerrainModel.Half + 4; x < TerrainModel.Half - 4; x += spacing)
        {
            for (float z = -TerrainModel.Half + 4; z < TerrainModel.Half - 4; z += spacing)
            {
                float px = x + _rng.RandfRange(-0.9f, 0.9f), pz = z + _rng.RandfRange(-0.9f, 0.9f);
                float f = _terrain.Forest(px, pz);
                if (f < 0.12f || _rng.Randf() > f * 1.15f)
                {
                    continue;
                }
                float y = _terrain.Height(px, pz);
                float s = _rng.RandfRange(0.6f, 1.1f) * (0.75f + 0.25f * f);
                var xf = new Transform3D(Basis.FromEuler(new Vector3(0, _rng.Randf() * Mathf.Tau, 0)).Scaled(new Vector3(s, s * _rng.RandfRange(0.9f, 1.2f), s)), new Vector3(px, y - 0.1f, pz));
                Color fol = _profile.FoliageColors[_rng.RandiRange(0, _profile.FoliageColors.Length - 1)];
                if (y > 8.5f || _terrain.Forest(px * 0.5f + 40f, pz * 0.5f) > 0.5f)
                {
                    pines.Add(xf);
                    pineCols.Add(fol.Darkened(0.12f).Jitter(_rng, 0.1f));
                }
                else
                {
                    oaks.Add(xf);
                    oakCols.Add(fol.Jitter(_rng, 0.15f));
                }
            }
        }

        FillMulti(MakeMulti("Pines", pine.Build(), pines.Count), pines, pineCols);
        FillMulti(MakeMulti("Oaks", oak.Build(), oaks.Count), oaks, oakCols);

        // rocks on slopes (detail, hidden at strategic range)
        var rockMesh = new MeshBuilder();
        rockMesh.Blob(Vector3.Zero, new Vector3(0.9f, 0.6f, 0.8f), Colors.White, 6, 4, 0.25f, 11);
        var rocks = new List<Transform3D>();
        var rockCols = new List<Color>();
        for (int i = 0; i < 2500 && rocks.Count < 420; i++)
        {
            float px = _rng.RandfRange(-95f, 95f), pz = _rng.RandfRange(-95f, 95f);
            float h = _terrain.Height(px, pz);
            if (h < 1.0f || _terrain.Slope(px, pz) < 0.12f || _terrain.Forest(px, pz) > 0.3f)
            {
                continue;
            }
            float s = _rng.RandfRange(0.5f, 2.2f);
            rocks.Add(new Transform3D(Basis.FromEuler(new Vector3(_rng.Randf(), _rng.Randf() * Mathf.Tau, _rng.Randf())).Scaled(new Vector3(s, s * 0.8f, s)), new Vector3(px, h + 0.1f, pz)));
            rockCols.Add(_profile.Rock.Lightened(0.15f).Jitter(_rng, 0.2f));
        }
        FillMulti(MakeMulti("Rocks", rockMesh.Build(), rocks.Count, 150f), rocks, rockCols);

        // riverside bushes and haystacks: Level B/C detail only
        var bushMesh = new MeshBuilder();
        bushMesh.Blob(new Vector3(0, 0.35f, 0), new Vector3(0.7f, 0.5f, 0.7f), Colors.White, 6, 4, 0.2f, 21);
        var bushes = new List<Transform3D>();
        var bushCols = new List<Color>();
        for (int i = 0; i < 4000 && bushes.Count < 520; i++)
        {
            float px = _rng.RandfRange(-90f, 90f), pz = _rng.RandfRange(-90f, 90f);
            float h = _terrain.Height(px, pz);
            float rd = _terrain.RiverDistance(px, pz);
            bool bank = rd is > 3.4f and < 6.5f;
            if (h < 0.8f || (!bank && _terrain.Forest(px, pz) is < 0.25f or > 0.6f) || _terrain.Dirt(px, pz) > 0.2f)
            {
                continue;
            }
            float s = _rng.RandfRange(0.6f, 1.3f);
            bushes.Add(new Transform3D(Basis.FromEuler(new Vector3(0, _rng.Randf() * Mathf.Tau, 0)).Scaled(new Vector3(s, s, s)), new Vector3(px, h - 0.05f, pz)));
            bushCols.Add(_profile.FoliageColors[_rng.RandiRange(0, _profile.FoliageColors.Length - 1)].Lightened(0.12f).Jitter(_rng, 0.15f));
        }
        FillMulti(MakeMulti("Bushes", bushMesh.Build(), bushes.Count, 95f), bushes, bushCols);

        var hay = new MeshBuilder();
        hay.Cylinder(new Vector3(0, 0, 0), 7, 0.55f, 0.55f, Colors.White);
        hay.Blob(new Vector3(0, 0.5f, 0), new Vector3(0.55f, 0.4f, 0.55f), Colors.White.Lightened(0.05f), 7, 3, 0f, 1);
        var stacks = new List<Transform3D>();
        var stackCols = new List<Color>();
        for (int i = 0; i < 6000 && stacks.Count < 70; i++)
        {
            float px = _rng.RandfRange(-80f, 80f), pz = _rng.RandfRange(0f, 70f);
            if (_terrain.Farm(px, pz) < 0.7f)
            {
                continue;
            }
            stacks.Add(new Transform3D(Basis.Identity.Scaled(Vector3.One * _rng.RandfRange(0.9f, 1.3f)), new Vector3(px, _terrain.Height(px, pz), pz)));
            stackCols.Add(_profile.Field1.Lightened(0.05f).Jitter(_rng, 0.1f));
        }
        FillMulti(MakeMulti("Haystacks", hay.Build(), stacks.Count, 90f), stacks, stackCols);
    }

    private static void FillMulti((MultiMeshInstance3D Node, MultiMesh Mm) m, List<Transform3D> xf, List<Color> col)
    {
        for (int i = 0; i < xf.Count; i++)
        {
            m.Mm.SetInstanceTransform(i, xf[i]);
            m.Mm.SetInstanceColor(i, col[i]);
        }
    }

    private void BuildHud()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        _hud = new Label { Position = new Vector2(16, 12) };
        _hud.AddThemeColorOverride("font_color", Colors.White);
        _hud.AddThemeColorOverride("font_outline_color", new Color(0, 0, 0, 0.85f));
        _hud.AddThemeConstantOverride("outline_size", 6);
        _hud.AddThemeFontSizeOverride("font_size", 18);
        layer.AddChild(_hud);
    }

    public override void _Process(double delta)
    {
        float dist = _rig.Distance;
        ViewLevel level = _rig.Level;

        float k = Mathf.Clamp(dist / 55f, 1f, 4.2f);
        foreach (Node3D n in _scaleWithDistance)
        {
            if (n.Name == "Border")
            {
                continue;
            }
            n.Scale = new Vector3(k, k, k);
        }

        _attrs.DofBlurFarDistance = dist * 1.35f + 25f;
        _attrs.DofBlurFarTransition = dist * 1.2f + 40f;
        float strategic = Mathf.SmoothStep(80f, 150f, dist);
        _terrainMat.SetShaderParameter("territory_focus", strategic * 0.9f);
        _townLabel.Scale = Vector3.One * Mathf.Clamp(dist * 0.016f, 0.7f, 3.8f);
        _townLabel.Modulate = new Color(1, 1, 1, 1f);

        float t = (float)Time.GetTicksMsec() / 1000f;
        foreach ((Node3D node, float speed, Vector3 axis) in _spinners)
        {
            node.Rotate(axis, speed * (float)delta);
        }
        foreach ((Node3D node, float phase, float baseY) in _bobbers)
        {
            node.Position = new Vector3(node.Position.X, baseY + Mathf.Sin(t * 0.9f + phase) * 0.08f, node.Position.Z);
            node.Rotation = new Vector3(Mathf.Sin(t * 0.7f + phase) * 0.03f, node.Rotation.Y, Mathf.Sin(t * 0.8f + phase) * 0.04f);
        }

        float fps = (float)Engine.GetFramesPerSecond();
        double draws = Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame);
        double prims = Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame);
        _hud.Text = $"IMPERIUM  Historical Diorama  [{_profile.ProfileId}]\n" +
                    $"View: {level}  distance {dist:F0}   (A > {CameraRig.StrategicFrom:F0} > B > {CameraRig.LocalBelow:F0} > C)\n" +
                    $"{fps:F0} fps   draws {draws:F0}   tris {prims / 1000:F0}k\n" +
                    "Wheel zoom · RMB/MMB drag pan · Shift+drag rotate · WASD/arrows move · Q/E rotate";
    }

    private async Task RunShot(string path)
    {
        string view = Arg("view") ?? "A";
        switch (view)
        {
            case "A": _rig.Set(new Vector3(0, 3, 6), 185f, -22f); break;
            case "B": _rig.Set(new Vector3(6, 3, 18), 64f, -30f); break;
            case "C": _rig.Set(new Vector3(-1, 4, 21), 24f, -35f); break;
            case "D": _rig.Set(new Vector3(-48, 8, -4), 46f, 30f); break;
            case "E": _rig.Set(new Vector3(14, 1, 50), 52f, 160f); break;
        }
        if (Arg("hud") == "0")
        {
            _hud.Visible = false;
        }
        for (int i = 0; i < 40; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
        Image img = GetViewport().GetTexture().GetImage();
        img.SavePng(path);
        GD.Print($"SHOT {path} view={view} level={_rig.Level} draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):F0} tris={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):F0} objects={Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):F0}");
        GetTree().Quit();
    }

    private async Task RunBench()
    {
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        (string Name, Vector3 T, float D)[] stops =
        {
            ("A-strategic", new Vector3(0, 3, 6), 185f),
            ("B-regional", new Vector3(6, 3, 18), 64f),
            ("C-local", new Vector3(-1, 4, 21), 24f),
        };
        foreach ((string name, Vector3 target, float d) in stops)
        {
            _rig.Set(target, d, -25f);
            for (int i = 0; i < 60; i++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            ulong t0 = Time.GetTicksUsec();
            const int frames = 300;
            for (int i = 0; i < frames; i++)
            {
                _rig.Set(target, d, -25f + i * 0.2f);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
            double ms = (Time.GetTicksUsec() - t0) / 1000.0 / frames;
            GD.Print(string.Create(CultureInfo.InvariantCulture, $"BENCH {name} frame_ms={ms:F2} fps={1000.0 / ms:F0} draws={Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):F0} tris={Performance.GetMonitor(Performance.Monitor.RenderTotalPrimitivesInFrame):F0} objects={Performance.GetMonitor(Performance.Monitor.RenderTotalObjectsInFrame):F0}"));
        }
        GetTree().Quit();
    }
}
