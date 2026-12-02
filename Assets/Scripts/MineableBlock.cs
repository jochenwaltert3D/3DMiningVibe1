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

    [Tooltip("Gesamte Schlagzahl bis die Schicht abgebaut ist.")]
    [Min(1)]
    public int maxHits = 2;

    [Tooltip("Verbleibende Schläge (Laufzeit). Startet immer bei maxHits.")]
    [System.NonSerialized]
    public int hitsRemaining = 2;

    public Color baseColor = Color.gray;

    Renderer cachedRenderer;
    MaterialPropertyBlock propertyBlock;
    bool initialized;
    int playSession = -1;
    static int globalPlaySession;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetPlaySessionStatic()
    {
        globalPlaySession = 0;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void BumpPlaySession()
    {
        globalPlaySession++;
    }

    protected virtual void Awake()
    {
        CacheRenderer();
        BindPlaySession(true);
        initialized = true;
        ApplyColor(baseColor);
    }

    protected virtual void OnEnable()
    {
        CacheRenderer();
        BindPlaySession(true);
        ApplyColor(baseColor);
    }

    protected virtual void Start()
    {
        BindPlaySession(true);
    }

    void OnValidate()
    {
        if (maxHits < 1)
            maxHits = 1;
        if (!Application.isPlaying)
            hitsRemaining = maxHits;
    }

    void BindPlaySession(bool forceReset)
    {
        if (forceReset || playSession != globalPlaySession)
        {
            playSession = globalPlaySession;
            ResetHitsFromMax();
        }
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
            BindPlaySession(false);
            return hitsRemaining;
        }
    }

    public bool Mine()
    {
        BindPlaySession(false);

        if (!initialized)
        {
            CacheRenderer();
            initialized = true;
        }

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
