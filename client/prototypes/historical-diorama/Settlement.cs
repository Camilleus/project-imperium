using System;
using System.Collections.Generic;
using Godot;

namespace Imperium.Prototypes.Diorama;

public partial class Diorama
{
    private readonly List<Vector3> _chimneys = new();

    private Color Wall() => _profile.WallColors[_rng.RandiRange(0, _profile.WallColors.Length - 1)].Jitter(_rng, 0.06f);

    private Color Roof() => _profile.RoofColors[_rng.RandiRange(0, _profile.RoofColors.Length - 1)].Jitter(_rng, 0.06f);

    private static Color WindowColor => new(0.16f, 0.2f, 0.26f);

    private static Color Timber => new(0.30f, 0.20f, 0.13f);

    /// <summary>One house variant; wall/roof colours are baked per variant, per-instance colour only tints.</summary>
    private Mesh HouseMesh(int variant, int style)
    {
        var b = new MeshBuilder();
        Color wall = _profile.WallColors[style % _profile.WallColors.Length];
        Color roof = _profile.RoofColors[style % _profile.RoofColors.Length];
        Color stone = _profile.StoneColor;
        float w, d, h;
        switch (variant)
        {
            case 0: (w, d, h) = (2.6f, 2.0f, 1.5f); break;
            case 1: (w, d, h) = (3.4f, 2.2f, 2.5f); break;
            default: (w, d, h) = (4.2f, 2.4f, 1.6f); break;
        }

        b.Box(new Vector3(0, 0.22f, 0), new Vector3(w + 0.14f, 0.44f, d + 0.14f), stone);
        b.Box(new Vector3(0, 0.44f + (h - 0.44f) / 2, 0), new Vector3(w, h - 0.44f, d), wall);
        if (variant == 1)
        {
            b.Box(new Vector3(0, h * 0.55f, 0), new Vector3(w + 0.1f, 0.12f, d + 0.1f), Timber);
            for (int i = -1; i <= 1; i++)
            {
                b.Box(new Vector3(i * w * 0.4f, h * 0.55f + 0.2f, d * 0.5f + 0.02f), new Vector3(0.1f, h * 0.9f, 0.05f), Timber);
            }
        }

        float roofH = variant == 1 ? 1.5f : 1.1f;
        b.Gable(new Vector3(0, h, 0), w + 0.5f, d * 0.5f + 0.3f, roofH, roof);
        b.Box(new Vector3(w * 0.28f, h + roofH * 0.6f, -d * 0.1f), new Vector3(0.36f, roofH + 0.5f, 0.36f), stone.Darkened(0.1f));
        b.Box(new Vector3(0, 0.44f + 0.55f, d * 0.5f + 0.02f), new Vector3(0.5f, 1.0f, 0.06f), Timber);
        int rows = variant == 1 ? 2 : 1;
        for (int r = 0; r < rows; r++)
        {
            float wy = 0.95f + r * 1.0f;
            for (int s = -1; s <= 1; s += 2)
            {
                b.Box(new Vector3(s * w * 0.3f, wy, d * 0.5f + 0.02f), new Vector3(0.38f, 0.42f, 0.05f), WindowColor);
                b.Box(new Vector3(s * w * 0.3f, wy, -d * 0.5f - 0.02f), new Vector3(0.38f, 0.42f, 0.05f), WindowColor);
            }
        }
        return b.Build();
    }

    private bool IsBuildable(float x, float z)
    {
        float h = _terrain.Height(x, z);
        return h > 1.2f && _terrain.RiverDistance(x, z) > 5.2f && _terrain.Slope(x, z) < 0.09f;
    }

