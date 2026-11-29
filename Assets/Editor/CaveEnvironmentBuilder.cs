using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace ThreeDMiningVibe1
{
    /// <summary>
    /// Baut eine organische Höhlenkammer um BlockRaster und Red_Gnome
    /// und setzt Höhlenlicht, Grubenlampe sowie URP-Materialien.
    /// </summary>
    public static class CaveEnvironmentBuilder
    {
        private const string ScenePath = "Assets/Scenes/SampleScene.unity";
        private const string MaterialFolder = "Assets/Materials/Cave";
        private const string CaveName = "CaveEnvironment";
        private const string LampName = "Grubenlampe";
        private const float ChamberSize = 18f;
        private const float FloorTopY = 0f;
        private const float CeilingBottomY = 8.35f;

        [MenuItem("Tools/3DMiningVibe1/Build Cave Environment")]
        public static void BuildCaveEnvironment()
        {
            Scene scene = OpenSampleScene();
            EditorSceneManager.SetActiveScene(scene);

            int undoGroup = Undo.GetCurrentGroup();
            Undo.SetCurrentGroupName("Build Cave Environment");

            Transform raster = FindSceneObject("BlockRaster");
            Transform gnome = FindSceneObject("Red_Gnome");
            Transform camera = FindSceneObject("Kamera");
            if (raster == null || gnome == null)
            {
                Debug.LogError("Build Cave Environment: BlockRaster oder Red_Gnome fehlt in SampleScene.");
                return;
            }

            Material rock = CreateLitMaterial(
                "CaveRock",
                new Color(0.23f, 0.19f, 0.16f),
                metallic: 0.02f,
                smoothness: 0.055f,
                emission: Color.black);
            Material oreGold = CreateLitMaterial(
                "CaveOreGold",
                new Color(0.78f, 0.58f, 0.16f),
                metallic: 0.62f,
                smoothness: 0.46f,
                emission: new Color(1.55f, 0.95f, 0.28f));
            Material oreCopper = CreateLitMaterial(
                "CaveOreCopper",
                new Color(0.62f, 0.30f, 0.16f),
                metallic: 0.48f,
                smoothness: 0.34f,
                emission: new Color(1.15f, 0.32f, 0.10f));

            Bounds blockBounds = EncapsulateColliders(raster, fallbackSize: 5f);
            ChamberLayout layout = SolveLayout(blockBounds, gnome.position, camera != null ? camera.position : gnome.position + new Vector3(0f, 4f, 8f));
            Bounds cameraAir = BuildCameraAir(blockBounds, gnome.position, camera != null ? camera.position : layout.FloorCenter + Vector3.forward * 6f);
            Bounds blockKeepout = ExpandXZ(blockBounds, 0.45f, 0.35f);
            Bounds gnomeKeepout = new Bounds(gnome.position + Vector3.up * 1.1f, new Vector3(2.4f, 2.8f, 2.4f));

            GameObject cave = RebuildRoot();
            Transform floors = CreateGroup(cave.transform, "Boden");
            Transform walls = CreateGroup(cave.transform, "Waende");
            Transform pillars = CreateGroup(cave.transform, "Saeulen");
            Transform ceiling = CreateGroup(cave.transform, "Decke");
            Transform ores = CreateGroup(cave.transform, "Erze");

            System.Random rng = new System.Random(20261129);
            int segments = 0;
            segments += BuildFloor(floors, layout, rock);
            segments += BuildWalls(walls, layout, rock, rng, cameraAir, blockKeepout, gnomeKeepout);
            segments += BuildPillars(pillars, layout, rock, rng, cameraAir, blockKeepout, gnomeKeepout);
            segments += BuildCeiling(ceiling, layout, rock, rng, cameraAir);
            segments += BuildOreVeins(ores, layout, oreGold, oreCopper, rng, cameraAir, blockKeepout, gnomeKeepout);

            int lamps = EnsureGnomeLamp(gnome, camera);
            LowerLegacyGround();
            ApplyCaveLighting();
            bool createdVolume = EnsureGlobalVolume();

            Physics.SyncTransforms();
            string sight = ValidateSightAndFloor(cave.transform, gnome.position, blockBounds.center, camera != null ? camera.position : Vector3.zero);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
            AssetDatabase.SaveAssets();
            Undo.CollapseUndoOperations(undoGroup);

            Debug.Log(
                "Höhle aufgebaut: " + CaveName +
                " (" + segments + " Fels-/Erzsegmente, Grundfläche " +
                layout.Min.x.ToString("0.0") + ".." + layout.Max.x.ToString("0.0") + " / " +
                layout.Min.z.ToString("0.0") + ".." + layout.Max.z.ToString("0.0") +
                ", Bodenoberkante y=" + FloorTopY.ToString("0.0") +
                "). Materialien: CaveRock, CaveOreGold, CaveOreCopper. " +
                "Grubenlampe: " + lamps + ". Global Volume neu: " + createdVolume + ". " +
                sight);
        }

        private static Scene OpenSampleScene()
        {
            Scene active = SceneManager.GetActiveScene();
            if (active.path == ScenePath)
            {
                return active;
            }

            return EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        private static Transform FindSceneObject(string objectName)
        {
            GameObject[] roots = SceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == objectName)
                {
                    return roots[i].transform;
                }
            }

            GameObject found = GameObject.Find(objectName);
            return found != null ? found.transform : null;
        }

        private struct ChamberLayout
        {
            public Vector3 Min;
            public Vector3 Max;
            public Vector3 FloorCenter;
        }

        private static ChamberLayout SolveLayout(Bounds blocks, Vector3 gnomePosition, Vector3 cameraPosition)
        {
            float minX = Mathf.Min(blocks.min.x, gnomePosition.x) - 2.2f;
            float maxX = Mathf.Max(blocks.max.x, gnomePosition.x) + 2.2f;
            float minZ = Mathf.Min(blocks.min.z, gnomePosition.z) - 2.4f;
            float maxZ = Mathf.Max(blocks.max.z, gnomePosition.z) + 2.4f;

            minX = Mathf.Min(minX, cameraPosition.x - 3.2f);
            maxX = Mathf.Max(maxX, cameraPosition.x + 3.2f);
            minZ = Mathf.Min(minZ, cameraPosition.z - 3.2f);
            maxZ = Mathf.Max(maxZ, cameraPosition.z + 3.2f);

            float sizeX = maxX - minX;
            float sizeZ = maxZ - minZ;
            if (sizeX < ChamberSize)
            {
                float pad = (ChamberSize - sizeX) * 0.5f;
                minX -= pad;
                maxX += pad;
            }

            if (sizeZ < ChamberSize)
            {
                float pad = (ChamberSize - sizeZ) * 0.5f;
                minZ -= pad;
                maxZ += pad;
            }

            // Kamera bleibt mindestens 2,4 m innerhalb der Vorderkante, in die sie schaut.
            Vector3 towardCamera = cameraPosition - blocks.center;
            towardCamera.y = 0f;
            if (towardCamera.sqrMagnitude < 0.01f)
            {
                towardCamera = Vector3.forward;
            }

            towardCamera.Normalize();
            if (Mathf.Abs(towardCamera.z) >= Mathf.Abs(towardCamera.x))
            {
                if (towardCamera.z >= 0f)
                {
                    maxZ = Mathf.Max(maxZ, cameraPosition.z + 2.6f);
                }
                else
                {
                    minZ = Mathf.Min(minZ, cameraPosition.z - 2.6f);
                }
            }
            else if (towardCamera.x >= 0f)
            {
                maxX = Mathf.Max(maxX, cameraPosition.x + 2.6f);
            }
            else
            {
                minX = Mathf.Min(minX, cameraPosition.x - 2.6f);
            }

            ChamberLayout layout;
            layout.Min = new Vector3(minX, FloorTopY, minZ);
            layout.Max = new Vector3(maxX, CeilingBottomY, maxZ);
            layout.FloorCenter = new Vector3((minX + maxX) * 0.5f, FloorTopY, (minZ + maxZ) * 0.5f);
            return layout;
        }

        private static Bounds BuildCameraAir(Bounds blocks, Vector3 gnomePosition, Vector3 cameraPosition)
        {
            Vector3 look = (blocks.center + gnomePosition) * 0.5f;
            look.y = Mathf.Max(1.35f, gnomePosition.y + 1.2f);
            Bounds air = new Bounds(cameraPosition, new Vector3(4.5f, 3.2f, 4.5f));
            air.Encapsulate(look);
            air.Encapsulate(blocks.center + Vector3.up * 1.6f);
            air.Encapsulate(gnomePosition + Vector3.up * 1.3f);
            Vector3 back = cameraPosition - look;
            back.y = 0f;
            if (back.sqrMagnitude > 0.01f)
            {
                air.Encapsulate(cameraPosition + back.normalized * 1.4f);
            }

            Vector3 min = air.min;
            min.y = Mathf.Max(min.y, 0.55f);
            air.min = min;
            air.Expand(new Vector3(1.4f, 0.8f, 0.8f));
            return air;
        }

        private static Bounds ExpandXZ(Bounds bounds, float xz, float y)
        {
            bounds.Expand(new Vector3(xz * 2f, y * 2f, xz * 2f));
            return bounds;
        }

        private static GameObject RebuildRoot()
        {
            Scene scene = SceneManager.GetActiveScene();
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i].name == CaveName)
                {
                    Undo.DestroyObjectImmediate(roots[i]);
                }
            }

            GameObject cave = new GameObject(CaveName);
            Undo.RegisterCreatedObjectUndo(cave, "Cave Environment");
            return cave;
        }

        private static Transform CreateGroup(Transform parent, string name)
        {
            GameObject group = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(group, "Cave Group");
            group.transform.SetParent(parent, false);
            return group.transform;
        }

        private static int BuildFloor(Transform parent, ChamberLayout layout, Material rock)
        {
            float width = layout.Max.x - layout.Min.x;
            float depth = layout.Max.z - layout.Min.z;
            const float thickness = 0.8f;
            CreateSegment(
                parent,
                "Hoehlenboden",
                PrimitiveType.Cube,
                new Vector3(layout.FloorCenter.x, FloorTopY - thickness * 0.5f, layout.FloorCenter.z),
                Vector3.zero,
                new Vector3(width, thickness, depth),
                rock,
                solidBox: true);
            return 1;
        }

        private static int BuildWalls(
            Transform parent,
            ChamberLayout layout,
            Material rock,
            System.Random rng,
            Bounds cameraAir,
            Bounds blockKeepout,
            Bounds gnomeKeepout)
        {
            int count = 0;
            count += WallRun(parent, rock, rng, cameraAir, blockKeepout, gnomeKeepout, layout.Min.x, layout.Max.x, layout.Min.z, true, false);
            count += WallRun(parent, rock, rng, cameraAir, blockKeepout, gnomeKeepout, layout.Min.x, layout.Max.x, layout.Max.z, true, true);
            count += WallRun(parent, rock, rng, cameraAir, blockKeepout, gnomeKeepout, layout.Min.z, layout.Max.z, layout.Min.x, false, false);
            count += WallRun(parent, rock, rng, cameraAir, blockKeepout, gnomeKeepout, layout.Min.z, layout.Max.z, layout.Max.x, false, true);

            count += ScatterSkirt(parent, rock, rng, layout, cameraAir, blockKeepout, gnomeKeepout);
            return count;
        }

        private static int WallRun(
            Transform parent,
            Material rock,
            System.Random rng,
            Bounds cameraAir,
            Bounds blockKeepout,
            Bounds gnomeKeepout,
            float from,
            float to,
            float edge,
            bool alongX,
            bool positiveEdge)
        {
            int created = 0;
            float length = to - from;
            int steps = Mathf.Max(4, Mathf.RoundToInt(length / 2.15f));
            for (int i = 0; i < steps; i++)
            {
                float t = (i + 0.5f) / steps;
                float along = Mathf.Lerp(from, to, t) + Next(rng, -0.18f, 0.18f);
                float height = Next(rng, 7.7f, 10.1f);
                float thickness = Next(rng, 1.55f, 2.85f);
                float span = (length / steps) * Next(rng, 1.18f, 1.48f);
                float yaw = Next(rng, -11f, 11f);
                float lean = Next(rng, 3.5f, 8.5f) * (positiveEdge ? -1f : 1f);
                float outward = thickness * 0.28f * (positiveEdge ? 1f : -1f);

                Vector3 position;
                Vector3 scale;
                Vector3 euler;
                if (alongX)
                {
                    position = new Vector3(along, height * 0.5f - 0.55f, edge + outward);
                    scale = new Vector3(span, height, thickness);
                    euler = new Vector3(lean * 0.25f, yaw, 0f);
                }
                else
                {
                    position = new Vector3(edge + outward, height * 0.5f - 0.55f, along);
                    scale = new Vector3(thickness, height, span);
                    euler = new Vector3(0f, yaw, lean * 0.25f);
                }

                if (IntersectsReserved(position, euler, scale, cameraAir) ||
                    IntersectsReserved(position, euler, scale, blockKeepout) ||
                    IntersectsReserved(position, euler, scale, gnomeKeepout))
                {
                    if (alongX)
                    {
                        position.z = edge + outward * 1.8f;
                    }
                    else
                    {
                        position.x = edge + outward * 1.8f;
                    }
                }

                string name = alongX
                    ? (positiveEdge ? "Wand_Nord_" : "Wand_Sued_") + i
                    : (positiveEdge ? "Wand_Ost_" : "Wand_West_") + i;
                CreateSegment(parent, name, PrimitiveType.Cube, position, euler, scale, rock, solidBox: true);
                created++;

                if (i % 2 == 0)
                {
                    Vector3 bulgePos = position + Vector3.up * Next(rng, -0.4f, 1.1f);
                    float bulge = Next(rng, 0.7f, 1.45f);
                    Vector3 bulgeScale = new Vector3(bulge, bulge * Next(rng, 0.8f, 1.3f), bulge);
                    if (!IntersectsReserved(bulgePos, euler, bulgeScale, cameraAir) &&
                        !IntersectsReserved(bulgePos, euler, bulgeScale, blockKeepout) &&
                        !IntersectsReserved(bulgePos, euler, bulgeScale, gnomeKeepout))
                    {
                        CreateSegment(parent, name + "_Wulst", PrimitiveType.Sphere, bulgePos, euler, bulgeScale, rock, solidBox: false);
                        created++;
                    }
                }
            }

            return created;
        }

        private static int ScatterSkirt(
            Transform parent,
            Material rock,
            System.Random rng,
            ChamberLayout layout,
            Bounds cameraAir,
            Bounds blockKeepout,
            Bounds gnomeKeepout)
        {
            int created = 0;
            for (int i = 0; i < 18; i++)
            {
                bool onX = Next(rng, 0f, 1f) > 0.5f;
                float x = onX ? Next(rng, layout.Min.x + 0.8f, layout.Max.x - 0.8f) : (Next(rng, 0f, 1f) > 0.5f ? layout.Min.x + Next(rng, 0.7f, 1.6f) : layout.Max.x - Next(rng, 0.7f, 1.6f));
                float z = onX ? (Next(rng, 0f, 1f) > 0.5f ? layout.Min.z + Next(rng, 0.7f, 1.6f) : layout.Max.z - Next(rng, 0.7f, 1.6f)) : Next(rng, layout.Min.z + 0.8f, layout.Max.z - 0.8f);
                float height = Next(rng, 0.7f, 1.8f);
                Vector3 scale = new Vector3(Next(rng, 0.8f, 1.8f), height, Next(rng, 0.7f, 1.6f));
                Vector3 position = new Vector3(x, height * 0.35f, z);
                Vector3 euler = new Vector3(Next(rng, -8f, 8f), Next(rng, 0f, 180f), Next(rng, -8f, 8f));
                if (IntersectsReserved(position, euler, scale, cameraAir) ||
                    IntersectsReserved(position, euler, scale, blockKeepout) ||
                    IntersectsReserved(position, euler, scale, gnomeKeepout))
                {
                    continue;
                }

                PrimitiveType primitive = i % 3 == 0 ? PrimitiveType.Sphere : PrimitiveType.Cube;
                CreateSegment(parent, "Randfels_" + i, primitive, position, euler, scale, rock, solidBox: primitive == PrimitiveType.Cube);
                created++;
            }

            return created;
        }

        private static int BuildPillars(
            Transform parent,
            ChamberLayout layout,
            Material rock,
            System.Random rng,
            Bounds cameraAir,
            Bounds blockKeepout,
            Bounds gnomeKeepout)
        {
            Vector3[] anchors =
            {
                new Vector3(layout.Min.x + 2.1f, 0f, layout.Min.z + 2.2f),
                new Vector3(layout.Max.x - 2.1f, 0f, layout.Min.z + 2.2f),
                new Vector3(layout.Min.x + 2.3f, 0f, layout.Max.z - 2.6f),
                new Vector3(layout.Max.x - 2.3f, 0f, layout.Max.z - 2.6f),
                new Vector3(layout.Min.x + 3.4f, 0f, layout.FloorCenter.z),
                new Vector3(layout.Max.x - 3.2f, 0f, layout.FloorCenter.z - 1.4f)
            };

            int created = 0;
            for (int i = 0; i < anchors.Length; i++)
            {
                float height = Next(rng, 5.5f, 8.8f);
                Vector3 scale = new Vector3(Next(rng, 0.9f, 1.7f), height, Next(rng, 0.85f, 1.55f));
                Vector3 position = anchors[i] + new Vector3(Next(rng, -0.25f, 0.25f), height * 0.5f - 0.3f, Next(rng, -0.25f, 0.25f));
                Vector3 euler = new Vector3(Next(rng, -4f, 4f), Next(rng, 0f, 40f), Next(rng, -4f, 4f));
                if (IntersectsReserved(position, euler, scale, cameraAir) ||
                    IntersectsReserved(position, euler, scale, blockKeepout) ||
                    IntersectsReserved(position, euler, scale, gnomeKeepout))
                {
                    continue;
                }

                CreateSegment(parent, "Saeule_" + i, PrimitiveType.Cube, position, euler, scale, rock, solidBox: true);
                Vector3 capScale = scale + new Vector3(0.45f, -height * 0.72f, 0.4f);
                Vector3 capPos = position + Vector3.up * (height * 0.28f);
                if (!IntersectsReserved(capPos, euler, capScale, cameraAir))
                {
                    CreateSegment(parent, "Saeule_" + i + "_Kopf", PrimitiveType.Cube, capPos, euler + new Vector3(0f, 18f, 0f), capScale, rock, solidBox: true);
                    created++;
                }

                created++;
            }

            return created;
        }

        private static int BuildCeiling(
            Transform parent,
            ChamberLayout layout,
            Material rock,
            System.Random rng,
            Bounds cameraAir)
        {
            int created = 0;
            float width = layout.Max.x - layout.Min.x;
            float depth = layout.Max.z - layout.Min.z;
            float stepX = width / 3f;
            float stepZ = depth / 3f;
            for (int ix = 0; ix < 3; ix++)
            {
                for (int iz = 0; iz < 3; iz++)
                {
                    float thickness = Next(rng, 0.85f, 1.55f);
                    float bottom = CeilingBottomY + Next(rng, -0.15f, 0.55f);
                    float x = layout.Min.x + (ix + 0.5f) * stepX + Next(rng, -0.25f, 0.25f);
                    float z = layout.Min.z + (iz + 0.5f) * stepZ + Next(rng, -0.25f, 0.25f);
                    Vector3 scale = new Vector3(stepX * Next(rng, 1.12f, 1.34f), thickness, stepZ * Next(rng, 1.12f, 1.34f));
                    Vector3 position = new Vector3(x, bottom + thickness * 0.5f, z);
                    Vector3 euler = new Vector3(0f, Next(rng, -8f, 8f), 0f);
                    if (IntersectsReserved(position, euler, scale, cameraAir))
                    {
                        position.y = cameraAir.max.y + thickness * 0.5f + 0.35f;
                    }

                    CreateSegment(parent, "Decke_" + ix + "_" + iz, PrimitiveType.Cube, position, euler, scale, rock, solidBox: true);
                    created++;
                }
            }

            created += BuildOverhang(parent, rock, rng, layout, cameraAir, layout.Min.z + depth * 0.22f, true);
            created += BuildOverhang(parent, rock, rng, layout, cameraAir, layout.Min.x + 1.4f, false);
            created += BuildOverhang(parent, rock, rng, layout, cameraAir, layout.Max.x - 1.4f, false);
            return created;
        }

        private static int BuildOverhang(
            Transform parent,
            Material rock,
            System.Random rng,
            ChamberLayout layout,
            Bounds cameraAir,
            float anchor,
            bool alongBack)
        {
            int created = 0;
            for (int i = 0; i < 3; i++)
            {
                float thickness = Next(rng, 0.55f, 1.05f);
                float bottom = Next(rng, 6.7f, 7.6f);
                Vector3 scale = alongBack
                    ? new Vector3(Next(rng, 3.2f, 5.4f), thickness, Next(rng, 1.6f, 2.8f))
                    : new Vector3(Next(rng, 1.5f, 2.4f), thickness, Next(rng, 3.4f, 5.2f));
                float along = alongBack
                    ? Mathf.Lerp(layout.Min.x + 2f, layout.Max.x - 2f, (i + 0.5f) / 3f)
                    : Mathf.Lerp(layout.Min.z + 1.5f, layout.FloorCenter.z, (i + 0.35f) / 3f);
                Vector3 position = alongBack
                    ? new Vector3(along, bottom + thickness * 0.5f, anchor)
                    : new Vector3(anchor, bottom + thickness * 0.5f, along);
                Vector3 euler = new Vector3(alongBack ? Next(rng, 6f, 12f) : 0f, Next(rng, -6f, 6f), alongBack ? 0f : Next(rng, -10f, 10f));
                if (IntersectsReserved(position, euler, scale, cameraAir))
                {
                    continue;
                }

                CreateSegment(parent, "Ueberhang_" + (alongBack ? "Hinten_" : "Seite_") + i, PrimitiveType.Cube, position, euler, scale, rock, solidBox: true);
                created++;
            }

            return created;
        }

        private static int BuildOreVeins(
            Transform parent,
            ChamberLayout layout,
            Material gold,
            Material copper,
            System.Random rng,
            Bounds cameraAir,
            Bounds blockKeepout,
            Bounds gnomeKeepout)
        {
            Vector3[] spots =
            {
                new Vector3(layout.Min.x + 1.15f, 1.6f, layout.FloorCenter.z - 2.5f),
                new Vector3(layout.Min.x + 1.35f, 2.4f, layout.FloorCenter.z + 1.2f),
                new Vector3(layout.Max.x - 1.2f, 1.8f, layout.Min.z + 3.2f),
                new Vector3(layout.Max.x - 1.35f, 3.1f, layout.FloorCenter.z + 0.4f),
                new Vector3(layout.FloorCenter.x - 2.2f, 2.2f, layout.Min.z + 1.15f),
                new Vector3(layout.FloorCenter.x + 3.1f, 1.4f, layout.Min.z + 1.3f)
            };

            int created = 0;
            for (int i = 0; i < spots.Length; i++)
            {
                Material material = i % 2 == 0 ? gold : copper;
                string prefix = i % 2 == 0 ? "Erzgold_" : "Erzkupfer_";
                Vector3 euler = new Vector3(Next(rng, -12f, 12f), Next(rng, 0f, 90f), Next(rng, -18f, 18f));
                Vector3 scale = new Vector3(Next(rng, 0.35f, 0.7f), Next(rng, 0.28f, 0.55f), Next(rng, 0.22f, 0.48f));
                if (IntersectsReserved(spots[i], euler, scale, cameraAir) ||
                    IntersectsReserved(spots[i], euler, scale, blockKeepout) ||
                    IntersectsReserved(spots[i], euler, scale, gnomeKeepout))
                {
                    continue;
                }

                CreateSegment(parent, prefix + i, PrimitiveType.Cube, spots[i], euler, scale, material, solidBox: true);
                Vector3 flake = spots[i] + new Vector3(Next(rng, -0.18f, 0.18f), Next(rng, 0.05f, 0.22f), Next(rng, -0.12f, 0.12f));
                Vector3 flakeScale = scale * 0.55f;
                if (!IntersectsReserved(flake, euler, flakeScale, cameraAir))
                {
                    CreateSegment(parent, prefix + i + "_Kristall", PrimitiveType.Sphere, flake, euler, flakeScale, material, solidBox: false);
                    created++;
                }

                created++;
            }

            return created;
        }

        private static GameObject CreateSegment(
            Transform parent,
            string name,
            PrimitiveType type,
            Vector3 position,
            Vector3 euler,
            Vector3 scale,
            Material material,
            bool solidBox)
        {
            GameObject segment = GameObject.CreatePrimitive(type);
            Undo.RegisterCreatedObjectUndo(segment, "Cave Segment");
            segment.name = name;
            segment.transform.SetParent(parent, false);
            segment.transform.position = position;
            segment.transform.rotation = Quaternion.Euler(euler);
            segment.transform.localScale = scale;

            MeshRenderer renderer = segment.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            renderer.receiveShadows = true;

            if (solidBox)
            {
                BoxCollider box = segment.GetComponent<BoxCollider>();
                if (box == null)
                {
                    Collider existing = segment.GetComponent<Collider>();
                    if (existing != null)
                    {
                        Undo.DestroyObjectImmediate(existing);
                    }

                    box = Undo.AddComponent<BoxCollider>(segment);
                }

                box.enabled = true;
                box.isTrigger = false;
            }
            else
            {
                SphereCollider sphere = segment.GetComponent<SphereCollider>();
                if (sphere == null)
                {
                    Collider existing = segment.GetComponent<Collider>();
                    if (existing != null)
                    {
                        Undo.DestroyObjectImmediate(existing);
                    }

                    sphere = Undo.AddComponent<SphereCollider>(segment);
                }

                sphere.enabled = true;
                sphere.isTrigger = false;
            }

            return segment;
        }

        private static bool IntersectsReserved(Vector3 position, Vector3 euler, Vector3 scale, Bounds reserved)
        {
            Bounds world = RotatedBounds(position, Quaternion.Euler(euler), scale);
            return world.Intersects(reserved);
        }

        private static Bounds RotatedBounds(Vector3 center, Quaternion rotation, Vector3 scale)
        {
            Vector3 extents = new Vector3(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z)) * 0.5f;
            Vector3 axisX = Abs(rotation * new Vector3(extents.x, 0f, 0f));
            Vector3 axisY = Abs(rotation * new Vector3(0f, extents.y, 0f));
            Vector3 axisZ = Abs(rotation * new Vector3(0f, 0f, extents.z));
            return new Bounds(center, (axisX + axisY + axisZ) * 2f);
        }

        private static Vector3 Abs(Vector3 value)
        {
            return new Vector3(Mathf.Abs(value.x), Mathf.Abs(value.y), Mathf.Abs(value.z));
        }

        private static int EnsureGnomeLamp(Transform gnome, Transform camera)
        {
            Transform existing = FindChildRecursive(gnome, LampName);
            GameObject lampObject;
            if (existing != null)
            {
                lampObject = existing.gameObject;
                Undo.RecordObject(lampObject.transform, "Grubenlampe");
            }
            else
            {
                lampObject = new GameObject(LampName);
                Undo.RegisterCreatedObjectUndo(lampObject, "Grubenlampe");
                lampObject.transform.SetParent(gnome, false);
            }

            Bounds visual = EncapsulateRenderers(gnome, lampObject.transform);
            Vector3 forward = VisualForward(gnome);
            Vector3 anchor = visual.size.y > 0.2f
                ? visual.center + Vector3.up * (visual.extents.y * 0.22f) + forward * Mathf.Max(0.28f, visual.extents.z * 0.42f)
                : gnome.position + Vector3.up * 1.15f + forward * 0.35f;
            lampObject.transform.position = anchor;
            lampObject.transform.rotation = Quaternion.LookRotation(forward + Vector3.down * 0.22f, Vector3.up);

            Light lamp = lampObject.GetComponent<Light>();
            if (lamp == null)
            {
                lamp = Undo.AddComponent<Light>(lampObject);
            }
            else
            {
                Undo.RecordObject(lamp, "Grubenlampe");
            }

            lamp.type = LightType.Point;
            lamp.lightUnit = LightUnit.Lumen;
            lamp.color = new Color(1f, 0.64f, 0.34f);
            lamp.useColorTemperature = false;
            float bodyHeight = Mathf.Max(visual.size.y, 1.4f);
            lamp.range = Mathf.Clamp(bodyHeight * 4.2f, 8f, 14f);
            lamp.intensity = 1650f;
            lamp.shadows = LightShadows.Soft;
            lamp.shadowStrength = 0.82f;
            lamp.bounceIntensity = 1f;
            lamp.enabled = true;

            UniversalAdditionalLightData additional = lampObject.GetComponent<UniversalAdditionalLightData>();
            if (additional == null)
            {
                additional = Undo.AddComponent<UniversalAdditionalLightData>(lampObject);
            }

            additional.usePipelineSettings = true;
            SerializedObject lampData = new SerializedObject(additional);
            SerializedProperty shadowTier = lampData.FindProperty("m_AdditionalLightsShadowResolutionTier");
            if (shadowTier != null)
            {
                shadowTier.intValue = UniversalAdditionalLightData.AdditionalLightsShadowResolutionTierLow;
                lampData.ApplyModifiedProperties();
            }
            if (camera != null)
            {
                SerializedObject gnomeData = new SerializedObject(gnome.GetComponent<GnomePlayerController>());
                SerializedProperty cameraReference = gnomeData.FindProperty("cameraReference");
                if (cameraReference != null && cameraReference.objectReferenceValue == null)
                {
                    cameraReference.objectReferenceValue = camera;
                    gnomeData.ApplyModifiedProperties();
                }
            }

            return 1;
        }

        private static Vector3 VisualForward(Transform gnome)
        {
            float yawOffset = 180f;
            GnomePlayerController controller = gnome.GetComponent<GnomePlayerController>();
            if (controller != null)
            {
                SerializedObject serialized = new SerializedObject(controller);
                SerializedProperty yaw = serialized.FindProperty("modelForwardYawOffset");
                if (yaw != null)
                {
                    yawOffset = yaw.floatValue;
                }
            }

            Vector3 forward = (gnome.rotation * Quaternion.Inverse(Quaternion.Euler(0f, yawOffset, 0f))) * Vector3.forward;
            forward.y = 0f;
            if (forward.sqrMagnitude < 0.0001f)
            {
                return Vector3.forward;
            }

            return forward.normalized;
        }

        private static void LowerLegacyGround()
        {
            Transform boden = FindSceneObject("Boden");
            if (boden == null)
            {
                return;
            }

            Undo.RecordObject(boden, "Boden unter Höhlenboden");
            float scaleY = Mathf.Abs(boden.localScale.y);
            if (scaleY < 0.01f)
            {
                scaleY = 1f;
            }

            Vector3 position = boden.position;
            position.y = -1.05f - scaleY * 0.5f;
            boden.position = position;

            Collider collider = boden.GetComponent<Collider>();
            if (collider != null)
            {
                Undo.RecordObject(collider, "Boden-Collider");
                collider.enabled = true;
                collider.isTrigger = false;
            }

            Renderer renderer = boden.GetComponent<Renderer>();
            if (renderer != null)
            {
                Undo.RecordObject(renderer, "Boden verdecken");
                renderer.enabled = false;
            }
        }

        private static void ApplyCaveLighting()
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.095f, 0.088f, 0.08f);
            RenderSettings.ambientEquatorColor = new Color(0.042f, 0.038f, 0.034f);
            RenderSettings.ambientGroundColor = new Color(0.018f, 0.015f, 0.013f);
            RenderSettings.ambientIntensity = 1f;
            RenderSettings.reflectionIntensity = 0.28f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Exponential;
            RenderSettings.fogColor = new Color(0.035f, 0.03f, 0.027f);
            RenderSettings.fogDensity = 0.018f;

            Transform sunTransform = FindSceneObject("Directional Light");
            if (sunTransform == null)
            {
                return;
            }

            Light sun = sunTransform.GetComponent<Light>();
            if (sun == null)
            {
                return;
            }

            Undo.RecordObject(sun, "Höhlen-Richtungslicht");
            sun.type = LightType.Directional;
            sun.lightUnit = LightUnit.Lux;
            sun.useColorTemperature = true;
            sun.color = Color.white;
            sun.colorTemperature = 7100f;
            sun.intensity = 0.48f;
            sun.shadows = LightShadows.Soft;
            sun.shadowStrength = 0.92f;
        }

        private static bool EnsureGlobalVolume()
        {
            Volume[] volumes = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include);
            Volume global = null;
            for (int i = 0; i < volumes.Length; i++)
            {
                if (volumes[i].isGlobal)
                {
                    global = volumes[i];
                    break;
                }
            }

            bool created = false;
            if (global == null)
            {
                GameObject volumeObject = new GameObject("Global Volume");
                Undo.RegisterCreatedObjectUndo(volumeObject, "Global Volume");
                global = Undo.AddComponent<Volume>(volumeObject);
                global.isGlobal = true;
                global.priority = 0f;
                global.weight = 1f;
                created = true;
            }

            VolumeProfile profile = global.sharedProfile;
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                profile.name = "CaveVolumeProfile";
                string path = "Assets/Settings/CaveVolumeProfile.asset";
                AssetDatabase.CreateAsset(profile, path);
                global.sharedProfile = profile;
            }
            else
            {
                Undo.RecordObject(profile, "Höhlen-Volume");
            }

            Tonemapping tonemapping = GetOrAdd(profile, out Tonemapping _);
            tonemapping.active = true;
            tonemapping.mode.Override(TonemappingMode.ACES);

            Bloom bloom = GetOrAdd(profile, out Bloom _);
            bloom.active = true;
            if (!bloom.intensity.overrideState)
            {
                bloom.intensity.Override(0.32f);
            }

            if (!bloom.threshold.overrideState)
            {
                bloom.threshold.Override(0.9f);
            }

            if (!bloom.scatter.overrideState)
            {
                bloom.scatter.Override(0.62f);
            }

            Vignette vignette = GetOrAdd(profile, out Vignette _);
            vignette.active = true;
            if (!vignette.intensity.overrideState)
            {
                vignette.intensity.Override(0.24f);
            }

            if (!vignette.smoothness.overrideState)
            {
                vignette.smoothness.Override(0.35f);
            }

            EditorUtility.SetDirty(profile);
            EditorUtility.SetDirty(global);
            return created;
        }

        private static T GetOrAdd<T>(VolumeProfile profile, out T component) where T : VolumeComponent
        {
            if (!profile.TryGet(out component))
            {
                component = profile.Add<T>(true);
            }

            return component;
        }

        private static string ValidateSightAndFloor(Transform cave, Vector3 gnomePosition, Vector3 blockCenter, Vector3 cameraPosition)
        {
            Vector3 floorProbe = new Vector3(gnomePosition.x, 4f, gnomePosition.z);
            string floor;
            if (Physics.Raycast(floorProbe, Vector3.down, out RaycastHit floorHit, 8f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                floor = "Boden unter Red_Gnome bei y=" + floorHit.point.y.ToString("0.00") + " (" + floorHit.collider.name + ")";
            }
            else
            {
                floor = "WARNUNG: kein Boden unter Red_Gnome";
                Debug.LogWarning(floor);
            }

            int blocked = 0;
            if (cameraPosition.sqrMagnitude > 0.01f)
            {
                blocked += CountBlockers(cameraPosition, gnomePosition + Vector3.up * 1.1f, cave);
                blocked += CountBlockers(cameraPosition, blockCenter + Vector3.up * 0.4f, cave);
            }

            int colliders = cave.GetComponentsInChildren<Collider>(true).Length;
            int inactive = 0;
            Collider[] all = cave.GetComponentsInChildren<Collider>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (!all[i].enabled || all[i].isTrigger)
                {
                    inactive++;
                }
            }

            if (blocked > 0)
            {
                Debug.LogWarning("Höhlengeometrie schneidet die Kamerasicht: " + blocked + " Treffer.");
            }

            return floor + ". Cave-Collider: " + colliders + ", inaktiv/Trigger: " + inactive + ", Sichtblocker: " + blocked + ".";
        }

        private static int CountBlockers(Vector3 from, Vector3 to, Transform cave)
        {
            Vector3 direction = to - from;
            float distance = direction.magnitude;
            if (distance < 0.05f)
            {
                return 0;
            }

            RaycastHit[] hits = Physics.RaycastAll(from, direction.normalized, distance - 0.15f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            int blocked = 0;
            for (int i = 0; i < hits.Length; i++)
            {
                Transform hit = hits[i].transform;
                if (hit != null && hit.IsChildOf(cave))
                {
                    Debug.LogWarning("Sicht von Kamera blockiert durch " + hit.name + " bei " + hits[i].point);
                    blocked++;
                }
            }

            return blocked;
        }

        private static Bounds EncapsulateColliders(Transform root, float fallbackSize)
        {
            Collider[] colliders = root.GetComponentsInChildren<Collider>(true);
            bool any = false;
            Bounds bounds = new Bounds(root.position, Vector3.one * fallbackSize);
            for (int i = 0; i < colliders.Length; i++)
            {
                if (!any)
                {
                    bounds = colliders[i].bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(colliders[i].bounds);
                }
            }

            return bounds;
        }

        private static Bounds EncapsulateRenderers(Transform root, Transform ignore)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            bool any = false;
            Bounds bounds = new Bounds(root.position, Vector3.one);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (ignore != null && (renderers[i].transform == ignore || renderers[i].transform.IsChildOf(ignore)))
                {
                    continue;
                }

                if (!any)
                {
                    bounds = renderers[i].bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderers[i].bounds);
                }
            }

            return any ? bounds : bounds;
        }

        private static Transform FindChildRecursive(Transform root, string childName)
        {
            if (root.name == childName)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindChildRecursive(root.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static Material CreateLitMaterial(string assetName, Color baseColor, float metallic, float smoothness, Color emission)
        {
            if (!AssetDatabase.IsValidFolder("Assets/Materials"))
            {
                AssetDatabase.CreateFolder("Assets", "Materials");
            }

            if (!AssetDatabase.IsValidFolder(MaterialFolder))
            {
                AssetDatabase.CreateFolder("Assets/Materials", "Cave");
            }

            string path = MaterialFolder + "/" + assetName + ".mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("URP-Lit-Shader wurde nicht gefunden.");
                shader = Shader.Find("Standard");
            }

            if (material == null)
            {
                material = new Material(shader) { name = assetName };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                Undo.RecordObject(material, "Höhlenmaterial");
                material.shader = shader;
            }

            material.SetColor("_BaseColor", baseColor);
            material.SetColor("_Color", baseColor);
            material.SetFloat("_Metallic", metallic);
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_WorkflowMode", 1f);
            material.SetFloat("_OcclusionStrength", 1f);
            bool emissive = emission.maxColorComponent > 0.01f;
            material.SetColor("_EmissionColor", emissive ? emission : Color.black);
            material.globalIlluminationFlags = emissive
                ? MaterialGlobalIlluminationFlags.BakedEmissive
                : MaterialGlobalIlluminationFlags.EmissiveIsBlack;
            if (shader != null)
            {
                material.SetKeyword(new LocalKeyword(shader, "_EMISSION"), emissive);
            }

            EditorUtility.SetDirty(material);
            return material;
        }

        private static float Next(System.Random random, float min, float max)
        {
            return Mathf.Lerp(min, max, (float)random.NextDouble());
        }
    }
}
