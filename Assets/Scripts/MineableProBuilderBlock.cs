using UnityEngine;
using CaveSystem;

/// <summary>
/// Kammer-Wandschale mit Härte pro Loch:
/// Links weich=1, Stirn Gold=4, Rechts hart=6 Schläge — für jedes neue Loch neu gezählt.
/// Goldader-Segmente unter "Goldader_Weich" werden beim Bruch entfernt (kein CarveableSolid),
/// damit die restliche Ader stehen bleibt.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class MineableProBuilderBlock : MineableBlock
{
    bool openedHole;

    public bool IsGoldVeinPiece
    {
        get
        {
            Transform p = transform.parent;
            return p != null && p.name == "Goldader_Weich";
        }
    }

    protected override void Awake()
    {
        EnsureHitCollider();
        base.Awake();
    }

    protected override void OnEnable()
    {
        EnsureHitCollider();
        base.OnEnable();
    }

    protected override void Start()
    {
        EnsureHitCollider();
        base.Start();
    }

    void EnsureHitCollider()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box == null)
            box = gameObject.AddComponent<BoxCollider>();
        box.isTrigger = false;
        box.enabled = !openedHole;

        MeshCollider mesh = GetComponent<MeshCollider>();
        if (mesh != null)
            mesh.enabled = true;

        // CarveableSolid nur für echte Wandschalen, nicht für Goldader-Stücke.
        if (!IsGoldVeinPiece && GetComponent<CarveableSolid>() == null)
            gameObject.AddComponent<CarveableSolid>();
    }

    /// <summary>
    /// Wand: Loch schnitzen und Zähler neu. Goldader-Stück: Objekt entfernen.
    /// </summary>
    public void OpenHole(Vector3 worldPoint, float radius)
    {
        if (IsGoldVeinPiece)
        {
            if (Application.isPlaying)
                Destroy(gameObject);
            else
                DestroyImmediate(gameObject);
            return;
        }

        CarveableSolid solid = GetComponent<CarveableSolid>();
        if (solid == null)
            solid = gameObject.AddComponent<CarveableSolid>();
        solid.Carve(worldPoint, Mathf.Clamp(radius, 0.35f, 0.7f));

        openedHole = true;
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
            box.enabled = false;

        MeshCollider mesh = GetComponent<MeshCollider>();
        if (mesh != null)
            mesh.enabled = true;

        ResetHitsFromMax();
    }
}
