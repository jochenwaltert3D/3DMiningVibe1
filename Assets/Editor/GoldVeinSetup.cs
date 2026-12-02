using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Stellt die gezackte Goldader an der weichen Kammerwand (hellgrau) wieder her.
/// </summary>
public static class GoldVeinSetup
{
    const string WallName = "Kammer_Wand_Links";
    const string VeinName = "Goldader_Weich";
    const string GoldMatPath = "Assets/Materials/Cave/Gestein_Gold.mat";

    [MenuItem("Tools/3DMiningVibe1/Recreate Soft Wall Gold Vein")]
    public static void RecreateFromMenu()
    {
        if (EditorApplication.isPlayingOrWillChangePlaymode)
        {
            Debug.LogError("Goldader: Bitte Play stoppen, dann erneut ausführen.");
            return;
        }

        GameObject vein = RecreateVein();
        if (vein == null)
        {
            Debug.LogError("Goldader: Weiche Wand '" + WallName + "' nicht gefunden.");
            return;
        }

        EditorSceneManager.MarkSceneDirty(SceneManager.GetActiveScene());
        Selection.activeGameObject = vein;
        SceneView.lastActiveSceneView?.FrameSelected();
        Debug.Log("Goldader_Weich wiederhergestellt an " + WallName + " (4 Schläge, Ore).");
    }

    public static GameObject RecreateVein()
    {
        GameObject wall = GameObject.Find(WallName);
        if (wall == null)
            return null;

        Transform parent = wall.transform.parent != null ? wall.transform.parent : wall.transform;

        GameObject old = GameObject.Find(VeinName);
        if (old != null)
            Undo.DestroyObjectImmediate(old);

        Material goldMat = AssetDatabase.LoadAssetAtPath<Material>(GoldMatPath);
        if (goldMat == null)
        {
            goldMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            goldMat.SetColor("_BaseColor", new Color(0.949f, 0.769f, 0.098f, 1f));
            AssetDatabase.CreateAsset(goldMat, GoldMatPath);
        }
        else
        {
            if (goldMat.HasProperty("_BaseColor"))
                goldMat.SetColor("_BaseColor", new Color(0.949f, 0.769f, 0.098f, 1f));
            if (goldMat.HasProperty("_Color"))
                goldMat.SetColor("_Color", new Color(0.898f, 0.663f, 0.063f, 1f));
            EditorUtility.SetDirty(goldMat);
        }

        Mesh mesh = BuildJaggedVeinMesh();
        GameObject vein = new GameObject(VeinName);
        Undo.RegisterCreatedObjectUndo(vein, "Recreate Goldader_Weich");
        vein.transform.SetParent(parent, false);
        vein.transform.position = wall.transform.position;
        vein.transform.rotation = wall.transform.rotation;
        vein.transform.localScale = Vector3.one;

        MeshFilter mf = vein.AddComponent<MeshFilter>();
        mf.sharedMesh = mesh;
        MeshRenderer mr = vein.AddComponent<MeshRenderer>();
        mr.sharedMaterial = goldMat;

        MeshCollider mc = vein.AddComponent<MeshCollider>();
        mc.sharedMesh = mesh;
        mc.convex = false;

        BoxCollider box = vein.AddComponent<BoxCollider>();
        Bounds b = mesh.bounds;
        box.center = b.center;
        box.size = b.size + new Vector3(0.08f, 0.08f, 0.16f);

        MineableProBuilderBlock block = vein.AddComponent<MineableProBuilderBlock>();
        block.maxHits = 4;
        block.kind = BlockKind.Ore;
        block.baseColor = new Color(0.949f, 0.769f, 0.098f, 1f);
        block.ResetHitsFromMax();

        if (vein.GetComponent<CaveSystem.CarveableSolid>() == null)
            vein.AddComponent<CaveSystem.CarveableSolid>();

        for (int n = 0; n < 5; n++)
        {
            GameObject nug = GameObject.CreatePrimitive(PrimitiveType.Cube);
            nug.name = "Goldsplitter_" + n;
            nug.transform.SetParent(vein.transform, false);
            float nx = Mathf.Lerp(-2.8f, 2.6f, n / 4f) + (n % 2 == 0 ? -0.15f : 0.2f);
            float ny = -2.35f + (n % 3) * 0.08f;
            nug.transform.localPosition = new Vector3(nx, ny, 0.32f);
            nug.transform.localRotation = Quaternion.Euler(12f * n, 35f * n, 8f * n);
            float s = 0.09f + (n % 3) * 0.035f;
            nug.transform.localScale = new Vector3(s * 1.5f, s * 0.75f, s);
            Renderer nr = nug.GetComponent<Renderer>();
            if (nr != null)
                nr.sharedMaterial = goldMat;
            Collider ncol = nug.GetComponent<Collider>();
            if (ncol != null)
                Object.DestroyImmediate(ncol);
        }

        MineableProBuilderBlock soft = wall.GetComponent<MineableProBuilderBlock>();
        if (soft != null)
        {
            soft.maxHits = 1;
            soft.kind = BlockKind.Stone;
            soft.baseColor = new Color(0.722f, 0.741f, 0.761f, 1f);
            soft.ResetHitsFromMax();
        }

        return vein;
    }

