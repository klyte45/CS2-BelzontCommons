using Belzont.Utils;
using Colossal.Mathematics;
using System.Collections.Generic;
using System.Linq;
using Unity.Mathematics;
using UnityEngine;

namespace BelzontWE.Commons.Utils.AssetPipeline
{
    /// <summary>
    /// General-purpose geometry helpers: triangle index arrays, cube vertex data,
    /// and the DecalCubeFromPlanes utility for generating decal cube geometry.
    /// </summary>
    public static class KGeometryHelper
    {
        public static readonly int[] kTriangleIndices = new int[]
        {
            0, 3, 1,
            3, 2, 1
        };

        public static
#if !DEBUG
    readonly
#endif
        int[] kTriangleIndicesCube = new int[]
        {
               0,                      1,   3,
               1,                      0,   2,
               4,                      5,   7,
               5,                      4,   6,
               8,                       9,   11,
               9,                       8,   10,
                12,                       13,    15,
                13,                       12,    14,
                16,                       17,    19,
                17,                       16,    18,
                20,                       21,    23,
                21,                       20,    22,
        };

        public static readonly Vector3[] kVerticesPositionsCube =
        {
            new(- 1,+ 1,+ 1),            new(+ 1,+ 1,- 1),            new(- 1,+ 1,- 1),            new(+ 1,+ 1,+ 1),
            new(+ 1,+ 1,+ 1),            new(- 1,- 1,+ 1),            new(+ 1,- 1,+ 1),            new(- 1,+ 1,+ 1),
            new(- 1,+ 1,- 1),            new(- 1,- 1,+ 1),            new(- 1,+ 1,+ 1),            new(- 1,- 1,- 1),
            new(+ 1,- 1,- 1),            new(- 1,+ 1,- 1),            new(+ 1,+ 1,- 1),            new(- 1,- 1,- 1),
            new(+ 1,- 1,- 1),            new(+ 1,+ 1,+ 1),            new(+ 1,- 1,+ 1),            new(+ 1,+ 1,- 1),
            new(- 1,- 1,+ 1),            new(+ 1,- 1,- 1),            new(+ 1,- 1,+ 1),            new(- 1,- 1,- 1),
        };

        public static readonly Vector2[] kUvCube = kVerticesPositionsCube.Select(x => new Vector2(x.x <= 0 ? 0 : 1, x.z <= 0 ? 0 : 1)).ToArray();

        public static void DecalCubeFromPlanes(Vector3[] originalVertices, Vector2[] originalUv, out Vector3[][] cubeVertices, out int[][] cubeTris, out Vector2[][] uvCube, out Matrix4x4[] cubeOffsets)
        {
            var verticesGroup = originalVertices.Select((x, i) => (x, i)).GroupBy(x => x.i / 4);

            var verticesBounds = verticesGroup.Select(x =>
            {
                var list = x.Select(x => x.x).ToList();
                return (minx: list.Min(x => x.x), maxx: list.Max(x => x.x), miny: list.Min(x => x.y), maxy: list.Max(x => x.y));
            });

            cubeVertices = verticesBounds
                .Select(x =>
                {
                    return kVerticesPositionsCube.Select((y, j) => (Vector3)new float3(math.sign(y.x) * .5f, y.y * -.5f, math.sign(y.z) * .5f)).ToArray();
                })
                .ToArray();
            cubeTris = verticesGroup.Select((_, i) => kTriangleIndicesCube).ToArray();
            cubeOffsets = verticesBounds.Select(x =>
            {
                var bounds = new Bounds2(new(x.minx, x.miny), new(x.maxx, x.maxy));
                var itemProportion = (x.maxx - x.minx) / (x.maxy - x.miny);
                return Matrix4x4.Translate((Vector3)new float3((bounds.min + bounds.Size() / 2) * new float2(-1, 1), 0).xzy) * Matrix4x4.Scale(new float3(bounds.Size(), 1).xzy);
            }).ToArray();

            uvCube = originalUv.Select((x, i) => (x, i)).GroupBy(x => x.i / 4).Select(x =>
            {
                var list = x.Select(x => x.x).ToList();
                return (minx: list.Min(x => x.x), maxx: list.Max(x => x.x), miny: list.Min(x => x.y), maxy: list.Max(x => x.y));
            })
                .Select(x => kUvCube.Select((y, j) => new Vector2(y.x < 0.5f ? x.minx : x.maxx, y.y < 0.5f ? x.miny : x.maxy)).ToArray())
                .ToArray();
        }

