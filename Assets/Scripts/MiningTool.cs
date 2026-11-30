using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine.UI;
using ThreeDMiningVibe1;
using CaveSystem;

public class MiningTool : MonoBehaviour
{
    [Tooltip("Länge des Mausstrahls von der Kamera bis zum Block.")]
    public float aimRayDistance = 40f;

    [Tooltip("Abbau nur, wenn der aktive Zwerg höchstens so weit vom Treffer entfernt ist.")]
    public float miningRange = 4.16f;

    [Tooltip("Steinbrocken. Leer erzeugt zur Laufzeit einfache Brocken.")]
    public GameObject stoneChunkPrefab;

    public int chunksPerHit = 2;

    [Tooltip("Radius der herausgebrochenen Kugel. Die Kugel sitzt in der Wand, damit dahinter Fels stehen bleibt.")]
    public float carveRadius = 0.5f;

    public LayerMask blockLayerMask = ~0;
    public bool faceGnomeTowardBlock = true;
    public ResourceHud hud;
    public Text crosshair;

    Color crosshairColor = Color.white;
    static readonly RaycastHit[] AimHits = new RaycastHit[32];

    void Awake()
    {
        if (crosshair != null)
            crosshairColor = crosshair.color;
    }

    void Update()
    {
        bool clicked = TryReadPrimaryClick(out Vector2 screenPosition);
        bool keyed = WasStrikeKeyPressed();
        if (!clicked && !keyed)
            return;

        Camera cam = GetComponent<Camera>();
        if (cam == null)
            cam = Camera.main;

        GnomePlayerController gnome = GnomePlayerController.ActiveTarget;
        if (gnome == null)
            return;

        PlayPickaxeSwing(gnome);
        gnome.TriggerMineAnimation(false);

        Ray ray = keyed || cam == null
            ? ForwardRay(gnome)
            : cam.ScreenPointToRay(screenPosition);
        if (!TryGetStrikeHit(ray, gnome, out RaycastHit hit))
            return;

        if (!IsWithinMiningRange(gnome, hit.collider))
            return;

        MineableBlock block = hit.collider.GetComponentInParent<MineableBlock>();
        if (faceGnomeTowardBlock)
        {
            Vector3 aim = hit.point - gnome.transform.position;
            gnome.FaceWorldDirection(aim);
        }

        ApplyMining(hit, block);
        StopAllCoroutines();
        StartCoroutine(FlashCrosshair());
    }

    public bool TryMineBlock(MineableBlock block)
    {
        if (block == null)
            return false;

        GnomePlayerController gnome = GnomePlayerController.ActiveTarget;
        Collider blockCollider = block.GetComponent<Collider>();
        if (gnome == null || blockCollider == null || !IsWithinMiningRange(gnome, blockCollider))
            return false;

        gnome.FaceWorldDirection(block.transform.position - gnome.transform.position);
        RaycastHit hit = new RaycastHit();
        Vector3 origin = gnome.transform.position + Vector3.up;
        Vector3 toBlock = blockCollider.bounds.center - origin;
        if (Physics.Raycast(origin, toBlock.normalized, out hit, miningRange + 1f, blockLayerMask, QueryTriggerInteraction.Ignore))
            return StrikeAndMine(gnome, hit, block);

        hit.point = ClosestColliderPoint(blockCollider, origin);
        hit.normal = (origin - hit.point).normalized;
        return StrikeAndMine(gnome, hit, block);
    }

    bool StrikeAndMine(GnomePlayerController gnome, RaycastHit hit, MineableBlock block)
    {
        Collider blockCollider = hit.collider != null ? hit.collider : block != null ? block.GetComponent<Collider>() : null;
        bool overhead = blockCollider != null && gnome.ShouldStrikeOverhead(blockCollider.bounds);
        if (!gnome.TriggerMineAnimation(overhead))
        {
            GnomeAxeSwing swing = gnome.GetComponent<GnomeAxeSwing>();
            if (swing == null)
                swing = gnome.gameObject.AddComponent<GnomeAxeSwing>();

            swing.Play();
        }

        PlayPickaxeSwing(gnome);
        return ApplyMining(hit, block);
    }

