using System.Collections.Generic;
using UnityEngine;

namespace CaveSystem
{
    /// <summary>
    /// Setzt Props per Raycast auf das fertige Höhlenmesh.
    /// Im Editor wird vorher Physics.SyncTransforms aufgerufen, damit die neuen MeshCollider abgefragt werden können.
    /// </summary>
    public static class CaveDetailScatterer
    {
        static readonly RaycastHit[] Hits = new RaycastHit[32];

        public static int Scatter(CaveGenerator host)
        {
            if (host == null || host.profile == null)
                return 0;

            CaveProfile profile = host.profile;
            if (profile.scatterPrefabs == null || profile.scatterPrefabs.Count == 0)
            {
                Debug.Log("Cave Generator: Keine Scatter-Prefabs im Profile. Das Mesh bleibt ohne Set-Dressing.");
                return 0;
            }

            // Auch im Play-Mode, damit Collider, die in diesem Frame entstanden sind, sofort getroffen werden.
            // Im Editor ist der Aufruf zwingend, weil die Physics-Szene sonst die neuen MeshCollider noch nicht kennt.
            Physics.SyncTransforms();

            CaveChunk[] chunks = host.GetComponentsInChildren<CaveChunk>();
            var rng = new System.Random(profile.seed ^ 0x51A7C3);
            var segmentBuffer = new List<int>(16);
            var placedPoints = new List<Vector3>(64);
            int placed = 0;

            for (int c = 0; c < chunks.Length; c++)
            {
                CaveChunk chunk = chunks[c];
                MeshCollider collider = chunk.GetComponent<MeshCollider>();
                if (collider == null || collider.sharedMesh == null)
                    continue;

                Transform dressing = chunk.transform.Find("Dressing");
                if (dressing == null)
                {
                    var dressingObject = new GameObject("Dressing");
                    dressingObject.transform.SetParent(chunk.transform, false);
                    dressing = dressingObject.transform;
                }

                CollectSegments(host, collider.bounds, segmentBuffer);
                if (segmentBuffer.Count == 0)
                    continue;

                placedPoints.Clear();
                int attempts = Mathf.Max(0, profile.scatterAttemptsPerChunk);
                for (int attempt = 0; attempt < attempts; attempt++)
                {
                    if (!TryPickHit(host, profile, rng, segmentBuffer, out RaycastHit hit))
                        continue;

                    CaveSurfaceMask surface = Classify(profile, hit.normal);
                    CaveScatterPrefab entry = Pick(profile, surface, rng);
                    if (entry == null || entry.prefab == null)
                        continue;

                    float clearance = Mathf.Max(entry.scaleRange.x, entry.scaleRange.y);
                    clearance = Mathf.Max(0.4f, clearance);
                    if (IsCrowded(placedPoints, hit.point, clearance * 0.85f))
                        continue;

                    float scale = RandomRange(rng, entry.scaleRange.x, entry.scaleRange.y);
                    Spawn(entry, dressing, hit, scale, rng);
                    placedPoints.Add(hit.point);
                    placed++;
                }
            }

            return placed;
        }

        static bool TryPickHit(CaveGenerator host, CaveProfile profile, System.Random rng, List<int> segments, out RaycastHit hit)
        {
            hit = default;
            int segmentIndex = segments[rng.Next(segments.Count)];
            CaveSegment segment = host.segments[segmentIndex];
            CaveNode a = host.nodes[segment.from];
            CaveNode b = host.nodes[segment.to];
            float t = (float)rng.NextDouble();
            float radius = Mathf.Lerp(a.radius, b.radius, t);
            Vector3 local = Vector3.Lerp(a.position, b.position, t) + RandomInsideSphere(rng) * (radius * 0.28f);

            Vector3 lossy = host.transform.lossyScale;
            float scale = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z));
            scale = Mathf.Max(0.001f, scale);

            Vector3 origin = host.transform.TransformPoint(local);
            Vector3 direction = host.transform.TransformDirection(RandomDirection(rng)).normalized;
            float distance = (radius * 2.8f + profile.NoiseMargin) * scale;
            int count = Physics.RaycastNonAlloc(origin, direction, Hits, distance, host.scatterMask, QueryTriggerInteraction.Ignore);

