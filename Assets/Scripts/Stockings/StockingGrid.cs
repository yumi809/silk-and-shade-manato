using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed class StockingGrid
{
    public readonly Vector3[] weights;
    public readonly int[] indices;
    // Each band includes the full reach of a grab centred anywhere in it.
    // Keep source order so seam hits and constraint accumulation stay stable.
    const float BandHeight = .12f;
    public const float MaxRadius = .119f;
    readonly Dictionary<int, List<int>> nearby = new Dictionary<int, List<int>>();
    readonly Tile[] tiles;
    public readonly int[] weld;
    public int TileCount => tiles.Length;
    public int WeldCount { get; private set; }
    public Tile GetTile(int index) => tiles[index];
    public List<int> Nearby(float height) => nearby[Mathf.FloorToInt(height / BandHeight)];
    public struct Tile
    {
        public int triangle;
        public Bounds bounds;
        public int weldStart;
    }

    public StockingGrid(BinaryReader reader, Vector4[] bind, int[] triangles)
    {
        weights = new Vector3[reader.ReadInt32()];
        for (int i = 0; i < weights.Length; i++)
            weights[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        indices = new int[reader.ReadInt32()];
        for (int i = 0; i < indices.Length; i++)
            indices[i] = reader.ReadInt32();
        tiles = new Tile[reader.ReadInt32()];
        weld = new int[tiles.Length * weights.Length];
        for (int i = 0; i < tiles.Length; i++)
        {
            int triangle = reader.ReadInt32();
            var bounds = new Bounds(bind[triangles[triangle]], Vector3.zero);
            bounds.Encapsulate((Vector3)bind[triangles[triangle+1]]);
            bounds.Encapsulate((Vector3)bind[triangles[triangle+2]]);
            var tile = new Tile
            {
                triangle = triangle,
                bounds = bounds,
                weldStart = i * weights.Length
            };
            for (int j = 0; j < weights.Length; j++)
            {
                weld[tile.weldStart + j] = reader.ReadInt32();
                WeldCount = Mathf.Max(WeldCount, weld[tile.weldStart + j] + 1);
            }
            int first = Mathf.FloorToInt((tile.bounds.min.y - MaxRadius) / BandHeight);
            int last = Mathf.FloorToInt((tile.bounds.max.y + MaxRadius) / BandHeight);
            for (int band = first; band <= last; band++)
            {
                if (!nearby.TryGetValue(band, out var list))
                    nearby.Add(band, list = new List<int>());
                list.Add(i);
            }
            tiles[i] = tile;
        }
    }

#if UNITY_EDITOR
    public static void Bake(BinaryWriter writer, int divisions, Vector4[] coordinates, int[] source)
    {
        if (divisions < 1) throw new System.ArgumentOutOfRangeException(nameof(divisions));
        var points = new List<Vector3>();
        var triangles = new List<int>();
        int Index(int x, int y) => y * (divisions + 1) - y * (y - 1) / 2 + x;
        for (int y = 0; y <= divisions; y++)
            for (int x = 0; x <= divisions - y; x++)
            {
                points.Add(new Vector3(divisions - x - y, x, y) / divisions);
                if (x + y == divisions)
                    continue;
                int a = Index(x, y), b = a + 1, c = Index(x, y + 1);
                triangles.Add(a);
                triangles.Add(b);
                triangles.Add(c);
                if (x + y + 1 < divisions)
                {
                    triangles.Add(b);
                    triangles.Add(c + 1);
                    triangles.Add(c);
                }
            }

        writer.Write(points.Count);
        foreach (var p in points)
        {
            writer.Write(p.x);
            writer.Write(p.y);
            writer.Write(p.z);
        }

        writer.Write(triangles.Count);
        foreach (int i in triangles)
            writer.Write(i);
        // The shared subdivision stencil plus welded vertex IDs encode the full
        // triangle adjacency without duplicating skin weights or atlas seams.
        var weld = new Dictionary<Vector3Int, int>();
        var tiles = new List<int>();
        for (int i = 0; i < source.Length; i += 3)
        {
            float side = coordinates[source[i]].w;
            if (Mathf.Abs(side) == 1 && coordinates[source[i + 1]].w == side && coordinates[source[i + 2]].w == side)
                tiles.Add(i);
        }

        writer.Write(tiles.Count);
        foreach (int i in tiles)
        {
            Vector3 a = coordinates[source[i]], b = coordinates[source[i + 1]], c = coordinates[source[i + 2]];
            writer.Write(i);
            foreach (var w in points)
            {
                var key = Vector3Int.RoundToInt((a * w.x + b * w.y + c * w.z) * 100000);
                if (!weld.TryGetValue(key, out int id))
                {
                    id = weld.Count;
                    weld.Add(key, id);
                }

                writer.Write(id);
            }
        }
    }
#endif
}
