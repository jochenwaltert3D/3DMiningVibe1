using System.Collections.Generic;
using UnityEngine;

namespace CaveSystem
{
    /// <summary>
    /// Separates Wandvolumen. Jeder Abbau schneidet eine Kugel heraus und ersetzt Mesh plus MeshCollider.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CarveableSolid : MonoBehaviour
    {
        [SerializeField] Bounds worldBounds;
        [SerializeField] bool boundsCaptured;
        [SerializeField] List<Vector4> digs = new List<Vector4>();

        public void Carve(Vector3 worldPoint, float radius)
        {
            CaptureBounds();
            radius = Mathf.Clamp(radius, 0.35f, 0.7f);
            if (digs == null)
                digs = new List<Vector4>();
            digs.Add(new Vector4(worldPoint.x, worldPoint.y, worldPoint.z, radius));
            Rebuild();
        }

        void CaptureBounds()
        {
            if (boundsCaptured)
                return;

            Renderer rend = GetComponent<Renderer>();
            Collider body = GetComponent<Collider>();
            // Schalen möglichst dünn aus dem sichtbaren Mesh, nicht aus der dicken Hit-Box —
            // sonst wächst das Carve-Mesh über aufliegende Adern (z.B. Goldader) und verdeckt sie.
            if (rend != null)
                worldBounds = rend.bounds;
            else if (body != null)
                worldBounds = body.bounds;
            else
                worldBounds = new Bounds(transform.position, transform.lossyScale);

            if (GetComponent<MineableProBuilderBlock>() != null)
            {
                Vector3 ext = worldBounds.extents;
                // Leicht nach innen, damit die Vorderfläche Adern nicht einschließt.
                ext.x = Mathf.Max(0.05f, ext.x * 0.98f);
                ext.y = Mathf.Max(0.05f, ext.y * 0.98f);
                ext.z = Mathf.Max(0.05f, ext.z * 0.72f);
                worldBounds.extents = ext;
            }

            boundsCaptured = true;
        }

        void Rebuild()
        {
            // Bei abbaubaren Schalen den BoxCollider behalten: sonst trifft der nächste
            // Klick durch das Mesh-Loch den Fels dahinter und die Schlagzahl stimmt nicht.
            bool preserveHitBox = GetComponent<MineableBlock>() != null;

            Collider[] colliders = GetComponents<Collider>();
            for (int i = 0; i < colliders.Length; i++)
            {
                if (colliders[i] is MeshCollider)
                    continue;
                if (preserveHitBox && colliders[i] is BoxCollider)
                    continue;
                colliders[i].enabled = false;
            }

            MeshFilter filter = GetComponent<MeshFilter>();
            if (filter == null)
                filter = gameObject.AddComponent<MeshFilter>();

            Mesh previous = filter.sharedMesh;
            Mesh carved = BuildMesh();
            filter.sharedMesh = carved;

            MeshCollider meshCollider = GetComponent<MeshCollider>();
            if (meshCollider == null)
                meshCollider = gameObject.AddComponent<MeshCollider>();
            meshCollider.convex = false;
            meshCollider.cookingOptions = MeshColliderCookingOptions.CookForFasterSimulation;
            meshCollider.sharedMesh = null;
            meshCollider.sharedMesh = carved;
            meshCollider.enabled = carved != null;

            if (previous != null && previous.name == "CarvedSolid")
            {
                if (Application.isPlaying)
                    Destroy(previous);
                else
                    DestroyImmediate(previous);
            }
        }

        Mesh BuildMesh()
        {
            // Wenig Rand bei Kammer-Schalen, sonst verschluckt das neue Mesh die Goldader.
            float margin = GetComponent<MineableProBuilderBlock>() != null ? 0.04f : 0.65f;
            Vector3 size = worldBounds.size + Vector3.one * (margin * 2f);
            float span = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            int cells = Mathf.Clamp(Mathf.CeilToInt(span / 0.3f), 8, 36);
            float cell = span / cells;
            Vector3 origin = worldBounds.min - Vector3.one * margin;

            var source = new BoxDensity(worldBounds, digs);
            Mesh mesh = MarchingCubesMesher.Build(source, origin, cells, cell, true, false, new MarchingCubesMesher.Scratch());
            if (mesh == null)
                return null;

            Vector3[] vertices = mesh.vertices;
            Vector3[] normals = mesh.normals;
            for (int i = 0; i < vertices.Length; i++)
            {
                Vector3 world = origin + vertices[i];
                vertices[i] = transform.InverseTransformPoint(world);
                if (normals != null && i < normals.Length)
                    normals[i] = transform.InverseTransformDirection(normals[i]).normalized;
            }

            mesh.vertices = vertices;
            mesh.normals = normals;
            mesh.RecalculateBounds();
            mesh.name = "CarvedSolid";
            return mesh;
        }

        sealed class BoxDensity : IDensitySource
        {
            readonly Bounds _bounds;
            readonly List<Vector4> _digs;

            public BoxDensity(Bounds bounds, List<Vector4> digs)
            {
                _bounds = bounds;
                _digs = digs;
            }

            public float Sample(Vector3 world)
            {
                Vector3 delta = world - _bounds.center;
                Vector3 q = new Vector3(Mathf.Abs(delta.x), Mathf.Abs(delta.y), Mathf.Abs(delta.z)) - _bounds.extents;
                float outside = Mathf.Min(Mathf.Max(q.x, Mathf.Max(q.y, q.z)), 0f);
                float inside = new Vector3(Mathf.Max(q.x, 0f), Mathf.Max(q.y, 0f), Mathf.Max(q.z, 0f)).magnitude;
                float density = -(outside + inside);

                if (_digs == null)
                    return density;

                for (int i = 0; i < _digs.Count; i++)
                {
                    Vector4 dig = _digs[i];
                    float carved = (world - new Vector3(dig.x, dig.y, dig.z)).magnitude - dig.w;
                    if (carved < density)
                        density = carved;
                }

                return density;
            }

            public Vector3 Gradient(Vector3 world, float epsilon)
            {
                float e = Mathf.Max(0.02f, epsilon);
                float dx = Sample(world + new Vector3(e, 0f, 0f)) - Sample(world - new Vector3(e, 0f, 0f));
                float dy = Sample(world + new Vector3(0f, e, 0f)) - Sample(world - new Vector3(0f, e, 0f));
                float dz = Sample(world + new Vector3(0f, 0f, e)) - Sample(world - new Vector3(0f, 0f, e));
                return new Vector3(dx, dy, dz) / (2f * e);
            }

            public bool IsBehindMouth(Vector3 world)
            {
                return false;
            }
        }
    }
}
