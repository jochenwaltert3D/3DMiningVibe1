using UnityEngine;
using CaveSystem;

/// <summary>
/// Kammer-Wandschale mit Härte pro Loch:
/// Links weich=1, Stirn Gold=4, Rechts hart=6 Schläge — für jedes neue Loch neu gezählt.
/// Die Wand bleibt stehen; nach einem Loch wird der Zähler zurückgesetzt.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class MineableProBuilderBlock : MineableBlock
{
    bool openedHole;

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
        // Vor dem ersten Loch: Box für zuverlässige Treffer.
        // Danach nur MeshCollider, damit Klicks durch Löcher den Fels treffen.
        box.enabled = !openedHole;

        MeshCollider mesh = GetComponent<MeshCollider>();
        if (mesh != null)
            mesh.enabled = true;

        if (GetComponent<CarveableSolid>() == null)
            gameObject.AddComponent<CarveableSolid>();
    }

    /// <summary>
    /// Schneidet ein Loch und setzt die Härte für das nächste Loch zurück.
    /// </summary>
    public void OpenHole(Vector3 worldPoint, float radius)
    {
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
