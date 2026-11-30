using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CaveSystem
{
    /// <summary>
    /// Steuert Spline, Dichtefeld, Chunk-Meshing und Set-Dressing.
    /// Der Ursprung dieses Objekts liegt im ersten Tunnel. Die Skalierung sollte 1 bleiben.
    /// </summary>
    [DisallowMultipleComponent]
    public class CaveGenerator : MonoBehaviour
    {
        public CaveProfile profile;

        [Tooltip("Set-Dressing direkt nach dem Mesh erzeugen.")]
        public bool generateDressing = true;

        [Tooltip("Gradienten des Dichtefelds. Das vermeidet sichtbare Normalen-Nähte zwischen Chunks. Ausgeschaltet wird Mesh.RecalculateNormals verwendet.")]
        public bool useAnalyticalNormals = true;

        [Tooltip("Dreht Winding und Normalen um, falls eine Pipeline die Innenflächen verwirft.")]
        public bool invertNormals;

        public LayerMask scatterMask = ~0;

        [Tooltip("Nach Generate Cave wird dieser Transform auf den Boden am ersten Höhlenknoten gesetzt.")]
        public Transform playerTransform;

        [Tooltip("Abstand der Füße über dem getroffenen Boden.")]
        [Min(0f)]
        public float playerSpawnClearance = 0.08f;

        public List<CaveNode> nodes = new List<CaveNode>();
        public List<CaveSegment> segments = new List<CaveSegment>();

        [Tooltip("Abgebaute Kugeln im lokalen Raum: xyz Mitte, w Radius.")]
        public List<Vector4> excavations = new List<Vector4>();

        Material _runtimeMaterial;

        void Reset()
        {
            scatterMask = ~0;
            generateDressing = true;
            useAnalyticalNormals = true;
        }

        [ContextMenu("Generate Cave")]
        public void GenerateCave()
        {
            if (profile == null)
            {
                Debug.LogError("Cave Generator: Kein Cave Profile zugewiesen.", this);
                return;
            }

            try
            {
                ClearCave();
                if (excavations != null)
                    excavations.Clear();
                Report("Baue Höhlenpfad", 0.02f);
                if (segments == null)
                    segments = new List<CaveSegment>();
                nodes = CaveSplineBuilder.Build(profile, segments);
                if (nodes.Count < 2 || segments.Count == 0)
                {
                    Debug.LogError("Cave Generator: Der Pfad hat keine gültigen Segmente ergeben.", this);
                    return;
                }

                var field = CreateField();
                List<Vector3Int> coords = CaveChunk.CollectCoords(profile, nodes, segments);
                var context = new CaveBuildContext
                {
                    profile = profile,
                    field = field,
                    material = ResolveMaterial(),
                    scratch = new MarchingCubesMesher.Scratch(),
                    useAnalyticalNormals = useAnalyticalNormals,
                    invertNormals = invertNormals
                };

                int built = 0;
                for (int i = 0; i < coords.Count; i++)
                {
                    Report("Meshe Chunk " + (i + 1) + " / " + coords.Count, 0.05f + 0.8f * (i / (float)Mathf.Max(1, coords.Count)));
                    if (CaveChunk.Create(context, coords[i], transform) != null)
                        built++;
                }

                if (built == 0)
                    Debug.LogWarning("Cave Generator: Kein Chunk hat eine Oberfläche erzeugt. Radius, Voxelgröße oder Noise prüfen.", this);

                if (generateDressing && built > 0)
                {
                    Report("Platziere Set-Dressing", 0.9f);
                    CaveDetailScatterer.Scatter(this);
                }

                if (built > 0 && playerTransform != null)
                {
                    Report("Setze Spieler an den Höhleneingang", 0.96f);
                    PlacePlayerAtCaveStart(playerTransform);
                }

                Report("Fertig", 1f);
                Debug.Log("Cave Generator: " + built + " Chunks, " + nodes.Count + " Knoten, " + segments.Count + " Segmente.", this);
            }
            finally
            {
                ClearProgress();
                MarkDirty();
            }
        }

        [ContextMenu("Regenerate Dressing Only")]
        public void RegenerateDressingOnly()
        {
            if (profile == null)
            {
                Debug.LogError("Cave Generator: Kein Cave Profile zugewiesen.", this);
                return;
            }

            if (GetComponentsInChildren<CaveChunk>().Length == 0)
            {
                Debug.LogWarning("Cave Generator: Es gibt noch kein Mesh. Zuerst Generate Cave ausführen.", this);
                return;
            }

            try
            {
                Report("Erneuere Set-Dressing", 0.3f);
                ClearDressing();
                CaveDetailScatterer.Scatter(this);
            }
            finally
            {
                ClearProgress();
                MarkDirty();
            }
        }

        [ContextMenu("Clear Cave")]
        public void ClearCave()
        {
            var doomed = new List<GameObject>();
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (child.GetComponent<CaveChunk>() != null)
                    doomed.Add(child.gameObject);
            }

            for (int i = 0; i < doomed.Count; i++)
                DestroyChunkHierarchy(doomed[i]);

            if (nodes != null)
                nodes.Clear();
            if (segments != null)
                segments.Clear();
            DestroyGenerated(_runtimeMaterial);
            _runtimeMaterial = null;
            MarkDirty();
        }

        public void ClearDressing()
        {
            CaveChunk[] chunks = GetComponentsInChildren<CaveChunk>();
            for (int i = 0; i < chunks.Length; i++)
            {
                Transform dressing = chunks[i].transform.Find("Dressing");
                if (dressing == null)
                    continue;

                var children = new List<GameObject>(dressing.childCount);
                for (int c = 0; c < dressing.childCount; c++)
                    children.Add(dressing.GetChild(c).gameObject);

                for (int c = 0; c < children.Count; c++)
                    DestroyGenerated(children[c]);
            }
        }

        /// <summary>
        /// Baut die Chunk-Meshes aus dem bestehenden Pfad neu, ohne Knoten oder Spieler zu verschieben.
        /// </summary>
        public void RebuildCaveMeshes()
        {
            if (profile == null || nodes == null || nodes.Count < 2 || segments == null || segments.Count == 0)
            {
                Debug.LogError("Cave Generator: Kein Pfad zum Neuaufbau der Meshes.", this);
                return;
            }

            try
            {
                var doomed = new List<GameObject>();
                for (int i = 0; i < transform.childCount; i++)
                {
                    Transform child = transform.GetChild(i);
                    if (child.GetComponent<CaveChunk>() != null)
                        doomed.Add(child.gameObject);
                }

                for (int i = 0; i < doomed.Count; i++)
                    DestroyChunkHierarchy(doomed[i]);

                CaveDensityField field = CreateField();
                List<Vector3Int> coords = CaveChunk.CollectCoords(profile, nodes, segments);
                var context = new CaveBuildContext
                {
                    profile = profile,
                    field = field,
                    material = ResolveMaterial(),
                    scratch = new MarchingCubesMesher.Scratch(),
                    useAnalyticalNormals = useAnalyticalNormals,
                    invertNormals = invertNormals
                };

                int built = 0;
                for (int i = 0; i < coords.Count; i++)
                {
                    if (CaveChunk.Create(context, coords[i], transform) != null)
                        built++;
                }

                Debug.Log("Cave Generator: " + built + " Chunks neu aufgebaut.", this);
            }
            finally
            {
                MarkDirty();
            }
        }

        /// <summary>
        /// Nimmt an der Weltposition eine Kugel aus dem Dichtefeld und baut die betroffenen Chunks neu.
        /// </summary>
        public bool Carve(Vector3 worldPoint, float radius)
        {
            return Carve(worldPoint, radius, Vector3.zero);
        }

        /// <summary>
        /// Schlägt eine Kugel in den Fels. intoWall zeigt von der Oberfläche tiefer in die Wand,
        /// damit hinter der alten Fläche weiter Gestein stehen bleibt.
        /// </summary>
        public bool Carve(Vector3 worldPoint, float radius, Vector3 intoWall)
        {
            if (profile == null || nodes == null || nodes.Count < 2 || segments == null || segments.Count == 0)
                return false;

            radius = Mathf.Clamp(radius, 0.35f, 0.7f);
            Vector3 center = worldPoint;
            if (intoWall.sqrMagnitude > 0.0001f)
                center += intoWall.normalized * (radius * 0.55f);

            Vector3 local = transform.InverseTransformPoint(center);
            if (excavations == null)
                excavations = new List<Vector4>();

            bool diggingDeeper = intoWall.sqrMagnitude > 0.0001f;
            if (!diggingDeeper && !TouchesExistingChunk(local, radius + 0.6f))
                return false;

            excavations.Add(new Vector4(local.x, local.y, local.z, radius));
            // Die Hülle hinter der Kugel bleibt Fels, damit der Hohlraum eine Rückwand hat und weiter abgegraben werden kann.
            float cover = radius + (diggingDeeper ? 1.8f : profile.voxelSize * 3f);
            RebuildVolume(local, cover);
            MarkDirty();
            return true;
        }

        bool TouchesExistingChunk(Vector3 localCenter, float radius)
        {
            CaveChunk[] existing = GetComponentsInChildren<CaveChunk>();
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] != null && ChunkIntersects(existing[i], localCenter, radius))
                    return true;
            }

            return false;
        }

        CaveDensityField CreateField()
        {
            var field = new CaveDensityField(profile, nodes, segments);
            field.SetDigs(excavations);
            return field;
        }

        void RebuildVolume(Vector3 localCenter, float radius)
        {
            CaveDensityField field = CreateField();
            var context = new CaveBuildContext
            {
                profile = profile,
                field = field,
                material = ResolveMaterial(),
                scratch = new MarchingCubesMesher.Scratch(),
                useAnalyticalNormals = useAnalyticalNormals,
                invertNormals = invertNormals
            };

            float size = Mathf.Max(0.5f, profile.chunkSize);
            Vector3 min = localCenter - Vector3.one * radius;
            Vector3 max = localCenter + Vector3.one * radius;
            int x0 = Mathf.FloorToInt(min.x / size);
            int y0 = Mathf.FloorToInt(min.y / size);
            int z0 = Mathf.FloorToInt(min.z / size);
            int x1 = Mathf.FloorToInt(max.x / size);
            int y1 = Mathf.FloorToInt(max.y / size);
            int z1 = Mathf.FloorToInt(max.z / size);

            var coords = new List<Vector3Int>();
            for (int y = y0; y <= y1; y++)
            {
                for (int z = z0; z <= z1; z++)
                {
                    for (int x = x0; x <= x1; x++)
                        coords.Add(new Vector3Int(x, y, z));
                }
            }

            CaveChunk[] existing = GetComponentsInChildren<CaveChunk>();
            var doomed = new List<GameObject>();
            for (int i = 0; i < existing.Length; i++)
            {
                CaveChunk chunk = existing[i];
                if (chunk == null)
                    continue;
                for (int c = 0; c < coords.Count; c++)
                {
                    if (chunk.coordinate != coords[c])
                        continue;
                    doomed.Add(chunk.gameObject);
                    break;
                }
            }

            for (int i = 0; i < doomed.Count; i++)
                DestroyChunkHierarchy(doomed[i]);

            for (int i = 0; i < coords.Count; i++)
                CaveChunk.Create(context, coords[i], transform);
        }

        static bool ChunkIntersects(CaveChunk chunk, Vector3 localCenter, float radius)
        {
            Vector3 center = chunk.transform.localPosition + chunk.localBounds.center;
            Vector3 extents = chunk.localBounds.extents;
            Vector3 closest = localCenter;
            closest.x = Mathf.Clamp(closest.x, center.x - extents.x, center.x + extents.x);
            closest.y = Mathf.Clamp(closest.y, center.y - extents.y, center.y + extents.y);
            closest.z = Mathf.Clamp(closest.z, center.z - extents.z, center.z + extents.z);
            return (closest - localCenter).sqrMagnitude <= radius * radius;
        }

        /// <summary>
        /// Setzt den Spieler auf den Höhlenboden unter dem ersten Knoten.
        /// Ein CharacterController wird für die Positionsänderung kurz ausgeschaltet.
        /// </summary>
        public bool PlacePlayerAtCaveStart(Transform player)
        {
            if (player == null)
                player = playerTransform;
            if (player == null)
            {
                Debug.LogWarning("Cave Generator: Kein Spieler zum Platzieren zugewiesen.", this);
                return false;
            }

            if (nodes == null || nodes.Count == 0)
            {
                Debug.LogWarning("Cave Generator: Keine Höhlenknoten. Zuerst die Höhle erzeugen.", this);
                return false;
            }

            Physics.SyncTransforms();

            CaveNode entrance = nodes[0];
            Vector3 origin = transform.TransformPoint(entrance.position);
            float castDistance = Mathf.Max(6f, entrance.radius * 3f);
            Vector3 rayStart = origin + Vector3.up * Mathf.Min(1.5f, entrance.radius * 0.35f);

            Vector3 floor = origin;
            bool hitFloor = false;
            RaycastHit[] hits = Physics.RaycastAll(rayStart, Vector3.down, castDistance, scatterMask, QueryTriggerInteraction.Ignore);
            float bestDistance = float.MaxValue;
            for (int i = 0; i < hits.Length; i++)
            {
                if (hits[i].collider == null || hits[i].collider.GetComponentInParent<CaveChunk>() == null)
                    continue;
                if (hits[i].distance < bestDistance)
                {
                    bestDistance = hits[i].distance;
                    floor = hits[i].point;
                    hitFloor = true;
                }
            }

            if (!hitFloor)
            {
                float flatten = profile != null ? Mathf.Max(1f, profile.floorFlatten) : 2.4f;
                floor = origin + Vector3.down * (entrance.radius / flatten);
                Debug.LogWarning("Cave Generator: Kein Boden-Raycast. Spieler wird unter dem ersten Knoten geschätzt platziert.", this);
            }

            CharacterController body = player.GetComponent<CharacterController>();
            bool reactivate = body != null && body.enabled;
            if (body != null)
                body.enabled = false;

            float clearance = playerSpawnClearance;
            if (body != null)
                clearance += body.skinWidth;
            player.position = floor + Vector3.up * clearance;

            if (body != null && reactivate)
                body.enabled = true;

            return true;
        }

        public Material ResolveMaterial()
        {
            if (profile != null && profile.caveMaterial != null)
                return profile.caveMaterial;

            if (_runtimeMaterial != null)
                return _runtimeMaterial;

            _runtimeMaterial = new Material(FindPipelineShader())
            {
                name = "CaveRuntimeMaterial"
            };

            Color rock = new Color(0.23f, 0.19f, 0.16f, 1f);
            if (_runtimeMaterial.HasProperty("_BaseColor"))
                _runtimeMaterial.SetColor("_BaseColor", rock);
            if (_runtimeMaterial.HasProperty("_Color"))
                _runtimeMaterial.SetColor("_Color", rock);
            if (_runtimeMaterial.HasProperty("_Smoothness"))
                _runtimeMaterial.SetFloat("_Smoothness", 0.16f);
            if (_runtimeMaterial.HasProperty("_Metallic"))
                _runtimeMaterial.SetFloat("_Metallic", 0.02f);
            return _runtimeMaterial;
        }

        public static void DestroyGenerated(UnityEngine.Object obj)
        {
            if (obj == null)
                return;

#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEngine.Object.DestroyImmediate(obj);
                return;
            }
