using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveSystem
{
    /// <summary>
    /// Marching Cubes nach Paul Bourke.
    /// Eckpunkt-Bits sind gesetzt, wenn die Dichte unter dem Iso-Wert liegt (Höhlenluft).
    /// Die Original-Winding-Order zeigt in Unity (linkshändig, Clockwise-Frontfaces) in die Höhle.
    /// Analytische Normalen sind der negierte Dichtegradient und stimmen an Chunk-Grenzen überein,
    /// weil beide Chunks dieselbe Weltposition und dasselbe Epsilon abtasten.
    /// </summary>
    public static class MarchingCubesMesher
    {
        public const float IsoLevel = 0f;

        static readonly int[,] CornerOffset =
        {
            { 0, 0, 0 },
            { 1, 0, 0 },
            { 1, 0, 1 },
            { 0, 0, 1 },
            { 0, 1, 0 },
            { 1, 1, 0 },
            { 1, 1, 1 },
            { 0, 1, 1 }
        };

        static readonly int[,] EdgeCorners =
        {
            { 0, 1 }, { 1, 2 }, { 2, 3 }, { 3, 0 },
            { 4, 5 }, { 5, 6 }, { 6, 7 }, { 7, 4 },
            { 0, 4 }, { 1, 5 }, { 2, 6 }, { 3, 7 }
        };

        public sealed class Scratch
        {
            public readonly List<Vector3> vertices = new List<Vector3>(8192);
            public readonly List<Vector3> normals = new List<Vector3>(8192);
            public readonly List<Vector2> uvs = new List<Vector2>(8192);
            public readonly List<int> triangles = new List<int>(16384);
            public readonly Dictionary<long, int> edges = new Dictionary<long, int>(8192);
            public readonly List<int> segments = new List<int>(32);
            public float[] density = Array.Empty<float>();
            public Vector3[] cornerPos = new Vector3[8];
            public float[] cornerVal = new float[8];
            public int[] cornerIndex = new int[8];
        }

        public static int CellsPerAxis(CaveProfile profile)
        {
            return Mathf.Max(1, Mathf.RoundToInt(profile.chunkSize / Mathf.Max(0.05f, profile.voxelSize)));
        }

        public static Mesh Build(
            CaveDensityField field,
            Vector3 chunkOrigin,
            int cells,
            float cellSize,
            bool analyticalNormals,
            bool invertNormals,
            Scratch scratch)
        {
            if (field == null || scratch == null || cells < 1)
                return null;

            int sampleCount = cells + 3;
            int volume = sampleCount * sampleCount * sampleCount;
            if (scratch.density.Length != volume)
                scratch.density = new float[volume];

            scratch.vertices.Clear();
            scratch.normals.Clear();
            scratch.uvs.Clear();
            scratch.triangles.Clear();
            scratch.edges.Clear();

            for (int z = 0; z < sampleCount; z++)
            {
                for (int y = 0; y < sampleCount; y++)
                {
                    for (int x = 0; x < sampleCount; x++)
                    {
                        Vector3 world = chunkOrigin + new Vector3(x - 1, y - 1, z - 1) * cellSize;
                        scratch.density[Index(x, y, z, sampleCount)] = field.Sample(world);
                    }
                }
            }

            float epsilon = cellSize * 0.5f;
            for (int z = 0; z < cells; z++)
            {
                for (int y = 0; y < cells; y++)
                {
                    for (int x = 0; x < cells; x++)
                        PolygoniseCell(field, chunkOrigin, sampleCount, x, y, z, cellSize, epsilon, analyticalNormals, invertNormals, scratch);
                }
            }

            if (scratch.triangles.Count < 3 || scratch.vertices.Count < 3)
                return null;

            var mesh = new Mesh { name = "CaveChunk" };
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(scratch.vertices);
            mesh.SetTriangles(scratch.triangles, 0, true);
            mesh.SetUVs(0, scratch.uvs);

            if (analyticalNormals)
                mesh.SetNormals(scratch.normals);
            else
                mesh.RecalculateNormals();

            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        static void PolygoniseCell(
            CaveDensityField field,
            Vector3 chunkOrigin,
            int sampleCount,
            int x,
            int y,
            int z,
            float cellSize,
            float epsilon,
            bool analyticalNormals,
            bool invertNormals,
            Scratch scratch)
        {
            int cubeIndex = 0;
            for (int i = 0; i < 8; i++)
            {
                int sx = x + 1 + CornerOffset[i, 0];
                int sy = y + 1 + CornerOffset[i, 1];
                int sz = z + 1 + CornerOffset[i, 2];
                int sampleIndex = Index(sx, sy, sz, sampleCount);
                float value = scratch.density[sampleIndex];
                scratch.cornerIndex[i] = sampleIndex;
                scratch.cornerVal[i] = value;
                scratch.cornerPos[i] = chunkOrigin + new Vector3(sx - 1, sy - 1, sz - 1) * cellSize;
                if (value < IsoLevel)
                    cubeIndex |= 1 << i;
            }

            int edgeMask = MarchingCubesTables.EdgeTable[cubeIndex];
            if (edgeMask == 0)
                return;

            for (int i = 0; i + 2 < 16; i += 3)
            {
                int e0 = MarchingCubesTables.TriTable[cubeIndex * 16 + i];
                if (e0 < 0)
                    break;
                int e1 = MarchingCubesTables.TriTable[cubeIndex * 16 + i + 1];
                int e2 = MarchingCubesTables.TriTable[cubeIndex * 16 + i + 2];
                if (invertNormals)
                {
                    int swap = e1;
                    e1 = e2;
                    e2 = swap;
                }

                int i0 = VertexForEdge(field, chunkOrigin, e0, epsilon, analyticalNormals, invertNormals, scratch);
                int i1 = VertexForEdge(field, chunkOrigin, e1, epsilon, analyticalNormals, invertNormals, scratch);
                int i2 = VertexForEdge(field, chunkOrigin, e2, epsilon, analyticalNormals, invertNormals, scratch);
                if (i0 == i1 || i1 == i2 || i2 == i0)
                    continue;

                Vector3 a = scratch.vertices[i0];
                Vector3 b = scratch.vertices[i1];
                Vector3 c = scratch.vertices[i2];
                if (Vector3.Cross(b - a, c - a).sqrMagnitude < 1e-12f)
                    continue;

                scratch.triangles.Add(i0);
                scratch.triangles.Add(i1);
                scratch.triangles.Add(i2);
            }
        }

        static int VertexForEdge(
            CaveDensityField field,
            Vector3 chunkOrigin,
            int edge,
            float epsilon,
            bool analyticalNormals,
            bool invertNormals,
            Scratch scratch)
        {
            int c0 = EdgeCorners[edge, 0];
            int c1 = EdgeCorners[edge, 1];
            int s0 = scratch.cornerIndex[c0];
            int s1 = scratch.cornerIndex[c1];
            if (s0 > s1)
            {
                int tmp = s0;
                s0 = s1;
                s1 = tmp;
            }

            long key = ((long)s0 << 32) | (uint)s1;
            if (scratch.edges.TryGetValue(key, out int existing))
                return existing;

            Vector3 p0 = scratch.cornerPos[c0];
            Vector3 p1 = scratch.cornerPos[c1];
            float v0 = scratch.cornerVal[c0];
            float v1 = scratch.cornerVal[c1];
            float denom = v1 - v0;
            float t = Mathf.Abs(denom) < 1e-6f ? 0.5f : Mathf.Clamp01((IsoLevel - v0) / denom);
            Vector3 world = Vector3.Lerp(p0, p1, t);

            int index = scratch.vertices.Count;
            scratch.vertices.Add(world - chunkOrigin);
            scratch.uvs.Add(new Vector2(world.x, world.z) * 0.25f);

            if (analyticalNormals)
            {
                Vector3 gradient = field.Gradient(world, epsilon);
                Vector3 normal = gradient.sqrMagnitude > 1e-8f ? -gradient.normalized : Vector3.up;
                if (invertNormals)
                    normal = -normal;
                scratch.normals.Add(normal);
            }
            else
            {
                scratch.normals.Add(Vector3.up);
            }

            scratch.edges.Add(key, index);
            return index;
        }

        static int Index(int x, int y, int z, int sampleCount)
        {
            return (z * sampleCount + y) * sampleCount + x;
        }
    }
}
