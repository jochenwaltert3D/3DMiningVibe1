using UnityEditor;
using UnityEngine;

namespace ThreeDMiningVibe1
{
    [CanEditMultipleObjects]
    [CustomEditor(typeof(GnomePlayerController))]
    public class GnomePlayerControllerEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            DrawDefaultInspector();

            EditorGUILayout.Space();
            EditorGUILayout.LabelField("Blickrichtung justieren", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox(
                "180° passt Modelle an, deren Vorwärtsachse entgegen Unity Z+ zeigt. Im Play-Modus ändern [ und ] den Offset in Schritten.",
                MessageType.None);

            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("−90°"))
            {
                AddYaw(-90f);
            }

            if (GUILayout.Button("+90°"))
            {
                AddYaw(90f);
            }

            if (GUILayout.Button("0°"))
            {
                SetYaw(0f);
            }

            if (GUILayout.Button("180°"))
            {
                SetYaw(180f);
            }

            EditorGUILayout.EndHorizontal();
        }

        private void AddYaw(float deltaDegrees)
        {
            SerializedProperty yaw = serializedObject.FindProperty("modelForwardYawOffset");
            serializedObject.Update();
            SetYawValue(yaw, Mathf.Repeat(yaw.floatValue + deltaDegrees, 360f));
        }

        private void SetYaw(float yawDegrees)
        {
            SerializedProperty yaw = serializedObject.FindProperty("modelForwardYawOffset");
            serializedObject.Update();
            SetYawValue(yaw, Mathf.Repeat(yawDegrees, 360f));
        }

        private void SetYawValue(SerializedProperty yaw, float yawDegrees)
        {
            yaw.floatValue = yawDegrees;
            serializedObject.ApplyModifiedProperties();
        }
    }

    public static class GnomeSetupTools
    {
        [MenuItem("Tools/3D Mining Vibe/Zwerg Blick-Offset 180°")]
        private static void SetSelectedYawTo180()
        {
            ApplyYawToSelection(180f);
        }

        [MenuItem("Tools/3D Mining Vibe/Zwerg Blick-Offset 0°")]
        private static void SetSelectedYawTo0()
        {
            ApplyYawToSelection(0f);
        }

        private static void ApplyYawToSelection(float yawDegrees)
        {
            int changed = 0;
            foreach (GameObject gameObject in Selection.gameObjects)
            {
                GnomePlayerController[] controllers = gameObject.GetComponentsInChildren<GnomePlayerController>(true);
                for (int i = 0; i < controllers.Length; i++)
                {
                    Undo.RecordObject(controllers[i], "Zwerg Blick-Offset");
                    controllers[i].SetModelForwardYaw(yawDegrees);
                    EditorUtility.SetDirty(controllers[i]);
                    changed++;
                }
            }

            if (changed == 0)
            {
                Debug.Log("Kein GnomePlayerController in der Auswahl.");
            }
        }
    }
}