    bool ApplyMining(RaycastHit hit, MineableBlock block)
    {
        SpawnStoneChunks(hit);
        CarveHole(hit);

        if (block == null)
            return false;

        bool broken = block.Mine();
        if (broken)
        {
            if (hud != null)
                hud.Add(block.kind);
            Destroy(block.gameObject);
        }

        return broken;
    }

    static Ray ForwardRay(GnomePlayerController gnome)
    {
        Vector3 origin = gnome.transform.position + Vector3.up * 1.05f;
        CharacterController body = gnome.GetComponent<CharacterController>();
        if (body != null)
            origin = gnome.transform.TransformPoint(body.center);

        Vector3 direction = gnome.PlanarLookDirection;
        if (direction.sqrMagnitude < 0.0001f)
            direction = gnome.transform.forward;
        return new Ray(origin, direction.normalized);
    }

    void PlayPickaxeSwing(GnomePlayerController gnome)
    {
        Transform pickaxe = FindPickaxe(gnome);
        if (pickaxe == null && Camera.main != null)
            pickaxe = FindPickaxe(Camera.main.transform);

        if (pickaxe == null)
            return;

        PickaxeSwing swing = pickaxe.GetComponent<PickaxeSwing>();
        if (swing == null)
            swing = pickaxe.gameObject.AddComponent<PickaxeSwing>();
        swing.Play();
    }

    static Transform FindPickaxe(GnomePlayerController gnome)
    {
        return gnome != null ? FindPickaxe(gnome.transform) : null;
    }

    static Transform FindPickaxe(Transform root)
    {
        if (root == null)
            return null;

        Transform[] parts = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < parts.Length; i++)
        {
            if (parts[i].name == "Pickaxe")
                return parts[i];
        }

