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

        [Header("Aktives Ziel")]
        [SerializeField] private bool setAsActiveOnEnable = true;

        [Header("Bewegung (WASD)")]
        [SerializeField] private float moveSpeed = 4.5f;
        [SerializeField] private float turnSpeed = 12f;
        [SerializeField] private Transform cameraReference;

        [Header("Schwerkraft (falls CharacterController vorhanden)")]
        [SerializeField] private float gravity = -20f;

        private CharacterController _characterController;
        private float _verticalVelocity;

        private void Awake()
        {
            _characterController = GetComponent<CharacterController>();
        }

        private void OnEnable()
        {
            if (setAsActiveOnEnable)
            {
                SetAsActiveTarget();
            }
        }

        private void OnDisable()
        {
            if (ActiveTarget == this)
            {
                ActiveTarget = null;
            }
        }

        public void SetAsActiveTarget()
        {
            ActiveTarget = this;
        }

        private void Update()
        {
            Vector2 moveInput = ReadMoveInput();
            if (moveInput.sqrMagnitude > 1f)
            {
                moveInput.Normalize();
            }

            Transform cam = ResolveCameraTransform();
            Vector3 moveDirection = CalculateWorldMoveDirection(moveInput, cam);

            if (moveDirection.sqrMagnitude > 0.0001f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(moveDirection, Vector3.up);
                transform.rotation = Quaternion.Slerp(
                    transform.rotation,
                    targetRotation,
                    turnSpeed * Time.deltaTime
                );
            }

            ApplyMovement(moveDirection);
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
                if (forward.sqrMagnitude < 0.0001f)
                {
                    forward = Vector3.forward;
                }
                forward.Normalize();

                right = cam.right;
                right.y = 0f;
                if (right.sqrMagnitude < 0.0001f)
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
    }
}