    private void BuildSettlement()
    {
        const int styles = 4;
        var xfs = new List<Transform3D>[3 * styles];
        var cols = new List<Color>[3 * styles];
        for (int i = 0; i < xfs.Length; i++)
        {
            xfs[i] = new();
            cols[i] = new();
        }
        var placed = new List<Vector2>();

        void TryPlace(Vector2 p, float yaw, int variant, float minGap)
        {
            if (!IsBuildable(p.X, p.Y))
            {
                return;
            }
            foreach (Vector2 q in placed)
            {
                if (q.DistanceTo(p) < minGap)
                {
                    return;
                }
            }
            if (TerrainModel.DistToPolyline(p, _terrain.RoadEast) < 1.9f || TerrainModel.DistToPolyline(p, _terrain.RoadWest) < 1.9f || TerrainModel.DistToPolyline(p, _terrain.RoadSouth) < 1.9f)
            {
                return;
            }
            placed.Add(p);
            float y = _terrain.Height(p.X, p.Y);
            float s = _rng.RandfRange(0.92f, 1.12f);
            int bucket = variant * styles + _rng.RandiRange(0, styles - 1);
            xfs[bucket].Add(new Transform3D(Basis.FromEuler(new Vector3(0, yaw, 0)).Scaled(new Vector3(s, s, s)), new Vector3(p.X, y - 0.05f, p.Y)));
            cols[bucket].Add(Colors.White.Jitter(_rng, 0.07f));
            if (variant != 2 && _rng.Randf() < 0.5f)
            {
                _chimneys.Add(new Vector3(p.X, y + 3.0f, p.Y));
            }
        }

        // houses fill streets radiating from the plaza, denser near the centre
        float[] angles = { 0.15f, 0.9f, 1.55f, 2.3f, 3.1f, 3.9f, 4.7f, 5.5f };
        foreach (float a in angles)
        {
            Vector2 dir = new(Mathf.Cos(a), Mathf.Sin(a));
            Vector2 side = new(-dir.Y, dir.X);
            for (float d = 9f; d < 30f; d += 3.8f)
            {
                foreach (float off in new[] { -4.2f, 4.2f })
                {
                    Vector2 p = TerrainModel.Town + dir * d + side * off + new Vector2(_rng.RandfRange(-0.5f, 0.5f), _rng.RandfRange(-0.5f, 0.5f));
                    float yaw = Mathf.Atan2(-dir.Y, dir.X) + (_rng.Randf() < 0.5f ? 0f : 0f) + _rng.RandfRange(-0.08f, 0.08f);
                    int v = d < 16f ? (_rng.Randf() < 0.6f ? 1 : 2) : _rng.RandiRange(0, 2);
                    TryPlace(p, yaw, v, 3.7f);
                }
            }
        }

        // farmsteads
        foreach (Vector2 f in new[] { new Vector2(-34f, 40f), new Vector2(42f, 42f), new Vector2(-14f, 52f), new Vector2(60f, 22f) })
        {
            for (int i = 0; i < 3; i++)
            {
                TryPlace(f + new Vector2(_rng.RandfRange(-4f, 4f), _rng.RandfRange(-4f, 4f)), _rng.Randf() * Mathf.Tau, i % 3, 3.4f);
            }
        }

        for (int b = 0; b < xfs.Length; b++)
        {
            if (xfs[b].Count == 0)
            {
                continue;
            }
            FillMulti(MakeMulti($"Houses{b / styles}_{b % styles}", HouseMesh(b / styles, b % styles), xfs[b].Count), xfs[b], cols[b]);
        }

        BuildLandmarks();
    }

