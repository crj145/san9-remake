using Godot;

namespace San9.Client.Godot;

/// <summary>Builds the offline map colour layer from indexed source terrain and seasonal palettes.</summary>
public static class MobileAtlasMapRaster
{
    public const int RasterWidth = 3072;
    public const int WorldWidth = 12800;
    public const int WorldVerticalMargin = 64;

    public static Rgb[] ComputeColors(MobileAtlasTerrainData terrain, MobileAtlasMapData map, int season)
    {
        if ((uint)season >= (uint)terrain.Palettes.Length) throw new ArgumentOutOfRangeException(nameof(season));
        var cache = new Dictionary<int, Rgb>();
        var colors = new Rgb[map.ImageIndex.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            int image = map.ImageIndex[i], paletteIndex = map.PaletteIndex[i];
            int key = image * terrain.Palettes[season].Length + paletteIndex;
            if (!cache.TryGetValue(key, out var color)) cache.Add(key, color = Mean(terrain, season, image, paletteIndex));
            float shade = map.Shade[i];
            colors[i] = new((byte)Math.Clamp(color.R * shade, 0f, 255f),
                (byte)Math.Clamp(color.G * shade, 0f, 255f), (byte)Math.Clamp(color.B * shade, 0f, 255f));
        }
        return colors;
    }

    public static MobileAtlasRasterImage Render(MobileAtlasInstallation installation, int season,
        CancellationToken token)
    {
        var map = installation.Map;
        var colors = ComputeColors(installation.Terrain, map, season);
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        for (int y = 0; y <= map.Height; y++)
            for (int x = 0; x <= map.Width; x++)
            {
                float wx = (x - y) * 32f, wy = map.CornerY[y * (map.Width + 1) + x];
                minX = Math.Min(minX, wx); maxX = Math.Max(maxX, wx);
                minY = Math.Min(minY, wy); maxY = Math.Max(maxY, wy);
            }
        minX -= 32; maxX += 32; minY -= WorldVerticalMargin; maxY += WorldVerticalMargin;
        int width = RasterWidth;
        int height = Math.Max(1, (int)MathF.Ceiling(width * (maxY - minY) / (maxX - minX)));
        float scaleX = width / (maxX - minX), scaleY = height / (maxY - minY);
        byte[] pixels = new byte[width * height * 4];
        for (int i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = 26; pixels[i + 1] = 40; pixels[i + 2] = 32; pixels[i + 3] = 255;
        }

        Vector2 Point(int x, int y)
        {
            float wx = (x - y) * 32f - minX;
            float wy = map.CornerY[y * (map.Width + 1) + x] - minY;
            return new(wx * scaleX, wy * scaleY);
        }
        for (int y = 0; y < map.Height; y++)
        {
            token.ThrowIfCancellationRequested();
            for (int x = 0; x < map.Width; x++)
            {
                int index = y * map.Width + x;
                var top = Point(x, y);
                var right = Point(x + 1, y);
                var bottom = Point(x + 1, y + 1);
                var left = Point(x, y + 1);
                FillTriangle(pixels, width, height, top, right, bottom, colors[index]);
                FillTriangle(pixels, width, height, top, bottom, left, colors[index]);
            }
        }
        return new(width, height, pixels, new(minX, minY, maxX - minX, maxY - minY));
    }

    private static Rgb Mean(MobileAtlasTerrainData terrain, int season, int image, int paletteIndex)
    {
        byte[] pixels = terrain.LandPixels[image];
        byte[] palette = terrain.Palettes[season][paletteIndex];
        long r = 0, g = 0, b = 0;
        for (int i = 0; i < pixels.Length; i++)
        {
            int offset = pixels[i] * 4;
            r += palette[offset]; g += palette[offset + 1]; b += palette[offset + 2];
        }
        long count = Math.Max(1, pixels.Length);
        return new((byte)(r / count), (byte)(g / count), (byte)(b / count));
    }

    private static void FillTriangle(byte[] pixels, int width, int height, Vector2 a, Vector2 b, Vector2 c, Rgb color)
    {
        float minX = MathF.Max(0, MathF.Floor(MathF.Min(a.X, MathF.Min(b.X, c.X))));
        float maxX = MathF.Min(width - 1, MathF.Ceiling(MathF.Max(a.X, MathF.Max(b.X, c.X))));
        float minY = MathF.Max(0, MathF.Floor(MathF.Min(a.Y, MathF.Min(b.Y, c.Y))));
        float maxY = MathF.Min(height - 1, MathF.Ceiling(MathF.Max(a.Y, MathF.Max(b.Y, c.Y))));
        float area = Edge(a, b, c);
        if (MathF.Abs(area) < .001f) return;
        float sign = area < 0 ? -1 : 1;
        for (int y = (int)minY; y <= (int)maxY; y++)
            for (int x = (int)minX; x <= (int)maxX; x++)
            {
                var point = new Vector2(x + .5f, y + .5f);
                if (Edge(a, b, point) * sign < -.01f || Edge(b, c, point) * sign < -.01f ||
                    Edge(c, a, point) * sign < -.01f) continue;
                int offset = (y * width + x) * 4;
                pixels[offset] = color.R; pixels[offset + 1] = color.G; pixels[offset + 2] = color.B;
                pixels[offset + 3] = 255;
            }
    }

    private static float Edge(Vector2 a, Vector2 b, Vector2 point) =>
        (point.X - a.X) * (b.Y - a.Y) - (point.Y - a.Y) * (b.X - a.X);
}

public readonly record struct MobileAtlasRasterImage(int Width, int Height, byte[] Pixels,
    WorldRectangle WorldBounds);

public readonly record struct WorldRectangle(float X, float Y, float Width, float Height)
{
    public float EndX => X + Width;
    public float EndY => Y + Height;
    public Vector2 Center => new(X + Width / 2, Y + Height / 2);
}
