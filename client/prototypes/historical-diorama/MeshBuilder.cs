using System;
using System.Collections.Generic;
using Godot;

namespace Imperium.Prototypes.Diorama;

/// <summary>Builds one ArrayMesh with per-vertex colours. Faces are submitted counter-clockwise seen from outside.</summary>
public sealed class MeshBuilder
{
    private readonly List<Vector3> _vertices = new();
    private readonly List<Vector3> _normals = new();
    private readonly List<Color> _colors = new();

    public Transform3D Xf { get; set; } = Transform3D.Identity;

    public int TriangleCount => _vertices.Count / 3;

    public void Tri(Vector3 a, Vector3 b, Vector3 c, Color color, Vector3? na = null, Vector3? nb = null, Vector3? nc = null)
    {
        a = Xf * a;
        b = Xf * b;
        c = Xf * c;
        Vector3 n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-10f)
        {
            return;
        }

        n = n.Normalized();
        _vertices.Add(a);
        _vertices.Add(c);
        _vertices.Add(b);
        _normals.Add(na.HasValue ? (Xf.Basis * na.Value).Normalized() : n);
        _normals.Add(nc.HasValue ? (Xf.Basis * nc.Value).Normalized() : n);
        _normals.Add(nb.HasValue ? (Xf.Basis * nb.Value).Normalized() : n);
        _colors.Add(color);
        _colors.Add(color);
        _colors.Add(color);
    }

    public void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
    {
        Tri(a, b, c, color);
        Tri(a, c, d, color);
    }

    public void Box(Vector3 center, Vector3 size, Color color, bool bottom = false)
    {
        Vector3 h = size * 0.5f;
        float x0 = center.X - h.X, x1 = center.X + h.X;
        float y0 = center.Y - h.Y, y1 = center.Y + h.Y;
        float z0 = center.Z - h.Z, z1 = center.Z + h.Z;
        Quad(new(x0, y1, z1), new(x1, y1, z1), new(x1, y1, z0), new(x0, y1, z0), color.Lightened(0.08f));
        Quad(new(x0, y0, z1), new(x1, y0, z1), new(x1, y1, z1), new(x0, y1, z1), color);
        Quad(new(x1, y0, z0), new(x0, y0, z0), new(x0, y1, z0), new(x1, y1, z0), color.Darkened(0.06f));
        Quad(new(x1, y0, z1), new(x1, y0, z0), new(x1, y1, z0), new(x1, y1, z1), color.Darkened(0.03f));
        Quad(new(x0, y0, z0), new(x0, y0, z1), new(x0, y1, z1), new(x0, y1, z0), color.Darkened(0.09f));
        if (bottom)
        {
            Quad(new(x0, y0, z0), new(x1, y0, z0), new(x1, y0, z1), new(x0, y0, z1), color.Darkened(0.3f));
        }
    }

    /// <summary>Gable roof: ridge along local X, base at y.</summary>
    public void Gable(Vector3 baseCenter, float length, float halfWidth, float height, Color color)
    {
        float hl = length * 0.5f;
        Vector3 a0 = baseCenter + new Vector3(-hl, 0, -halfWidth), b0 = baseCenter + new Vector3(-hl, 0, halfWidth), r0 = baseCenter + new Vector3(-hl, height, 0);
        Vector3 a1 = baseCenter + new Vector3(hl, 0, -halfWidth), b1 = baseCenter + new Vector3(hl, 0, halfWidth), r1 = baseCenter + new Vector3(hl, height, 0);
        Quad(b0, b1, r1, r0, color.Lightened(0.05f));
        Quad(a1, a0, r0, r1, color.Darkened(0.12f));
        Tri(b1, a1, r1, color.Darkened(0.2f));
        Tri(a0, b0, r0, color.Darkened(0.2f));
    }

    public void Pyramid(Vector3 baseCenter, float halfX, float halfZ, float height, Color color)
    {
        Vector3 p00 = baseCenter + new Vector3(-halfX, 0, -halfZ), p10 = baseCenter + new Vector3(halfX, 0, -halfZ);
        Vector3 p11 = baseCenter + new Vector3(halfX, 0, halfZ), p01 = baseCenter + new Vector3(-halfX, 0, halfZ);
        Vector3 apex = baseCenter + new Vector3(0, height, 0);
        Tri(p01, p11, apex, color);
        Tri(p10, p00, apex, color.Darkened(0.14f));
        Tri(p11, p10, apex, color.Darkened(0.06f));
        Tri(p00, p01, apex, color.Darkened(0.1f));
    }

    public void Frustum(Vector3 baseCenter, int sides, float r0, float r1, float height, Color color, bool smooth = false)
    {
        for (int i = 0; i < sides; i++)
        {
            float t0 = i * Mathf.Tau / sides, t1 = (i + 1) * Mathf.Tau / sides;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(t0) * r0, 0, Mathf.Sin(t0) * r0);
            Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(t1) * r0, 0, Mathf.Sin(t1) * r0);
            Vector3 u0 = baseCenter + new Vector3(Mathf.Cos(t0) * r1, height, Mathf.Sin(t0) * r1);
            Vector3 u1 = baseCenter + new Vector3(Mathf.Cos(t1) * r1, height, Mathf.Sin(t1) * r1);
            Color c = color.Darkened(0.12f * (0.5f + 0.5f * Mathf.Sin(t0 + 1.0f)));
            if (smooth)
            {
                Vector3 n0 = new(Mathf.Cos(t0), 0.2f, Mathf.Sin(t0)), n1 = new(Mathf.Cos(t1), 0.2f, Mathf.Sin(t1));
                Tri(b1, b0, u0, c, n1, n0, n0);
                Tri(b1, u0, u1, c, n1, n0, n1);
            }
            else
            {
                Quad(b1, b0, u0, u1, c);
            }
        }
    }

    public void Cylinder(Vector3 baseCenter, int sides, float r, float height, Color color) => Frustum(baseCenter, sides, r, r, height, color);

    public void Cone(Vector3 baseCenter, int sides, float r, float height, Color color, bool smooth = false)
    {
        Vector3 apex = baseCenter + new Vector3(0, height, 0);
        for (int i = 0; i < sides; i++)
        {
            float t0 = i * Mathf.Tau / sides, t1 = (i + 1) * Mathf.Tau / sides;
            Vector3 b0 = baseCenter + new Vector3(Mathf.Cos(t0) * r, 0, Mathf.Sin(t0) * r);
            Vector3 b1 = baseCenter + new Vector3(Mathf.Cos(t1) * r, 0, Mathf.Sin(t1) * r);
            Color c = color.Darkened(0.14f * (0.5f + 0.5f * Mathf.Sin(t0 + 1.0f)));
            if (smooth)
            {
                Vector3 n0 = new(Mathf.Cos(t0), 0.6f, Mathf.Sin(t0)), n1 = new(Mathf.Cos(t1), 0.6f, Mathf.Sin(t1));
                Vector3 nm = (n0 + n1).Normalized() + Vector3.Up * 0.4f;
                Tri(b1, b0, apex, c, n1, n0, nm.Normalized());
            }
            else
            {
                Tri(b1, b0, apex, c);
            }
        }
    }

    /// <summary>Smooth-shaded squashed sphere used for foliage, bushes, rocks, haystacks.</summary>
    public void Blob(Vector3 center, Vector3 radii, Color color, int segments = 8, int rings = 5, float jitter = 0f, int seed = 0)
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)seed };
        var pts = new Vector3[rings + 1, segments + 1];
        for (int i = 0; i <= rings; i++)
        {
            float lat = Mathf.Pi * (-0.5f + (float)i / rings);
            for (int j = 0; j <= segments; j++)
            {
                float lon = Mathf.Tau * (j % segments) / segments;
                float k = 1f + (i is > 0 && i < rings ? rng.RandfRange(-jitter, jitter) : 0f);
                pts[i, j] = new Vector3(Mathf.Cos(lat) * Mathf.Cos(lon) * k, Mathf.Sin(lat), Mathf.Cos(lat) * Mathf.Sin(lon) * k);
            }
            if (jitter > 0f)
            {
                pts[i, segments] = pts[i, 0];
            }
        }

        for (int i = 0; i < rings; i++)
        {
            for (int j = 0; j < segments; j++)
            {
                Vector3 a = pts[i, j + 1], b = pts[i, j], c = pts[i + 1, j], d = pts[i + 1, j + 1];
                Color shade = color.Lightened(0.22f * Mathf.Max(0, (a.Y + c.Y) * 0.5f)).Darkened(0.08f * (j % 2));
                Vector3 wa = center + a * radii, wb = center + b * radii, wc = center + c * radii, wd = center + d * radii;
                Tri(wa, wb, wc, shade, a, b, c);
                Tri(wa, wc, wd, shade, a, c, d);
            }
        }
    }

    public ArrayMesh Build()
    {
        var mesh = new ArrayMesh();
        if (_vertices.Count == 0)
        {
            return mesh;
        }

        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = _vertices.ToArray();
        arrays[(int)Mesh.ArrayType.Normal] = _normals.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = _colors.ToArray();
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }
}

public static class ColorExt
{
    public static Color Jitter(this Color c, RandomNumberGenerator rng, float amount)
    {
        float k = 1f + rng.RandfRange(-amount, amount);
        return new Color(Math.Clamp(c.R * k, 0, 1), Math.Clamp(c.G * k, 0, 1), Math.Clamp(c.B * k, 0, 1), c.A);
    }
}
