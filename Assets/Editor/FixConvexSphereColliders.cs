using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Ersetzt MeshCollider auf dem Builtin-Sphere-Mesh durch SphereCollider.
/// Unity 6 warnt sonst: Convex Mesh &gt; 256 Polygone (Source mesh name: Sphere).
/// </summary>
public static class FixConvexSphereColliders
{
    [MenuItem("Tools/3DMiningVibe1/Fix Convex Sphere Colliders")]
    public static void FixFromMenu()
    {
        int fixedCount = FixOpenScenes();
        Debug.Log("FixConvexSphereColliders: " + fixedCount + " Sphere-MeshCollider → SphereCollider.");
    }

    static int FixOpenScenes()
    {
        int total = 0;
        for (int s = 0; s < SceneManager.sceneCount; s++)
        {
            Scene scene = SceneManager.GetSceneAt(s);
            if (!scene.IsValid() || !scene.isLoaded)
                continue;

            int before = total;
            GameObject[] roots = scene.GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
                total += FixHierarchy(roots[i]);

            if (total > before)
                EditorSceneManager.MarkSceneDirty(scene);
        }

        return total;
    }

    static int FixHierarchy(GameObject root)
    {
        int count = 0;
        MeshCollider[] meshes = root.GetComponentsInChildren<MeshCollider>(true);
        for (int i = 0; i < meshes.Length; i++)
        {
            MeshCollider mc = meshes[i];
            if (mc == null || !IsBuiltinSphereMesh(mc.sharedMesh))
                continue;

            GameObject go = mc.gameObject;
            bool wasEnabled = mc.enabled;
            bool wasTrigger = mc.isTrigger;
            Object.DestroyImmediate(mc, true);

            SphereCollider sphere = go.GetComponent<SphereCollider>();
            if (sphere == null)
                sphere = go.AddComponent<SphereCollider>();
            sphere.enabled = wasEnabled;
            sphere.isTrigger = wasTrigger;
            sphere.center = Vector3.zero;
            sphere.radius = 0.5f;
            count++;
        }

        return count;
    }

    static bool IsBuiltinSphereMesh(Mesh mesh)
    {
        return mesh != null && mesh.name == "Sphere";
    }
}
