using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ThreeDMiningVibe1
{
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(40)]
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

        [Header("Intro-Framing")]
        [SerializeField] private float sequenceDistance = 11.5f;
        [SerializeField, Range(0f, 0.7f)] private float sequenceSecondaryBlend = 0.38f;

        [Header("First Person")]
        [SerializeField] private Vector3 firstPersonPickaxeLocal = new Vector3(0.32f, -0.28f, 0.62f);
        [SerializeField] private Vector3 firstPersonPickaxeEuler = new Vector3(72f, 16f, -18f);
        [SerializeField] private float eyeForward = 0.18f;
        [SerializeField] private float eyeDrop = 0.05f;

        public bool IsFirstPerson { get; private set; }
        public static bool FirstPersonActive { get; private set; }

        private float _yaw;
        private Vector3 _smoothedPivot;
        private bool _hasPivot;
        private bool _yawInitialized;
        private bool _orbiting;
        private bool _suppressOrbit;
        private Vector2 _cursorBeforeOrbit;
        private Transform _sequenceSecondary;
        private float _savedDistance;
        private bool _sequenceFraming;
        private Transform _pickaxe;
        private Transform _pickaxeParent;
        private Vector3 _pickaxeLocalPosition;
        private Quaternion _pickaxeLocalRotation;
        private Vector3 _pickaxeLocalScale;
        private Renderer[] _bodyRenderers;
        private bool[] _bodyRendererWasEnabled;
        private float _savedNearClip;
        private bool _nearClipSaved;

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

        private void OnDisable()
        {
            if (IsFirstPerson)
            {
                ExitFirstPerson();
            }

            FirstPersonActive = false;
        }

        public void TogglePerspective()
        {
            if (IsFirstPerson)
            {
                ExitFirstPerson();
            }
            else
            {
                EnterFirstPerson();
            }
        }

        private void Update()
        {
            if (WasPerspectiveKeyPressed())
            {
                TogglePerspective();
            }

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
                float pitchMin = IsFirstPerson ? -75f : minPitch;
                float pitchMax = IsFirstPerson ? 80f : maxPitch;
                pitch = Mathf.Clamp(pitch - look.y * mouseSensitivity, pitchMin, pitchMax);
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

            if (IsFirstPerson)
            {
                ApplyFirstPerson(target);
                return;
            }

            if (!_yawInitialized)
            {
                AlignYawToCurrentView();
            }

            Vector3 pivotBase = target.position;
            if (_sequenceFraming && _sequenceSecondary != null)
            {
                pivotBase = Vector3.Lerp(target.position, _sequenceSecondary.position, sequenceSecondaryBlend);
            }

            Vector3 pivot = pivotBase + Vector3.up * pivotHeight;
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

        public void BeginIntroFraming(Transform secondary)
        {
            if (!_sequenceFraming)
            {
                _savedDistance = distance;
            }

            _sequenceSecondary = secondary;
            _sequenceFraming = secondary != null;
            if (_sequenceFraming)
            {
                distance = Mathf.Max(distance, sequenceDistance);
                Transform target = ResolveTarget();
                if (target != null)
                {
                    Vector3 mid = Vector3.Lerp(target.position, secondary.position, sequenceSecondaryBlend);
                    Vector3 from = transform.position - (mid + Vector3.up * pivotHeight);
                    if (from.sqrMagnitude > 0.0001f)
                    {
                        _yaw = Mathf.Atan2(-from.x, -from.z) * Mathf.Rad2Deg;
                        _yawInitialized = true;
                    }
                }
            }
        }

        public void EndIntroFraming()
        {
            if (_sequenceFraming)
            {
                distance = _savedDistance;
            }

            _sequenceSecondary = null;
            _sequenceFraming = false;
        }

        private void EnterFirstPerson()
        {
            Transform target = ResolveTarget();
            if (target == null)
            {
                return;
            }

            _yaw = transform.eulerAngles.y;
            pitch = 8f;
            _yawInitialized = true;
            IsFirstPerson = true;
            FirstPersonActive = true;
            HideBody(target);
            AttachPickaxeToCamera(target);

            Camera cam = GetComponent<Camera>();
            if (cam != null && !_nearClipSaved)
            {
                _savedNearClip = cam.nearClipPlane;
                _nearClipSaved = true;
                cam.nearClipPlane = 0.05f;
            }
        }

        private void ExitFirstPerson()
        {
            IsFirstPerson = false;
            FirstPersonActive = false;
            RestoreBody();
            RestorePickaxe();

            Camera cam = GetComponent<Camera>();
            if (cam != null && _nearClipSaved)
            {
                cam.nearClipPlane = _savedNearClip;
                _nearClipSaved = false;
            }
        }

        private void ApplyFirstPerson(Transform target)
        {
            if (!_yawInitialized)
            {
                AlignYawToCurrentView();
            }

            Quaternion look = Quaternion.Euler(pitch, _yaw, 0f);
            Transform eye = FindEyeAnchor(target);
            Vector3 eyeBase = eye != null ? eye.position : target.position + Vector3.up * 1.55f;
            transform.SetPositionAndRotation(eyeBase + look * new Vector3(0f, -eyeDrop, eyeForward), look);

            GnomePlayerController gnome = target.GetComponent<GnomePlayerController>();
            if (gnome != null)
            {
                gnome.FaceWorldDirection(look * Vector3.forward);
            }

            if (_pickaxe != null)
            {
                PickaxeSwing swing = _pickaxe.GetComponent<PickaxeSwing>();
                if (swing == null || !swing.IsSwinging)
                {
                    _pickaxe.localPosition = firstPersonPickaxeLocal;
                    _pickaxe.localRotation = Quaternion.Euler(firstPersonPickaxeEuler);
                }
            }
        }

        private void HideBody(Transform target)
        {
            Renderer[] renderers = target.GetComponentsInChildren<Renderer>(true);
            var hidden = new System.Collections.Generic.List<Renderer>(renderers.Length);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (IsPickaxeRenderer(renderers[i].transform))
                {
                    renderers[i].enabled = true;
                    continue;
                }

                hidden.Add(renderers[i]);
            }

            _bodyRenderers = hidden.ToArray();
            _bodyRendererWasEnabled = new bool[_bodyRenderers.Length];
            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                _bodyRendererWasEnabled[i] = _bodyRenderers[i].enabled;
                _bodyRenderers[i].enabled = false;
            }
        }

        private void RestoreBody()
        {
            if (_bodyRenderers == null)
            {
                return;
            }

            for (int i = 0; i < _bodyRenderers.Length; i++)
            {
                if (_bodyRenderers[i] != null)
                {
                    _bodyRenderers[i].enabled = _bodyRendererWasEnabled[i];
                }
            }

            _bodyRenderers = null;
            _bodyRendererWasEnabled = null;
        }

        private void AttachPickaxeToCamera(Transform target)
        {
            _pickaxe = FindNamedChild(target, "Pickaxe");
            if (_pickaxe == null)
            {
                return;
            }

            _pickaxeParent = _pickaxe.parent;
            _pickaxeLocalPosition = _pickaxe.localPosition;
            _pickaxeLocalRotation = _pickaxe.localRotation;
            _pickaxeLocalScale = _pickaxe.localScale;
            _pickaxe.SetParent(transform, false);
            _pickaxe.localPosition = firstPersonPickaxeLocal;
            _pickaxe.localRotation = Quaternion.Euler(firstPersonPickaxeEuler);
            PickaxeSwing swing = _pickaxe.GetComponent<PickaxeSwing>();
            if (swing != null)
            {
                swing.RecaptureRest();
            }
        }

        private void RestorePickaxe()
        {
            if (_pickaxe == null)
            {
                return;
            }

            _pickaxe.SetParent(_pickaxeParent, false);
            _pickaxe.localPosition = _pickaxeLocalPosition;
            _pickaxe.localRotation = _pickaxeLocalRotation;
            _pickaxe.localScale = _pickaxeLocalScale;
            PickaxeSwing swing = _pickaxe.GetComponent<PickaxeSwing>();
            if (swing != null)
            {
                swing.RecaptureRest();
            }

            _pickaxe = null;
            _pickaxeParent = null;
        }

        private static Transform FindEyeAnchor(Transform target)
        {
            Transform fallback = null;
            Transform[] all = target.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < all.Length; i++)
            {
                if (all[i].name == "B-head")
                {
                    return all[i];
                }

                if (all[i].name == "Red_Gnome Head")
                {
                    fallback = all[i];
                }
            }

            return fallback;
        }

        private static Transform FindNamedChild(Transform root, string childName)
        {
            if (root.name == childName)
            {
                return root;
            }

            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindNamedChild(root.GetChild(i), childName);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private static bool IsPickaxeRenderer(Transform node)
        {
            while (node != null)
            {
                if (node.name == "Pickaxe")
                {
                    return true;
                }

                node = node.parent;
            }

            return false;
        }

        private static bool WasPerspectiveKeyPressed()
        {
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null && keyboard.kKey.wasPressedThisFrame)
            {
                return true;
            }
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.K))
            {
                return true;
            }
#endif
            return false;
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
