using System.Collections.Generic;
using Godot;

namespace Imperium.Prototypes.Diorama;

/// <summary>Deterministic procedural landscape: height, river, masks. Prototype-only stand-in for generated map data.</summary>
public sealed class TerrainModel
{
    public const float Half = 100f;
    public static readonly Vector2 Town = new(0f, 20f);
    public static readonly Vector2 Hill = new(-52f, -6f);
    public const float TownHeight = 3.4f;

    private readonly FastNoiseLite _base = new() { Seed = 7, Frequency = 0.011f, FractalOctaves = 4, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth };
    private readonly FastNoiseLite _detail = new() { Seed = 21, Frequency = 0.045f, FractalOctaves = 3, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth };
    private readonly FastNoiseLite _forest = new() { Seed = 99, Frequency = 0.028f, FractalOctaves = 2, NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth };

    public List<Vector2> River { get; } = BuildSpline(new Vector2[]
    {
        new(-6, -105), new(-14, -70), new(-8, -45), new(4, -28), new(24, -12), new(34, 6), new(30, 28), new(32, 44), new(40, 60), new(44, 80),
    });

    public List<Vector2> RoadEast { get; } = BuildSpline(new Vector2[] { new(0, 20), new(14, 22), new(30, 22), new(50, 18), new(76, 24), new(104, 20) });
    public List<Vector2> RoadWest { get; } = BuildSpline(new Vector2[] { new(0, 20), new(-16, 18), new(-30, 8), new(-44, -2), new(-52, -6) });
    public List<Vector2> RoadSouth { get; } = BuildSpline(new Vector2[] { new(0, 20), new(-2, 32), new(2, 44), new(10, 54) });

    public List<Vector2> Border { get; } = BuildSpline(new Vector2[]
    {
        new(-98, -40), new(-70, -64), new(-30, -76), new(10, -68), new(40, -78), new(78, -62), new(86, -20), new(74, 18), new(80, 52), new(60, 76),
    });

    public static List<Vector2> BuildSpline(Vector2[] pts, int sub = 8)
    {
        var res = new List<Vector2>();
        for (int i = 0; i < pts.Length - 1; i++)
        {
            Vector2 p0 = pts[System.Math.Max(i - 1, 0)], p1 = pts[i], p2 = pts[i + 1], p3 = pts[System.Math.Min(i + 2, pts.Length - 1)];
            for (int s = 0; s < sub; s++)
            {
                float t = (float)s / sub;
                res.Add(0.5f * (2f * p1 + (-p0 + p2) * t + (2f * p0 - 5f * p1 + 4f * p2 - p3) * t * t + (-p0 + 3f * p1 - 3f * p2 + p3) * t * t * t));
            }
        }
        res.Add(pts[^1]);
        return res;
    }

    public static float DistToPolyline(Vector2 p, List<Vector2> line)
    {
        float best = float.MaxValue;
        for (int i = 0; i < line.Count - 1; i++)
        {
            Vector2 a = line[i], b = line[i + 1], ab = b - a;
            float t = Mathf.Clamp((p - a).Dot(ab) / ab.LengthSquared(), 0f, 1f);
            best = Mathf.Min(best, p.DistanceTo(a + ab * t));
        }
        return best;
    }

    public float Height(float x, float z)
    {
        float r = new Vector2(x, z).Length() / Half;
        float n = (_base.GetNoise2D(x, z) + 1f) * 0.5f;
        float d = _detail.GetNoise2D(x, z);
        float h = n * 11f + d * 1.6f;

        float north = Mathf.SmoothStep(-20f, -75f, z);
        h += north * (14f + 22f * Mathf.Pow(Mathf.Max(0f, n - 0.25f), 0.9f) * 2.2f);

        float coast = Mathf.SmoothStep(42f, 78f, z + d * 10f);
        h -= coast * 16f;
        h -= Mathf.SmoothStep(0.8f, 1.12f, r) * 14f;

        Vector2 p = new(x, z);

        float hillD = p.DistanceTo(Hill);
        h = Mathf.Lerp(h, 8.4f + d * 0.4f, 1f - Mathf.SmoothStep(8f, 15f, hillD));

        float townD = p.DistanceTo(Town);
        h = Mathf.Lerp(h, TownHeight + d * 0.35f, 1f - Mathf.SmoothStep(18f, 42f, townD));

        float riv = DistToPolyline(p, River);
        h -= 2.2f * Mathf.Exp(-(riv * riv) / (2f * 3.2f * 3.2f));
        return h;
    }

    public Vector3 Normal(float x, float z)
    {
        const float e = 0.6f;
        float hl = Height(x - e, z), hr = Height(x + e, z), hd = Height(x, z - e), hu = Height(x, z + e);
        return new Vector3(hl - hr, 2f * e, hd - hu).Normalized();
    }

    public float Slope(float x, float z) => 1f - Normal(x, z).Y;

    public float Dirt(float x, float z)
    {
        Vector2 p = new(x, z);
        float d = 1f - Mathf.SmoothStep(14f, 24f, p.DistanceTo(Town));
        float road = Mathf.Min(DistToPolyline(p, RoadEast), Mathf.Min(DistToPolyline(p, RoadWest), DistToPolyline(p, RoadSouth)));
        float rd = 1f - Mathf.SmoothStep(0.9f, 1.7f, road);
        float hillTop = 1f - Mathf.SmoothStep(10f, 17f, p.DistanceTo(Hill));
        return Mathf.Clamp(Mathf.Max(d * 0.85f, Mathf.Max(rd, hillTop * 0.7f)), 0f, 1f);
    }

    public float Farm(float x, float z)
    {
        float h = Height(x, z);
        float townD = new Vector2(x, z).DistanceTo(Town);
        float ring = Mathf.SmoothStep(20f, 27f, townD) * (1f - Mathf.SmoothStep(46f, 62f, townD));
        float flat = 1f - Mathf.SmoothStep(0.03f, 0.1f, Slope(x, z));
        float nearWater = Mathf.SmoothStep(1.0f, 1.8f, h);
        float inland = 1f - Mathf.SmoothStep(-20f, -4f, -z);
        return Mathf.Clamp(ring * flat * nearWater * (0.55f + 0.45f * _forest.GetNoise2D(x * 2f, z * 2f + 50f)) * 1.4f, 0f, 1f) * (inland > -1f ? 1f : 0f);
    }

    public float Forest(float x, float z)
    {
        float h = Height(x, z);
        float f = Mathf.SmoothStep(-0.05f, 0.3f, _forest.GetNoise2D(x, z));
        float alt = Mathf.SmoothStep(1.4f, 3.5f, h) * (1f - Mathf.SmoothStep(18f, 26f, h));
        float slope = 1f - Mathf.SmoothStep(0.22f, 0.4f, Slope(x, z));
        float clear = Mathf.SmoothStep(16f, 26f, new Vector2(x, z).DistanceTo(Town));
        float road = Mathf.Min(DistToPolyline(new Vector2(x, z), RoadEast), Mathf.Min(DistToPolyline(new Vector2(x, z), RoadWest), DistToPolyline(new Vector2(x, z), RoadSouth)));
        float hill = Mathf.SmoothStep(10f, 16f, new Vector2(x, z).DistanceTo(Hill));
        return f * alt * slope * clear * Mathf.SmoothStep(1.4f, 2.8f, road) * hill * (1f - Farm(x, z));
    }

    public float RiverDistance(float x, float z) => DistToPolyline(new Vector2(x, z), River);
}
