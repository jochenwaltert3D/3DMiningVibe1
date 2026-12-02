using UnityEngine;
using CaveSystem;

/// <summary>
/// Abbaubare ProBuilder-Wandschale mit fester Schlagzahl.
/// Jeder Treffer höhlt aus wie eine Gangwand; der BoxCollider bleibt bis zum Bruch,
/// damit die Schlagzahl nicht auf den Fels dahinter „durchrutscht“.
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider))]
public class MineableProBuilderBlock : MineableBlock
{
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
        box.enabled = true;
        box.isTrigger = false;

        MeshCollider mesh = GetComponent<MeshCollider>();
        if (mesh != null)
            mesh.enabled = true;

        if (GetComponent<CarveableSolid>() == null)
            gameObject.AddComponent<CarveableSolid>();
    }
}
