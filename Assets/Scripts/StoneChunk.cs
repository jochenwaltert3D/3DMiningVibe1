using UnityEngine;

/// <summary>
/// Abgebrochenes Gesteinsstück. Liegt nach dem Aufprall und verschwindet nach einiger Zeit.
/// </summary>
public class StoneChunk : MonoBehaviour
{
    public float lifetime = 22f;

    bool _armed;

    public void Arm(float seconds)
    {
        lifetime = Mathf.Clamp(seconds, 15f, 30f);
        if (_armed)
            return;

        _armed = true;

        if (!Application.isPlaying)
        {
            DestroyImmediate(gameObject);
            return;
        }

        Destroy(gameObject, lifetime);
    }

    void Start()
    {
        if (!_armed)
            Arm(lifetime);
    }
}
