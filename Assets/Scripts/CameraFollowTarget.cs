using UnityEngine;

namespace ThreeDMiningVibe1
{
    [DisallowMultipleComponent]
    public class CameraFollowTarget : MonoBehaviour
    {
        [Header("Ziel")]
        [SerializeField] private Transform explicitTarget;
        [SerializeField] private bool followActiveGnomeTarget = true;

        [Header("Position & Glättung")]
        [SerializeField] private Vector3 offset = new Vector3(0f, 5f, -7f);
        [SerializeField] private float smoothSpeed = 8f;
        [SerializeField] private bool lookAtTarget = true;

        private void LateUpdate()
        {
            Transform target = ResolveTarget();
            if (target == null)
            {
                return;
            }

            Vector3 desiredPosition = target.position + offset;
            float t = 1f - Mathf.Exp(-smoothSpeed * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, desiredPosition, t);

            if (lookAtTarget)
            {
                transform.LookAt(target.position + Vector3.up * 1.0f);
            }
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
    }
}