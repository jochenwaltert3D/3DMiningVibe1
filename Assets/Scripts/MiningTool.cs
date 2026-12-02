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
    [Tooltip("Länge des Mausstrahls von der Kamera bis zum Block (Third- und First-Person).")]
    public float aimRayDistance = 40f;

    [Tooltip("Fallback / Anzeige; Abbau nutzt min/maxMineDistance.")]
    public float miningRange = 4.16f;

    [Tooltip("Mindestabstand Zwerg → Trefferpunkt für Abbau.")]
    public float minMineDistance = 0.85f;

    [Tooltip("Maximalabstand Zwerg → Trefferpunkt für Abbau.")]
    public float maxMineDistance = 4.16f;

    [Tooltip("Steinbrocken. Leer erzeugt zur Laufzeit einfache Brocken.")]
    public GameObject stoneChunkPrefab;

    public int chunksPerHit = 2;

    [Tooltip("Radius der herausgebrochenen Kugel.")]
    public float carveRadius = 0.5f;

    public LayerMask blockLayerMask = ~0;
    public bool faceGnomeTowardBlock = true;
    public ResourceHud hud;
    public Text crosshair;

    [Header("Abstands-Feedback")]
    [Tooltip("Optionales UI-Textfeld. Leer → wird unter dem Canvas angelegt.")]
    public Text distanceFeedbackLabel;

    [Tooltip("Anzeigedauer des Abstands-Texts in Sekunden.")]
    public float distanceFeedbackSeconds = 1f;

    Color crosshairColor = Color.white;
    static readonly RaycastHit[] AimHits = new RaycastHit[32];
    Coroutine crosshairRoutine;
    CanvasGroup distanceFeedbackGroup;
    float distanceFeedbackHideAt = -1f;

    void Awake()
    {
        NormalizeDistances();
        if (crosshair != null)
            crosshairColor = crosshair.color;
        EnsureDistanceFeedbackLabel();
    }

    void OnEnable()
    {
        NormalizeDistances();
        EnsureDistanceFeedbackLabel();
    }

    void NormalizeDistances()
    {
        if (maxMineDistance < 0.1f)
            maxMineDistance = Mathf.Max(0.1f, miningRange);
        if (minMineDistance < 0f)
            minMineDistance = 0f;
        if (minMineDistance > maxMineDistance)
            minMineDistance = Mathf.Max(0f, maxMineDistance - 0.1f);
    }

    void Update()
    {
        // Feedback zeitgesteuert ohne Coroutine-Abhängigkeit vom aktiven GO.
        TickDistanceFeedback();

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

        if (!TryGetStrikeHit(ray, gnome, out RaycastHit hit, out MineableBlock block))
            return;

        float distance = DistanceFromGnome(gnome, hit.point);

        if (distance < minMineDistance)
        {
            ShowDistanceFeedback("zu nah");
            return;
        }

        if (distance > maxMineDistance)
        {
            ShowDistanceFeedback("zu weit");
            return;
        }

        if (faceGnomeTowardBlock)
        {
            Vector3 aim = hit.point - gnome.transform.position;
            gnome.FaceWorldDirection(aim);
        }

        bool isChamberShell = block is MineableProBuilderBlock;
        bool broken = ApplyMining(hit, block);
        if (isChamberShell)
        {
            if (broken)
                ShowDistanceFeedback("Loch!");
            else if (block != null)
                ShowDistanceFeedback("noch " + Mathf.Max(0, block.HitsLeft));
            else
                ShowDistanceFeedback("ok");
        }
        else
        {
            ShowDistanceFeedback("ok");
        }

        FlashCrosshairOnce();
    }

    public bool TryMineBlock(MineableBlock block)
    {
        if (block == null)
            return false;

        GnomePlayerController gnome = GnomePlayerController.ActiveTarget;
        Collider blockCollider = block.GetComponent<Collider>();
        if (blockCollider == null)
            blockCollider = block.GetComponentInChildren<Collider>();
        if (gnome == null || blockCollider == null)
            return false;

        Vector3 origin = GnomeOrigin(gnome);
        Vector3 closest = ClosestColliderPoint(blockCollider, origin);
        float distance = Vector3.Distance(origin, closest);
        if (distance < minMineDistance || distance > maxMineDistance)
            return false;

        gnome.FaceWorldDirection(block.transform.position - gnome.transform.position);
        RaycastHit hit = new RaycastHit();
        Vector3 toBlock = blockCollider.bounds.center - origin;
        if (Physics.Raycast(origin, toBlock.normalized, out hit, maxMineDistance + 1f, blockLayerMask, QueryTriggerInteraction.Ignore))
            return StrikeAndMine(gnome, hit, block);

        hit.point = closest;
        hit.normal = (origin - closest).normalized;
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
        BlockKind chunkKind = block != null ? block.kind : BlockKind.Stone;
        SpawnStoneChunks(hit, chunkKind);

        if (block != null)
        {
            // Härte pro Loch: nach maxHits Schlägen entsteht EIN Loch, Zähler startet neu.
            bool holeReady = block.Mine();
            if (!holeReady)
                return false;

            MineableProBuilderBlock chamber = block as MineableProBuilderBlock;
            if (chamber != null)
            {
                OpenChamberHole(hit, chamber);
                if (hud != null)
                    hud.Add(block.kind);
                return true;
            }

            if (hud != null)
                hud.Add(block.kind);
            DestroyPlayOrEditor(block.gameObject);
            return true;
        }

        CarveHole(hit);
        return false;
    }

    static void DestroyPlayOrEditor(Object target)
    {
        if (target == null)
            return;
        if (Application.isPlaying)
            Destroy(target);
        else
            DestroyImmediate(target);
    }

    void OpenChamberHole(RaycastHit hit, MineableProBuilderBlock chamber)
    {
        if (chamber == null)
            return;

        bool goldPiece = chamber.IsGoldVeinPiece;
        float radius = Mathf.Clamp(carveRadius, 0.35f, 0.7f);
        chamber.OpenHole(hit.point, radius);

        // Wandloch: Fels dahinter. Goldstück: Ader-Root nicht anfassen.
        if (goldPiece)
            return;

        Vector3 normal = hit.normal.sqrMagnitude > 0.0001f ? hit.normal : Vector3.forward;
        CarveRockBehind(hit.point, normal, radius);

        // Sicherstellen, dass die Goldader nach einem Wand-Carve noch aktiv vor der Wand sitzt.
        KeepGoldVeinInFrontOfSoftWall();
    }

    static void KeepGoldVeinInFrontOfSoftWall()
    {
        GameObject wall = GameObject.Find("Kammer_Wand_Links");
        GameObject vein = GameObject.Find("Goldader_Weich");
        if (wall == null || vein == null)
            return;

        if (!vein.activeSelf)
            vein.SetActive(true);

        Transform wallParent = wall.transform.parent;
        if (wallParent != null && vein.transform.parent != wallParent)
            vein.transform.SetParent(wallParent, true);

        Vector3 target = wall.transform.position + wall.transform.forward * 0.22f;
        if ((vein.transform.position - target).sqrMagnitude > 0.01f)
            vein.transform.position = target;

        for (int i = 0; i < vein.transform.childCount; i++)
        {
            Transform child = vein.transform.GetChild(i);
            if (child != null && !child.gameObject.activeSelf)
                child.gameObject.SetActive(true);
        }
    }

    static Ray ForwardRay(GnomePlayerController gnome)
    {
        Vector3 origin = GnomeOrigin(gnome);
        Vector3 direction = gnome.PlanarLookDirection;
        if (direction.sqrMagnitude < 0.0001f)
            direction = gnome.transform.forward;
        return new Ray(origin, direction.normalized);
    }

    static Vector3 GnomeOrigin(GnomePlayerController gnome)
    {
        Vector3 origin = gnome.transform.position + Vector3.up * 1.05f;
        CharacterController body = gnome.GetComponent<CharacterController>();
        if (body != null)
            origin = gnome.transform.TransformPoint(body.center);
        return origin;
    }

    static float DistanceFromGnome(GnomePlayerController gnome, Vector3 worldPoint)
    {
        return Vector3.Distance(GnomeOrigin(gnome), worldPoint);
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

    void SpawnStoneChunks(RaycastHit hit, BlockKind kind = BlockKind.Stone)
    {
        if (!Application.isPlaying)
            return;
        if (hit.normal.sqrMagnitude < 0.0001f && hit.point == Vector3.zero)
            return;

        int count = Mathf.Max(1, chunksPerHit);
        const float debrisScale = 0.34f;
        Vector3 origin = hit.point + hit.normal * 0.05f;
        Color chunkColor = kind == BlockKind.Ore
            ? new Color(0.949f, 0.769f, 0.098f, 1f)
            : new Color(0.55f, 0.55f, 0.58f, 1f);

        for (int i = 0; i < count; i++)
        {
            Vector3 point = origin + Random.insideUnitSphere * 0.03f;
            GameObject chunk = stoneChunkPrefab != null
                ? Instantiate(stoneChunkPrefab, point, Random.rotation)
                : CreateFallbackChunk(point);
            chunk.name = kind == BlockKind.Ore ? "GoldChunk" : "StoneChunk";
            chunk.transform.localScale *= debrisScale;
            ApplyChunkColor(chunk, chunkColor);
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

    static void ApplyChunkColor(GameObject chunk, Color color)
    {
        Renderer rend = chunk.GetComponent<Renderer>();
        if (rend == null)
            return;
        MaterialPropertyBlock block = new MaterialPropertyBlock();
        rend.GetPropertyBlock(block);
        block.SetColor("_BaseColor", color);
        block.SetColor("_Color", color);
        rend.SetPropertyBlock(block);
    }

    void CarveHole(RaycastHit hit)
    {
        if (hit.collider == null)
            return;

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

        if (hit.collider.GetComponentInParent<MineableBlock>() != null)
            return;

        if (CanCarveSolid(hit.collider))
        {
            CarveableSolid solid = hit.collider.GetComponent<CarveableSolid>();
            if (solid == null)
                solid = hit.collider.gameObject.AddComponent<CarveableSolid>();
            solid.Carve(hit.point, radius);
        }

        CarveRockBehind(hit.point, hit.normal, radius);

        CaveGenerator nearby = FindAnyObjectByType<CaveGenerator>();
        if (nearby != null)
            nearby.Carve(hit.point, radius, -hit.normal);
    }

    static void CarveRockBehind(Vector3 point, Vector3 normal, float radius)
    {
        if (normal.sqrMagnitude < 0.0001f)
            return;

        Vector3 intoRock = -normal.normalized;
        Vector3 probe = point + intoRock * (radius * 0.85f);
        Collider[] hits = Physics.OverlapSphere(probe, radius * 0.55f, ~0, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i];
            if (col == null || !CanCarveSolid(col))
                continue;
            if (col.GetComponentInParent<MineableBlock>() != null)
                continue;
            if (col.name.IndexOf("Fels_", System.StringComparison.Ordinal) < 0
                && col.GetComponent<CarveableSolid>() == null)
                continue;

            CarveableSolid solid = col.GetComponent<CarveableSolid>();
            if (solid == null)
                solid = col.gameObject.AddComponent<CarveableSolid>();
            solid.Carve(probe, radius);
        }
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

    bool TryGetStrikeHit(Ray ray, GnomePlayerController gnome, out RaycastHit hit, out MineableBlock block)
    {
        hit = default;
        block = null;
        float distance = Mathf.Max(aimRayDistance, maxMineDistance + 12f);
        int count = Physics.RaycastNonAlloc(ray, AimHits, distance, blockLayerMask, QueryTriggerInteraction.Ignore);
        if (count <= 0)
            return false;

        float nearestAny = float.PositiveInfinity;
        float nearestMineable = float.PositiveInfinity;
        RaycastHit bestAny = default;
        RaycastHit bestMineable = default;
        bool foundAny = false;
        bool foundMineable = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = AimHits[i].collider;
            if (col == null || IsGnomeCollider(col, gnome))
                continue;
            if (col.isTrigger)
                continue;
            if (col.GetComponentInParent<StoneChunk>() != null)
                continue;
            if (col.GetComponentInParent<CaveDoor>() != null)
                continue;
            if (IsIgnorableProp(col))
                continue;

            float d = AimHits[i].distance;
            if (d < nearestAny)
            {
                nearestAny = d;
                bestAny = AimHits[i];
                foundAny = true;
            }

            MineableBlock mb = col.GetComponentInParent<MineableBlock>();
            if (mb != null && d < nearestMineable)
            {
                nearestMineable = d;
                bestMineable = AimHits[i];
                foundMineable = true;
            }
        }

        if (!foundAny)
            return false;

        // Mineable nur leicht bevorzugen. Großer Bonus (1.5m) hat Goldader-Treffer
        // vor die weiche Wand gezogen und die Ader „weggeschnitzt“.
        if (foundMineable && nearestMineable <= nearestAny + 0.12f)
        {
            hit = bestMineable;
            block = bestMineable.collider.GetComponentInParent<MineableBlock>();
            return true;
        }

        // Fels hinter einer noch intakten Schale: Schale wählen, wenn knapp dahinter.
        hit = bestAny;
        block = hit.collider != null ? hit.collider.GetComponentInParent<MineableBlock>() : null;
        if (block == null && foundMineable && nearestMineable <= nearestAny + 1.25f)
        {
            string n = bestAny.collider != null ? bestAny.collider.name : string.Empty;
            bool looksLikeRock = n.IndexOf("Fels_", System.StringComparison.Ordinal) >= 0
                || bestAny.collider.GetComponentInParent<CarveableSolid>() != null;
            if (looksLikeRock)
            {
                hit = bestMineable;
                block = bestMineable.collider.GetComponentInParent<MineableBlock>();
                return true;
            }
        }

        // Fallback: Klick landet auf Fels hinter noch intakter Kammerwand → Schale zählen.
        if (block == null && TryRetargetChamberShell(ray, ref hit, out MineableBlock shell))
            block = shell;

        return true;
    }

    static bool TryRetargetChamberShell(Ray ray, ref RaycastHit hit, out MineableBlock block)
    {
        block = null;
        MineableProBuilderBlock[] shells = FindObjectsByType<MineableProBuilderBlock>(FindObjectsInactive.Exclude);
        MineableProBuilderBlock best = null;
        Collider bestCol = null;
        float bestDist = 1.35f;

        for (int i = 0; i < shells.Length; i++)
        {
            MineableProBuilderBlock shell = shells[i];
            if (shell == null || shell.HitsLeft <= 0)
                continue;

            Collider col = shell.GetComponent<BoxCollider>();
            if (col == null)
                col = shell.GetComponent<Collider>();
            if (col == null || !col.enabled)
                continue;

            Bounds bounds = col.bounds;
            float rayDist = Vector3.Cross(ray.direction.normalized, bounds.center - ray.origin).magnitude;
            if (rayDist > 1.25f)
                continue;

            float d = Vector3.Distance(hit.point, bounds.ClosestPoint(hit.point));
            if (d < bestDist)
            {
                bestDist = d;
                best = shell;
                bestCol = col;
            }
        }

        if (best == null || bestCol == null)
            return false;

        block = best;
        Vector3 closest = ClosestColliderPoint(bestCol, hit.point);
        hit.point = closest;
        Vector3 n = (ray.origin - closest).normalized;
        if (n.sqrMagnitude > 0.0001f)
            hit.normal = n;
        return true;
    }

    static bool IsIgnorableProp(Collider col)
    {
        string name = col.name;
        if (name == "Kern" || name == "Halter")
            return true;
        if (name.StartsWith("Fackel_", System.StringComparison.Ordinal))
            return true;
        if (name.StartsWith("Grubenlampe_", System.StringComparison.Ordinal))
            return true;
        if (name.StartsWith("Lampe_", System.StringComparison.Ordinal))
            return true;
        return false;
    }

    static bool IsGnomeCollider(Collider col, GnomePlayerController gnome)
    {
        Transform hitTransform = col.transform;
        return hitTransform == gnome.transform || hitTransform.IsChildOf(gnome.transform);
    }

    static Vector3 ClosestColliderPoint(Collider col, Vector3 origin)
    {
        MeshCollider mesh = col as MeshCollider;
        if (mesh != null && !mesh.convex)
            return col.bounds.ClosestPoint(origin);
        return col.ClosestPoint(origin);
    }

    void EnsureDistanceFeedbackLabel()
    {
        Canvas canvas = ResolveFeedbackCanvas();
        if (distanceFeedbackLabel == null && canvas != null)
        {
            Transform existing = canvas.transform.Find("MineDistanceFeedback");
            if (existing != null)
                distanceFeedbackLabel = existing.GetComponent<Text>();
        }

        if (distanceFeedbackLabel == null)
        {
            if (canvas == null)
                return;

            GameObject go = new GameObject("MineDistanceFeedback", typeof(RectTransform));
            go.transform.SetParent(canvas.transform, false);
            RectTransform rect = go.GetComponent<RectTransform>();
            rect.anchorMin = new Vector2(0.5f, 0.62f);
            rect.anchorMax = new Vector2(0.5f, 0.62f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(520f, 80f);
            rect.anchoredPosition = Vector2.zero;
            distanceFeedbackLabel = go.AddComponent<Text>();
        }

        GameObject labelGo = distanceFeedbackLabel.gameObject;
        labelGo.SetActive(true);

        if (distanceFeedbackLabel.font == null)
            distanceFeedbackLabel.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (distanceFeedbackLabel.font == null)
            distanceFeedbackLabel.font = Font.CreateDynamicFontFromOSFont(new[] { "Segoe UI", "Arial", "Helvetica" }, 36);

        distanceFeedbackLabel.fontSize = 42;
        distanceFeedbackLabel.fontStyle = FontStyle.Bold;
        distanceFeedbackLabel.alignment = TextAnchor.MiddleCenter;
        distanceFeedbackLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
        distanceFeedbackLabel.verticalOverflow = VerticalWrapMode.Overflow;
        distanceFeedbackLabel.raycastTarget = false;
        distanceFeedbackLabel.supportRichText = false;

        distanceFeedbackGroup = labelGo.GetComponent<CanvasGroup>();
        if (distanceFeedbackGroup == null)
            distanceFeedbackGroup = labelGo.AddComponent<CanvasGroup>();
        distanceFeedbackGroup.blocksRaycasts = false;
        distanceFeedbackGroup.interactable = false;
        distanceFeedbackGroup.ignoreParentGroups = true;

        labelGo.transform.SetAsLastSibling();
    }

    Canvas ResolveFeedbackCanvas()
    {
        if (hud != null)
        {
            Canvas fromHud = hud.GetComponentInParent<Canvas>();
            if (fromHud != null)
                return fromHud;
        }

        if (crosshair != null)
        {
            Canvas fromCrosshair = crosshair.GetComponentInParent<Canvas>();
            if (fromCrosshair != null)
                return fromCrosshair;
        }

        Canvas[] all = FindObjectsByType<Canvas>(FindObjectsInactive.Exclude);
        for (int i = 0; i < all.Length; i++)
        {
            if (all[i] != null && all[i].isActiveAndEnabled)
                return all[i];
        }

        return null;
    }

    void ShowDistanceFeedback(string message)
    {
        EnsureDistanceFeedbackLabel();
        if (distanceFeedbackLabel == null)
            return;

        distanceFeedbackLabel.gameObject.SetActive(true);
        if (!distanceFeedbackLabel.enabled)
            distanceFeedbackLabel.enabled = true;

        distanceFeedbackLabel.text = message;
        if (message == "ok" || message == "Loch!" || message.StartsWith("noch ", System.StringComparison.Ordinal))
            distanceFeedbackLabel.color = new Color(0.45f, 1f, 0.45f, 1f);
        else if (message == "zu weit")
            distanceFeedbackLabel.color = new Color(1f, 0.82f, 0.3f, 1f);
        else
            distanceFeedbackLabel.color = new Color(1f, 0.4f, 0.35f, 1f);

        if (distanceFeedbackGroup == null)
            distanceFeedbackGroup = distanceFeedbackLabel.GetComponent<CanvasGroup>();
        if (distanceFeedbackGroup != null)
        {
            distanceFeedbackGroup.alpha = 1f;
            distanceFeedbackGroup.ignoreParentGroups = true;
        }

        distanceFeedbackHideAt = Time.unscaledTime + Mathf.Max(0.05f, distanceFeedbackSeconds);
        distanceFeedbackLabel.transform.SetAsLastSibling();
    }

    void TickDistanceFeedback()
    {
        if (distanceFeedbackHideAt < 0f)
            return;
        if (distanceFeedbackLabel == null)
        {
            distanceFeedbackHideAt = -1f;
            return;
        }

        if (Time.unscaledTime < distanceFeedbackHideAt)
            return;

        distanceFeedbackHideAt = -1f;
        distanceFeedbackLabel.text = string.Empty;
        if (distanceFeedbackGroup != null)
            distanceFeedbackGroup.alpha = 0f;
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

    void FlashCrosshairOnce()
    {
        if (crosshair == null)
            return;
        if (crosshairRoutine != null)
            StopCoroutine(crosshairRoutine);
        crosshairRoutine = StartCoroutine(FlashCrosshair());
    }

    IEnumerator FlashCrosshair()
    {
        if (crosshair == null)
            yield break;
        crosshair.color = new Color(1f, 0.85f, 0.2f, 1f);
        yield return new WaitForSecondsRealtime(0.12f);
        crosshair.color = crosshairColor;
        crosshairRoutine = null;
    }
}