        return null;
    }

    void SpawnStoneChunks(RaycastHit hit)
    {
        if (hit.normal.sqrMagnitude < 0.0001f && hit.point == Vector3.zero)
            return;

        int count = Mathf.Max(1, chunksPerHit);
        const float debrisScale = 0.34f;
        Vector3 origin = hit.point + hit.normal * 0.05f;
        for (int i = 0; i < count; i++)
        {
            Vector3 point = origin + Random.insideUnitSphere * 0.03f;
            GameObject chunk = stoneChunkPrefab != null
                ? Instantiate(stoneChunkPrefab, point, Random.rotation)
                : CreateFallbackChunk(point);
            chunk.name = "StoneChunk";
            chunk.transform.localScale *= debrisScale;
            Rigidbody body = chunk.GetComponent<Rigidbody>();
            if (body == null)
                body = chunk.AddComponent<Rigidbody>();
            body.mass = Random.Range(0.08f, 0.22f);
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            Vector3 impulse = hit.normal * Random.Range(1.2f, 2.4f);
            impulse += Vector3.down * Random.Range(0.15f, 0.7f);
            impulse += Random.insideUnitSphere * 0.55f;
            body.AddForce(impulse, ForceMode.Impulse);
            body.AddTorque(Random.insideUnitSphere * 1.4f, ForceMode.Impulse);
            StoneChunk life = chunk.GetComponent<StoneChunk>();
            if (life == null)
                life = chunk.AddComponent<StoneChunk>();
            life.Arm(Random.Range(15f, 28f));
        }
    }

    void CarveHole(RaycastHit hit)
    {
        if (hit.collider == null)
            return;

        // Schräge Stollenwände haben oft eine deutliche Y-Komponente. Nur Boden und Decke bleiben ausgenommen.
        CaveChunk chunk = hit.collider.GetComponentInParent<CaveChunk>();
        if (Mathf.Abs(hit.normal.y) > 0.82f && chunk == null)
            return;
        if (chunk != null && Mathf.Abs(hit.normal.y) > 0.82f)
            return;

        float radius = Mathf.Clamp(carveRadius, 0.35f, 0.7f);
        if (chunk != null)
        {
            CaveGenerator generator = chunk.GetComponentInParent<CaveGenerator>();
            if (generator != null)
                generator.Carve(hit.point, radius, -hit.normal);
            return;
        }

        if (hit.collider.GetComponentInParent<MineableBlock>() != null || !CanCarveSolid(hit.collider))
            return;

        CarveableSolid solid = hit.collider.GetComponent<CarveableSolid>();
        if (solid == null)
            solid = hit.collider.gameObject.AddComponent<CarveableSolid>();
        solid.Carve(hit.point, radius);

        CaveGenerator nearby = chunk != null ? null : FindAnyObjectByType<CaveGenerator>();
        if (nearby != null)
            nearby.Carve(hit.point, radius);
    }

    static bool CanCarveSolid(Collider col)
    {
        string name = col.name;
        if (name.IndexOf("Boden", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Decke", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Torbogen", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Schwelle", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Rahmen", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Sturz", System.StringComparison.Ordinal) >= 0)
            return false;
        if (name.IndexOf("Tuer", System.StringComparison.Ordinal) >= 0)
            return false;
        return true;
    }

    static GameObject CreateFallbackChunk(Vector3 point)
    {
        GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        float size = Random.Range(0.08f, 0.18f);
        chunk.transform.position = point;
        chunk.transform.rotation = Random.rotation;
        chunk.transform.localScale = new Vector3(size, size * Random.Range(0.55f, 1.05f), size * Random.Range(0.7f, 1.25f));
        return chunk;
    }

    bool TryGetStrikeHit(Ray ray, GnomePlayerController gnome, out RaycastHit hit)
    {
        hit = default;
        float distance = Mathf.Clamp(miningRange, 2.5f, 6f);
        int count = Physics.RaycastNonAlloc(ray, AimHits, distance, blockLayerMask, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = AimHits[i].collider;
            if (col == null || IsGnomeCollider(col, gnome) || AimHits[i].distance >= nearest)
                continue;
            if (col.GetComponentInParent<StoneChunk>() != null)
                continue;
            if (col.GetComponentInParent<CaveDoor>() != null)
                continue;

            nearest = AimHits[i].distance;
            hit = AimHits[i];
            found = true;
        }

        return found;
    }

    static bool IsGnomeCollider(Collider col, GnomePlayerController gnome)
    {
        Transform hitTransform = col.transform;
        return hitTransform == gnome.transform || hitTransform.IsChildOf(gnome.transform);
    }

    bool IsWithinMiningRange(GnomePlayerController gnome, Collider blockCollider)
    {
        Vector3 origin = gnome.transform.position;
        CharacterController body = gnome.GetComponent<CharacterController>();
        if (body != null)
            origin = gnome.transform.TransformPoint(body.center);

        Vector3 closest = ClosestColliderPoint(blockCollider, origin);
        return (closest - origin).sqrMagnitude <= miningRange * miningRange;
    }

    static Vector3 ClosestColliderPoint(Collider col, Vector3 origin)
    {
        MeshCollider mesh = col as MeshCollider;
        if (mesh != null && !mesh.convex)
            return col.bounds.ClosestPoint(origin);

        return col.ClosestPoint(origin);
    }

    bool TryReadPrimaryClick(out Vector2 screenPosition)
    {
        screenPosition = Vector2.zero;

#if ENABLE_INPUT_SYSTEM
        Mouse mouse = Mouse.current;
        if (mouse != null)
        {
            if (!mouse.leftButton.wasPressedThisFrame)
                return false;

            screenPosition = mouse.position.ReadValue();
            return true;
        }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
        if (!Input.GetMouseButtonDown(0))
            return false;

        screenPosition = Input.mousePosition;
        return true;
#else
        return false;
#endif
    }

    static bool WasStrikeKeyPressed()
    {
#if ENABLE_INPUT_SYSTEM
        Keyboard keyboard = Keyboard.current;
        if (keyboard != null && (keyboard.fKey.wasPressedThisFrame || keyboard.eKey.wasPressedThisFrame))
            return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
        if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.E))
            return true;
#endif
        return false;
    }

    IEnumerator FlashCrosshair()
    {
        if (crosshair == null)
            yield break;

        crosshair.color = new Color(1f, 0.85f, 0.2f, 1f);
        yield return new WaitForSeconds(0.12f);
        crosshair.color = crosshairColor;
    }
}
