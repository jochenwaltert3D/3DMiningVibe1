using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ThreeDMiningVibe1
{
    [DisallowMultipleComponent]
    public class CameraFollowTarget : MonoBehaviour
    {
        [Header("Ziel")]
        [SerializeField] private Transform explicitTarget;
        [SerializeField] private bool followActiveGnomeTarget = true;

        [Header("Orbit (Maus)")]
        [SerializeField] private float distance = 7f;
        [SerializeField] private float minDistance = 3.5f;
        [SerializeField] private float maxDistance = 12f;
        [SerializeField] private float pivotHeight = 1.35f;
        [SerializeField] private float pitch = 28f;
        [SerializeField] private float minPitch = 8f;
        [SerializeField] private float maxPitch = 68f;
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private float zoomSpeed = 1.2f;
        [SerializeField] private float followSmooth = 14f;
        [Tooltip("Rechte Maustaste dreht die Kamera. Der Mauszeiger bleibt frei, damit Blöcke angeklickt werden können.")]
        [SerializeField] private bool orbitWithRightMouse = true;
        [SerializeField] private float collisionRadius = 0.25f;
        [SerializeField] private LayerMask cameraCollision = ~0;

        private static readonly RaycastHit[] CollisionHits = new RaycastHit[16];

        private float _yaw;
        private Vector3 _smoothedPivot;
        private bool _hasPivot;
        private bool _yawInitialized;
        private bool _orbiting;
        private bool _suppressOrbit;
        private Vector2 _cursorBeforeOrbit;

        private void Awake()
        {
            if (transform.parent != null)
            {
                transform.SetParent(null, true);
            }
        }

        private void Start()
        {
            AlignYawToCurrentView();
            SetCursorLocked(false);
        }

        private void Update()
        {
            if (WasEscapePressed())
            {
                _orbiting = false;
                _suppressOrbit = true;
                SetCursorLocked(false);
            }

            if (!IsRightMouseHeld())
            {
                _suppressOrbit = false;
            }

            bool wantOrbit = orbitWithRightMouse && IsRightMouseHeld() && !_suppressOrbit;
            if (wantOrbit && !_orbiting)
            {
                _cursorBeforeOrbit = ReadCursorPosition();
                _orbiting = true;
                SetCursorLocked(true);
            }
            else if (!wantOrbit && _orbiting)
            {
                _orbiting = false;
                SetCursorLocked(false);
                WarpCursor(_cursorBeforeOrbit);
            }

            if (_orbiting)
            {
                Vector2 look = ReadLookDelta();
                _yaw += look.x * mouseSensitivity;
                pitch = Mathf.Clamp(pitch - look.y * mouseSensitivity, minPitch, maxPitch);
            }

            float scroll = ReadScrollNotches();
            if (Mathf.Abs(scroll) > 0.01f)
            {
                distance = Mathf.Clamp(distance - scroll * zoomSpeed, minDistance, maxDistance);
            }
        }

        private void LateUpdate()
        {
            Transform target = ResolveTarget();
            if (target == null)
            {
                return;
            }

            if (!_yawInitialized)
            {
                AlignYawToCurrentView();
            }

            Vector3 pivot = target.position + Vector3.up * pivotHeight;
            if (!_hasPivot)
            {
                _smoothedPivot = pivot;
                _hasPivot = true;
            }
            else
            {
                float follow = 1f - Mathf.Exp(-followSmooth * Time.deltaTime);
                _smoothedPivot = Vector3.Lerp(_smoothedPivot, pivot, follow);
            }

            Quaternion orbit = Quaternion.Euler(pitch, _yaw, 0f);
            Vector3 desired = _smoothedPivot + orbit * new Vector3(0f, 0f, -distance);
            transform.position = PushOutOfCollision(_smoothedPivot, desired, target);

            Vector3 toPivot = _smoothedPivot - transform.position;
            if (toPivot.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(toPivot, Vector3.up);
            }
        }

        private void AlignYawToCurrentView()
        {
            Transform target = ResolveTarget();
            if (target == null)
            {
                return;
            }

            Vector3 fromTarget = transform.position - (target.position + Vector3.up * pivotHeight);
            if (fromTarget.sqrMagnitude < 0.0001f)
            {
                fromTarget = -target.forward;
            }

            _yaw = Mathf.Atan2(-fromTarget.x, -fromTarget.z) * Mathf.Rad2Deg;
            _yawInitialized = true;
        }

        private Vector3 PushOutOfCollision(Vector3 pivot, Vector3 desired, Transform target)
        {
            Vector3 offset = desired - pivot;
            float length = offset.magnitude;
            if (length < 0.001f)
            {
                return desired;
            }

            Vector3 direction = offset / length;
            int count = Physics.SphereCastNonAlloc(
                pivot,
                collisionRadius,
                direction,
                CollisionHits,
                length,
                cameraCollision,
                QueryTriggerInteraction.Ignore);

            float nearest = float.PositiveInfinity;
            bool blocked = false;
            for (int i = 0; i < count; i++)
            {
                Transform hitTransform = CollisionHits[i].transform;
                if (hitTransform == null || hitTransform == target || hitTransform.IsChildOf(target))
                {
                    continue;
                }

                if (CollisionHits[i].distance < nearest)
                {
                    nearest = CollisionHits[i].distance;
                    blocked = true;
                }
            }

            if (!blocked)
            {
                return desired;
            }

            float allowed = Mathf.Max(nearest - collisionRadius, 0.4f);
            return pivot + direction * Mathf.Min(allowed, length);
        }

        private Transform ResolveTarget()
        {
            if (explicitTarget != null)
            {
                return explicitTarget;
            }

            if (followActiveGnomeTarget && GnomePlayerController.ActiveTarget != null)
            {
                return GnomePlayerController.ActiveTarget.transform;
            }

            return null;
        }

        private static void SetCursorLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.Locked : CursorLockMode.None;
            Cursor.visible = !locked;
        }

        private static bool WasEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                return keyboard.escapeKey.wasPressedThisFrame;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetKeyDown(KeyCode.Escape);
#else
            return false;
#endif
        }

        private static bool IsRightMouseHeld()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                return mouse.rightButton.isPressed;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.GetMouseButton(1);
#else
            return false;
#endif
        }

        private static Vector2 ReadCursorPosition()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                return mouse.position.ReadValue();
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.mousePosition;
#else
            return Vector2.zero;
#endif
        }

        private static void WarpCursor(Vector2 screenPosition)
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                mouse.WarpCursorPosition(screenPosition);
            }
#endif
        }

        private static Vector2 ReadLookDelta()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                return mouse.delta.ReadValue();
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(Input.GetAxisRaw("Mouse X"), Input.GetAxisRaw("Mouse Y")) * 10f;
#else
            return Vector2.zero;
#endif
        }

        private static float ReadScrollNotches()
        {
#if ENABLE_INPUT_SYSTEM
            Mouse mouse = Mouse.current;
            if (mouse != null)
            {
                return mouse.scroll.ReadValue().y / 120f;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            return Input.mouseScrollDelta.y;
#else
            return 0f;
#endif
        }
    }
}
