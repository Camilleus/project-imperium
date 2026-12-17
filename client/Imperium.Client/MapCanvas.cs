using System;
using System.Collections.Generic;
using Godot;
using Imperium.Api;
using Imperium.Client.Logic;

namespace Imperium.Client;

/// <summary>
/// Province-level 2D map. Reads only <see cref="WorldSnapshot"/>; the cell grid is painted once into a soft texture
/// (owner pigment x terrain tone x hand-made-looking grain), then borders, terrain marks, rivers and settlements are drawn over it.
/// </summary>
public partial class MapCanvas : Control
{
    private const int PixelsPerCell = 6;
    private const float Margin = 28f;

    private WorldSnapshot? _snapshot;
    private MapGeometry? _geometry;
    private ImageTexture? _texture;
    private float _scale = 1f;
    private Vector2 _origin;
    private int _hover;
    private int _selected;
    private PoliticalMapView? _past;
    private int[] _highlight = Array.Empty<int>();

    public event Action<int>? ProvinceSelected;

    public int SelectedProvince => _selected;

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Stop;
        ClipContents = true;
        Resized += Layout;
    }

    public void ShowWorld(WorldSnapshot snapshot)
    {
        bool newMap = _snapshot is null || !ReferenceEquals(_snapshot.Map, snapshot.Map);
        _snapshot = snapshot;
        if (newMap)
        {
            Rebuild();
            Layout();
        }
        QueueRedraw();
    }

    /// <summary>Shows the political map as it was at a past tick, or the live map when <paramref name="past"/> is null. Presentation only.</summary>
    public void ShowHistory(PoliticalMapView? past)
    {
        bool same = ReferenceEquals(past, _past) || (past is not null && _past is not null && SameHoldings(past, _past));
        _past = past;
        if (!same && _snapshot is not null)
        {
            Rebuild();
        }
        QueueRedraw();
    }

    public void Highlight(IEnumerable<int> provinces)
    {
        _highlight = System.Linq.Enumerable.ToArray(provinces);
        QueueRedraw();
    }

    private static bool SameHoldings(PoliticalMapView a, PoliticalMapView b)
    {
        if (a.Provinces.Length != b.Provinces.Length) return false;
        for (int i = 0; i < a.Provinces.Length; i++)
        {
            if (a.Provinces[i].Owner != b.Provinces[i].Owner || a.Provinces[i].Controller != b.Provinces[i].Controller) return false;
        }
        return true;
    }

    private int OwnerOf(int province) => _past is not null ? _past.Provinces[province - 1].Owner.Value : _snapshot!.Provinces[province - 1].Owner.Value;

    private void Rebuild()
    {
        _geometry = new MapGeometry(_snapshot!.Map, OwnerOf);
        _texture = PaintBase(_snapshot);
    }

    public void Select(int province)
    {
        _selected = province;
        ProvinceSelected?.Invoke(province);
        QueueRedraw();
    }

    public Vector2 CellCentre(int x, int y) => _origin + new Vector2(x + 0.5f, y + 0.5f) * _scale;

    public override void _GuiInput(InputEvent @event)
    {
        if (_geometry is null) return;
        if (@event is InputEventMouseMotion motion)
        {
            int hover = ProvinceAtLocal(motion.Position);
            if (hover != _hover)
            {
                _hover = hover;
                QueueRedraw();
            }
        }
        else if (@event is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            int province = ProvinceAtLocal(click.Position);
            if (province != 0) Select(province);
            AcceptEvent();
        }
    }

    public override void _Notification(int what)
    {
        if (what == NotificationMouseExit && _hover != 0)
        {
            _hover = 0;
            QueueRedraw();
        }
    }

    private int ProvinceAtLocal(Vector2 local)
    {
        if (_geometry is null) return 0;
        Vector2 cell = (local - _origin) / _scale;
        return _geometry.ProvinceAtPoint(cell.X, cell.Y);
    }

    private void Layout()
    {
        if (_geometry is null) return;
        Vector2 room = Size - new Vector2(Margin * 2, Margin * 2);
        _scale = MathF.Max(4f, MathF.Min(room.X / _geometry.Width, room.Y / _geometry.Height));
        _origin = (Size - new Vector2(_geometry.Width, _geometry.Height) * _scale) / 2f;
        QueueRedraw();
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Palette.Table);
        if (_snapshot is null || _geometry is null || _texture is null) return;

        Vector2 mapSize = new Vector2(_geometry.Width, _geometry.Height) * _scale;
        DrawRect(new Rect2(_origin - new Vector2(18, 18), mapSize + new Vector2(36, 36)), Palette.Parchment);
        DrawRect(new Rect2(_origin - new Vector2(10, 10), mapSize + new Vector2(20, 20)), Palette.Sea);
        DrawRect(new Rect2(_origin - new Vector2(4, 4), mapSize + new Vector2(8, 8)), Palette.SeaShallow);
        DrawTextureRect(_texture, new Rect2(_origin, mapSize), false);

        foreach (Edge e in _geometry.Edges)
        {
            if (!e.CountryBorder) DrawLine(Vertex(e.X1, e.Y1), Vertex(e.X2, e.Y2), new Color(Palette.Ink, 0.55f), 1.5f);
        }
        foreach (Edge e in _geometry.Edges)
        {
            if (e.CountryBorder) DrawLine(Vertex(e.X1, e.Y1), Vertex(e.X2, e.Y2), Palette.Ink, 3.5f);
        }

        foreach (ProvinceView p in _snapshot.Provinces) DrawTerrainMarks(p);
        foreach (ProvinceView p in _snapshot.Provinces)
        {
            if (p.HasRiver) DrawRiver(p);
        }

        if (_hover != 0 && _hover != _selected) DrawOutline(_hover, new Color(1f, 1f, 1f, 0.8f), 3f);
        if (_past is not null)
        {
            foreach (ProvinceHoldingView h in _past.Provinces)
            {
                if (h.Owner != h.Controller) DrawOutline(h.Province.Value, Palette.Country(h.Controller.Value), 4f);
            }
        }
        foreach (int province in _highlight) DrawOutline(province, new Color(1f, 0.95f, 0.6f), 6f);
        if (_selected != 0) DrawOutline(_selected, Palette.Gold, 5f);

        Font font = ThemeDB.FallbackFont;
        foreach (ProvinceView p in _snapshot.Provinces)
        {
            Vector2 at = CellCentre(p.CenterX, p.CenterY) + new Vector2(0, -_scale * 1.1f);
            DrawStringOutline(font, at - new Vector2(60, 0), p.Name, HorizontalAlignment.Center, 120, 11, 3, new Color(Palette.Ink, 0.85f));
            DrawString(font, at - new Vector2(60, 0), p.Name, HorizontalAlignment.Center, 120, 11, new Color(Palette.Parchment, 0.85f));
        }
        foreach (SettlementView s in _snapshot.Settlements) DrawSettlement(s, font);
    }

    private Vector2 Vertex(int x, int y) => _origin + new Vector2(x, y) * _scale;

    private void DrawOutline(int province, Color color, float width)
    {
        if (_geometry is null) return;
        foreach (Edge e in _geometry.OutlineOf(province)) DrawLine(Vertex(e.X1, e.Y1), Vertex(e.X2, e.Y2), color, width);
    }

    private static uint Hash(int a, int b, int c)
    {
        uint h = (uint)(a * 73856093) ^ (uint)(b * 19349663) ^ (uint)(c * 83492791);
        h ^= h >> 13;
        h *= 0x5bd1e995;
        h ^= h >> 15;
        return h;
    }

    private ImageTexture PaintBase(WorldSnapshot s)
    {
        int w = s.Map.Width * PixelsPerCell;
        int h = s.Map.Height * PixelsPerCell;
        var image = Image.CreateEmpty(w, h, false, Image.Format.Rgba8);
        for (int py = 0; py < h; py++)
        {
            for (int px = 0; px < w; px++)
            {
                int cx = px / PixelsPerCell;
                int cy = py / PixelsPerCell;
                ProvinceView p = s.Provinces[s.Map.CellProvince[cy * s.Map.Width + cx] - 1];
                Color baseColor = Palette.Terrain(p.Terrain, Palette.Country(OwnerOf(p.Id.Value)));
                float coarse = (Hash(cx, cy, p.Id.Value) & 0xFF) / 255f - 0.5f;
                float grain = (Hash(px, py, 7) & 0xFF) / 255f - 0.5f;
                float light = 1f + coarse * 0.10f + grain * 0.05f - (py % PixelsPerCell == 0 ? 0.015f : 0f);
                image.SetPixel(px, py, new Color(baseColor.R * light, baseColor.G * light, baseColor.B * light));
            }
        }
        var texture = ImageTexture.CreateFromImage(image);
        TextureFilter = TextureFilterEnum.Linear;
        return texture;
    }

    private void DrawTerrainMarks(ProvinceView p)
    {
        if (_geometry is null) return;
        Color ink = new(Palette.Ink, 0.55f);
        for (int y = 0; y < _geometry.Height; y++)
        {
            for (int x = 0; x < _geometry.Width; x++)
            {
                if (_geometry.ProvinceAt(x, y) != p.Id.Value) continue;
                uint h = Hash(x, y, 31);
                if (h % 9 != 0) continue;
                if (Math.Abs(x - p.CenterX) + Math.Abs(y - p.CenterY) < 2) continue;
                Vector2 c = CellCentre(x, y);
                float u = _scale * 0.34f;
                switch (p.Terrain)
                {
                    case "mountains":
                        DrawColoredPolygon(new[] { c + new Vector2(-u, u * 0.8f), c + new Vector2(0, -u * 1.1f), c + new Vector2(u, u * 0.8f) }, new Color(0.40f, 0.38f, 0.38f, 0.9f));
                        DrawColoredPolygon(new[] { c + new Vector2(0, -u * 1.1f), c + new Vector2(u * 0.45f, -u * 0.1f), c + new Vector2(-u * 0.1f, -u * 0.25f) }, new Color(0.95f, 0.95f, 0.95f, 0.8f));
                        break;
                    case "hills":
                        DrawArc(c, u, MathF.PI, MathF.Tau, 10, ink, 1.6f);
                        break;
                    case "forest":
                        DrawCircle(c, u * 0.85f, new Color(0.15f, 0.30f, 0.16f, 0.85f));
                        DrawCircle(c + new Vector2(-u * 0.25f, -u * 0.3f), u * 0.45f, new Color(0.30f, 0.46f, 0.26f, 0.7f));
                        break;
                    case "steppe":
                        DrawLine(c + new Vector2(-u * 0.5f, 0), c + new Vector2(u * 0.5f, 0), new Color(0.55f, 0.45f, 0.20f, 0.7f), 1.2f);
                        break;
                    default:
                        DrawLine(c + new Vector2(-u * 0.4f, 0), c + new Vector2(0, -u * 0.6f), new Color(0.42f, 0.50f, 0.22f, 0.6f), 1.2f);
                        DrawLine(c + new Vector2(0, -u * 0.6f), c + new Vector2(u * 0.4f, 0), new Color(0.42f, 0.50f, 0.22f, 0.6f), 1.2f);
                        break;
                }
            }
        }
    }

    private void DrawRiver(ProvinceView p)
    {
        if (_geometry is null) return;
        int left = p.CenterX;
        int right = p.CenterX;
        while (_geometry.ProvinceAt(left - 1, p.CenterY) == p.Id.Value) left--;
        while (_geometry.ProvinceAt(right + 1, p.CenterY) == p.Id.Value) right++;
        var points = new List<Vector2>();
        for (int x = left; x <= right + 1; x++)
        {
            float wobble = ((Hash(x, p.CenterY, 5) & 0xFF) / 255f - 0.5f) * 0.9f;
            points.Add(_origin + new Vector2(x, p.CenterY + 0.5f + wobble) * _scale);
        }
        if (points.Count >= 2) DrawPolyline(points.ToArray(), Palette.River, Math.Max(2f, _scale * 0.22f), true);
    }

    private void DrawSettlement(SettlementView s, Font font)
    {
        Vector2 c = CellCentre(s.X, s.Y);
        float u = _scale * (s.Kind == "city" ? 0.62f : s.Kind == "town" ? 0.46f : 0.32f);
        Color wall = Palette.Parchment;
        Color roof = new(0.55f, 0.20f, 0.16f);
        Color line = Palette.Ink;
        DrawCircle(c + new Vector2(0, u * 0.5f), u * 1.5f, new Color(0, 0, 0, 0.25f));
        if (s.Kind == "city")
        {
            DrawRect(new Rect2(c + new Vector2(-u, -u * 0.5f), new Vector2(u * 2, u * 1.5f)), wall);
            for (int i = 0; i < 3; i++) DrawRect(new Rect2(c + new Vector2(-u + i * u * 0.78f, -u * 0.95f), new Vector2(u * 0.44f, u * 0.45f)), wall);
            DrawRect(new Rect2(c + new Vector2(-u * 0.22f, u * 0.2f), new Vector2(u * 0.44f, u * 0.8f)), line);
            DrawRect(new Rect2(c + new Vector2(-u, -u * 0.5f), new Vector2(u * 2, u * 1.5f)), line, false, 1.6f);
        }
        else
        {
            DrawRect(new Rect2(c + new Vector2(-u, -u * 0.2f), new Vector2(u * 2, u * 1.1f)), wall);
            DrawColoredPolygon(new[] { c + new Vector2(-u * 1.2f, -u * 0.2f), c + new Vector2(0, -u * 1.2f), c + new Vector2(u * 1.2f, -u * 0.2f) }, roof);
            DrawRect(new Rect2(c + new Vector2(-u, -u * 0.2f), new Vector2(u * 2, u * 1.1f)), line, false, 1.4f);
        }
        float width = 140f;
        Vector2 at = c + new Vector2(-width / 2, u * 2.1f + 8);
        DrawStringOutline(font, at, s.Name, HorizontalAlignment.Center, width, 12, 4, new Color(Palette.Ink, 0.9f));
        DrawString(font, at, s.Name, HorizontalAlignment.Center, width, 12, s.Kind == "city" ? Palette.Gold : Palette.Parchment);
    }
}