    private void BuildLandmarks()
    {
        float h = TerrainModel.TownHeight;
        Vector2 c = TerrainModel.Town;
        Color stone = _profile.StoneColor;
        Color roofRed = _profile.RoofColors[0];

        // church with a tall tower: the strongest silhouette in town
        var church = new MeshBuilder();
        church.Box(new Vector3(0, 0.3f, 0), new Vector3(3.8f, 0.6f, 8.6f), stone.Darkened(0.1f));
        church.Box(new Vector3(0, 0.6f + 1.6f, 0), new Vector3(3.2f, 3.2f, 8.0f), stone);
        church.Gable(new Vector3(0, 3.8f, 0), 8.6f, 2.1f, 1.7f, roofRed.Darkened(0.1f));
        church.Xf = Transform3D.Identity;
        church.Box(new Vector3(0, 0.6f + 3.2f, 4.6f), new Vector3(2.6f, 6.4f, 2.6f), stone.Lightened(0.05f));
        church.Box(new Vector3(0, 7.7f, 4.6f), new Vector3(2.9f, 0.3f, 2.9f), stone.Darkened(0.15f));
        church.Box(new Vector3(0, 8.7f, 4.6f), new Vector3(2.2f, 1.8f, 2.2f), stone.Lightened(0.08f));
        church.Pyramid(new Vector3(0, 9.6f, 4.6f), 1.4f, 1.4f, 4.6f, new Color(0.30f, 0.46f, 0.42f));
        church.Box(new Vector3(0, 14.4f, 4.6f), new Vector3(0.08f, 0.9f, 0.08f), new Color(0.85f, 0.7f, 0.2f));
        church.Box(new Vector3(0, 14.6f, 4.6f), new Vector3(0.5f, 0.08f, 0.08f), new Color(0.85f, 0.7f, 0.2f));
        for (int s = -1; s <= 1; s += 2)
        {
            church.Box(new Vector3(s * 1.62f, 2.4f, 0.4f), new Vector3(0.05f, 1.5f, 0.8f), WindowColor);
            church.Box(new Vector3(s * 1.62f, 2.4f, -1.8f), new Vector3(0.05f, 1.5f, 0.8f), WindowColor);
            church.Box(new Vector3(s * 1.12f, 8.7f, 4.6f), new Vector3(0.05f, 1.1f, 0.6f), WindowColor.Darkened(0.4f));
            church.Box(new Vector3(0, 8.7f, 4.6f + s * 1.12f), new Vector3(0.6f, 1.1f, 0.05f), WindowColor.Darkened(0.4f));
        }
        church.Frustum(new Vector3(0, 0.6f, -4.4f), 8, 1.5f, 1.4f, 2.8f, stone);
        church.Cone(new Vector3(0, 3.4f, -4.4f), 8, 1.7f, 1.6f, roofRed.Darkened(0.1f));
        PlaceLandmark("Church", church.Build(), new Vector3(c.X + 4f, h - 0.2f, c.Y - 3f), 0.45f);

        // market square: well and stalls
        var well = new MeshBuilder();
        well.Cylinder(Vector3.Zero, 10, 0.7f, 0.7f, stone);
        well.Box(new Vector3(-0.65f, 1.3f, 0), new Vector3(0.12f, 1.2f, 0.12f), Timber);
        well.Box(new Vector3(0.65f, 1.3f, 0), new Vector3(0.12f, 1.2f, 0.12f), Timber);
        well.Gable(new Vector3(0, 1.9f, 0), 1.9f, 0.8f, 0.5f, roofRed);
        PlaceLandmark("Well", well.Build(), new Vector3(c.X - 3f, h, c.Y + 1f), 0f);
        Color[] awn = { new(0.78f, 0.22f, 0.18f), new(0.2f, 0.42f, 0.7f), new(0.9f, 0.76f, 0.25f), new(0.24f, 0.55f, 0.32f) };
        for (int i = 0; i < 4; i++)
        {
            var stall = new MeshBuilder();
            stall.Box(new Vector3(0, 0.4f, 0), new Vector3(1.8f, 0.8f, 1.1f), Timber.Lightened(0.1f));
            stall.Box(new Vector3(0, 1.75f, 0), new Vector3(2.1f, 0.12f, 1.5f), awn[i]);
            stall.Box(new Vector3(-0.95f, 1.0f, -0.6f), new Vector3(0.08f, 1.5f, 0.08f), Timber);
            stall.Box(new Vector3(0.95f, 1.0f, -0.6f), new Vector3(0.08f, 1.5f, 0.08f), Timber);
            float ang = i * 0.5f + 0.3f;
            Vector2 p = c + new Vector2(-3f + Mathf.Cos(ang) * 4.5f, 2f + Mathf.Sin(ang) * 3.0f);
            var n = PlaceLandmark($"Stall{i}", stall.Build(), new Vector3(p.X, _terrain.Height(p.X, p.Y), p.Y), 0f);
            n.RotationDegrees = new Vector3(0, i * 37f, 0);
            n.VisibilityRangeEnd = 90f;
        }

        // windmill on a ridge east of town
        Vector2 wp = new(-16f, 42f);
        float wh = _terrain.Height(wp.X, wp.Y);
        var mill = new MeshBuilder();
        mill.Frustum(Vector3.Zero, 10, 2.0f, 1.3f, 5.4f, new Color(0.9f, 0.86f, 0.76f), smooth: true);
        mill.Cone(new Vector3(0, 5.4f, 0), 10, 1.7f, 1.9f, Timber.Lightened(0.05f), smooth: true);
        mill.Box(new Vector3(0, 0.9f, 1.95f), new Vector3(0.7f, 1.4f, 0.15f), Timber);
        PlaceLandmark("Windmill", mill.Build(), new Vector3(wp.X, wh, wp.Y), 0f);
        var blades = new Node3D { Name = "Blades", Position = new Vector3(wp.X, wh + 4.9f, wp.Y + 1.5f) };
        var bm = new MeshBuilder();
        bm.Box(new Vector3(0, 0, 0.1f), new Vector3(0.45f, 0.45f, 0.5f), Timber);
        for (int i = 0; i < 4; i++)
        {
            bm.Xf = new Transform3D(Basis.FromEuler(new Vector3(0, 0, i * Mathf.Pi / 2)), Vector3.Zero);
            bm.Box(new Vector3(0, 2.4f, 0), new Vector3(0.14f, 4.8f, 0.14f), Timber);
            bm.Box(new Vector3(0.45f, 2.9f, 0.06f), new Vector3(0.8f, 3.2f, 0.04f), new Color(0.95f, 0.92f, 0.84f));
        }
        blades.AddChild(new MeshInstance3D { Mesh = bm.Build(), MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled } });
        AddChild(blades);
        _spinners.Add((blades, 0.6f, Vector3.Forward));

