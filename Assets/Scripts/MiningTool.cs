using System.Collections;
using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif
using UnityEngine.UI;
using ThreeDMiningVibe1;

public class MiningTool : MonoBehaviour
{
    [Tooltip("Länge des Mausstrahls von der Kamera bis zum Block.")]
    public float aimRayDistance = 40f;

    [Tooltip("Abbau nur, wenn der aktive Zwerg höchstens so weit vom getroffenen Block entfernt ist.")]
    public float miningRange = 3f;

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
        if (!TryReadPrimaryClick(out Vector2 screenPosition))
            return;

        Camera cam = GetComponent<Camera>();
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return;

        GnomePlayerController gnome = GnomePlayerController.ActiveTarget;
        if (gnome == null)
            return;

        Ray ray = cam.ScreenPointToRay(screenPosition);
        if (!TryGetAimedBlock(ray, gnome, out RaycastHit hit, out MineableBlock block))
            return;

        if (!IsWithinMiningRange(gnome, hit.collider))
            return;

        if (faceGnomeTowardBlock)
        {
            Vector3 toBlock = block.transform.position - gnome.transform.position;
            gnome.FaceWorldDirection(toBlock);
        }

        GnomeAxeSwing swing = gnome.GetComponent<GnomeAxeSwing>();
        if (swing == null)
        {
            swing = gnome.gameObject.AddComponent<GnomeAxeSwing>();
        }

        swing.Play();

        bool broken = block.Mine();
        if (broken)
        {
            if (hud != null)
                hud.Add(block.kind);
            Destroy(block.gameObject);
        }

        StopAllCoroutines();
        StartCoroutine(FlashCrosshair());
    }

    bool TryGetAimedBlock(Ray ray, GnomePlayerController gnome, out RaycastHit hit, out MineableBlock block)
    {
        hit = default;
        block = null;
        int count = Physics.RaycastNonAlloc(ray, AimHits, aimRayDistance, blockLayerMask, QueryTriggerInteraction.Ignore);
        float nearest = float.PositiveInfinity;
        bool found = false;

        for (int i = 0; i < count; i++)
        {
            Collider col = AimHits[i].collider;
            if (col == null || IsGnomeCollider(col, gnome) || AimHits[i].distance >= nearest)
                continue;

            nearest = AimHits[i].distance;
            hit = AimHits[i];
            found = true;
        }

        if (!found)
            return false;

        block = hit.collider.GetComponentInParent<MineableBlock>();
        return block != null;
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

        Vector3 closest = blockCollider.ClosestPoint(origin);
        return (closest - origin).sqrMagnitude <= miningRange * miningRange;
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

    IEnumerator FlashCrosshair()
    {
        if (crosshair == null)
            yield break;

        crosshair.color = new Color(1f, 0.85f, 0.2f, 1f);
        yield return new WaitForSeconds(0.12f);
        crosshair.color = crosshairColor;
    }
}
