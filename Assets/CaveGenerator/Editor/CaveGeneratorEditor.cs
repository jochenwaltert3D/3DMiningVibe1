using UnityEditor;
using UnityEngine;
using CaveSystem;

namespace CaveSystem.EditorTools
{
    [CustomEditor(typeof(CaveGenerator))]
    public class CaveGeneratorEditor : Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            var generator = (CaveGenerator)target;
            EditorGUILayout.Space(8f);
            EditorGUILayout.HelpBox(
                "Der Ursprung des Objekts liegt im ersten Tunnel. Scene-Gizmos zeigen den Pfad und die Chunk-Grenzen, vor dem Generieren als Vorschau aus dem Profile. Scatter-Prefabs brauchen eine +Y-Achse, die von der Oberfläche in die Höhle zeigt.",
                MessageType.Info);

            int chunks = generator.GetComponentsInChildren<CaveChunk>(true).Length;
            int nodeCount = generator.nodes != null ? generator.nodes.Count : 0;
            int segmentCount = generator.segments != null ? generator.segments.Count : 0;
            EditorGUILayout.LabelField("Knoten", nodeCount.ToString());
            EditorGUILayout.LabelField("Segmente", segmentCount.ToString());
            EditorGUILayout.LabelField("Chunks", chunks.ToString());

            using (new EditorGUI.DisabledScope(generator.profile == null))
            {
                if (GUILayout.Button("Generate Cave", GUILayout.Height(28f)))
                    generator.GenerateCave();

                if (GUILayout.Button("Regenerate Dressing Only", GUILayout.Height(24f)))
                    generator.RegenerateDressingOnly();
            }

            if (GUILayout.Button("Clear Cave", GUILayout.Height(24f)))
                generator.ClearCave();

            EditorGUILayout.Space(4f);
            using (new EditorGUI.DisabledScope(generator.profile == null))
            {
                if (GUILayout.Button("Create Triplanar Material"))
                    CreateAndAssignMaterial(generator);
            }

            if (generator.profile == null)
                EditorGUILayout.HelpBox("Lege über Assets → Create → Cave Generator → Cave Profile ein Profil an und ziehe es hierher.", MessageType.Warning);

            if (GUI.changed)
                SceneView.RepaintAll();
        }

        static void CreateAndAssignMaterial(CaveGenerator generator)
        {
            Shader shader = Shader.Find("CaveGenerator/CaveTriplanar");
            if (shader == null)
            {
                Debug.LogError("Shader CaveGenerator/CaveTriplanar wurde nicht gefunden.");
                return;
            }

            if (!AssetDatabase.IsValidFolder("Assets/CaveGenerator/Materials"))
                AssetDatabase.CreateFolder("Assets/CaveGenerator", "Materials");

            string path = AssetDatabase.GenerateUniqueAssetPath("Assets/CaveGenerator/Materials/CaveTriplanar.mat");
            var material = new Material(shader)
            {
                name = "CaveTriplanar"
            };
            material.SetColor("_BaseColor", new Color(0.24f, 0.2f, 0.17f, 1f));
            material.SetFloat("_Smoothness", 0.18f);
            material.SetFloat("_Metallic", 0.02f);
            material.SetFloat("_TriplanarScale", 0.22f);
            material.SetFloat("_NormalStrength", 0.85f);
            AssetDatabase.CreateAsset(material, path);

            Undo.RecordObject(generator.profile, "Assign Cave Material");
            generator.profile.caveMaterial = material;
            EditorUtility.SetDirty(generator.profile);
            AssetDatabase.SaveAssets();
            Debug.Log("Triplanar-Material erzeugt: " + path, material);
        }
    }
}
