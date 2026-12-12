using System;
using System.Collections.Generic;
using Imperium.Api;

namespace Imperium.Client.Logic;

/// <summary>An axis-aligned unit edge between two grid vertices, in cell coordinates.</summary>
public readonly record struct Edge(int X1, int Y1, int X2, int Y2, int ProvinceA, int ProvinceB, bool CountryBorder);

/// <summary>Godot-free view geometry over a <see cref="MapView"/>: cell lookup and province/country border edges.</summary>
public sealed class MapGeometry
{
    private readonly MapView _map;
    private readonly List<Edge> _edges = new();
    private readonly Dictionary<int, List<Edge>> _outlines = new();

    public MapGeometry(MapView map, Func<int, int> ownerOfProvince)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(ownerOfProvince);
        _map = map;
        for (int y = 0; y < map.Height; y++)
        {
            for (int x = 0; x < map.Width; x++)
            {
                int here = map.CellProvince[y * map.Width + x];
                if (x + 1 < map.Width) AddEdge(here, map.CellProvince[y * map.Width + x + 1], x + 1, y, x + 1, y + 1, ownerOfProvince);
                if (y + 1 < map.Height) AddEdge(here, map.CellProvince[(y + 1) * map.Width + x], x, y + 1, x + 1, y + 1, ownerOfProvince);
            }
        }
    }

    public int Width => _map.Width;

    public int Height => _map.Height;

    public IReadOnlyList<Edge> Edges => _edges;

    /// <summary>Province id at a cell, or 0 outside the map.</summary>
    public int ProvinceAt(int x, int y) => x < 0 || y < 0 || x >= _map.Width || y >= _map.Height ? 0 : _map.CellProvince[y * _map.Width + x];

    /// <summary>Province id at a continuous map position given in cell units, or 0 outside the map.</summary>
    public int ProvinceAtPoint(double cellX, double cellY) => ProvinceAt((int)Math.Floor(cellX), (int)Math.Floor(cellY));

    /// <summary>All border edges of one province, including the ones against another country.</summary>
    public IReadOnlyList<Edge> OutlineOf(int province) => _outlines.TryGetValue(province, out List<Edge>? list) ? list : Array.Empty<Edge>();

    private void AddEdge(int a, int b, int x1, int y1, int x2, int y2, Func<int, int> owner)
    {
        if (a == b) return;
        var edge = new Edge(x1, y1, x2, y2, a, b, owner(a) != owner(b));
        _edges.Add(edge);
        Outline(a).Add(edge);
        Outline(b).Add(edge);
    }

    private List<Edge> Outline(int province)
    {
        if (!_outlines.TryGetValue(province, out List<Edge>? list)) _outlines[province] = list = new List<Edge>();
        return list;
    }
}