#endif
            if (obj is GameObject go)
                go.SetActive(false);
            UnityEngine.Object.Destroy(obj);
        }

        static Shader FindPipelineShader()
        {
            RenderPipelineAsset pipeline = GraphicsSettings.currentRenderPipeline;
            string pipelineName = pipeline != null ? pipeline.GetType().Name : string.Empty;
            Shader shader = null;

            if (pipelineName.IndexOf("HDRenderPipeline", StringComparison.Ordinal) >= 0)
                shader = Shader.Find("HDRP/Lit");
            else
            {
                shader = Shader.Find("CaveGenerator/CaveTriplanar");
                if (shader == null)
                    shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            if (shader == null)
                shader = Shader.Find("Standard");
            if (shader == null)
                shader = Shader.Find("Diffuse");
            if (shader == null)
                shader = Shader.Find("Hidden/InternalErrorShader");
            return shader;
        }

        static void DestroyChunkHierarchy(GameObject chunk)
        {
            MeshFilter[] filters = chunk.GetComponentsInChildren<MeshFilter>(true);
            for (int i = 0; i < filters.Length; i++)
            {
                Mesh mesh = filters[i].sharedMesh;
                filters[i].sharedMesh = null;
                MeshCollider collider = filters[i].GetComponent<MeshCollider>();
                if (collider != null)
                    collider.sharedMesh = null;
                DestroyGenerated(mesh);
            }

            DestroyGenerated(chunk);
        }

        void OnDrawGizmosSelected()
        {
            if (profile == null)
                return;

            bool preview = nodes == null || nodes.Count == 0;
            List<CaveNode> drawNodes = nodes;
            List<CaveSegment> drawSegments = segments;
            if (preview)
            {
                drawSegments = new List<CaveSegment>();
                drawNodes = CaveSplineBuilder.Build(profile, drawSegments);
            }

            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.color = preview ? new Color(0.35f, 0.85f, 1f, 0.95f) : new Color(0.2f, 0.95f, 0.45f, 0.95f);
            if (drawSegments != null && drawNodes != null)
            {
                for (int i = 0; i < drawSegments.Count; i++)
                {
                    CaveSegment segment = drawSegments[i];
                    if (segment.from < 0 || segment.to < 0 || segment.from >= drawNodes.Count || segment.to >= drawNodes.Count)
                        continue;
                    Gizmos.DrawLine(drawNodes[segment.from].position, drawNodes[segment.to].position);
                }

                for (int i = 0; i < drawNodes.Count; i++)
                {
                    Gizmos.color = drawNodes[i].isChamber
                        ? new Color(1f, 0.68f, 0.18f, 0.95f)
                        : new Color(0.45f, 0.8f, 1f, 0.45f);
                    Gizmos.DrawWireSphere(drawNodes[i].position, drawNodes[i].isChamber ? 0.55f : 0.2f);
                }
            }

            CaveChunk[] chunks = GetComponentsInChildren<CaveChunk>();
            Gizmos.color = new Color(1f, 1f, 1f, 0.28f);
            if (chunks.Length > 0)
            {
                for (int i = 0; i < chunks.Length; i++)
                {
                    Gizmos.matrix = chunks[i].transform.localToWorldMatrix;
                    Gizmos.DrawWireCube(chunks[i].localBounds.center, chunks[i].localBounds.size);
                }
            }
            else if (drawNodes != null && drawSegments != null)
            {
                Gizmos.matrix = transform.localToWorldMatrix;
                List<Vector3Int> coords = CaveChunk.CollectCoords(profile, drawNodes, drawSegments);
                for (int i = 0; i < coords.Count; i++)
                {
                    Bounds bounds = CaveChunk.BoundsOf(profile, coords[i]);
                    Gizmos.DrawWireCube(bounds.center, bounds.size);
                }
            }

            Gizmos.matrix = Matrix4x4.identity;
        }

        static void Report(string message, float progress)
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEditor.EditorUtility.DisplayProgressBar("Cave Generator", message, Mathf.Clamp01(progress));
#else
            _ = message;
            _ = progress;
#endif
        }

        static void ClearProgress()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
                UnityEditor.EditorUtility.ClearProgressBar();
#endif
        }

        void MarkDirty()
        {
#if UNITY_EDITOR
            if (!Application.isPlaying)
            {
                UnityEditor.EditorUtility.SetDirty(this);
                if (gameObject.scene.IsValid())
                    UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(gameObject.scene);
            }
#endif
        }
    }
}
