using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveSystem
{
    /// <summary>
    /// Ein generierter Höhlenabschnitt. Das Mesh liegt im lokalen Raum des Chunks,
    /// der Chunk selbst sitzt auf seiner Welt-Ecke im Raum des Generators.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CaveChunk : MonoBehaviour
    {
        public Vector3Int coordinate;
        public Bounds localBounds;

        public static Bounds BoundsOf(CaveProfile profile, Vector3Int coord)
        {
            float size = profile.chunkSize;
            Vector3 origin = new Vector3(coord.x, coord.y, coord.z) * size;
            return new Bounds(origin + Vector3.one * (size * 0.5f), Vector3.one * size);
        }

        public static List<Vector3Int> CollectCoords(CaveProfile profile, IReadOnlyList<CaveNode> nodes, IReadOnlyList<CaveSegment> segments)
        {
            var coords = new List<Vector3Int>();
            if (profile == null || nodes == null || segments == null || segments.Count == 0)
                return coords;

            float margin = profile.NoiseMargin;
            float chunkSize = Mathf.Max(0.5f, profile.chunkSize);
            bool any = false;
            Vector3 min = Vector3.zero;
            Vector3 max = Vector3.zero;

            for (int i = 0; i < segments.Count; i++)
            {
                CaveSegment link = segments[i];
                if (link.from < 0 || link.to < 0 || link.from >= nodes.Count || link.to >= nodes.Count)
                    continue;

                CaveNode a = nodes[link.from];
                CaveNode b = nodes[link.to];
                float reach = Mathf.Max(a.radius, b.radius) + margin;
                Vector3 lo = Vector3.Min(a.position, b.position) - Vector3.one * reach;
                Vector3 hi = Vector3.Max(a.position, b.position) + Vector3.one * reach;
                if (!any)
                {
                    min = lo;
                    max = hi;
                    any = true;
                }
                else
                {
                    min = Vector3.Min(min, lo);
                    max = Vector3.Max(max, hi);
                }
            }

            if (!any)
                return coords;

            int x0 = Mathf.FloorToInt(min.x / chunkSize);
            int y0 = Mathf.FloorToInt(min.y / chunkSize);
            int z0 = Mathf.FloorToInt(min.z / chunkSize);
            int x1 = Mathf.FloorToInt((max.x - 0.0001f) / chunkSize);
            int y1 = Mathf.FloorToInt((max.y - 0.0001f) / chunkSize);
            int z1 = Mathf.FloorToInt((max.z - 0.0001f) / chunkSize);
            long volume = (long)(x1 - x0 + 1) * (y1 - y0 + 1) * (z1 - z0 + 1);
            if (volume > 8000)
            {
                Debug.LogError("Cave Generator: Das Chunk-Raster ist zu groß. Chunk-Größe erhöhen oder die Höhle kürzer halten.");
                return coords;
            }

            for (int y = y0; y <= y1; y++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                    {
                        var coord = new Vector3Int(x, y, z);
                        if (EntirelyBehindEntrance(BoundsOf(profile, coord), nodes, segments))
                            continue;
                        if (Touches(BoundsOf(profile, coord), nodes, segments, margin))
                            coords.Add(coord);
                    }
                }
            }

            coords.Sort(CompareCoords);
            return coords;
        }

        public static CaveChunk Create(CaveBuildContext context, Vector3Int coord, Transform parent)
        {
            CaveProfile profile = context.profile;
            int cells = MarchingCubesMesher.CellsPerAxis(profile);
            float cellSize = profile.chunkSize / cells;
            Vector3 origin = new Vector3(coord.x, coord.y, coord.z) * profile.chunkSize;

            Bounds query = BoundsOf(profile, coord);
            query.Expand(cellSize * 2f);
            context.field.CollectSegments(query, context.scratch.segments);
            bool dug = context.field.IntersectsDig(query);
            if (context.scratch.segments.Count == 0 && !dug)
                return null;

            // Ausserhalb der Stollen bleibt das Feld massiver Fels. Ein Abbau schneidet dort einen Hohlraum hinein.
            context.field.SetSegmentFilter(context.scratch.segments.Count > 0 ? context.scratch.segments : null);
            Mesh mesh = MarchingCubesMesher.Build(
                context.field,
                origin,
                cells,
                cellSize,
                context.useAnalyticalNormals,
                context.invertNormals,
                context.scratch);
            context.field.SetSegmentFilter(null);

            if (mesh == null)
                return null;

            var go = new GameObject("Chunk_" + coord.x + "_" + coord.y + "_" + coord.z);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = origin;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
#if UNITY_EDITOR
            if (!Application.isPlaying)
                go.isStatic = true;
#endif

            var chunk = go.AddComponent<CaveChunk>();
            chunk.coordinate = coord;
            chunk.localBounds = new Bounds(Vector3.one * (profile.chunkSize * 0.5f), Vector3.one * profile.chunkSize);

            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = context.material;
            renderer.shadowCastingMode = ShadowCastingMode.On;

            var collider = go.AddComponent<MeshCollider>();
            collider.enabled = true;
            collider.convex = false;
            // Mesh-Cleaning und Weld reißen an Chunk-Nähten und dünnen Felsdreiecken Löcher in den Collider.
            collider.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation;
            collider.sharedMesh = null;
            collider.sharedMesh = mesh;

            var dressing = new GameObject("Dressing");
            dressing.transform.SetParent(go.transform, false);
            return chunk;
        }

        static bool EntirelyBehindEntrance(Bounds chunk, IReadOnlyList<CaveNode> nodes, IReadOnlyList<CaveSegment> segments)
        {
            if (segments.Count == 0)
                return false;

            CaveSegment first = segments[0];
            if (first.from < 0 || first.to < 0 || first.from >= nodes.Count || first.to >= nodes.Count)
                return false;

            Vector3 forward = nodes[first.to].position - nodes[first.from].position;
            if (forward.sqrMagnitude < 0.0001f)
                return false;

            forward.Normalize();
            Vector3 entrance = nodes[first.from].position;
            Vector3 farthest = chunk.center;
            Vector3 ext = chunk.extents;
            farthest.x += Mathf.Sign(forward.x) * ext.x;
            farthest.y += Mathf.Sign(forward.y) * ext.y;
            farthest.z += Mathf.Sign(forward.z) * ext.z;
            return Vector3.Dot(farthest - entrance, forward) < -0.15f;
        }

        static bool Touches(Bounds chunk, IReadOnlyList<CaveNode> nodes, IReadOnlyList<CaveSegment> segments, float margin)
        {
            for (int i = 0; i < segments.Count; i++)
            {
                CaveSegment link = segments[i];
                if (link.from < 0 || link.to < 0 || link.from >= nodes.Count || link.to >= nodes.Count)
                    continue;

                CaveNode a = nodes[link.from];
                CaveNode b = nodes[link.to];
                var capsule = new Bounds(a.position, Vector3.zero);
                capsule.Encapsulate(b.position);
                capsule.Expand(Mathf.Max(a.radius, b.radius) + margin);
                if (capsule.Intersects(chunk))
                    return true;
            }

            return false;
        }

        static int CompareCoords(Vector3Int a, Vector3Int b)
        {
            int c = a.x.CompareTo(b.x);
            if (c != 0)
                return c;
            c = a.y.CompareTo(b.y);
            if (c != 0)
                return c;
            return a.z.CompareTo(b.z);
        }
    }

    public sealed class CaveBuildContext
    {
        public CaveProfile profile;
        public CaveDensityField field;
        public Material material;
        public MarchingCubesMesher.Scratch scratch;
        public bool useAnalyticalNormals = true;
        public bool invertNormals;
    }
}
