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

    [Tooltip("Schläge pro Loch (Härte). Nach jedem Loch wird neu gezählt.")]
    [Min(1)]
    public int maxHits = 2;

    [Tooltip("Verbleibende Schläge (nur Laufzeit).")]
    [System.NonSerialized]
    public int hitsRemaining = 2;

    public Color baseColor = Color.gray;

    Renderer cachedRenderer;
    MaterialPropertyBlock propertyBlock;
    bool initialized;
    bool sessionBound;
    int boundSession = int.MinValue;
    static int playSession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStaticSession()
    {
        playSession = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void BeginPlaySession()
    {
        playSession++;
    }

    protected virtual void Awake()
    {
        CacheRenderer();
        EnsureSessionHits(true);
        initialized = true;
        ApplyColor(baseColor);
    }

    protected virtual void OnEnable()
    {
        CacheRenderer();
        // Nur bei neuer Play-Session zurücksetzen — nicht mitten im Abbau.
        EnsureSessionHits(false);
        ApplyColor(baseColor);
    }

    protected virtual void Start()
    {
        EnsureSessionHits(false);
    }

    void OnValidate()
    {
        if (maxHits < 1)
            maxHits = 1;
        if (!Application.isPlaying)
            hitsRemaining = maxHits;
    }

    void EnsureSessionHits(bool force)
    {
        if (!force && sessionBound && boundSession == playSession)
            return;

        boundSession = playSession;
        sessionBound = true;
        ResetHitsFromMax();
    }

    public void ResetHitsFromMax()
    {
        if (maxHits < 1)
            maxHits = 1;
        hitsRemaining = maxHits;
    }

    public int HitsLeft
    {
        get
        {
            EnsureSessionHits(false);
            return hitsRemaining;
        }
    }

    /// <summary>
    /// Ein Schlag. true = Schicht ist durchbrochen (Loch / Bruch).
    /// </summary>
    public bool Mine()
    {
        EnsureSessionHits(false);

        if (!initialized)
        {
            CacheRenderer();
            initialized = true;
        }

        if (hitsRemaining <= 0)
            hitsRemaining = 1;

        hitsRemaining--;
        if (hitsRemaining <= 0)
        {
            hitsRemaining = 0;
            return true;
        }

        StopAllCoroutines();
        StartCoroutine(Flash());
        return false;
    }

    IEnumerator Flash()
    {
        ApplyColor(Color.white);
        yield return new WaitForSecondsRealtime(0.12f);
        ApplyColor(baseColor);
    }

    void CacheRenderer()
    {
        if (cachedRenderer == null)
            cachedRenderer = GetComponent<Renderer>();
        if (propertyBlock == null)
            propertyBlock = new MaterialPropertyBlock();
    }

    void ApplyColor(Color color)
    {
        CacheRenderer();
        if (cachedRenderer == null)
            return;

        cachedRenderer.GetPropertyBlock(propertyBlock);
        propertyBlock.SetColor("_BaseColor", color);
        propertyBlock.SetColor("_Color", color);
        cachedRenderer.SetPropertyBlock(propertyBlock);
    }
}
