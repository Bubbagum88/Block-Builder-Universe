using System.Collections.Generic;
using UnityEngine;

namespace BlockBuilder
{
    /// <summary>
    /// The floating block island. For M0 it is a made-up test terrain (hills,
    /// sand, water, stone, a few trees) from noise; reading Minecraft region
    /// files replaces it in M1.
    ///
    /// One local unit is one block; the transform's scale sets how big a block
    /// looks. The origin is the centre of the island's bottom.
    /// </summary>
    [RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
    public class Diorama : MonoBehaviour
    {
        public const int SizeX = 64, SizeY = 32, SizeZ = 64, SeaLevel = 10;

        enum Block : byte { Air, Grass, Dirt, Stone, Sand, Water, Log, Leaves }

        // Flat colours until textures come in.
        static readonly Color32[] Colors =
        {
            new Color32(0, 0, 0, 0),
            new Color32(92, 158, 64, 255),
            new Color32(133, 94, 61, 255),
            new Color32(128, 128, 128, 255),
            new Color32(219, 204, 140, 255),
            new Color32(51, 97, 204, 255),
            new Color32(102, 77, 46, 255),
            new Color32(51, 122, 46, 255),
        };

        // Face directions and the light each gets, baked into the colour so the
        // blocks read clearly with an unlit material (top brightest).
        static readonly (Vector3Int dir, float light)[] Faces =
        {
            (Vector3Int.up, 1f), (Vector3Int.down, 0.5f),
            (Vector3Int.right, 0.8f), (Vector3Int.left, 0.8f),
            (new Vector3Int(0, 0, 1), 0.65f), (new Vector3Int(0, 0, -1), 0.65f),
        };

        Block[] blocks;

        void Awake()
        {
            var t = Time.realtimeSinceStartup;
            Generate();
            var mesh = BuildMesh();
            GetComponent<MeshFilter>().sharedMesh = mesh;
            Debug.Log($"BlockBuilder: diorama {SizeX}x{SizeY}x{SizeZ} built in " +
                      $"{(Time.realtimeSinceStartup - t) * 1000f:F0} ms, {mesh.vertexCount / 4} faces");
        }

        int Index(int x, int y, int z) => (y * SizeZ + z) * SizeX + x;

        Block Get(int x, int y, int z) =>
            x < 0 || y < 0 || z < 0 || x >= SizeX || y >= SizeY || z >= SizeZ
                ? Block.Air : blocks[Index(x, y, z)];

        void Set(int x, int y, int z, Block b)
        {
            if (x < 0 || y < 0 || z < 0 || x >= SizeX || y >= SizeY || z >= SizeZ) return;
            blocks[Index(x, y, z)] = b;
        }

        void Generate()
        {
            blocks = new Block[SizeX * SizeY * SizeZ];
            var rng = new System.Random(1);
            for (int x = 0; x < SizeX; x++)
            for (int z = 0; z < SizeZ; z++)
            {
                float n = Mathf.PerlinNoise(x * 0.05f + 10.3f, z * 0.05f + 7.1f) * 2f - 1f;
                int h = Mathf.Clamp(SeaLevel + 2 + (int)(n * 9f), 2, SizeY - 8);
                bool beach = h <= SeaLevel + 1;
                for (int y = 0; y < h; y++)
                {
                    var b = Block.Stone;
                    if (y == h - 1) b = beach ? Block.Sand : Block.Grass;
                    else if (y >= h - 4) b = beach ? Block.Sand : Block.Dirt;
                    Set(x, y, z, b);
                }
                for (int y = h; y < SeaLevel; y++) Set(x, y, z, Block.Water);
                if (!beach && x > 2 && z > 2 && x < SizeX - 3 && z < SizeZ - 3 && rng.NextDouble() < 0.012)
                    Tree(x, h, z);
            }
        }

        void Tree(int x, int y, int z)
        {
            for (int dy = 2; dy < 6; dy++)
            for (int dx = -2; dx <= 2; dx++)
            for (int dz = -2; dz <= 2; dz++)
                if (Mathf.Abs(dx) + Mathf.Abs(dz) <= (dy < 4 ? 3 : 1))
                    Set(x + dx, y + dy, z + dz, Block.Leaves);
            for (int dy = 0; dy < 5; dy++) Set(x, y + dy, z, Block.Log);
        }

        // One quad per block face that touches air (or a solid face touching
        // water). Faces at the island's edge count as touching air.
        Mesh BuildMesh()
        {
            var verts = new List<Vector3>();
            var cols = new List<Color32>();
            var tris = new List<int>();
            var offset = new Vector3(-SizeX / 2f, 0f, -SizeZ / 2f);
            for (int y = 0; y < SizeY; y++)
            for (int z = 0; z < SizeZ; z++)
            for (int x = 0; x < SizeX; x++)
            {
                var b = blocks[Index(x, y, z)];
                if (b == Block.Air) continue;
                foreach (var (d, light) in Faces)
                {
                    var n = Get(x + d.x, y + d.y, z + d.z);
                    if (n != Block.Air && !(n == Block.Water && b != Block.Water)) continue;
                    int start = verts.Count;
                    foreach (var c in Quad(d)) verts.Add(new Vector3(x, y, z) + c + offset);
                    var col = (Color)Colors[(int)b] * light;
                    col.a = 1f;
                    for (int i = 0; i < 4; i++) cols.Add(col);
                    tris.AddRange(new[] { start, start + 1, start + 2, start, start + 2, start + 3 });
                }
            }
            var mesh = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        // The four corners of a unit cube's face, wound clockwise seen from
        // outside (Unity's front faces).
        static Vector3[] Quad(Vector3Int d)
        {
            if (d == Vector3Int.up) return new[] { V(0, 1, 0), V(0, 1, 1), V(1, 1, 1), V(1, 1, 0) };
            if (d == Vector3Int.down) return new[] { V(0, 0, 0), V(1, 0, 0), V(1, 0, 1), V(0, 0, 1) };
            if (d == Vector3Int.right) return new[] { V(1, 0, 0), V(1, 1, 0), V(1, 1, 1), V(1, 0, 1) };
            if (d == Vector3Int.left) return new[] { V(0, 0, 1), V(0, 1, 1), V(0, 1, 0), V(0, 0, 0) };
            if (d.z == 1) return new[] { V(1, 0, 1), V(1, 1, 1), V(0, 1, 1), V(0, 0, 1) };
            return new[] { V(0, 0, 0), V(0, 1, 0), V(1, 1, 0), V(1, 0, 0) };
        }

        static Vector3 V(float x, float y, float z) => new Vector3(x, y, z);
    }
}
