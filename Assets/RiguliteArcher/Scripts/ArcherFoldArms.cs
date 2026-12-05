using UnityEngine;

namespace Art.RiguliteArcher {
    /// Arms folded on the chest, laid over whatever the animator plays (the menu's third archer stands in Idle).
    /// The archer has no such clip, so each arm is bent by a two-bone IK after the animator: the left hand goes in
    /// under the right arm, the right hand lies over the left forearm. Every distance is a share of the shoulders'
    /// width, so it fits any size; the targets breathe with the chest.
    [DefaultExecutionOrder(200)]
    public class ArcherFoldArms : MonoBehaviour {
        [Range(0f, 1f)] public float weight = 1f;
        [Header("Hand targets (shares of the shoulders' width from the shoulders' middle)")]
        [Tooltip("Left hand: across to the right (x), forward (y), down (z)")]
        public Vector3 leftHand = new(0.62f, 0.40f, 0.36f);
        [Tooltip("Right hand: across to the left (x), forward (y), down (z)")]
        public Vector3 rightHand = new(0.58f, 0.58f, 0.28f);
        [Tooltip("Elbows: out to the side (x), forward (y), down (z)")]
        public Vector3 elbow = new(1.2f, 0.5f, 0.7f);

        private Transform _lu, _ll, _lh, _ru, _rl, _rh;
        private bool _found;

        private void Find() {
            _found = true;
            foreach (Transform t in GetComponentsInChildren<Transform>(true)) {
                switch (t.name) {
                    case "LeftUpperArm": _lu = t; break;
                    case "LeftLowerArm": _ll = t; break;
                    case "LeftHand": _lh = t; break;
                    case "RightUpperArm": _ru = t; break;
                    case "RightLowerArm": _rl = t; break;
                    case "RightHand": _rh = t; break;
                }
            }
        }

        private void LateUpdate() => Apply(Time.time);

        /// lays the arms over the pose the animator has just set (also from the menu preview, which samples clips)
        public void Apply(float time) {
            if (!_found) Find();
            if (_lu == null || _ll == null || _lh == null || _ru == null || _rl == null || _rh == null || weight <= 0f)
                return;
            Vector3 sL = _lu.position, sR = _ru.position;
            Vector3 up = transform.up;
            Vector3 toLeft = sL - sR;
            float sw = toLeft.magnitude;
            if (sw < 1e-4f) return;
            toLeft -= up * Vector3.Dot(toLeft, up);
            toLeft.Normalize();
            Vector3 fwd = Vector3.Cross(up, toLeft);
            Vector3 mid = (sL + sR) * 0.5f;
            Vector3 breath = up * (Mathf.Sin(time * 1.7f) * 0.012f * sw);

            Vector3 tL = mid - toLeft * leftHand.x * sw + fwd * leftHand.y * sw - up * leftHand.z * sw + breath;
            Vector3 tR = mid + toLeft * rightHand.x * sw + fwd * rightHand.y * sw - up * rightHand.z * sw + breath;
            Vector3 pL = sL + (toLeft * elbow.x + fwd * elbow.y - up * elbow.z) * sw;
            Vector3 pR = sR + (-toLeft * elbow.x + fwd * elbow.y - up * elbow.z) * sw;
            Solve(_lu, _ll, _lh, tL, pL);
            Solve(_ru, _rl, _rh, tR, pR);
        }

        private void Solve(Transform upper, Transform lower, Transform hand, Vector3 target, Vector3 pole) {
            Quaternion upper0 = upper.rotation, lower0 = lower.rotation;
            Vector3 a = upper.position, b = lower.position, c = hand.position;
            float l1 = (b - a).magnitude, l2 = (c - b).magnitude;
            if (l1 < 1e-5f || l2 < 1e-5f) return;
            Vector3 at = target - a;
            float d = Mathf.Clamp(at.magnitude, Mathf.Abs(l1 - l2) + 1e-4f, (l1 + l2) * 0.999f);
            Vector3 dir = at.sqrMagnitude > 1e-8f ? at.normalized : transform.forward;
            float cosA = Mathf.Clamp((l1 * l1 + d * d - l2 * l2) / (2f * l1 * d), -1f, 1f);
            float sinA = Mathf.Sqrt(1f - cosA * cosA);
            Vector3 pv = pole - a;
            pv -= dir * Vector3.Dot(pv, dir);
            if (pv.sqrMagnitude < 1e-8f) pv = -transform.up;
            pv.Normalize();
            Vector3 elbowAt = a + l1 * (dir * cosA + pv * sinA);
            upper.rotation = Quaternion.FromToRotation(b - a, elbowAt - a) * upper.rotation;
            Vector3 b2 = lower.position, c2 = hand.position;
            lower.rotation = Quaternion.FromToRotation(c2 - b2, a + dir * d - b2) * lower.rotation;
            if (weight < 1f) {
                upper.rotation = Quaternion.Slerp(upper0, upper.rotation, weight);
                lower.rotation = Quaternion.Slerp(lower0, lower.rotation, weight);
            }
        }
    }
}
