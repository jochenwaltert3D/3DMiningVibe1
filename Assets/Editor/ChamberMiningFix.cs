using UnityEditor;
using UnityEngine;

/// <summary>
/// Kammerwände: Härte pro Loch — weich 1 / Gold 4 / hart 6 Schläge, danach Zähler neu.
/// </summary>
public static class ChamberMiningFix
{
    struct WallSpec
    {
        public string name;
        public int maxHits;
        public BlockKind kind;
        public Color color;
    }

    static readonly WallSpec[] Walls =
    {
        new WallSpec
        {
            name = "Kammer_Wand_Links",
            maxHits = 1,
            kind = BlockKind.Stone,
            color = new Color(0.722f, 0.741f, 0.761f, 1f)
        },
        new WallSpec
        {
            name = "Kammer_Stirn",
            maxHits = 4,
            kind = BlockKind.Ore,
            color = new Color(0.91f, 0.725f, 0.137f, 1f)
        },
        new WallSpec
        {
            name = "Kammer_Wand_Rechts",
            maxHits = 6,
            kind = BlockKind.Stone,
            color = new Color(0.243f, 0.259f, 0.282f, 1f)
        }
    };

    [InitializeOnEnterPlayMode]
    static void OnEnterPlayMode(EnterPlayModeOptions options)
    {
        EditorApplication.delayCall += ApplyRuntimeFixes;
    }

    [MenuItem("Tools/3DMiningVibe1/Fix Chamber Mining Walls")]
    public static void FixFromMenu()
    {
        int fixedCount = ApplyWallSpecs(true);
        Debug.Log("Chamber Mining: " + fixedCount + " Wände auf 1/4/6 Schläge vor Loch gesetzt.");
    }

    static void ApplyRuntimeFixes()
    {
        if (!EditorApplication.isPlaying)
            return;
        ApplyWallSpecs(false);
    }

    static int ApplyWallSpecs(bool markSceneDirty)
    {
        int count = 0;
        for (int i = 0; i < Walls.Length; i++)
        {
            WallSpec spec = Walls[i];
            GameObject go = GameObject.Find(spec.name);
            if (go == null)
                continue;

            MineableProBuilderBlock block = go.GetComponent<MineableProBuilderBlock>();
            if (block == null)
                block = go.AddComponent<MineableProBuilderBlock>();

            block.maxHits = spec.maxHits;
            block.kind = spec.kind;
            block.baseColor = spec.color;
            block.ResetHitsFromMax();

            BoxCollider box = go.GetComponent<BoxCollider>();
            if (box == null)
                box = go.AddComponent<BoxCollider>();
            box.enabled = true;
            box.isTrigger = false;

            if (go.GetComponent<CaveSystem.CarveableSolid>() == null)
                go.AddComponent<CaveSystem.CarveableSolid>();

            count++;
        }

        // Goldader an der weichen Wand: 4 Schläge pro Loch, Ore-Brocken.
        GameObject vein = GameObject.Find("Goldader_Weich");
        if (vein != null)
        {
            MineableProBuilderBlock veinBlock = vein.GetComponent<MineableProBuilderBlock>();
            if (veinBlock == null)
                veinBlock = vein.AddComponent<MineableProBuilderBlock>();
            veinBlock.maxHits = 4;
            veinBlock.kind = BlockKind.Ore;
            veinBlock.baseColor = new Color(0.949f, 0.769f, 0.098f, 1f);
            veinBlock.ResetHitsFromMax();

            BoxCollider veinBox = vein.GetComponent<BoxCollider>();
            if (veinBox != null)
            {
                veinBox.enabled = true;
                veinBox.isTrigger = false;
            }

            if (vein.GetComponent<CaveSystem.CarveableSolid>() == null)
                vein.AddComponent<CaveSystem.CarveableSolid>();
            count++;
        }

        if (markSceneDirty && !Application.isPlaying)
            UnityEditor.SceneManagement.EditorSceneManager.MarkAllScenesDirty();

        return count;
    }
}
