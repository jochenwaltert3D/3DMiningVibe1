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
        [SerializeField] private float turnSpeed = 12f;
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

        [Header("Schwerkraft (falls CharacterController vorhanden)")]
        [SerializeField] private float gravity = -20f;

        private CharacterController _characterController;
        private float _verticalVelocity;
        private float _planarSpeed;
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
            _characterController = GetComponent<CharacterController>();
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

            if (_animator == null)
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

            if (moveDirection.sqrMagnitude > MoveDeadzoneSqr)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up) * ModelYawRotation();
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    turnSpeed * Time.deltaTime
                );
            }

            _planarSpeed = moveDirection.magnitude * moveSpeed;
            ApplyMovement(moveDirection);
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

        private void ApplyMovement(Vector3 horizontalDirection)
        {
            if (_characterController != null)
            {
                if (_characterController.isGrounded && _verticalVelocity < 0f)
                {
                    _verticalVelocity = -2f;
                }

                _verticalVelocity += gravity * Time.deltaTime;
                Vector3 velocity = horizontalDirection * moveSpeed;
                velocity.y = _verticalVelocity;
                _characterController.Move(velocity * Time.deltaTime);
            }
            else
            {
                transform.position += horizontalDirection * (moveSpeed * Time.deltaTime);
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