    static Mesh BuildJaggedVeinMesh()
    {
        const int segments = 10;
        var centerLine = new List<Vector3>(segments + 1);
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            float x = Mathf.Lerp(-3.2f, 3.2f, t);
            float y = Mathf.Lerp(-1.8f, 1.9f, t);
            float jag = ((i % 2 == 0) ? 1f : -1f) * (0.18f + (i % 3) * 0.07f);
            float jagY = ((i % 3 == 0) ? -1f : 1f) * (0.12f + (i % 2) * 0.08f);
            centerLine.Add(new Vector3(x + jag * 0.35f, y + jagY, 0f));
        }

        const float halfWidth = 0.32f;
        const float protrudeOut = 0.28f;
        const float protrudeIn = 0.2f;

        var verts = new List<Vector3>();
        var tris = new List<int>();

        for (int i = 0; i < centerLine.Count; i++)
        {
            Vector3 c = centerLine[i];
            Vector3 tangent;
            if (i == 0)
                tangent = (centerLine[1] - centerLine[0]).normalized;
            else if (i == centerLine.Count - 1)
                tangent = (centerLine[i] - centerLine[i - 1]).normalized;
            else
                tangent = (centerLine[i + 1] - centerLine[i - 1]).normalized;

            Vector3 side = Vector3.Cross(tangent, Vector3.forward).normalized;
            float w = halfWidth * (0.75f + 0.45f * Mathf.Sin(i * 1.7f) * Mathf.Cos(i * 0.9f));
            if (w < 0.18f)
                w = 0.18f;
            float zOut = protrudeOut * (0.85f + 0.3f * Mathf.Abs(Mathf.Sin(i * 2.1f)));

            verts.Add(c + side * w + Vector3.forward * zOut);
            verts.Add(c - side * w + Vector3.forward * zOut);
            verts.Add(c - side * w + Vector3.forward * -protrudeIn);
            verts.Add(c + side * w + Vector3.forward * -protrudeIn);
        }

        for (int i = 0; i < segments; i++)
        {
            int b = i * 4;
            int n = (i + 1) * 4;
            tris.Add(b); tris.Add(n); tris.Add(b + 1);
            tris.Add(b + 1); tris.Add(n); tris.Add(n + 1);
            tris.Add(b + 3); tris.Add(b + 2); tris.Add(n + 3);
            tris.Add(b + 2); tris.Add(n + 2); tris.Add(n + 3);
            tris.Add(b); tris.Add(b + 3); tris.Add(n);
            tris.Add(b + 3); tris.Add(n + 3); tris.Add(n);
            tris.Add(b + 1); tris.Add(n + 1); tris.Add(b + 2);
            tris.Add(b + 2); tris.Add(n + 1); tris.Add(n + 2);
        }

        tris.Add(0); tris.Add(1); tris.Add(2);
        tris.Add(0); tris.Add(2); tris.Add(3);
        int e = segments * 4;
        tris.Add(e); tris.Add(e + 2); tris.Add(e + 1);
        tris.Add(e); tris.Add(e + 3); tris.Add(e + 2);

        Mesh mesh = new Mesh { name = "Goldader_Weich_Mesh" };
        mesh.SetVertices(verts);
        mesh.SetTriangles(tris, 0);
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
