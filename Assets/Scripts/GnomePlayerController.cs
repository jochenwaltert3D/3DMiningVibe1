using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace ThreeDMiningVibe1
{
    [DisallowMultipleComponent]
    public class GnomePlayerController : MonoBehaviour
    {
        public static GnomePlayerController ActiveTarget { get; private set; }

        private const float MoveDeadzoneSqr = 0.0001f;
        private const float AnimatorMoveThreshold = 0.05f;

        [Header("Aktives Ziel")]
        [SerializeField] private bool setAsActiveOnEnable = true;

        [Header("Bewegung (WASD)")]
        [SerializeField] private float moveSpeed = 4.5f;
        [SerializeField] private float moveAcceleration = 22f;
        [SerializeField] private float turnSpeed = 14f;
        [SerializeField] private Transform cameraReference;

        [Header("Blickrichtung")]
        [Tooltip("Y-Drehung nach LookRotation. 180°, wenn die Modell-Vorwärtsachse entgegen Unity Z+ zeigt. Im Play-Modus mit [ und ] in Schritten testen, oder über das Komponenten-Kontextmenü.")]
        [SerializeField] private float modelForwardYawOffset = 180f;
        [SerializeField] private bool adjustYawOffsetInPlayMode = true;
        [SerializeField] private float yawNudgeStep = 15f;

        [Header("Animator")]
        [SerializeField] private Animator animator;

        [Header("Prozeduraler Schritt")]
        [Tooltip("Hebt und watschelt das sichtbare Kind beim Gehen und führt es beim Anhalten in die Ausgangslage zurück. Ausschalten, sobald ein Lauf-Clip die Beine animiert.")]
        [SerializeField] private bool useProceduralStepBounce = true;
        [SerializeField] private Transform visualChild;
        [SerializeField] private float stepFrequency = 9f;
        [SerializeField] private float stepHeight = 0.045f;
        [SerializeField] private float stepSway = 0.02f;
        [SerializeField] private float stepRollDegrees = 5f;
        [SerializeField] private float stepReturnSpeed = 10f;

        [Header("Boden")]
        [Tooltip("Legt eine Kapsel um die sichtbaren Renderer und setzt den Zwerg auf den nächsten Boden darunter.")]
        [SerializeField] private bool fitCapsuleToRenderers = true;
        [SerializeField] private float gravity = -20f;

        private static bool _worldCollidersChecked;
        private static readonly RaycastHit[] GroundHits = new RaycastHit[32];

        private CharacterController _characterController;
        private float _verticalVelocity;
        private bool _hasSafeGround;
        private Vector3 _safeGroundPosition;
        private float _planarSpeed;
        private Vector3 _planarVelocity;
        private float _stepPhase;
        private float _cachedYawOffset = float.NaN;
        private Quaternion _modelYawRotation = Quaternion.identity;
        private bool _hasSpeedParameter;
        private bool _hasIsMovingParameter;
        private int _speedParameterHash;
        private int _isMovingParameterHash;
        private VisualRestPose[] _visualRests = System.Array.Empty<VisualRestPose>();

        private struct VisualRestPose
        {
            public Transform Target;
            public Vector3 LocalPosition;
            public Quaternion LocalRotation;
        }

        private void Awake()
        {
            EnsureMiningWorldColliders();
            ConfigureGroundCapsule();
            ResolveAnimator();
            CacheAnimatorParameters();
            ResolveVisualChild();
            CacheVisualRestPoses();
        }

        private void OnEnable()
        {
            if (setAsActiveOnEnable)
            {
                SetAsActiveTarget();
            }

            if (animator == null)
            {
                ResolveAnimator();
            }

            CacheAnimatorParameters();
        }

        private void OnDisable()
        {
            RestoreVisualImmediate();

            if (ActiveTarget == this)
            {
                ActiveTarget = null;
            }
        }

        public void SetAsActiveTarget()
        {
            ActiveTarget = this;
        }

        public Vector3 PlanarLookDirection
        {
            get
            {
                Vector3 facing = (transform.rotation * Quaternion.Inverse(ModelYawRotation())) * Vector3.forward;
                facing.y = 0f;
                if (facing.sqrMagnitude < MoveDeadzoneSqr)
                {
                    return Vector3.forward;
                }

                return facing.normalized;
            }
        }

        public void FaceWorldDirection(Vector3 worldDirection)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < MoveDeadzoneSqr)
            {
                return;
            }

            transform.rotation = Quaternion.LookRotation(worldDirection.normalized, Vector3.up) * ModelYawRotation();
        }

        public void ConfigureGroundCapsule()
        {
            _characterController = GetComponent<CharacterController>();
            if (_characterController == null)
            {
                _characterController = gameObject.AddComponent<CharacterController>();
            }

            if (fitCapsuleToRenderers && TryGetCombinedRendererBounds(out Bounds visual))
            {
                ApplyCapsule(visual, scaleAffectsCapsule: true);
                if (!CapsuleMatchesVisualHeight(visual.size.y))
                {
                    ApplyCapsule(visual, scaleAffectsCapsule: false);
                }
            }
            else
            {
                ApplyFallbackCapsule();
            }

            ClampCapsuleConstraints();
            SnapCapsuleToGround();
        }

        public void SetModelForwardYaw(float yawDegrees)
        {
            modelForwardYawOffset = Mathf.Repeat(yawDegrees, 360f);
            _cachedYawOffset = float.NaN;
        }

        public void AddModelForwardYaw(float deltaDegrees)
        {
            SetModelForwardYaw(modelForwardYawOffset + deltaDegrees);
        }

        [ContextMenu("Blick-Offset −90°")]
        private void ContextYawMinus90()
        {
            AddModelForwardYaw(-90f);
        }

        [ContextMenu("Blick-Offset +90°")]
        private void ContextYawPlus90()
        {
            AddModelForwardYaw(90f);
        }

        [ContextMenu("Blick-Offset auf 0°")]
        private void ContextYawZero()
        {
            SetModelForwardYaw(0f);
        }

        [ContextMenu("Blick-Offset auf 180°")]
        private void ContextYaw180()
        {
            SetModelForwardYaw(180f);
        }

        [ContextMenu("Animator-Parameter neu einlesen")]
        private void ContextRefreshAnimatorParameters()
        {
            ResolveAnimator();
            CacheAnimatorParameters();
        }

        private void Update()
        {
            ApplyPlayModeYawNudge();

            Vector2 moveInput = ReadMoveInput();
            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            Transform cam = ResolveCameraTransform();
            Vector3 moveDirection = CalculateWorldMoveDirection(moveInput, cam);

            Vector3 desiredVelocity = moveDirection * moveSpeed;
            float accel = Mathf.Max(0.01f, moveAcceleration);
            _planarVelocity = Vector3.MoveTowards(_planarVelocity, desiredVelocity, accel * Time.deltaTime);

            Vector3 faceDirection = moveDirection.sqrMagnitude > MoveDeadzoneSqr ? moveDirection : _planarVelocity;
            faceDirection.y = 0f;
            if (faceDirection.sqrMagnitude > MoveDeadzoneSqr)
            {
                Quaternion targetRotation = Quaternion.LookRotation(faceDirection.normalized, Vector3.up) * ModelYawRotation();
                float turnBlend = 1f - Mathf.Exp(-turnSpeed * Time.deltaTime);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnBlend);
            }

            _planarSpeed = _planarVelocity.magnitude;
            ApplyMovement(_planarVelocity);
            ApplyAnimatorLocomotion(_planarSpeed);
        }

        private void LateUpdate()
        {
            UpdateProceduralStep(_planarSpeed);
        }

        private Quaternion ModelYawRotation()
        {
            if (!Mathf.Approximately(_cachedYawOffset, modelForwardYawOffset))
            {
                _cachedYawOffset = modelForwardYawOffset;
                _modelYawRotation = Quaternion.Euler(0f, modelForwardYawOffset, 0f);
            }

            return _modelYawRotation;
        }

        private void ApplyPlayModeYawNudge()
        {
            if (!adjustYawOffsetInPlayMode || !Application.isPlaying || Mathf.Abs(yawNudgeStep) < 0.001f)
            {
                return;
            }

            float delta = 0f;
#if ENABLE_INPUT_SYSTEM
            Keyboard keyboard = Keyboard.current;
            if (keyboard != null)
            {
                if (keyboard.leftBracketKey.wasPressedThisFrame)
                {
                    delta -= yawNudgeStep;
                }

                if (keyboard.rightBracketKey.wasPressedThisFrame)
                {
                    delta += yawNudgeStep;
                }
            }
            else
#endif
            {
#if ENABLE_LEGACY_INPUT_MANAGER
                if (Input.GetKeyDown(KeyCode.LeftBracket))
                {
                    delta -= yawNudgeStep;
                }

                if (Input.GetKeyDown(KeyCode.RightBracket))
                {
                    delta += yawNudgeStep;
                }
#endif
            }

            if (Mathf.Abs(delta) > 0.001f)
            {
                AddModelForwardYaw(delta);
            }
        }

        private Vector2 ReadMoveInput()
        {
#if ENABLE_INPUT_SYSTEM
            if (Keyboard.current != null)
            {
                float x = 0f;
                float y = 0f;

                if (Keyboard.current.aKey.isPressed) x -= 1f;
                if (Keyboard.current.dKey.isPressed) x += 1f;
                if (Keyboard.current.sKey.isPressed) y -= 1f;
                if (Keyboard.current.wKey.isPressed) y += 1f;

                if (Mathf.Abs(x) > 0.01f || Mathf.Abs(y) > 0.01f)
                {
                    return new Vector2(x, y);
                }
            }
#endif

#if ENABLE_LEGACY_INPUT_MANAGER
            return new Vector2(
                Input.GetAxisRaw("Horizontal"),
                Input.GetAxisRaw("Vertical")
            );
#else
            return Vector2.zero;
#endif
        }

        private Transform ResolveCameraTransform()
        {
            if (cameraReference != null)
            {
                return cameraReference;
            }

            if (Camera.main != null)
            {
                cameraReference = Camera.main.transform;
                return cameraReference;
            }

            return null;
        }

        private Vector3 CalculateWorldMoveDirection(Vector2 input, Transform cam)
        {
            if (Mathf.Abs(input.x) < 0.001f && Mathf.Abs(input.y) < 0.001f)
            {
                return Vector3.zero;
            }

            Vector3 forward;
            Vector3 right;

            if (cam != null)
            {
                forward = cam.forward;
                forward.y = 0f;
                if (forward.sqrMagnitude < MoveDeadzoneSqr)
                {
                    forward = Vector3.forward;
                }
                forward.Normalize();

                right = cam.right;
                right.y = 0f;
                if (right.sqrMagnitude < MoveDeadzoneSqr)
                {
                    right = Vector3.right;
                }
                right.Normalize();
            }
            else
            {
                forward = Vector3.forward;
                right = Vector3.right;
            }

            Vector3 dir = forward * input.y + right * input.x;
            return dir.sqrMagnitude > 1f ? dir.normalized : dir;
        }

        private static void EnsureMiningWorldColliders()
        {
            if (_worldCollidersChecked)
            {
                return;
            }

            _worldCollidersChecked = true;
            EnsureCollidersOnNamedObject("Boden");
            EnsureCollidersOnNamedObject("BlockRaster");
        }

        private static void EnsureCollidersOnNamedObject(string objectName)
        {
            GameObject root = GameObject.Find(objectName);
            if (root == null)
            {
                return;
            }

            Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform child = transforms[i];
                if (child.GetComponent<MeshFilter>() == null)
                {
                    continue;
                }

                Collider existing = child.GetComponent<Collider>();
                if (existing != null)
                {
                    existing.enabled = true;
                    existing.isTrigger = false;
                    continue;
                }

                BoxCollider box = child.gameObject.AddComponent<BoxCollider>();
                box.isTrigger = false;
            }
        }

        private bool TryGetCombinedRendererBounds(out Bounds bounds)
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
            bool any = false;
            bounds = default;
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer renderer = renderers[i];
                if (renderer == null || renderer.bounds.size.sqrMagnitude < 0.0001f)
                {
                    continue;
                }

                if (!any)
                {
                    bounds = renderer.bounds;
                    any = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            return any && bounds.size.y > 0.05f;
        }

        private void ApplyCapsule(Bounds visual, bool scaleAffectsCapsule)
        {
            float scaleY = scaleAffectsCapsule ? Mathf.Max(Mathf.Abs(transform.lossyScale.y), 0.0001f) : 1f;
            float scaleHorizontal = scaleAffectsCapsule
                ? Mathf.Max(Mathf.Abs(transform.lossyScale.x), Mathf.Abs(transform.lossyScale.z), 0.0001f)
                : 1f;

            float worldHeight = Mathf.Max(visual.size.y, 0.3f);
            float worldRadius = Mathf.Clamp(Mathf.Max(visual.extents.x, visual.extents.z) * 0.35f, 0.12f, worldHeight * 0.4f);
            float height = worldHeight / scaleY;
            float radius = worldRadius / scaleHorizontal;
            height = Mathf.Max(height, radius * 2f + 0.05f);

            Vector3 center = scaleAffectsCapsule
                ? transform.InverseTransformPoint(visual.center)
                : visual.center - transform.position;
            center.x = 0f;
            center.z = 0f;

            _characterController.height = height;
            _characterController.radius = radius;
            _characterController.center = center;
        }

        private void ApplyFallbackCapsule()
        {
            _characterController.height = 1.2f;
            _characterController.radius = 0.3f;
            _characterController.center = new Vector3(0f, 0.6f, 0f);
        }

        private bool CapsuleMatchesVisualHeight(float visualWorldHeight)
        {
            float capsuleHeight = _characterController.bounds.size.y;
            if (capsuleHeight < 0.01f || visualWorldHeight < 0.01f)
            {
                return false;
            }

            float ratio = capsuleHeight / visualWorldHeight;
            return ratio > 0.75f && ratio < 1.25f;
        }

        private void ClampCapsuleConstraints()
        {
            float radius = Mathf.Max(0.05f, _characterController.radius);
            float height = Mathf.Max(_characterController.height, radius * 2f + 0.05f);
            _characterController.radius = radius;
            _characterController.height = height;
            _characterController.skinWidth = Mathf.Min(0.03f, radius * 0.2f);
            _characterController.stepOffset = Mathf.Clamp(height * 0.15f, 0.01f, height);
            _characterController.slopeLimit = 50f;
            _characterController.minMoveDistance = 0f;
        }

        private void SnapCapsuleToGround()
        {
            if (_characterController == null)
            {
                return;
            }

            Bounds capsule = _characterController.bounds;
            Vector3 origin = new Vector3(capsule.center.x, capsule.max.y + 0.25f, capsule.center.z);
            float distance = capsule.size.y + 8f;
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                GroundHits,
                distance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDistance = float.PositiveInfinity;
            float groundY = 0f;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider col = GroundHits[i].collider;
                if (col == null || col.transform == transform || col.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (GroundHits[i].distance < bestDistance)
                {
                    bestDistance = GroundHits[i].distance;
                    groundY = GroundHits[i].point.y;
                    found = true;
                }
            }

            if (!found)
            {
                return;
            }

            float delta = groundY - capsule.min.y;
            if (Mathf.Abs(delta) > 0.001f)
            {
                transform.position += new Vector3(0f, delta, 0f);
            }
        }

        private bool ProbeSupport(out RaycastHit support)
        {
            support = default;
            Bounds capsule = _characterController.bounds;
            Vector3 origin = new Vector3(capsule.center.x, capsule.min.y + 0.2f, capsule.center.z);
            float distance = _characterController.stepOffset + _characterController.skinWidth + 0.4f;
            int count = Physics.RaycastNonAlloc(
                origin,
                Vector3.down,
                GroundHits,
                distance,
                Physics.DefaultRaycastLayers,
                QueryTriggerInteraction.Ignore);

            float bestDistance = float.PositiveInfinity;
            bool found = false;
            for (int i = 0; i < count; i++)
            {
                Collider body = GroundHits[i].collider;
                if (body == null || body.transform == transform || body.transform.IsChildOf(transform))
                {
                    continue;
                }

                if (GroundHits[i].normal.y < 0.2f || GroundHits[i].distance >= bestDistance)
                {
                    continue;
                }

                bestDistance = GroundHits[i].distance;
                support = GroundHits[i];
                found = true;
            }

            if (found)
            {
                _safeGroundPosition = transform.position;
                _hasSafeGround = true;
            }

            return found;
        }

        private void RecoverIfFallenThrough(Vector3 before, bool wasSupported)
        {
            if (ProbeSupport(out _))
            {
                return;
            }

            if (!_hasSafeGround || _verticalVelocity > 1f)
            {
                return;
            }

            float drop = _safeGroundPosition.y - transform.position.y;
            if (drop < 1.15f && (wasSupported || before.y - transform.position.y < 0.8f))
            {
                return;
            }

            _characterController.enabled = false;
            transform.position = _safeGroundPosition;
            _characterController.enabled = true;
            _verticalVelocity = -2f;
            _planarVelocity = Vector3.zero;
        }

        private void ApplyMovement(Vector3 planarVelocity)
        {
            if (_characterController == null)
            {
                _characterController = GetComponent<CharacterController>();
            }

            if (_characterController != null)
            {
                bool supported = _characterController.isGrounded || ProbeSupport(out _);
                if (supported && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }

                if (!supported)
                {
                    _verticalVelocity += gravity * Time.deltaTime;
                }

                Vector3 velocity = planarVelocity;
                velocity.y = _verticalVelocity;
                Vector3 before = transform.position;
                _characterController.Move(velocity * Time.deltaTime);
                RecoverIfFallenThrough(before, supported);
            }
            else
            {
                transform.position += planarVelocity * Time.deltaTime;
            }
        }

        private void ResolveAnimator()
        {
            if (animator != null)
            {
                return;
            }

            animator = GetComponent<Animator>();
            if (animator == null)
            {
                animator = GetComponentInChildren<Animator>(true);
            }
        }

        private void CacheAnimatorParameters()
        {
            _hasSpeedParameter = false;
            _hasIsMovingParameter = false;

            if (animator == null || animator.runtimeAnimatorController == null)
            {
                return;
            }

            AnimatorControllerParameter[] parameters = animator.parameters;
            for (int i = 0; i < parameters.Length; i++)
            {
                AnimatorControllerParameter parameter = parameters[i];
                if (parameter.type == AnimatorControllerParameterType.Float && parameter.name == "Speed")
                {
                    _hasSpeedParameter = true;
                    _speedParameterHash = parameter.nameHash;
                }
                else if (parameter.type == AnimatorControllerParameterType.Bool && parameter.name == "IsMoving")
                {
                    _hasIsMovingParameter = true;
                    _isMovingParameterHash = parameter.nameHash;
                }
            }
        }

        private void ApplyAnimatorLocomotion(float planarSpeed)
        {
            if (animator == null || !animator.isActiveAndEnabled || animator.runtimeAnimatorController == null)
            {
                return;
            }

            if (_hasSpeedParameter)
            {
                animator.SetFloat(_speedParameterHash, planarSpeed);
            }

            if (_hasIsMovingParameter)
            {
                animator.SetBool(_isMovingParameterHash, planarSpeed > AnimatorMoveThreshold);
            }
        }

        private void ResolveVisualChild()
        {
            if (visualChild == transform)
            {
                visualChild = null;
            }
        }

        private void CacheVisualRestPoses()
        {
            if (visualChild != null && visualChild != transform)
            {
                _visualRests = new[] { CaptureRest(visualChild) };
                return;
            }

            int rigCount = CountVisualCandidates(skipSkinnedRenderers: true);
            bool bounceRigOnly = rigCount > 0;
            int count = bounceRigOnly ? rigCount : CountVisualCandidates(skipSkinnedRenderers: false);
            if (count == 0)
            {
                _visualRests = System.Array.Empty<VisualRestPose>();
                return;
            }

            _visualRests = new VisualRestPose[count];
            int index = 0;
            for (int i = 0; i < transform.childCount; i++)
            {
                Transform child = transform.GetChild(i);
                if (!IsVisualCandidate(child, skipSkinnedRenderers: bounceRigOnly))
                {
                    continue;
                }

                _visualRests[index++] = CaptureRest(child);
            }

            if (_visualRests.Length == 1)
            {
                visualChild = _visualRests[0].Target;
            }
        }

        private int CountVisualCandidates(bool skipSkinnedRenderers)
        {
            int count = 0;
            for (int i = 0; i < transform.childCount; i++)
            {
                if (IsVisualCandidate(transform.GetChild(i), skipSkinnedRenderers))
                {
                    count++;
                }
            }

            return count;
        }

        private static bool IsVisualCandidate(Transform child, bool skipSkinnedRenderers)
        {
            if (child == null || child.GetComponent<Camera>() != null)
            {
                return false;
            }

            if (skipSkinnedRenderers && child.GetComponent<SkinnedMeshRenderer>() != null)
            {
                return false;
            }

            return true;
        }

        private static VisualRestPose CaptureRest(Transform target)
        {
            return new VisualRestPose
            {
                Target = target,
                LocalPosition = target.localPosition,
                LocalRotation = target.localRotation
            };
        }

        private void UpdateProceduralStep(float planarSpeed)
        {
            if (_visualRests.Length == 0)
            {
                return;
            }

            bool stepping = useProceduralStepBounce && planarSpeed > AnimatorMoveThreshold;
            if (stepping)
            {
                float stride = Mathf.Clamp01(planarSpeed / Mathf.Max(moveSpeed, 0.01f));
                _stepPhase += Time.deltaTime * stepFrequency * Mathf.Lerp(0.65f, 1f, stride);
                float wave = Mathf.Sin(_stepPhase);
                Vector3 offset = new Vector3(wave * stepSway * stride, Mathf.Abs(wave) * stepHeight * stride, 0f);
                Quaternion roll = Quaternion.Euler(0f, 0f, wave * stepRollDegrees * stride);
                ApplyVisualOffset(offset, roll);
                return;
            }

            float blend = 1f - Mathf.Exp(-stepReturnSpeed * Time.deltaTime);
            bool settled = true;
            for (int i = 0; i < _visualRests.Length; i++)
            {
                Transform visual = _visualRests[i].Target;
                if (visual == null)
                {
                    continue;
                }

                visual.localPosition = Vector3.Lerp(visual.localPosition, _visualRests[i].LocalPosition, blend);
                visual.localRotation = Quaternion.Slerp(visual.localRotation, _visualRests[i].LocalRotation, blend);
                if ((visual.localPosition - _visualRests[i].LocalPosition).sqrMagnitude > 0.0000001f)
                {
                    settled = false;
                }
            }

            if (settled)
            {
                _stepPhase = 0f;
            }
        }

        private void ApplyVisualOffset(Vector3 localOffset, Quaternion localRoll)
        {
            for (int i = 0; i < _visualRests.Length; i++)
            {
                Transform visual = _visualRests[i].Target;
                if (visual == null)
                {
                    continue;
                }

                visual.localPosition = _visualRests[i].LocalPosition + localOffset;
                visual.localRotation = _visualRests[i].LocalRotation * localRoll;
            }
        }

        private void RestoreVisualImmediate()
        {
            for (int i = 0; i < _visualRests.Length; i++)
            {
                Transform visual = _visualRests[i].Target;
                if (visual == null)
                {
                    continue;
                }

                visual.localPosition = _visualRests[i].LocalPosition;
                visual.localRotation = _visualRests[i].LocalRotation;
            }

            _stepPhase = 0f;
        }
    }
}
