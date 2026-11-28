using System.Collections;
using UnityEngine;

public enum BlockKind
{
    Stone,
    Ore
}

public class MineableBlock : MonoBehaviour
{
    public BlockKind kind = BlockKind.Stone;
    public int hitsRemaining = 2;
    public Color baseColor = Color.gray;

    Renderer cachedRenderer;
    MaterialPropertyBlock propertyBlock;

    void Awake()
    {
        cachedRenderer = GetComponent<Renderer>();
        propertyBlock = new MaterialPropertyBlock();
    }

    public bool Mine()
    {
        hitsRemaining--;
        if (hitsRemaining <= 0)
            return true;

        StopAllCoroutines();
        StartCoroutine(Flash());
        return false;
    }

    IEnumerator Flash()
    {
        ApplyColor(Color.white);
        yield return new WaitForSeconds(0.12f);
        ApplyColor(baseColor);
    }

    void ApplyColor(Color color)
    {
        if (cachedRenderer == null)
            return;

        cachedRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor("_BaseColor", color);
        propertyBlock.SetColor("_Color", color);
        cachedRenderer.SetPropertyBlock(propertyBlock);
    }
}