            float bestDistance = float.MaxValue;
            int best = -1;
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].collider == null || Hits[i].collider.GetComponent<CaveChunk>() == null)
                    continue;
                if (Hits[i].distance < bestDistance)
                {
                    bestDistance = Hits[i].distance;
                    best = i;
                }
            }

            if (best < 0)
                return false;

            hit = Hits[best];
            return true;
        }

        static void CollectSegments(CaveGenerator host, Bounds worldChunk, List<int> into)
        {
            into.Clear();
            for (int i = 0; i < host.segments.Count; i++)
            {
                CaveSegment segment = host.segments[i];
                if (segment.from < 0 || segment.to < 0 || segment.from >= host.nodes.Count || segment.to >= host.nodes.Count)
                    continue;

                CaveNode a = host.nodes[segment.from];
                CaveNode b = host.nodes[segment.to];
                Vector3 worldA = host.transform.TransformPoint(a.position);
                Vector3 worldB = host.transform.TransformPoint(b.position);
                float reach = Mathf.Max(a.radius, b.radius) + host.profile.NoiseMargin;
                var bounds = new Bounds(worldA, Vector3.zero);
                bounds.Encapsulate(worldB);
                bounds.Expand(reach * MaxScale(host.transform));
                if (bounds.Intersects(worldChunk))
                    into.Add(i);
            }
        }

        static CaveSurfaceMask Classify(CaveProfile profile, Vector3 normal)
        {
            float up = Vector3.Dot(normal.normalized, Vector3.up);
            if (up >= profile.floorDotThreshold)
                return CaveSurfaceMask.Floor;
            if (up <= -profile.ceilingDotThreshold)
                return CaveSurfaceMask.Ceiling;
            return CaveSurfaceMask.Wall;
        }

        static CaveScatterPrefab Pick(CaveProfile profile, CaveSurfaceMask surface, System.Random rng)
        {
            float total = 0f;
            List<CaveScatterPrefab> entries = profile.scatterPrefabs;
            for (int i = 0; i < entries.Count; i++)
            {
                CaveScatterPrefab entry = entries[i];
                if (entry == null || entry.prefab == null || entry.weight <= 0f)
                    continue;
                if ((entry.surfaces & surface) == 0)
                    continue;
                total += entry.weight;
            }

            if (total <= 0f)
                return null;

            float roll = (float)rng.NextDouble() * total;
            for (int i = 0; i < entries.Count; i++)
            {
                CaveScatterPrefab entry = entries[i];
                if (entry == null || entry.prefab == null || entry.weight <= 0f)
                    continue;
                if ((entry.surfaces & surface) == 0)
                    continue;
                roll -= entry.weight;
                if (roll <= 0f)
                    return entry;
            }

            return null;
        }

        static void Spawn(CaveScatterPrefab entry, Transform parent, RaycastHit hit, float scale, System.Random rng)
        {
            GameObject instance = InstantiatePrefab(entry.prefab, parent);
            if (instance == null)
                return;

            Vector3 normal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal.normalized : Vector3.up;
            Vector3 tangent = Vector3.Cross(normal, Mathf.Abs(normal.y) > 0.92f ? Vector3.right : Vector3.up);
            if (tangent.sqrMagnitude < 0.0001f)
                tangent = Vector3.right;
            tangent.Normalize();

            Quaternion align = Quaternion.FromToRotation(Vector3.up, normal);
            Quaternion spin = Quaternion.AngleAxis((float)rng.NextDouble() * 360f, normal);
            float tilt = ((float)rng.NextDouble() * 2f - 1f) * entry.maxTiltDegrees;
            Quaternion tiltRotation = Quaternion.AngleAxis(tilt, tangent);
            Quaternion rotation = tiltRotation * spin * align;

            instance.transform.SetPositionAndRotation(hit.point - normal * entry.embedDepth, rotation);
            instance.transform.localScale = Vector3.one * Mathf.Max(0.01f, scale);
        }

        static GameObject InstantiatePrefab(GameObject prefab, Transform parent)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                return (GameObject)UnityEditor.PrefabUtility.InstantiatePrefab(prefab, parent);
#endif
            return Object.Instantiate(prefab, parent);
        }

        static bool IsCrowded(List<Vector3> points, Vector3 candidate, float minDistance)
        {
            float minSqr = minDistance * minDistance;
            for (int i = 0; i < points.Count; i++)
            {
                if ((points[i] - candidate).sqrMagnitude < minSqr)
                    return true;
            }

            return false;
        }

        static Vector3 RandomDirection(System.Random rng)
        {
            // Leichte Bevorzugung von Boden und Decke, Wände bleiben über die seitlichen Richtungen erreichbar.
            float roll = (float)rng.NextDouble();
            if (roll < 0.34f)
                return Vector3.down;
            if (roll < 0.5f)
                return Vector3.up;

            float yaw = (float)(rng.NextDouble() * Mathf.PI * 2.0);
            float pitch = ((float)rng.NextDouble() - 0.5f) * 1.2f;
            return new Vector3(Mathf.Cos(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Sin(yaw) * Mathf.Cos(pitch));
        }

        static Vector3 RandomInsideSphere(System.Random rng)
        {
            for (int i = 0; i < 8; i++)
            {
                var p = new Vector3(
                    (float)(rng.NextDouble() * 2.0 - 1.0),
                    (float)(rng.NextDouble() * 2.0 - 1.0),
                    (float)(rng.NextDouble() * 2.0 - 1.0));
                if (p.sqrMagnitude <= 1f)
                    return p;
            }

            return Vector3.zero;
        }

        static float RandomRange(System.Random rng, float a, float b)
        {
            if (a > b)
            {
                float swap = a;
                a = b;
                b = swap;
            }

            return Mathf.Lerp(a, b, (float)rng.NextDouble());
        }

        static float MaxScale(Transform transform)
        {
            Vector3 lossy = transform.lossyScale;
            return Mathf.Max(0.001f, Mathf.Max(Mathf.Abs(lossy.x), Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));
        }
    }
}