        // bridge where the east road crosses the river
        Vector2 br = Closest(_terrain.RoadEast, _terrain.River);
        var bridge = new MeshBuilder();
        bridge.Box(new Vector3(0, 0.45f, 0), new Vector3(9.5f, 0.35f, 2.1f), stone);
        bridge.Box(new Vector3(0, 0.75f, 1.0f), new Vector3(9.5f, 0.35f, 0.2f), stone.Darkened(0.1f));
        bridge.Box(new Vector3(0, 0.75f, -1.0f), new Vector3(9.5f, 0.35f, 0.2f), stone.Darkened(0.1f));
        bridge.Box(new Vector3(-3.6f, -0.3f, 0), new Vector3(1.2f, 1.6f, 2.0f), stone.Darkened(0.2f));
        bridge.Box(new Vector3(3.6f, -0.3f, 0), new Vector3(1.2f, 1.6f, 2.0f), stone.Darkened(0.2f));
        Vector2 rd = RoadDirectionAt(_terrain.RoadEast, br);
        float bh = Mathf.Max(_terrain.Height(br.X, br.Y) + 0.6f, _terrain.Height(br.X - rd.X * 5f, br.Y - rd.Y * 5f));
        PlaceLandmark("Bridge", bridge.Build(), new Vector3(br.X, bh - 0.1f, br.Y), Mathf.Atan2(-rd.Y, rd.X));