        /// <summary>
        /// Extrudes a connected front plane into a closed decal box: front at z=+0.5, back at z=-0.5,
        /// and side quads on every boundary edge. Side UVs use kUvCube-style min/max corner sampling.
        /// </summary>
        public static void DecalBoxFromPlaneMesh(
            Vector3[] frontVerts,
            int[] frontTris,
            Vector2[] frontUv,
            out Vector3[] boxVertices,
            out int[] boxTriangles,
            out Vector2[] boxUv)
        {
            var n = frontVerts.Length;
            var verts = new List<Vector3>(n * 2 + 48);
            var uvs = new List<Vector2>(n * 2 + 48);
            for (int i = 0; i < n; i++)
            {
                verts.Add(new Vector3(frontVerts[i].x, frontVerts[i].y, 0.5f));
                uvs.Add(frontUv[i]);
            }
            for (int i = 0; i < n; i++)
            {
                verts.Add(new Vector3(frontVerts[i].x, frontVerts[i].y, -0.5f));
                uvs.Add(frontUv[i]);
            }

            var tris = new List<int>(frontTris.Length * 2 + 64);
            for (int i = 0; i < frontTris.Length; i += 3)
            {
                tris.Add(frontTris[i]);
                tris.Add(frontTris[i + 1]);
                tris.Add(frontTris[i + 2]);
            }
            for (int i = 0; i < frontTris.Length; i += 3)
            {
                tris.Add(frontTris[i + 2] + n);
                tris.Add(frontTris[i + 1] + n);
                tris.Add(frontTris[i] + n);
            }

            var edgeCount = new Dictionary<(int a, int b), int>();
            void AddEdge(int a, int b)
            {
                var key = a < b ? (a, b) : (b, a);
                edgeCount[key] = edgeCount.TryGetValue(key, out var c) ? c + 1 : 1;
            }
            for (int i = 0; i < frontTris.Length; i += 3)
            {
                AddEdge(frontTris[i], frontTris[i + 1]);
                AddEdge(frontTris[i + 1], frontTris[i + 2]);
                AddEdge(frontTris[i + 2], frontTris[i]);
            }

            var directed = new List<(int a, int b)>();
            for (int i = 0; i < frontTris.Length; i += 3)
            {
                TryDirected(frontTris[i], frontTris[i + 1], edgeCount, directed);
                TryDirected(frontTris[i + 1], frontTris[i + 2], edgeCount, directed);
                TryDirected(frontTris[i + 2], frontTris[i], edgeCount, directed);
            }

            foreach (var (a, b) in directed)
            {
                var uvMin = Vector2.Min(frontUv[a], frontUv[b]);
                var uvMax = Vector2.Max(frontUv[a], frontUv[b]);
                var af = verts.Count;
                verts.Add(new Vector3(frontVerts[a].x, frontVerts[a].y, 0.5f));
                verts.Add(new Vector3(frontVerts[b].x, frontVerts[b].y, 0.5f));
                verts.Add(new Vector3(frontVerts[b].x, frontVerts[b].y, -0.5f));
                verts.Add(new Vector3(frontVerts[a].x, frontVerts[a].y, -0.5f));
                uvs.Add(SampleKUv(verts[af], frontVerts[a], frontVerts[b], uvMin, uvMax, frontUv[a]));
                uvs.Add(SampleKUv(verts[af + 1], frontVerts[a], frontVerts[b], uvMin, uvMax, frontUv[b]));
                uvs.Add(SampleKUv(verts[af + 2], frontVerts[a], frontVerts[b], uvMin, uvMax, frontUv[b]));
                uvs.Add(SampleKUv(verts[af + 3], frontVerts[a], frontVerts[b], uvMin, uvMax, frontUv[a]));
                tris.Add(af);
                tris.Add(af + 1);
                tris.Add(af + 2);
                tris.Add(af);
                tris.Add(af + 2);
                tris.Add(af + 3);
            }

            boxVertices = verts.ToArray();
            boxUv = uvs.ToArray();
            boxTriangles = tris.ToArray();
        }

        private static void TryDirected(int a, int b, Dictionary<(int a, int b), int> edgeCount, List<(int a, int b)> directed)
        {
            var key = a < b ? (a, b) : (b, a);
            if (edgeCount[key] == 1)
                directed.Add((a, b));
        }

        private static Vector2 SampleKUv(Vector3 v, Vector3 a, Vector3 b, Vector2 uvMin, Vector2 uvMax, Vector2 fallback)
        {
            var da = (v.x - a.x) * (v.x - a.x) + (v.y - a.y) * (v.y - a.y);
            var db = (v.x - b.x) * (v.x - b.x) + (v.y - b.y) * (v.y - b.y);
            var u = da <= db ? uvMin.x : uvMax.x;
            var vv = v.z <= 0f ? uvMin.y : uvMax.y;
            if (float.IsNaN(u) || float.IsNaN(vv)) return fallback;
            return new Vector2(u, vv);
        }
    }
}
