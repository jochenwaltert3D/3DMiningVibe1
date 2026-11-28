using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public class MiningTool : MonoBehaviour
{
    public float range = 4.5f;
    public ResourceHud hud;
    public Text crosshair;

    Color crosshairColor = Color.white;

    void Awake()
    {
        if (crosshair != null)
            crosshairColor = crosshair.color;
    }

    void Update()
    {
        Mouse mouse = Mouse.current;
        if (mouse == null || !mouse.leftButton.wasPressedThisFrame)
            return;

        Camera cam = GetComponent<Camera>();
        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return;

        Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        if (!Physics.Raycast(ray, out RaycastHit hit, range))
            return;

        MineableBlock block = hit.collider.GetComponent<MineableBlock>();
        if (block == null)
            return;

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

    IEnumerator FlashCrosshair()
    {
        if (crosshair == null)
            yield break;

        crosshair.color = new Color(1f, 0.85f, 0.2f, 1f);
        yield return new WaitForSeconds(0.12f);
        crosshair.color = crosshairColor;
    }
}