        // town wall segments with gate towers on the landward side
        var wall = new MeshBuilder();
        Vector2 a0 = c + new Vector2(-22f, -3f);
        for (int i = 0; i <= 7; i++)
        {
            float ang = Mathf.Lerp(Mathf.Pi * 1.08f, Mathf.Pi * 1.92f, i / 7f);
            Vector2 p = c + new Vector2(Mathf.Cos(ang) * 24f, Mathf.Sin(ang) * 17f);
            if (!IsBuildable(p.X, p.Y) && _terrain.RiverDistance(p.X, p.Y) < 4.5f)
            {
                a0 = p;
                continue;
            }
            float y = _terrain.Height(p.X, p.Y);
            Vector2 prev = a0;
            if (i > 0)
            {
                WallSegment(wall, prev, p);
            }
            wall.Cylinder(new Vector3(p.X, y - 0.5f, p.Y), 8, 1.35f, 4.6f, stone.Lightened(0.04f));
            wall.Cone(new Vector3(p.X, y + 4.1f, p.Y), 8, 1.7f, 1.9f, _profile.RoofColors[1]);
            a0 = p;
        }
        var wn = new MeshInstance3D { Name = "TownWall", Mesh = wall.Build(), MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.95f } };
        AddChild(wn);

        _townLabel = new Label3D
        {
            Text = "AURELIA",
            Position = new Vector3(c.X, h + 17f, c.Y),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            FontSize = 72,
            OutlineSize = 20,
            PixelSize = 0.022f,
            NoDepthTest = true,
            Modulate = new Color(1f, 0.97f, 0.88f),
            OutlineModulate = new Color(0.1f, 0.07f, 0.04f, 0.9f),
            FixedSize = false,
        };
        AddChild(_townLabel);
    }

    private void WallSegment(MeshBuilder m, Vector2 a, Vector2 b)
    {
        Color stone = _profile.StoneColor;
        float len = a.DistanceTo(b);
        int parts = Math.Max(1, (int)(len / 2.5f));
        for (int i = 0; i < parts; i++)
        {
            Vector2 p0 = a.Lerp(b, (float)i / parts), p1 = a.Lerp(b, (float)(i + 1) / parts);
            float y0 = _terrain.Height(p0.X, p0.Y), y1 = _terrain.Height(p1.X, p1.Y);
            float y = Mathf.Max(y0, y1);
            Vector2 mid = (p0 + p1) * 0.5f;
            Vector2 d = (p1 - p0);
            m.Xf = new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.Atan2(-d.Y, d.X), 0)), new Vector3(mid.X, 0, mid.Y));
            m.Box(new Vector3(0, y - 0.6f + 1.7f, 0), new Vector3(d.Length() + 0.05f, 3.4f, 1.0f), stone);
            if (i % 2 == 0)
            {
                m.Box(new Vector3(0, y + 1.5f + 0.35f, 0), new Vector3(d.Length() * 0.6f, 0.7f, 1.05f), stone.Lightened(0.06f));
            }
        }
        m.Xf = Transform3D.Identity;
    }

    private static Vector2 Closest(List<Vector2> road, List<Vector2> river)
    {
        float best = float.MaxValue;
        Vector2 res = road[0];
        foreach (Vector2 p in road)
        {
            float d = TerrainModel.DistToPolyline(p, river);
            if (d < best)
            {
                best = d;
                res = p;
            }
        }
        return res;
    }

    private static Vector2 RoadDirectionAt(List<Vector2> road, Vector2 p)
    {
        int best = 0;
        float bd = float.MaxValue;
        for (int i = 0; i < road.Count; i++)
        {
            float d = road[i].DistanceTo(p);
            if (d < bd)
            {
                bd = d;
                best = i;
            }
        }
        return (road[Math.Min(best + 1, road.Count - 1)] - road[Math.Max(best - 1, 0)]).Normalized();
    }

    private MeshInstance3D PlaceLandmark(string name, Mesh mesh, Vector3 pos, float yaw)
    {
        var mi = new MeshInstance3D
        {
            Name = name,
            Mesh = mesh,
            Position = pos,
            Rotation = new Vector3(0, yaw, 0),
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.92f, MetallicSpecular = 0.2f },
        };
        AddChild(mi);
        return mi;
    }

    private void BuildCastle()
    {
        Vector2 hp = TerrainModel.Hill;
        float y = 8.4f;
        Color stone = _profile.StoneColor.Darkened(0.04f);
        Color roof = new(0.22f, 0.36f, 0.58f);
        var m = new MeshBuilder();
        m.Box(new Vector3(0, 1.0f, 0), new Vector3(11f, 2.0f, 11f), stone.Darkened(0.12f));
        m.Box(new Vector3(0, 2.0f + 3.6f, 0), new Vector3(5.2f, 7.2f, 5.2f), stone.Lightened(0.05f));
        m.Box(new Vector3(0, 9.3f, 0), new Vector3(6.0f, 0.5f, 6.0f), stone.Darkened(0.1f));
        for (int i = 0; i < 8; i++)
        {
            float t = i * Mathf.Tau / 8;
            m.Box(new Vector3(Mathf.Cos(t) * 2.75f, 9.9f, Mathf.Sin(t) * 2.75f), new Vector3(0.9f, 0.9f, 0.9f), stone.Lightened(0.08f));
        }
        m.Pyramid(new Vector3(0, 9.55f, 0), 2.1f, 2.1f, 3.0f, roof);
        m.Box(new Vector3(0, 13.5f, 0), new Vector3(0.1f, 1.6f, 0.1f), Timber);
        m.Box(new Vector3(0.7f, 14.0f, 0), new Vector3(1.4f, 0.8f, 0.04f), _profile.BorderColor);
        for (int sx = -1; sx <= 1; sx += 2)
        {
            for (int sz = -1; sz <= 1; sz += 2)
            {
                Vector3 tp = new(sx * 5.4f, 1.8f, sz * 5.4f);
                m.Frustum(tp, 10, 1.7f, 1.45f, 6.0f, stone, smooth: true);
                m.Frustum(tp + new Vector3(0, 6.0f, 0), 10, 1.85f, 1.85f, 0.5f, stone.Darkened(0.08f));
                m.Cone(tp + new Vector3(0, 6.5f, 0), 10, 2.0f, 2.6f, roof, smooth: true);
            }
        }
        // curtain walls
        for (int s = -1; s <= 1; s += 2)
        {
            m.Box(new Vector3(s * 5.4f, 3.8f, 0), new Vector3(1.0f, 3.6f, 9.0f), stone);
            m.Box(new Vector3(0, 3.8f, s * 5.4f), new Vector3(9.0f, 3.6f, 1.0f), stone);
        }
        m.Box(new Vector3(0, 2.8f, 5.45f), new Vector3(2.2f, 2.2f, 1.4f), Timber.Darkened(0.2f));
        PlaceLandmark("Castle", m.Build(), new Vector3(hp.X, y, hp.Y), 0.3f);
    }

    private void BuildHarbour()
    {
        float x = 12f;
        float z = 40f;
        while (z < 90f && _terrain.Height(x, z) > 0.2f)
        {
            z += 0.5f;
        }

        var dock = new MeshBuilder();
        dock.Box(new Vector3(0, 0.25f, 4.5f), new Vector3(2.4f, 0.22f, 12f), Timber.Lightened(0.15f));
        dock.Box(new Vector3(5f, 0.25f, 10.2f), new Vector3(10f, 0.22f, 2.2f), Timber.Lightened(0.15f));
        for (int i = 0; i < 6; i++)
        {
            dock.Box(new Vector3(-1.1f, -0.4f, i * 2.2f), new Vector3(0.18f, 1.6f, 0.18f), Timber);
            dock.Box(new Vector3(1.1f, -0.4f, i * 2.2f), new Vector3(0.18f, 1.6f, 0.18f), Timber);
        }
        dock.Box(new Vector3(-2.2f, 0.9f, -1.5f), new Vector3(2.6f, 1.6f, 2.2f), Wall());
        dock.Gable(new Vector3(-2.2f, 1.7f, -1.5f), 3.0f, 1.4f, 1.1f, _profile.RoofColors[2]);
        for (int i = 0; i < 5; i++)
        {
            dock.Cylinder(new Vector3(0.6f + (i % 2) * 0.5f, 0.36f + (i / 3) * 0.7f, 2.6f + i * 0.7f), 8, 0.32f, 0.68f, Timber.Lightened(0.2f));
        }
        PlaceLandmark("Dock", dock.Build(), new Vector3(x, 0.15f, z - 1.5f), 0f);

        for (int i = 0; i < 3; i++)
        {
            var ship = new MeshBuilder();
            Color hull = new Color(0.40f, 0.26f, 0.16f).Jitter(_rng, 0.1f);
            ship.Box(new Vector3(0, 0.35f, 0), new Vector3(1.6f, 0.7f, 5.0f), hull);
            ship.Tri(new Vector3(-0.8f, 0.7f, 2.5f), new Vector3(0.8f, 0.7f, 2.5f), new Vector3(0, 0.6f, 4.0f), hull.Lightened(0.1f));
            ship.Tri(new Vector3(0.8f, 0.7f, -2.5f), new Vector3(-0.8f, 0.7f, -2.5f), new Vector3(0, 0.9f, -3.2f), hull.Lightened(0.1f));
            ship.Box(new Vector3(0, 0.78f, 0), new Vector3(1.4f, 0.1f, 4.8f), Timber.Lightened(0.2f));
            ship.Box(new Vector3(0, 3.0f, 0.2f), new Vector3(0.12f, 4.6f, 0.12f), Timber);
            ship.Quad(new Vector3(0, 5.0f, 0.3f), new Vector3(0, 1.4f, 0.3f), new Vector3(1.9f, 1.8f, 0.5f), new Vector3(1.9f, 4.6f, 0.5f), new Color(0.96f, 0.92f, 0.82f));
            ship.Quad(new Vector3(1.9f, 4.6f, 0.5f), new Vector3(1.9f, 1.8f, 0.5f), new Vector3(0, 1.4f, 0.3f), new Vector3(0, 5.0f, 0.3f), new Color(0.9f, 0.85f, 0.74f));
            var node = PlaceLandmark($"Ship{i}", ship.Build(), new Vector3(x + 9f + i * 7f, 0.0f, z + 8f + i * 4f), 0.5f + i * 0.9f);
            node.MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
            _bobbers.Add((node, i * 1.7f, 0.0f));
        }
    }

    private void BuildPopulation()
    {
        // marching column on the east road: unit presentation test (formation = MultiMesh, banner = strategic marker)
        var fig = new MeshBuilder();
        fig.Cylinder(Vector3.Zero, 6, 0.2f, 0.7f, new Color(0.30f, 0.30f, 0.34f));
        fig.Frustum(new Vector3(0, 0.7f, 0), 6, 0.26f, 0.2f, 0.7f, Colors.White);
        fig.Blob(new Vector3(0, 1.62f, 0), new Vector3(0.18f, 0.2f, 0.18f), new Color(0.9f, 0.74f, 0.6f), 6, 3, 0f, 1);
        fig.Blob(new Vector3(0, 1.72f, 0), new Vector3(0.21f, 0.14f, 0.21f), new Color(0.55f, 0.56f, 0.6f), 6, 3, 0f, 1);
        fig.Box(new Vector3(0.28f, 1.1f, 0), new Vector3(0.05f, 2.1f, 0.05f), Timber.Lightened(0.15f));
        fig.Box(new Vector3(-0.22f, 1.0f, 0.05f), new Vector3(0.06f, 0.5f, 0.4f), new Color(0.62f, 0.2f, 0.18f));

        var xf = new List<Transform3D>();
        var cl = new List<Color>();
        Vector2 start = new(34f, 21f);
        Vector2 dir = RoadDirectionAt(_terrain.RoadEast, start);
        Vector2 side = new(-dir.Y, dir.X);
        for (int r = 0; r < 6; r++)
        {
            for (int c = 0; c < 4; c++)
            {
                Vector2 p = start + dir * (r * 0.95f) + side * ((c - 1.5f) * 0.85f);
                xf.Add(new Transform3D(Basis.FromEuler(new Vector3(0, Mathf.Atan2(-dir.Y, dir.X) + Mathf.Pi / 2f, 0)), new Vector3(p.X, _terrain.Height(p.X, p.Y) + 0.08f, p.Y)));
                cl.Add(new Color(0.72f, 0.2f, 0.18f).Jitter(_rng, 0.05f));
            }
        }
        for (int i = 0; i < 40; i++)
        {
            Vector2 p = TerrainModel.Town + new Vector2(_rng.RandfRange(-14f, 14f), _rng.RandfRange(-12f, 14f));
            if (_terrain.Dirt(p.X, p.Y) < 0.4f || !IsBuildable(p.X, p.Y) || _terrain.RiverDistance(p.X, p.Y) < 6f)
            {
                continue;
            }
            xf.Add(new Transform3D(Basis.FromEuler(new Vector3(0, _rng.Randf() * Mathf.Tau, 0)).Scaled(Vector3.One * 0.8f), new Vector3(p.X, _terrain.Height(p.X, p.Y) + 0.05f, p.Y)));
            cl.Add(new Color[] { new(0.4f, 0.5f, 0.7f), new(0.7f, 0.6f, 0.3f), new(0.5f, 0.38f, 0.28f), new(0.62f, 0.7f, 0.5f) }[_rng.RandiRange(0, 3)]);
        }
        FillMulti(MakeMulti("People", fig.Build(), xf.Count, 85f), xf, cl);

        // strategic army token: shield on a pole, scaled with camera distance so it stays legible at Level A
        var tok = new MeshBuilder();
        tok.Cylinder(Vector3.Zero, 6, 0.12f, 4f, Timber);
        tok.Cylinder(new Vector3(0, 3.5f, 0), 12, 1.5f, 0.35f, new Color(0.72f, 0.2f, 0.18f));
        tok.Cylinder(new Vector3(0, 3.55f, 0), 12, 0.8f, 0.4f, new Color(0.95f, 0.85f, 0.4f));
        var tn = PlaceLandmark("ArmyToken", tok.Build(), new Vector3(start.X + dir.X * 2.5f, _terrain.Height(start.X, start.Y) + 1.8f, start.Y + dir.Y * 2.5f), 0f);
        tn.RotationDegrees = new Vector3(-90f, 0, 0);
        tn.RotationDegrees = Vector3.Zero;
        _scaleWithDistance.Add(tn);
    }

    private void BuildSmoke()
    {
        var shape = new ParticleProcessMaterial
        {
            Direction = new Vector3(0.35f, 1f, 0.1f),
            Spread = 12f,
            InitialVelocityMin = 0.7f,
            InitialVelocityMax = 1.2f,
            Gravity = new Vector3(0.25f, 0.05f, 0f),
            ScaleMin = 0.5f,
            ScaleMax = 1.1f,
            ScaleCurve = new CurveTexture { Curve = SmokeScale() },
            ColorRamp = new GradientTexture1D { Gradient = new Gradient { Colors = [new Color(0.82f, 0.82f, 0.82f, 0.0f), new Color(0.85f, 0.85f, 0.85f, 0.55f), new Color(0.92f, 0.92f, 0.92f, 0f)], Offsets = [0f, 0.2f, 1f] } },
        };
        var quad = new QuadMesh { Size = Vector2.One * 1.2f };
        quad.Material = new StandardMaterial3D
        {
            AlbedoTexture = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(1f, 0.5f), Width = 64, Height = 64, Gradient = new Gradient { Colors = [Colors.White, new Color(1, 1, 1, 0)], Offsets = [0.1f, 1f] } },
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            ParticlesAnimHFrames = 1,
            ParticlesAnimVFrames = 1,
        };
        int count = 0;
        foreach (Vector3 p in _chimneys)
        {
            if (count++ % 3 != 0)
            {
                continue;
            }
            AddChild(new GpuParticles3D
            {
                Name = "ChimneySmoke",
                Position = p,
                Amount = 14,
                Lifetime = 5.0,
                Preprocess = 6.0,
                ProcessMaterial = shape,
                DrawPass1 = quad,
                VisibilityRangeEnd = 100f,
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            });
        }
    }

    private static Curve SmokeScale()
    {
        var c = new Curve();
        c.AddPoint(new Vector2(0f, 0.4f));
        c.AddPoint(new Vector2(1f, 1.8f));
        return c;
    }
}
