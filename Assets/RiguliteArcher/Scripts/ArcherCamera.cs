using UnityEngine;

namespace Art.RiguliteArcher {
    /// Top-down follow camera. Mouse wheel zooms in/out (closer = lower, more cinematic angle),
    /// Q / E orbit around the character. Movement input is camera-relative, so WASD follows the orbit.
    public class ArcherCamera : MonoBehaviour {
        [SerializeField] private Transform _target;
        [SerializeField] private float _pitch = 52f;
        [SerializeField] private float _yaw = 0f;
        [SerializeField] private float _distance = 5.5f;
        [SerializeField] private Vector2 _distanceRange = new(3f, 12f);
        [SerializeField] private float _lookHeight = 0.5f;
        [Tooltip("Horizontal follow sharpness, 1/s (high = the character stays centred)")]
        [SerializeField] private float _followSharpness = 30f;
        [Tooltip("Vertical follow sharpness while the character is on the ground, 1/s. In the air the height is held, so a jump doesn't bob the camera")]
        [SerializeField] private float _heightSmooth = 4f;

        [Header("Zoom")]
        [Tooltip("Zoom step per wheel notch, as a fraction of the current distance")]
        [SerializeField] private float _zoomStep = 0.14f;
        [SerializeField] private float _zoomSmooth = 10f;
        [Tooltip("Pitch at the nearest zoom; the far end uses Pitch")]
        [SerializeField] private float _pitchNear = 38f;

        [Header("Orbit (Q / E)")]
        [SerializeField] private float _orbitSpeed = 130f;
        [SerializeField] private float _orbitSmooth = 10f;

        private float _targetDistance = -1f;
        private float _targetYaw;
        private bool _ready;

        public Transform Target { get => _target; set => _target = value; }

        private void Init() {
            if (_ready) return;
            _ready = true;
            _targetDistance = _distance;
            _targetYaw = _yaw;
        }

        private float CurrentPitch() {
            float t = Mathf.InverseLerp(_distanceRange.x, _distanceRange.y, _distance);
            return Mathf.Lerp(_pitchNear, _pitch, Mathf.SmoothStep(0f, 1f, t));
        }

        private void LateUpdate() {
            if (_target == null)
                return;
            Init();
            float dt = Time.unscaledDeltaTime;
            if (Application.isPlaying) {
                bool paused = ArcherControlsScroll.IsOpen;   // the controls scroll: no zoom, no orbit
                float wheel = paused ? 0f : Input.mouseScrollDelta.y;
                if (Mathf.Abs(wheel) > 0.01f)
                    _targetDistance = Mathf.Clamp(_targetDistance * Mathf.Exp(-wheel * _zoomStep), _distanceRange.x, _distanceRange.y);
                float orbit = paused ? 0f : (Input.GetKey(KeyCode.E) ? 1f : 0f) - (Input.GetKey(KeyCode.Q) ? 1f : 0f);
                _targetYaw += orbit * _orbitSpeed * dt;
                _distance = Mathf.Lerp(_distance, _targetDistance, 1f - Mathf.Exp(-_zoomSmooth * dt));
                _yaw = Mathf.LerpAngle(_yaw, _targetYaw, 1f - Mathf.Exp(-_orbitSmooth * dt));
            }
            Quaternion rot = Quaternion.Euler(CurrentPitch(), _yaw, 0f);
            Vector3 focus = _target.position + Vector3.up * _lookHeight;
            if (_cc == null) _cc = _target.GetComponent<CharacterController>();
            bool grounded = _cc == null || _cc.isGrounded;
            float tdt = Time.deltaTime;
            Vector3 prev = _lastFocus == Vector3.zero ? focus : _lastFocus;
            // horizontally the look-at point stays on the character; vertically it only follows the ground level
            float k = Application.isPlaying ? 1f - Mathf.Exp(-_followSharpness * tdt) : 1f;
            float ky = !Application.isPlaying ? 1f : grounded ? 1f - Mathf.Exp(-_heightSmooth * tdt) : 0f;
            Vector3 focusLag = new Vector3(Mathf.Lerp(prev.x, focus.x, k), Mathf.Lerp(prev.y, focus.y, ky), Mathf.Lerp(prev.z, focus.z, k));
            if (focus.y < focusLag.y - 1.5f) focusLag.y = focus.y + 1.5f;   // a long fall: don't lose the character
            _lastFocus = focusLag;
            transform.SetPositionAndRotation(focusLag - rot * Vector3.forward * _distance, rot);
        }

        private Vector3 _lastFocus;
        private CharacterController _cc;

        public void Snap() {
            if (_target == null)
                return;
            Init();
            Quaternion rot = Quaternion.Euler(CurrentPitch(), _yaw, 0f);
            _lastFocus = _target.position + Vector3.up * _lookHeight;
            transform.SetPositionAndRotation(_lastFocus - rot * Vector3.forward * _distance, rot);
        }
    }
}
