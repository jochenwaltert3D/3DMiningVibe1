using UnityEngine;

namespace ThreeDMiningVibe1
{
    [DisallowMultipleComponent]
    public class GnomeAxeSwing : MonoBehaviour
    {
        [SerializeField] private float swingDuration = 0.42f;
        [SerializeField] private float swingDegrees = 78f;

        private struct SwingBone
        {
            public Transform Bone;
            public Quaternion RestLocal;
            public float Weight;
        }

        private SwingBone[] _bones = System.Array.Empty<SwingBone>();
        private float _swingTime = -1f;
        private bool _bound;

        private void Awake()
        {
            BindBones();
        }

        public void Play()
        {
            if (!_bound)
            {
                BindBones();
            }

            if (_bones.Length == 0)
            {
                return;
            }

            _swingTime = 0f;
        }

        private void LateUpdate()
        {
            if (_swingTime < 0f || _bones.Length == 0)
            {
                return;
            }

            _swingTime += Time.deltaTime;
            float duration = Mathf.Max(0.05f, swingDuration);
            float normalized = Mathf.Clamp01(_swingTime / duration);
            float phase = SwingPhase(normalized);
            Vector3 axis = transform.right;
            float sign = -1f;

            for (int i = 0; i < _bones.Length; i++)
            {
                Transform bone = _bones[i].Bone;
                if (bone == null)
                {
                    continue;
                }

                float angle = sign * phase * swingDegrees * _bones[i].Weight;
                Quaternion worldRest = bone.parent != null
                    ? bone.parent.rotation * _bones[i].RestLocal
                    : _bones[i].RestLocal;
                Quaternion swung = Quaternion.AngleAxis(angle, axis) * worldRest;
                bone.localRotation = bone.parent != null
                    ? Quaternion.Inverse(bone.parent.rotation) * swung
                    : swung;
            }

            if (normalized >= 1f)
            {
                RestoreRest();
                _swingTime = -1f;
            }
        }

        private void OnDisable()
        {
            RestoreRest();
            _swingTime = -1f;
        }

        private static float SwingPhase(float normalized)
        {
            if (normalized < 0.28f)
            {
                return Mathf.SmoothStep(0f, 1f, normalized / 0.28f);
            }

            if (normalized < 0.46f)
            {
                return Mathf.Lerp(1f, -0.45f, (normalized - 0.28f) / 0.18f);
            }

            return Mathf.Lerp(-0.45f, 0f, (normalized - 0.46f) / 0.54f);
        }

        private void BindBones()
        {
            Transform upperArm = null;
            Transform forearm = null;
            Transform axeBone = null;
            Transform axeControl = null;

            Transform[] transforms = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < transforms.Length; i++)
            {
                Transform candidate = transforms[i];
                switch (candidate.name)
                {
                    case "Red_Gnome R UpperArm":
                        upperArm = candidate;
                        break;
                    case "Red_Gnome R Forearm":
                        forearm = candidate;
                        break;
                    case "axe_bone":
                        axeBone = candidate;
                        break;
                    case "axe_control":
                        axeControl = candidate;
                        break;
                }
            }

            int count = 0;
            if (upperArm != null) count++;
            if (forearm != null) count++;
            if (axeBone != null) count++;
            if (upperArm == null && axeControl != null) count++;

            _bones = new SwingBone[count];
            int index = 0;
            if (upperArm != null)
            {
                _bones[index++] = Capture(upperArm, 1f);
            }

            if (forearm != null)
            {
                _bones[index++] = Capture(forearm, 0.72f);
            }

            if (axeBone != null)
            {
                _bones[index++] = Capture(axeBone, 1f);
            }

            if (upperArm == null && axeControl != null)
            {
                _bones[index] = Capture(axeControl, 1f);
            }

            _bound = true;
        }

        private static SwingBone Capture(Transform bone, float weight)
        {
            return new SwingBone
            {
                Bone = bone,
                RestLocal = bone.localRotation,
                Weight = weight
            };
        }

        private void RestoreRest()
        {
            for (int i = 0; i < _bones.Length; i++)
            {
                if (_bones[i].Bone != null)
                {
                    _bones[i].Bone.localRotation = _bones[i].RestLocal;
                }
            }
        }
    }
}
