using System;
using System.Collections.Generic;
using UnityEngine;

namespace CaveSystem
{
    /// <summary>
    /// Oberflächen, auf denen Set-Dressing spawnen darf.
    /// </summary>
    [Flags]
    public enum CaveSurfaceMask
    {
        Floor = 1,
        Wall = 2,
        Ceiling = 4
    }

    /// <summary>
    /// Gewichtetes Prefab für Felsen, Stalaktiten, Stalagmiten oder Geröll.
    /// Die lokale +Y-Achse des Prefabs zeigt nach dem Platzieren entlang der Oberflächennormale in die Höhle.
    /// </summary>
    [Serializable]
    public class CaveScatterPrefab
    {
        public GameObject prefab;

        [Min(0f)]
        public float weight = 1f;

        public Vector2 scaleRange = new Vector2(0.75f, 1.35f);

        [Tooltip("Wie tief das Prefab entlang der Normale ins Mesh geschoben wird, damit die Basis nicht schwebt.")]
        [Min(0f)]
        public float embedDepth = 0.15f;

        public CaveSurfaceMask surfaces = CaveSurfaceMask.Floor;

        [Range(0f, 40f)]
        public float maxTiltDegrees = 7f;
    }

    /// <summary>
    /// Alle gestaltbaren Parameter einer prozeduralen Höhle.
    /// Der Generator ist pipeline-agnostisch: unter URP das mitgelieferte Triplanar-Material verwenden,
    /// unter HDRP ein HDRP-Lit- oder Triplanar-Material in den Material-Slot legen.
    /// </summary>
    [CreateAssetMenu(fileName = "CaveProfile", menuName = "Cave Generator/Cave Profile")]
    public class CaveProfile : ScriptableObject
    {
        [Header("Layout")]
        public int seed = 14621;

        [Min(8f)]
        [Tooltip("Länge des Hauptpfads in Metern.")]
        public float caveLength = 72f;

        [Min(0)]
        public int chamberCount = 3;

        [Range(0f, 1f)]
        public float branchProbability = 0.16f;

        [Min(0.5f)]
        public float tunnelRadiusMin = 1.85f;

        [Min(0.5f)]
        public float tunnelRadiusMax = 2.25f;

        [Min(1f)]
        [Tooltip("Kammern multiplizieren den lokalen Tunnelradius.")]
        public float chamberRadiusMultiplier = 1.48f;

        [Min(1f)]
        [Tooltip("Abstand der Spline-Knoten. Kleiner ergibt engere Kurven, größer längere Segmente.")]
        public float nodeSpacing = 5.5f;

        [Range(0, 2)]
        public int maxBranchDepth = 1;

        [Range(0.2f, 0.75f)]
        public float branchLengthFactor = 0.42f;

        [Header("Voxelisierung")]
        [Tooltip("Kantenlänge eines Marching-Cubes-Voxels in Metern. 0.4–0.6 ist ein guter Kompromiss.")]
        [Range(0.25f, 1.25f)]
        public float voxelSize = 0.45f;

        [Min(4f)]
        public float chunkSize = 16f;

        [Header("Noise")]
        [Range(0f, 1f)]
        [Tooltip("Wie stark der Hauptpfad organisch aus der Richtung driftet.")]
        public float macroCurvature = 0.28f;

        [Tooltip("Frequenz der großräumigen Dichteverformung (1/Meter).")]
        public float macroFrequency = 0.032f;

        [Tooltip("Amplitude der Makro-Verformung in Metern.")]
        public float macroAmplitude = 0.18f;

        public float mesoFrequency = 0.22f;
        public float mesoAmplitude = 0.14f;

        public float microFrequency = 0.85f;
        public float microAmplitude = 0.045f;

        [Range(1f, 5f)]
        [Tooltip("1 = runder Querschnitt. Höhere Werte flachen den Boden ab und halten ihn begehbar.")]
        public float floorFlatten = 3.05f;

        [Tooltip("Unebenheit des Bodens in Metern.")]
        public float floorRoughness = 0.07f;

        [Header("Material")]
        [Tooltip("Triplanares PBR-Material. Leer lässt den Generator zur Laufzeit CaveGenerator/CaveTriplanar oder das aktive Pipeline-Lit verwenden.")]
        public Material caveMaterial;

        [Header("Set-Dressing")]
        public List<CaveScatterPrefab> scatterPrefabs = new List<CaveScatterPrefab>();

        [Min(0)]
        public int scatterAttemptsPerChunk = 40;

        [Range(0.15f, 0.9f)]
        [Tooltip("Dot(Normale, Up) ab diesem Wert gilt als Boden.")]
        public float floorDotThreshold = 0.48f;

        [Range(0.15f, 0.9f)]
        [Tooltip("Dot(Normale, Up) unter dem negativen Schwellwert gilt als Decke.")]
        public float ceilingDotThreshold = 0.48f;

        void OnEnable()
        {
            if (scatterPrefabs == null)
                scatterPrefabs = new List<CaveScatterPrefab>();
        }

        void OnValidate()
        {
            voxelSize = Mathf.Clamp(voxelSize, 0.2f, 1.5f);
            chunkSize = Mathf.Max(chunkSize, voxelSize * 4f);
            caveLength = Mathf.Max(8f, caveLength);
            nodeSpacing = Mathf.Max(1f, nodeSpacing);
            tunnelRadiusMin = Mathf.Max(0.4f, tunnelRadiusMin);
            tunnelRadiusMax = Mathf.Max(tunnelRadiusMin, tunnelRadiusMax);
            chamberRadiusMultiplier = Mathf.Max(1f, chamberRadiusMultiplier);
            floorFlatten = Mathf.Max(1f, floorFlatten);
            macroFrequency = Mathf.Max(0.0001f, macroFrequency);
            mesoFrequency = Mathf.Max(0.0001f, mesoFrequency);
            microFrequency = Mathf.Max(0.0001f, microFrequency);
            floorRoughness = Mathf.Max(0f, floorRoughness);
        }

        /// <summary>
        /// Reichweite, um die Tunnel-AABBs erweitert werden, damit Noise-Ausbuchtungen nicht abgeschnitten werden.
        /// </summary>
        public float NoiseMargin =>
            Mathf.Abs(macroAmplitude) + Mathf.Abs(mesoAmplitude) + Mathf.Abs(microAmplitude) + Mathf.Abs(floorRoughness) + 0.75f;
    }
}
