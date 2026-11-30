using UnityEngine;

namespace ThreeDMiningVibe1
{
    /// <summary>
    /// Holt mit der Spitzhacke aus und schlägt sie nach vorn unten. Läuft nach dem Spieler-LateUpdate.
    /// </summary>
    [DefaultExecutionOrder(80)]
    public class PickaxeSwing : MonoBehaviour
    {
        [SerializeField] private float duration = 0.38f;

        Quaternion _rest = Quaternion.identity;
        float _time = -1f;
        bool _hasRest;

        void Awake()
        {
            CaptureRest();
        }

        public bool IsSwinging => _time >= 0f;

        public void Play()
        {
            if (!_hasRest || _time < 0f)
                CaptureRest();

            _time = 0f;
        }

        public void RecaptureRest()
        {
            CaptureRest();
        }

        void LateUpdate()
        {
            if (_time < 0f)
                return;

            _time += Time.deltaTime;
            float normalized = Mathf.Clamp01(_time / Mathf.Max(0.05f, duration));
            float pitch = StrikePitch(normalized);
            transform.localRotation = _rest * Quaternion.Euler(pitch, 0f, 0f);
            if (normalized >= 1f)
            {
                transform.localRotation = _rest;
                _time = -1f;
            }
        }

        static float StrikePitch(float normalized)
        {
            if (normalized < 0.32f)
                return Mathf.Lerp(0f, -62f, normalized / 0.32f);

            if (normalized < 0.52f)
                return Mathf.Lerp(-62f, 78f, (normalized - 0.32f) / 0.2f);

            return Mathf.Lerp(78f, 0f, (normalized - 0.52f) / 0.48f);
        }

        void CaptureRest()
        {
            _rest = transform.localRotation;
            _hasRest = true;
        }
    }
}
