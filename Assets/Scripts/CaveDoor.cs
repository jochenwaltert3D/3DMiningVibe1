using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ThreeDMiningVibe1
{
    /// <summary>
    /// Schwenkt die Tür am seitlichen Scharnier. Ein Klick auf den Tür-Collider öffnet oder schließt sie,
    /// solange der Zwerg in Reichweite steht. Der Collider hängt am Türblatt und schwenkt mit.
    /// </summary>
    public class CaveDoor : MonoBehaviour
    {
        [SerializeField] private Transform hinge;
        [SerializeField] private float openAngle = 100f;
        [SerializeField] private float swingSpeed = 160f;
        [SerializeField] private float interactRange = 4.5f;

        private bool _wantOpen;
        private float _angle;
        private int _toggledFrame = -1;

        public bool IsOpen => _wantOpen;

        private void Awake()
        {
            if (hinge == null)
                hinge = transform;
        }

        private void OnMouseDown()
        {
            TryToggle();
        }

        private void Update()
        {
            if (WasClicked())
            {
                Ray ray = PointerRay();
                RaycastHit hit;
                if (Physics.Raycast(ray, out hit, 40f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)
                    && hit.collider != null
                    && (hit.collider.transform == transform || hit.collider.transform.IsChildOf(transform) || transform.IsChildOf(hit.collider.transform)))
                {
                    TryToggle();
                }
            }

            float target = _wantOpen ? openAngle : 0f;
            _angle = Mathf.MoveTowards(_angle, target, swingSpeed * Time.deltaTime);
            hinge.localRotation = Quaternion.Euler(0f, _angle, 0f);
        }

        private void TryToggle()
        {
            if (_toggledFrame == Time.frameCount)
                return;

            GnomePlayerController gnome = GnomePlayerController.ActiveTarget;
            if (gnome == null)
                gnome = FindAnyObjectByType<GnomePlayerController>();
            if (gnome != null)
            {
                Vector3 doorPoint = hinge != null ? hinge.position : transform.position;
                Vector3 flat = gnome.transform.position - doorPoint;
                flat.y = 0f;
                if (flat.sqrMagnitude > interactRange * interactRange)
                    return;
            }

            _toggledFrame = Time.frameCount;
            _wantOpen = !_wantOpen;
        }

        private static bool WasClicked()
        {
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetMouseButtonDown(0))
                return true;
#endif
            return false;
        }

        private static Ray PointerRay()
        {
            Camera cam = Camera.main;
            Vector3 pointer = Vector3.zero;
#if ENABLE_INPUT_SYSTEM
            if (Mouse.current != null)
            {
                Vector2 position = Mouse.current.position.ReadValue();
                pointer = new Vector3(position.x, position.y, 0f);
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (pointer.sqrMagnitude < 0.01f)
                pointer = Input.mousePosition;
#endif
            if (cam == null)
                return new Ray(pointer, Vector3.forward);
            return cam.ScreenPointToRay(pointer);
        }
    }
}
