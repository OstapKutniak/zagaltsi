using UnityEngine;
using PackEnemy = RSG.Archer.Characters.ArcherEnemy;

namespace Art.RiguliteArcher {
    /// Playground controller for the Rigulite Archer: WASD camera-relative run, F shoot, Space jump, Left Alt dodge roll,
    /// Left Shift dash, H hit react, 1 / 2 / 3 bow / crossbow / staff, G emote wheel
    /// (ArcherEmoteWheel; the weapon is put away while an emote plays). With the staff: Z shockwave, X rune blast
    /// (ArcherStaffSkills: the key shows where it goes, a click casts it). The camera orbits on Q / E.
    /// K opens the scroll with all the keys (ArcherControlsScroll), R revives a fallen friend (ArcherRevive).
    [RequireComponent(typeof(CharacterController))]
    public class ArcherController : MonoBehaviour {
        public struct InputFrame {
            public Vector2 Move;
            public bool Shoot, Roll, Dash, Jump, Death, Hit, Swap;
            /// the weapon picked by its key: 1 bow, 2 crossbow, 3 staff (0 = none)
            public int Pick;
            public int Grade;
            /// grade 0 (no hood, no scarf); separate because Grade == 0 means "no grade key"
            public bool Grade0;
            /// the move as a world direction (the other player's archer, ArcherNetGame): Move and the camera are skipped
            public Vector3 World;
            public bool HasWorld;
        }

        [SerializeField] private Animator _animator;
        [SerializeField] private ArcherGrades _grades;
        [SerializeField] private Transform _cameraTransform;
        [SerializeField] private ArcherArrow _arrowPrefab;
        [SerializeField] private Transform _arrowSpawn;
        [Tooltip("Arrow visual shown between the drawing hand and the bow during the draw")]
        [SerializeField] private Transform _nockedArrow;
        [SerializeField] private Transform _rightHand;
        [SerializeField] private Transform _rightForearm;
        [SerializeField] private float _nockShowTime = 5f / 30f;

        [Header("Locomotion")]
        [SerializeField] private float _runSpeed = 2.6f;
        [SerializeField] private float _runAnimSpeedAt = 1.7f;
        [SerializeField] private float _turnSpeed = 14f;
        [SerializeField] private float _gravity = 20f;

        [Header("Shoot")]
        [SerializeField] private float _shootLength = 30f / 30f;
        [SerializeField] private float _releaseTime = 10f / 30f;
        [SerializeField] private float _shootCancelTime = 14f / 30f;
        [SerializeField] private float _arrowSpeed = 16f;
        [Tooltip("Turn to the best enemy while drawing and send the arrow at it (keyboard aiming is too coarse otherwise)")]
        [SerializeField] private bool _aimAssist = true;
        [SerializeField] private float _aimRange = 13f;
        [Tooltip("Damage of an arrow at outfit grades 0, 1, 2, 3. The staff's plain shot does the same;\n"
            + "a crossbow bolt does this times the crossbow's factor")]
        [SerializeField] private int[] _arrowDamageByGrade = { 1, 1, 2, 3 };

        [Header("Crossbow (keys 1 / 2 / 3 pick the bow, the crossbow, the staff; clips CBIdle, CBShoot, ...)")]
        [SerializeField] private float _cbShootLength = 26f / 30f;
        [Tooltip("The crossbow is always loaded: no draw, the bolt leaves at the end of the lunge")]
        [SerializeField] private float _cbReleaseTime = 8f / 30f;
        [SerializeField] private float _cbShootCancelTime = 14f / 30f;
        [SerializeField] private float _boltSpeed = 19f;
        [Tooltip("Seconds from one bolt to the next: the crossbow reloads (the bow manages a shot in about 0.47 s)")]
        [SerializeField] private float _cbReload = 0.85f;
        [Tooltip("A bolt hits this many times harder than an arrow of the same grade")]
        [SerializeField] private int _cbDamageFactor = 2;

        [Header("Staff (third weapon on R; clips STIdle, STShoot, ...)")]
        [SerializeField] private float _stShootLength = 28f / 30f;
        [Tooltip("The cast: the magic projectile leaves the crystal at the end of the thrust")]
        [SerializeField] private float _stReleaseTime = 9f / 30f;
        [SerializeField] private float _stShootCancelTime = 16f / 30f;
        [SerializeField] private float _orbSpeed = 15f;
        [Tooltip("The staff's plain shot only reaches this far from the archer, m: the orb goes out in the air.\n"
            + "Its strength is the skills. ArcherStaffSkills shows the reach as a faint ring on the ground")]
        [SerializeField] private float _stRange = 3.5f;
        [Tooltip("Staff skill E (rune blast): Archer_ST_Rune, 46 frames; the staff hits the ground on frame 32;\n"
            + "the crystal draws the sign between the two Draw times. Skill Q (shockwave) uses the normal cast clip.")]
        [SerializeField] private float _stRuneLength = 46f / 30f;
        [SerializeField] private float _stRuneReleaseTime = 32f / 30f;
        [SerializeField] private float _stRuneCancelTime = 38f / 30f;
        [SerializeField] private Vector2 _stRuneDrawTime = new(7f / 30f, 24f / 30f);

        [Header("Keys")]
        [SerializeField] private KeyCode _jumpKey = KeyCode.Space;
        [SerializeField] private KeyCode _rollKey = KeyCode.LeftAlt;
        [SerializeField] private KeyCode _dashKey = KeyCode.LeftShift;

        [Header("Jump")]
        [Tooltip("Launch speed, m/s. With the jump gravity below the root rises 0.62 m: a 0.5 m stone with a small margin")]
        [SerializeField] private float _jumpSpeed = 5.45f;
        [SerializeField] private float _jumpGravity = 24f;
        [Tooltip("Crouch before the feet leave the ground (launch frame of Archer_JumpStart)")]
        [SerializeField] private float _jumpLaunchTime = 4f / 30f;
        [SerializeField] private float _airSpeed = 2.6f;
        [Tooltip("How quickly the air velocity follows the stick, 1/s")]
        [SerializeField] private float _airControl = 6f;
        [Tooltip("Landing absorb: no input before this")]
        [SerializeField] private float _landCancelTime = 4f / 30f;
        [Tooltip("The same after the hardest landing (the deep squat has to read)")]
        [SerializeField] private float _landHardCancelTime = 7f / 30f;
        [Tooltip("Impact speed, m/s: at or below the first the softest landing plays (JumpLandSoft), at the second "
            + "the deepest (JumpLandHard). A jump on flat ground lands at the jump speed, in the middle (JumpLand)")]
        [SerializeField] private Vector2 _landImpactSpeeds = new(2.5f, 8.5f);
        [Tooltip("Length of the softest / the hardest landing clip, seconds")]
        [SerializeField] private Vector2 _landLengths = new(14f / 30f, 20f / 30f);
        [Tooltip("Walking off a ledge: after this long without ground the fall pose plays")]
        [SerializeField] private float _fallDelay = 0.12f;

        [Header("Jump arm follow-through")]
        [Tooltip("During the jump the arms trail the animation (inertia): upper arm, forearm, hand sharpness, 1/s")]
        [SerializeField] private Vector3 _armLag = new(18f, 14f, 11f);
        [SerializeField] private float _armLagBlend = 0.2f;

        [Header("Dodge roll")]
        [SerializeField] private float _rollLength = 24f / 30f;
        [SerializeField] private float _rollCancelAt = 0.75f;
        [SerializeField] private float _rollDistance = 2.4f;
        [SerializeField] private AnimationCurve _rollCurve = new(
            new Keyframe(0f, 0f, 0f, 0f), new Keyframe(0.1f, 0.03f), new Keyframe(0.6f, 0.9f), new Keyframe(0.72f, 1f, 0f, 0f),
            new Keyframe(1f, 1f, 0f, 0f));

        [Header("Dash (Left Shift)")]
        [Tooltip("Lunge length in metres (pack tiles are 1 m)")]
        [SerializeField] private float _dashDistance = 1.5f;
        [SerializeField] private float _dashLength = 0.24f;
        [SerializeField] private float _dashCooldown = 0.3f;
        [Tooltip("Arms swept back / torso lean while dashing, in degrees")]
        [SerializeField] private float _dashLean = 24f;
        [SerializeField] private float _dashPoseIn = 0.05f;
        [SerializeField] private float _dashPoseOut = 0.16f;

        [SerializeField] private float _hitLength = 16f / 30f;
        [SerializeField] private float _hitKnockback = 0.3f;
        [SerializeField] private float _hitKnockTime = 0.2f;

        [Header("Death")]
        [Tooltip("Bow root; it is detached and dropped with physics when the archer hits the floor")]
        [SerializeField] private Transform _bow;
        [SerializeField] private float _bowDropTime = 15f / 30f;

        private enum State { Move, Shoot, Roll, Dash, Hit, Dead, JumpPrep, Air, Land, Emote, Skill }
        private static readonly int JumpPhaseId = Animator.StringToHash("JumpPhase");
        private static readonly int LandForceId = Animator.StringToHash("LandForce");
        private float _landForce = 0.5f;     // 0 soft .. 1 hard, from the impact speed
        private bool _hasLandForce;
        private Vector3 _airVel;
        private float _launchHold;
        private float _ungroundedTime;

        private ArcherBowString _bowString;
        private Transform _spine, _chest, _head, _lUpper, _lLower, _lHand, _rUpper, _rLower;
        private Vector3 _dashDir, _dashStart;
        private float _dashPose, _dashReadyAt;

        private CharacterController _cc;
        private State _state;
        private float _stateTime;
        private bool _released;
        private Vector3 _rollDir, _rollStart;
        private float _vy;
        private string _anim;
        private Transform _bowParent;
        private Vector3 _bowLocalPos;
        private Quaternion _bowLocalRot;
        private bool _bowDropped;
        private Vector3 _hitDir;
        private PackEnemy _aimTarget;
        private ArcherCrossbow _crossbow;
        private bool _crossbowMode;
        private ArcherStaff _staff;
        private bool _staffMode;
        private Transform _droppedWeapon;
        private ArcherProgress _progress;
        private float _shootReadyAt;      // the crossbow is reloading until then
        private bool _shootQueued;        // shoot was pressed during the reload
        private ArcherEmoteWheel _emotes;
        private string _emoteState;
        private float _emoteLength;
        private bool _emoteLoop, _emoteMoveHeld, _kneel;
        private ArcherStaffSkills _skills;
        private int _skill;              // 1 shockwave, 2 rune blast
        private Vector3 _skillAim;

        private float ShootLength => _staffMode ? _stShootLength : _crossbowMode ? _cbShootLength : _shootLength;
        private float ReleaseTime => _staffMode ? _stReleaseTime : _crossbowMode ? _cbReleaseTime : _releaseTime;
        private float ShootCancelTime => _staffMode ? _stShootCancelTime : _crossbowMode ? _cbShootCancelTime : _shootCancelTime;
        /// the crossbow is in hand instead of the bow
        public bool CrossbowEquipped => _crossbowMode;
        /// the staff is in hand instead of the bow
        public bool StaffEquipped => _staffMode;
        /// how far the staff's plain shot reaches, m
        public float StaffRange => _stRange;
        /// winding up the staff's cast (the projectile has not left yet) and how far into it, 0..1
        public bool IsCasting => _staffMode && (_state == State.Shoot || _state == State.Skill) && !_released;
        public float CastProgress => Mathf.Clamp01(_stateTime / Mathf.Max(_state == State.Skill ? SkillRelease : _stReleaseTime, 1e-3f));
        /// the staff skill being cast (1 shockwave, 2 rune blast), 0 when none
        public int ActiveSkill => _state == State.Skill ? _skill : 0;
        /// the crystal is tracing the sign of the rune blast right now
        public bool SkillDrawing => _state == State.Skill && _skill == 2 && _runeClip
            && _stateTime >= _stRuneDrawTime.x && _stateTime <= _stRuneDrawTime.y;
        private bool _runeClip;          // the animator has the rune cast (else the blast uses the normal cast clip)
        private bool RuneTiming => _skill == 2 && _runeClip;
        private float SkillRelease => RuneTiming ? _stRuneReleaseTime : _stReleaseTime;
        private float SkillLength => RuneTiming ? _stRuneLength : _stShootLength;
        private float SkillCancel => RuneTiming ? _stRuneCancelTime : _stShootCancelTime;

        /// set by tests to drive the character without a keyboard
        public InputFrame? InputOverride { get; set; }
        /// the other player's archer in a game on two (ArcherNetGame): driven over the network, it adds none of the
        /// player's own systems (enemies, HUD, rooms, the controls scroll) and is not where the sounds are heard from
        public bool Remote { get; set; }
        /// what this archer did in the last frame (the input it acted on, its move as a world direction)
        public InputFrame LastInput { get; private set; }
        public Vector3 LastMove { get; private set; }
        /// 0 bow, 1 crossbow, 2 staff
        public int Weapon => _staffMode ? 2 : _crossbowMode ? 1 : 0;
        public bool Grounded => _state == State.Move;
        /// a staff skill was cast (skill, point) / an emote was played (state, length, loop): sent to the other player
        public event System.Action<int, Vector3> SkillCast;
        public event System.Action<string, float, bool> EmotePlayed;
        public bool IsDead => _state == State.Dead;
        public bool IsEmoting => _state == State.Emote;
        /// kneeling by a fallen friend to bring him back (ArcherRevive): the Revive clip, the weapon put away
        public bool IsKneeling => _state == State.Emote && _kneel;
        public const float KneelLength = 96f / 30f;

        /// down on one knee for the revive (from standing or running on the ground); false if he can't now
        public bool Kneel() {
            if (IsKneeling) return true;
            if (_state != State.Move) return false;
            _kneel = true;
            _emoteState = _animator.HasState(0, Animator.StringToHash("Revive")) ? "Revive" : "Idle";
            _emoteLength = KneelLength;
            _emoteLoop = false;
            Enter(State.Emote);
            return true;
        }

        /// up from the knee (the revive was broken off, or the friend is up)
        public void StopKneel() {
            if (IsKneeling) Enter(State.Move);
        }
        /// in the travelling part of the dodge roll (attacks pass through)
        public bool IsDodging => _state == State.Roll && _stateTime < _rollLength * _rollCancelAt;
        /// drawing the bow (arrow nocked, not released yet) and how far into the draw, 0..1
        public bool IsDrawing => !_crossbowMode && !_staffMode && _state == State.Shoot && !_released && _stateTime >= _nockShowTime;
        public float DrawProgress => Mathf.Clamp01((_stateTime - _nockShowTime) / Mathf.Max(_releaseTime - _nockShowTime, 1e-3f));
        public Transform NockedArrow => _nockedArrow;
        /// arrow instance and the point it left the bow
        public event System.Action<ArcherArrow, Vector3> ArrowFired;

        // sound (ArcherAudio): the wind-up of a shot or a cast, the emote's own sound, where the run cycle is
        private static readonly int[] RunStates = {
            Animator.StringToHash("Run"), Animator.StringToHash("CBRun"), Animator.StringToHash("STRun")
        };
        private ArcherAudio.Voice _windupVoice, _emoteVoice;
        private float _stepPhase = -1f;

        private void Awake() {
            _cc = GetComponent<CharacterController>();
            if (_animator == null)
                _animator = GetComponentInChildren<Animator>();
            if (_grades == null)
                _grades = GetComponent<ArcherGrades>();
            if (_cameraTransform == null && Camera.main != null)
                _cameraTransform = Camera.main.transform;
            if (_animator != null)
                foreach (AnimatorControllerParameter p in _animator.parameters)
                    if (p.nameHash == LandForceId) _hasLandForce = true;

            Transform Bone(string n) {
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name == n) return t;
                return null;
            }
            Transform str = Bone("Bow_String");
            if (str != null && str.GetComponent<MeshFilter>() != null) {
                _bowString = str.GetComponent<ArcherBowString>();
                if (_bowString == null) _bowString = str.gameObject.AddComponent<ArcherBowString>();
            }
            _spine = Bone("Spine");
            _chest = Bone("Chest");
            _head = Bone("Head");
            _lUpper = Bone("LeftUpperArm");
            _lLower = Bone("LeftLowerArm");
            _lHand = Bone("LeftHand");
            _rUpper = Bone("RightUpperArm");
            _rLower = Bone("RightLowerArm");
            if (_rightHand == null) _rightHand = Bone("RightHand");
            _crossbow = GetComponent<ArcherCrossbow>();
            if (_crossbow == null) _crossbow = gameObject.AddComponent<ArcherCrossbow>();
            _staff = GetComponent<ArcherStaff>();
            if (_staff == null) _staff = gameObject.AddComponent<ArcherStaff>();
            if (GetComponent<ArcherVfx>() == null) gameObject.AddComponent<ArcherVfx>();
        }

        private void Start() => Play("Idle", 0f);

        /// Hit by an enemy: flinch and slide along the hit direction.
        /// A hit. A heavy one (a gel's jump, later the big ones) throws the archer into the hit reaction whatever he
        /// does; a light one (a wisp's bolt, a bat's bite) hurts but does not break a skill being cast.
        public void TakeHit(Vector3 direction, bool heavy = true) {
            if (_state == State.Dead)
                return;
            if (!heavy && _state == State.Skill) {
                ArcherAudio.Play("hurt", transform.position, 0.7f);
                return;
            }
            direction.y = 0f;
            _hitDir = direction.sqrMagnitude > 1e-4f ? direction.normalized : -transform.forward;
            Enter(State.Hit);
        }

        /// Emote from the wheel: an animator state played once (length in seconds) or looped until something else
        /// happens. Only from standing or running on the ground. The weapon is put away while it plays.
        public bool PlayEmote(string state, float length, bool loop) {
            if (_state != State.Move && _state != State.Emote)
                return false;
            if (_animator == null || !_animator.HasState(0, Animator.StringToHash(state)))
                return false;
            _kneel = false;
            _emoteState = state;
            _emoteLength = length;
            _emoteLoop = loop;
            Enter(State.Emote);
            EmotePlayed?.Invoke(state, length, loop);
            return true;
        }

        /// Staff skill from ArcherStaffSkills: turn to the point and cast (1 shockwave, 2 rune blast).
        /// Only with the staff in hand, standing or running on the ground, or once a shot can be cancelled.
        public bool CastSkill(int skill, Vector3 point) {
            if (!_staffMode || _staff == null)
                return false;
            bool free = _state == State.Move || (_state == State.Shoot && _stateTime >= ShootCancelTime)
                || (_state == State.Skill && _stateTime >= SkillCancel);
            if (!free)
                return false;
            _skill = skill;
            _skillAim = point;
            Enter(State.Skill);
            SkillCast?.Invoke(skill, point);
            return true;
        }

        /// Thrown into the air (the pit trap): he flies with this velocity, the stick takes over only once he is
        /// on his way, so he leaves the pit even with no key held.
        public void Launch(Vector3 velocity) {
            if (_state == State.Dead)
                return;
            _vy = velocity.y;
            _airVel = new Vector3(velocity.x, 0f, velocity.z);
            _launchHold = 0.45f;
            Enter(State.Air);
            ArcherAudio.Play("jump", transform.position, 0.8f, 0.85f);
        }

        /// up again (a friend revived him: ArcherRevive / ArcherNetGame)
        public void Revive() {
            if (_state != State.Dead) return;
            Enter(State.Move);
            ArcherAudio.Play("revive", transform.position);
        }

        public void Kill() {
            if (_state != State.Dead)
                Enter(State.Dead);
        }

        private InputFrame ReadInput() {
            if (InputOverride.HasValue)
                return InputOverride.Value;
            var f = new InputFrame();
            if (ArcherControlsScroll.IsOpen)
                return f;   // the controls scroll is open: the game stands still
            Vector2 m = Vector2.zero;
            if (Input.GetKey(KeyCode.W)) m.y += 1;
            if (Input.GetKey(KeyCode.S)) m.y -= 1;
            if (Input.GetKey(KeyCode.D)) m.x += 1;
            if (Input.GetKey(KeyCode.A)) m.x -= 1;
            f.Move = Vector2.ClampMagnitude(m, 1f);
            // a click on the emote wheel is not a shot
            f.Shoot = Input.GetKeyDown(KeyCode.F) || (Input.GetMouseButtonDown(0) && (_emotes == null || !_emotes.BlocksClick));
            // the crossbow is still reloading: the press is remembered and goes off as soon as the bolt is in place
            if (_crossbowMode && Time.time < _shootReadyAt) {
                if (f.Shoot) _shootQueued = true;
                f.Shoot = false;
            } else if (_shootQueued) {
                if (_crossbowMode && Time.time - _shootReadyAt < 0.5f) f.Shoot = true;
                else _shootQueued = false;
            }
            // while a staff skill is being aimed the shot input casts it instead
            if (_skills != null && _skills.BlocksShoot) f.Shoot = false;
            f.Roll = Input.GetKeyDown(_rollKey);
            f.Dash = Input.GetKeyDown(_dashKey);
            f.Jump = Input.GetKeyDown(_jumpKey);
            // no key brings a fallen archer back: alone the run starts over, in a party a friend revives him (ArcherRevive)
            f.Hit = Input.GetKeyDown(KeyCode.H);
            f.Pick = Input.GetKeyDown(KeyCode.Alpha1) || Input.GetKeyDown(KeyCode.Keypad1) ? 1
                : Input.GetKeyDown(KeyCode.Alpha2) || Input.GetKeyDown(KeyCode.Keypad2) ? 2
                : Input.GetKeyDown(KeyCode.Alpha3) || Input.GetKeyDown(KeyCode.Keypad3) ? 3 : 0;
            // no grade keys: the outfit grade is the level (ArcherProgress); Grade / Grade0 stay for InputOverride
            return f;
        }

        private Vector3 WorldDir(Vector2 move) {
            Transform cam = _cameraTransform != null ? _cameraTransform : transform;
            Vector3 fwd = Vector3.ProjectOnPlane(cam.forward, Vector3.up).normalized;
            Vector3 right = Vector3.Cross(Vector3.up, fwd);
            return fwd * move.y + right * move.x;
        }

        private void Update() {
            InputFrame inp = ReadInput();
            float dt = Time.deltaTime;
            _stateTime += dt;

            if (_grades != null) {
                if (inp.Grade > 0) _grades.SetGrade(inp.Grade);
                else if (inp.Grade0) _grades.SetGrade(0);
            }

            // weapon switch: on the ground, between actions (the carry clips differ from the first frame)
            if (inp.Swap && _state == State.Move)
                NextWeapon();
            if (inp.Pick > 0 && _state == State.Move)
                PickWeapon(inp.Pick - 1, false);

            if (inp.Death) {
                if (_state == State.Dead) {
                    Enter(State.Move);
                    ArcherAudio.Play("revive", transform.position);
                } else {
                    Enter(State.Dead);
                }
            }

            Vector3 dir = inp.HasWorld ? inp.World : WorldDir(inp.Move);
            LastInput = inp;
            LastMove = dir;
            Vector3 motion = Vector3.zero;

            switch (_state) {
                case State.Move:
                    if (!_cc.isGrounded && _vy < 0f) _ungroundedTime += dt; else _ungroundedTime = 0f;
                    if (_ungroundedTime > _fallDelay && !GroundBelow(0.3f)) { StartFall(); break; }
                    if (inp.Jump) { Enter(State.JumpPrep); break; }
                    if (inp.Dash && CanDash) { StartDash(dir); break; }
                    if (inp.Roll) { StartRoll(dir); break; }
                    if (inp.Shoot) { Enter(State.Shoot); break; }
                    if (inp.Hit) { _hitDir = -transform.forward; Enter(State.Hit); break; }
                    if (dir.sqrMagnitude > 0.01f) {
                        Face(dir, dt);
                        motion = dir * _runSpeed;
                        Play("Run", 0.12f);
                        _animator.speed = Mathf.Clamp(_runSpeed * dir.magnitude / _runAnimSpeedAt, 0.8f, 1.8f);
                    } else {
                        Play("Idle", 0.18f);
                        _animator.speed = 1f;
                    }
                    break;
                case State.Shoot:
                    if (_aimTarget != null && _aimTarget.Dead) _aimTarget = null;
                    if (_stateTime < ReleaseTime) {
                        if (_aimTarget != null) Face(_aimTarget.transform.position - transform.position, dt * 1.8f);
                        else if (dir.sqrMagnitude > 0.01f) Face(dir, dt * 0.6f);
                    }
                    if (!_released && _stateTime >= ReleaseTime) {
                        _released = true;
                        if (_aimTarget != null) {
                            Vector3 to = _aimTarget.transform.position - transform.position;
                            to.y = 0f;
                            if (to.sqrMagnitude > 1e-4f) transform.rotation = Quaternion.LookRotation(to, Vector3.up);
                        }
                        FireArrow();
                    }
                    if (_stateTime >= ShootCancelTime && (inp.Roll || inp.Shoot || (inp.Dash && CanDash) || dir.sqrMagnitude > 0.01f)) {
                        if (inp.Dash && CanDash) StartDash(dir);
                        else if (inp.Roll) StartRoll(dir);
                        else if (inp.Shoot) Enter(State.Shoot);
                        else Enter(State.Move);
                    } else if (_stateTime >= ShootLength) {
                        Enter(State.Move);
                    }
                    break;
                case State.Roll: {
                    float k = Mathf.Clamp01(_stateTime / _rollLength);
                    Vector3 target = _rollStart + _rollDir * (_rollDistance * _rollCurve.Evaluate(k));
                    Vector3 cur = transform.position;
                    motion = new Vector3(target.x - cur.x, 0, target.z - cur.z) / Mathf.Max(dt, 1e-4f);
                    if (k >= 1f || (k >= _rollCancelAt && dir.sqrMagnitude > 0.01f)) Enter(State.Move);
                    break;
                }
                case State.Dash: {
                    // fast lunge: most of the distance in the first half, easing out
                    float k = Mathf.Clamp01(_stateTime / _dashLength);
                    float ease = 1f - (1f - k) * (1f - k) * (1f - k);
                    Vector3 target = _dashStart + _dashDir * (_dashDistance * ease);
                    Vector3 cur = transform.position;
                    motion = new Vector3(target.x - cur.x, 0, target.z - cur.z) / Mathf.Max(dt, 1e-4f);
                    if (k >= 1f) Enter(State.Move);
                    break;
                }
                case State.Hit:
                    if (_stateTime < _hitKnockTime)   // knockback slide, decelerating
                        motion = _hitDir * (2f * _hitKnockback / _hitKnockTime * (1f - _stateTime / _hitKnockTime));
                    if (inp.Dash && CanDash) { StartDash(dir); break; }
                    if (inp.Roll) { StartRoll(dir); break; }
                    if (_stateTime >= _hitLength) Enter(State.Move);
                    break;
                case State.Skill: {
                    Vector3 to = _skillAim - transform.position;
                    to.y = 0f;
                    if (_stateTime < SkillRelease && to.sqrMagnitude > 0.01f) Face(to, dt * 1.8f);
                    if (!_released && (inp.Roll || (inp.Dash && CanDash))) {
                        // his own dodge breaks the cast off: nothing is released, and the skill is not spent
                        if (_skills != null) _skills.Refund(_skill);
                        if (inp.Dash && CanDash) StartDash(dir);
                        else StartRoll(dir);
                        break;
                    }
                    if (!_released && _stateTime >= SkillRelease) {
                        _released = true;
                        if (_skill == 1 && to.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(to, Vector3.up);
                        if (_skills != null) _skills.Release(_skill, _skillAim);
                    }
                    if (_stateTime >= SkillCancel && (inp.Roll || inp.Shoot || (inp.Dash && CanDash) || dir.sqrMagnitude > 0.01f)) {
                        if (inp.Dash && CanDash) StartDash(dir);
                        else if (inp.Roll) StartRoll(dir);
                        else if (inp.Shoot) Enter(State.Shoot);
                        else Enter(State.Move);
                    } else if (_stateTime >= SkillLength) {
                        Enter(State.Move);
                    }
                    break;
                }
                case State.Emote:
                    if (!_cc.isGrounded && _vy < 0f) _ungroundedTime += dt; else _ungroundedTime = 0f;
                    if (_ungroundedTime > _fallDelay && !GroundBelow(0.3f)) { StartFall(); break; }
                    if (inp.Jump) { Enter(State.JumpPrep); break; }
                    if (inp.Dash && CanDash) { StartDash(dir); break; }
                    if (inp.Roll) { StartRoll(dir); break; }
                    if (inp.Shoot) { Enter(State.Shoot); break; }
                    if (inp.Hit) { _hitDir = -transform.forward; Enter(State.Hit); break; }
                    // a move key that was already down when the emote started does not break it: let go and press again
                    if (dir.sqrMagnitude <= 0.01f) _emoteMoveHeld = false;
                    else if (!_emoteMoveHeld) { Enter(State.Move); break; }
                    if (!_emoteLoop && _stateTime >= _emoteLength) Enter(State.Move);
                    break;
                case State.Dead:
                    if (!_bowDropped && _stateTime >= _bowDropTime)
                        DropBow();
                    break;
                case State.JumpPrep:
                    // anticipation crouch: feet planted, a little momentum carries on, turn toward the stick
                    if (dir.sqrMagnitude > 0.01f) Face(dir, dt);
                    motion = dir * (_runSpeed * 0.35f);
                    if (_stateTime >= _jumpLaunchTime) {
                        _vy = _jumpSpeed;
                        _airVel = dir * _airSpeed;
                        ArcherAudio.Play("jump", transform.position);
                        Enter(State.Air);
                    }
                    break;
                case State.Air:
                    if (_launchHold > 0f) _launchHold -= dt;   // thrown: no steering yet
                    else _airVel = Vector3.Lerp(_airVel, dir * _airSpeed, 1f - Mathf.Exp(-_airControl * dt));
                    if (dir.sqrMagnitude > 0.01f) Face(dir, dt * 0.5f);
                    motion = _airVel;
                    _animator.SetFloat(JumpPhaseId, Mathf.Clamp01((_jumpSpeed - _vy) / (2f * _jumpSpeed)));
                    break;
                case State.Land: {
                    // absorb: the slide dies out over the squash, then any input cancels into running
                    float k = Mathf.Clamp01(_stateTime / 0.12f);
                    motion = _airVel * (1f - k);
                    // the harder the landing, the longer the squat holds him (and the longer its clip)
                    float cancel = Mathf.Lerp(_landCancelTime, _landHardCancelTime, Mathf.Clamp01(_landForce * 2f - 1f));
                    if (_stateTime >= cancel) {
                        if (inp.Jump) { Enter(State.JumpPrep); break; }
                        if (inp.Dash && CanDash) { StartDash(dir); break; }
                        if (inp.Roll) { StartRoll(dir); break; }
                        if (inp.Shoot) { Enter(State.Shoot); break; }
                        if (dir.sqrMagnitude > 0.01f) { Enter(State.Move); break; }
                    }
                    if (_stateTime >= Mathf.Lerp(_landLengths.x, _landLengths.y, _landForce)) Enter(State.Move);
                    break;
                }
            }

            bool airborne = _state == State.Air;
            float g = airborne ? _jumpGravity : _gravity;
            if (_cc.isGrounded && _vy <= 0f) _vy = -1f;
            else _vy -= g * dt;
            motion.y = _vy;
            CollisionFlags flags = _cc.Move(motion * dt);
            if ((flags & CollisionFlags.Above) != 0 && _vy > 0f) _vy = 0f;
            if (_state == State.Air && _stateTime > 0.05f && _vy <= 0f && _cc.isGrounded) {
                // _vy still holds the speed he hit the ground with: the higher the fall, the deeper the squat
                _landForce = Mathf.InverseLerp(_landImpactSpeeds.x, _landImpactSpeeds.y, -_vy);
                Enter(State.Land);
            }
        }

        /// the other player's archer holds what he holds (his own game decided it: no level check here)
        public void NetWeapon(int weapon) {
            if (_state == State.Move || _state == State.Emote) PickWeapon(weapon, true);
        }

        /// Swap (the other player's copy when the weapon is out of step): bow -> crossbow -> staff -> bow,
        /// skipping a weapon the model or the animator doesn't have yet
        private void NextWeapon() {
            int current = Weapon;
            for (int i = 1; i <= 2; i++)
                if (HasWeapon((current + i) % 3)) { PickWeapon((current + i) % 3, false); return; }
        }

        private bool HasWeapon(int w) => w == 0
            || (w == 1 && _crossbow != null && _crossbow.Available)
            || (w == 2 && _staff != null && _staff.Available && _animator.HasState(0, Animator.StringToHash("STIdle")));

        /// keys 1 / 2 / 3: the bow, the crossbow, the staff (from level 1; before that only the bow)
        private void PickWeapon(int next, bool any) {
            if (next == Weapon || !HasWeapon(next))
                return;
            if (!any && next != 0 && _progress != null && !_progress.WeaponsUnlocked) {
                ArcherAudio.Play("deny");
                return;   // level 0: only the bow
            }
            _shootQueued = false;
            _crossbowMode = next == 1;
            _staffMode = next == 2;
            if (_crossbow != null) {
                _crossbow.HideBow(_staffMode);
                _crossbow.Equip(_crossbowMode);
                _crossbowMode = _crossbow.Equipped;
            }
            if (_staff != null) {
                _staff.Equip(_staffMode);
                _staffMode = _staff.Equipped;
            }
            _anim = null;   // the Move branch cross-fades into the other weapon's Idle / Run
            if (_state == State.Emote) StowWeapon(true);   // a weapon picked while kneeling stays put away
            ArcherAudio.Play("swap", transform.position, 1f, _staffMode ? 1.12f : _crossbowMode ? 0.88f : 1f);
        }

        private bool GroundBelow(float distance) =>
            Physics.SphereCast(transform.position + Vector3.up * (_cc.radius + 0.05f), _cc.radius * 0.8f, Vector3.down,
                out _, distance + 0.05f, ~0, QueryTriggerInteraction.Ignore);

        private void StartFall() {
            _airVel = new Vector3(_cc.velocity.x, 0f, _cc.velocity.z);
            Enter(State.Air);
            _animator.SetFloat(JumpPhaseId, Mathf.Max(0.62f, Mathf.Clamp01((_jumpSpeed - _vy) / (2f * _jumpSpeed))));
        }

        private void LateUpdate() {
            // also after a script reload in Play mode (Awake doesn't run again then)
            if (!_vfxChecked && Remote) {
                // the other player's archer: only what it needs to look and fight like him
                _vfxChecked = true;
                if (GetComponent<ArcherVfx>() == null) gameObject.AddComponent<ArcherVfx>();
                if (GetComponent<ArcherCombat>() == null) gameObject.AddComponent<ArcherCombat>();
                if (_crossbow == null) _crossbow = GetComponent<ArcherCrossbow>();
                if (_crossbow == null) _crossbow = gameObject.AddComponent<ArcherCrossbow>();
                if (_staff == null) _staff = GetComponent<ArcherStaff>();
                if (_staff == null) _staff = gameObject.AddComponent<ArcherStaff>();
                if (_skills == null) _skills = GetComponent<ArcherStaffSkills>();
                if (_skills == null) _skills = gameObject.AddComponent<ArcherStaffSkills>();
                _progress = GetComponent<ArcherProgress>();
                if (_progress == null) _progress = gameObject.AddComponent<ArcherProgress>();
                if (GetComponent<ArcherPalette>() == null) gameObject.AddComponent<ArcherPalette>();
            }
            if (!_vfxChecked) {
                _vfxChecked = true;
                if (GetComponent<ArcherVfx>() == null) gameObject.AddComponent<ArcherVfx>();
                if (GetComponent<ArcherCombat>() == null) gameObject.AddComponent<ArcherCombat>();
                if (GetComponent<ArcherEnemySpawner>() == null) gameObject.AddComponent<ArcherEnemySpawner>();
                if (GetComponent<ArcherHud>() == null) gameObject.AddComponent<ArcherHud>();
                if (_crossbow == null) _crossbow = GetComponent<ArcherCrossbow>();
                if (_crossbow == null) _crossbow = gameObject.AddComponent<ArcherCrossbow>();
                if (_staff == null) _staff = GetComponent<ArcherStaff>();
                if (_staff == null) _staff = gameObject.AddComponent<ArcherStaff>();
                if (_emotes == null) _emotes = GetComponent<ArcherEmoteWheel>();
                if (_emotes == null) _emotes = gameObject.AddComponent<ArcherEmoteWheel>();
                if (_skills == null) _skills = GetComponent<ArcherStaffSkills>();
                if (_skills == null) _skills = gameObject.AddComponent<ArcherStaffSkills>();
                if (GetComponent<ArcherControlsScroll>() == null) gameObject.AddComponent<ArcherControlsScroll>();
                _progress = GetComponent<ArcherProgress>();
                if (_progress == null) _progress = gameObject.AddComponent<ArcherProgress>();
                if (GetComponent<ArcherPalette>() == null) gameObject.AddComponent<ArcherPalette>();
                if (GetComponent<ArcherDungeon>() == null) gameObject.AddComponent<ArcherDungeon>();
                ArcherAudio.Focus = transform;   // sounds are heard from where the archer stands
                ArcherAudio.Warm();
            }
            ApplyArmLag(Time.deltaTime);
            ApplyDashPose(Time.deltaTime);
            UpdateNockAndString();
            Footsteps();
        }

        /// A step sounds when a foot comes down in the Run clip: frames 3 and 12 of its 18.
        private void Footsteps() {
            float phase = -1f;
            if (_state == State.Move && _cc.isGrounded && _animator != null) {
                AnimatorStateInfo info = _animator.IsInTransition(0)
                    ? _animator.GetNextAnimatorStateInfo(0) : _animator.GetCurrentAnimatorStateInfo(0);
                int h = info.shortNameHash;
                if (h == RunStates[0] || h == RunStates[1] || h == RunStates[2]) phase = Mathf.Repeat(info.normalizedTime, 1f);
            }
            if (phase >= 0f && _stepPhase >= 0f && phase != _stepPhase) {
                bool wrapped = phase < _stepPhase;
                for (int i = 0; i < 2; i++) {
                    float c = i == 0 ? 3f / 18f : 12f / 18f;
                    bool down = wrapped ? (c > _stepPhase || c <= phase) : (c > _stepPhase && c <= phase);
                    if (down) ArcherAudio.Play("step", transform.position, 1f, 1f, 0f, 0.07f);
                }
            }
            _stepPhase = phase;
        }

        private void UpdateNockAndString() {
            bool drawing = IsDrawing;
            if (_nockedArrow != null && _nockedArrow.gameObject.activeSelf != drawing)
                _nockedArrow.gameObject.SetActive(drawing);
            if (!drawing || _rightHand == null)
                return;
            Vector3 fist = _rightHand.position;
            if (_rightForearm != null)
                fist += (_rightHand.position - _rightForearm.position).normalized * 0.05f;
            // the string's nock point sits in the drawing fist: the string bends back into a V while drawn
            if (_bowString != null)
                _bowString.Pull(fist);
            Transform rest = ArrowRest();
            if (_nockedArrow == null || rest == null)
                return;
            Vector3 dir = rest.position - fist;
            if (dir.sqrMagnitude < 1e-4f)
                return;
            dir.Normalize();
            _nockedArrow.SetPositionAndRotation(fist + dir * 0.24f, Quaternion.LookRotation(dir, Vector3.up));
        }

        [System.NonSerialized] private Transform _arrowRest;
        [System.NonSerialized] private bool _arrowRestChecked;

        /// where the nocked arrow crosses the bow: the model's Bow_ArrowRest (on top of the bow fist, beside the riser),
        /// the bow root for a model exported without it
        private Transform ArrowRest() {
            if (!_arrowRestChecked) {
                _arrowRestChecked = true;
                foreach (Transform t in GetComponentsInChildren<Transform>(true))
                    if (t.name == "Bow_ArrowRest") { _arrowRest = t; break; }
            }
            return _arrowRest != null ? _arrowRest : _arrowSpawn;
        }

        // ------------------------------------------------------------------ jump: arms with inertia
        [System.NonSerialized] private bool _vfxChecked;
        private Transform[] _lagBones;
        private Quaternion[] _lagRot;
        private float[] _lagK;
        private float _lagWeight;

        /// The jump clips swing the arms a long way in a few frames (air poses follow the vertical speed).
        /// Letting each arm bone chase its animated rotation with a little lag turns that into a smooth swing with
        /// follow-through (the hand lags the forearm, the forearm the upper arm) instead of a snap.
        private void ApplyArmLag(float dt) {
            if (_lagBones == null) {
                _lagBones = new[] { _lUpper, _lLower, _lHand, _rUpper, _rLower, _rightHand };
                _lagK = new[] { _armLag.x, _armLag.y, _armLag.z, _armLag.x, _armLag.y, _armLag.z };
                _lagRot = new Quaternion[_lagBones.Length];
                for (int i = 0; i < _lagBones.Length; i++)
                    if (_lagBones[i] != null) _lagRot[i] = _lagBones[i].localRotation;
            }
            bool want = _state is State.JumpPrep or State.Air or State.Land;
            _lagWeight = Mathf.MoveTowards(_lagWeight, want ? 1f : 0f, dt / Mathf.Max(_armLagBlend, 1e-3f));
            float w = Mathf.SmoothStep(0f, 1f, _lagWeight);
            for (int i = 0; i < _lagBones.Length; i++) {
                Transform b = _lagBones[i];
                if (b == null) continue;
                Quaternion anim = b.localRotation;
                if (w <= 0f || dt <= 0f) { _lagRot[i] = anim; continue; }
                _lagRot[i] = Quaternion.Slerp(_lagRot[i], anim, 1f - Mathf.Exp(-_lagK[i] * dt));
                b.localRotation = Quaternion.Slerp(anim, _lagRot[i], w);
            }
        }

        // ------------------------------------------------------------------ dash
        private bool CanDash => Time.time >= _dashReadyAt;

        private void StartDash(Vector3 dir) {
            _dashDir = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_dashDir, Vector3.up);
            _dashStart = transform.position;
            _dashReadyAt = Time.time + _dashLength + _dashCooldown;
            Enter(State.Dash);
        }

        /// Procedural lunge pose layered over the (sped-up) run clip: torso pitched forward,
        /// both arms flung straight back, head kept up looking ahead.
        private void ApplyDashPose(float dt) {
            float want = _state == State.Dash ? 1f : 0f;
            float rate = want > _dashPose ? 1f / Mathf.Max(_dashPoseIn, 1e-3f) : 1f / Mathf.Max(_dashPoseOut, 1e-3f);
            _dashPose = Mathf.MoveTowards(_dashPose, want, rate * dt);
            float w = Mathf.SmoothStep(0f, 1f, _dashPose);
            if (w <= 0.001f)
                return;
            Vector3 fwd = transform.forward, up = Vector3.up, right = transform.right;
            if (_spine != null) _spine.rotation = Quaternion.AngleAxis(_dashLean * 0.55f * w, right) * _spine.rotation;
            if (_chest != null) _chest.rotation = Quaternion.AngleAxis(_dashLean * 0.45f * w, right) * _chest.rotation;
            if (_head != null) _head.rotation = Quaternion.AngleAxis(-_dashLean * 0.7f * w, right) * _head.rotation;
            if (_crossbowMode)
                return;   // both hands stay on the crossbow
            SweepArm(_lUpper, _lLower, _lHand, fwd, up, w);
            // the staff arm keeps its carry: swept back, the staff would point into the ground behind him
            if (!_staffMode) SweepArm(_rUpper, _rLower, _rightHand, fwd, up, w);
        }

        private void SweepArm(Transform upper, Transform lower, Transform hand, Vector3 fwd, Vector3 up, float w) {
            if (upper == null || lower == null || hand == null)
                return;
            Vector3 outSide = Vector3.ProjectOnPlane(upper.position - (_chest != null ? _chest.position : transform.position), up);
            outSide = Vector3.ProjectOnPlane(outSide, fwd).normalized;
            // straight back and a little down/out, like a sprinter's lunge
            // outward enough that the forearms pass beside the cape, not through it
            Vector3 target = (-fwd * 0.78f - up * 0.38f + outSide * 0.55f).normalized;
            Vector3 cur = lower.position - upper.position;
            upper.rotation = Quaternion.FromToRotation(cur, Vector3.Slerp(cur.normalized, target, w)) * upper.rotation;
            Vector3 cur2 = hand.position - lower.position;
            Vector3 target2 = (target + up * 0.12f).normalized;
            lower.rotation = Quaternion.FromToRotation(cur2, Vector3.Slerp(cur2.normalized, target2, w)) * lower.rotation;
        }

        private void Face(Vector3 dir, float dt) {
            dir.y = 0f;
            if (dir.sqrMagnitude < 1e-6f)
                return;
            Quaternion want = Quaternion.LookRotation(dir, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, want, 1f - Mathf.Exp(-_turnSpeed * dt));
        }

        private void StartRoll(Vector3 dir) {
            _rollDir = dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_rollDir, Vector3.up);
            _rollStart = transform.position;
            Enter(State.Roll);
        }

        private void DropBow() {
            Transform weapon = _staffMode && _staff != null && _staff.Root != null ? _staff.Root
                : _crossbowMode && _crossbow != null && _crossbow.Root != null ? _crossbow.Root : _bow;
            if (weapon == null)
                return;
            _bowDropped = true;
            _droppedWeapon = weapon;
            _bowParent = weapon.parent;
            _bowLocalPos = weapon.localPosition;
            _bowLocalRot = weapon.localRotation;
            weapon.SetParent(null, true);
            var local = new Bounds();
            bool any = false;
            foreach (MeshFilter mf in weapon.GetComponentsInChildren<MeshFilter>()) {
                Bounds mb = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++) {
                    var c = new Vector3((i & 1) == 0 ? mb.min.x : mb.max.x, (i & 2) == 0 ? mb.min.y : mb.max.y,
                        (i & 4) == 0 ? mb.min.z : mb.max.z);
                    Vector3 p = weapon.InverseTransformPoint(mf.transform.TransformPoint(c));
                    if (!any) { local = new Bounds(p, Vector3.zero); any = true; }
                    else local.Encapsulate(p);
                }
            }
            var col = weapon.gameObject.AddComponent<BoxCollider>();
            col.center = local.center;
            col.size = Vector3.Max(local.size, Vector3.one * 0.05f);
            Physics.IgnoreCollision(col, _cc);
            var rb = weapon.gameObject.AddComponent<Rigidbody>();
            rb.mass = 0.4f;
            rb.linearVelocity = transform.right * -0.6f + Vector3.up * 0.8f;
            rb.angularVelocity = transform.forward * 4f;
        }

        private void RestoreBow() {
            Transform weapon = _droppedWeapon != null ? _droppedWeapon : _bow;
            if (!_bowDropped || weapon == null)
                return;
            _bowDropped = false;
            _droppedWeapon = null;
            Destroy(weapon.GetComponent<Rigidbody>());
            Destroy(weapon.GetComponent<BoxCollider>());
            weapon.SetParent(_bowParent, false);
            weapon.SetLocalPositionAndRotation(_bowLocalPos, _bowLocalRot);
        }

        private void StowWeapon(bool stowed) {
            if (_crossbow != null) _crossbow.Stow(stowed);   // the bow and the crossbow
            if (_staff != null) _staff.Stow(stowed);
        }

        private void Enter(State s) {
            if (_state == State.Dead && s != State.Dead)
                RestoreBow();
            if (_state == State.Emote && s != State.Emote) {
                _kneel = false;
                StowWeapon(false);   // back in hand (also before a death drops it)
                ArcherAudio.Stop(_emoteVoice, 0.15f);
            }
            if ((_state == State.Shoot || _state == State.Skill) && !_released)
                ArcherAudio.Stop(_windupVoice, 0.04f);   // broken off before the release
            _state = s;
            _stateTime = 0f;
            _animator.speed = 1f;
            switch (s) {
                case State.Move: _ungroundedTime = 0f; break;   // the Move branch picks Run / Idle next frame (no pop)
                case State.JumpPrep: Play("JumpStart", 0.08f, true); break;
                case State.Air:
                    _animator.SetFloat(JumpPhaseId, 0f);
                    Play("JumpAir", 0.1f, true);
                    break;
                case State.Land:
                    if (_hasLandForce) _animator.SetFloat(LandForceId, _landForce);
                    Play("JumpLand", 0.08f, true);
                    ArcherAudio.Play("land", transform.position, Mathf.Lerp(0.5f, 1f, _landForce), Mathf.Lerp(1.1f, 0.9f, _landForce));
                    break;
                case State.Shoot:
                    _released = false;
                    _shootQueued = false;
                    _aimTarget = _aimAssist ? PickAimTarget() : null;
                    Play("Shoot", 0.08f, true);
                    // the string is drawn once the arrow is on it; the staff gathers light; the crossbow is already loaded
                    _windupVoice = _staffMode ? ArcherAudio.Play("staff_charge", transform.position)
                        : _crossbowMode ? default : ArcherAudio.Play("bow_draw", transform.position, 1f, 1f, _nockShowTime);
                    break;
                case State.Roll: Play("DodgeRoll", 0.05f, true); ArcherAudio.Play("roll", transform.position); break;
                case State.Dash:
                    Play("Run", 0.04f, true);
                    _animator.speed = 1.9f;
                    ArcherAudio.Play("dash", transform.position);
                    break;
                case State.Hit: Play("HitReact", 0.05f, true); ArcherAudio.Play("hurt", transform.position); break;
                case State.Dead: Play("Death", 0.08f, true); ArcherAudio.Play("death", transform.position); break;
                case State.Skill:
                    _released = false;
                    _runeClip = _animator.HasState(0, Animator.StringToHash("STRune"));
                    Play(RuneTiming ? "Rune" : "Shoot", 0.08f, true);
                    _windupVoice = _skill == 1 ? ArcherAudio.Play("cast_start", transform.position) : default;
                    break;
                case State.Emote:
                    StowWeapon(true);
                    _emoteMoveHeld = true;
                    _ungroundedTime = 0f;
                    Play(_emoteState, 0.14f, true);
                    if (!_kneel) {
                        // EmoteDance -> emote_dance; a looped emote has a looped sound of the clip's length
                        string sound = "emote_" + (_emoteState.StartsWith("Emote") ? _emoteState.Substring(5) : _emoteState).ToLowerInvariant();
                        ArcherAudio.Stop(_emoteVoice, 0.1f);
                        _emoteVoice = _emoteLoop ? ArcherAudio.Loop(sound, 0.8f) : ArcherAudio.Play(sound, transform.position);
                    }
                    break;
            }
        }

        private void Play(string state, float fade, bool restart = false) {
            string prefix = _staffMode ? "ST" : _crossbowMode ? "CB" : null;
            if (prefix != null && _animator.HasState(0, Animator.StringToHash(prefix + state)))
                state = prefix + state;
            if (!restart && _anim == state)
                return;
            // a missing state would leave the animator blending toward the bind pose (broken arms): skip it
            if (!_animator.HasState(0, Animator.StringToHash(state)))
                return;
            _anim = state;
            _animator.CrossFadeInFixedTime(state, fade, 0, 0f);
        }

        private void FireArrow() {
            bool nocked = _nockedArrow != null && _nockedArrow.gameObject.activeSelf;
            if (_nockedArrow != null)
                _nockedArrow.gameObject.SetActive(false);
            ArcherArrow a = null;
            Vector3 pos;
            float speed = _arrowSpeed;
            bool orb = _staffMode && _staff != null;
            if (orb) {
                // a magic projectile out of the staff's crystal
                a = _staff.Fire(out pos);
                if (a == null)
                    return;
                speed = _orbSpeed;
            } else if (_crossbowMode && _crossbow != null) {
                // the loaded bolt itself becomes the projectile; the next one takes its time
                float reload = Mathf.Max(0.2f, _cbReload - _cbReleaseTime);
                _crossbow.ReloadWithin(reload);
                a = _crossbow.Fire(_arrowPrefab, out pos);
                if (a == null)
                    return;
                speed = _boltSpeed;
                _shootReadyAt = Time.time + reload;
            } else {
                if (_arrowPrefab == null)
                    return;
                pos = nocked ? _nockedArrow.position
                    : _arrowSpawn != null ? _arrowSpawn.position : transform.position + Vector3.up * 0.55f;
                pos.y = Mathf.Max(pos.y, transform.position.y + 0.45f);
            }
            float gravity = a != null ? a.Gravity : _arrowPrefab.Gravity;
            Vector3 velocity = transform.forward * speed;
            if (_aimTarget != null && !_aimTarget.Dead) {
                // lead a moving enemy a little and lift the aim by the arrow's drop over the flight
                Vector3 aim = _aimTarget.AimPoint;
                var targetBody = _aimTarget.GetComponent<CharacterController>();
                float t = Vector3.Distance(pos, aim) / speed;
                if (targetBody != null && targetBody.enabled) {
                    Vector3 lead = targetBody.velocity;
                    lead.y = 0f;
                    aim += Vector3.ClampMagnitude(lead, 3f) * t;
                    t = Vector3.Distance(pos, aim) / speed;
                }
                aim.y += 0.5f * gravity * t * t;
                Vector3 to = aim - pos;
                if (to.sqrMagnitude > 0.01f) velocity = to.normalized * speed;
            }
            if (a == null) a = Instantiate(_arrowPrefab, pos, Quaternion.LookRotation(velocity, Vector3.up));
            else a.transform.rotation = Quaternion.LookRotation(velocity, Vector3.up);
            if (orb) a.transform.position = pos - velocity.normalized * a.TipOffset;   // its head starts in the crystal
            int damage = 1;
            if (_arrowDamageByGrade != null && _arrowDamageByGrade.Length > 0)
                damage = _arrowDamageByGrade[Mathf.Clamp(_grades != null ? _grades.Grade : 3, 0, _arrowDamageByGrade.Length - 1)];
            if (!orb && _crossbowMode && _crossbow != null) damage *= Mathf.Max(1, _cbDamageFactor);
            a.Damage = damage;
            if (orb) {
                // the staff's plain shot is short: the orb dies where the ring on the ground runs
                Vector3 ahead = pos - transform.position;
                ahead.y = 0f;
                a.MaxRange = Mathf.Max(0.5f, _stRange - ahead.magnitude);
            }
            a.Launch(velocity, _cc);
            if (orb) {
                ArcherAudio.Play("staff_shot", pos);
            } else {
                bool bolt = _crossbowMode && _crossbow != null;
                a.Heavy = bolt;
                ArcherAudio.Play(bolt ? "crossbow_shot" : "bow_shot", pos);
                if (_grades != null && _grades.Grade >= 3) ArcherAudio.Play("rune_shot", pos, 0.7f);   // rune arrows
            }
            ArrowFired?.Invoke(a, pos);
        }

        /// Nearest living enemy, preferring the ones the archer already faces.
        private PackEnemy PickAimTarget() {
            PackEnemy best = null;
            float bestScore = float.MaxValue;
            var all = ArcherNet.Targets;   // in a guest's game the enemies are the host's, shown here (ArcherNetGame)
            float range = _staffMode ? Mathf.Min(_aimRange, _stRange + 0.4f) : _aimRange;   // the staff: only who the orb can reach
            for (int i = 0; i < all.Count; i++) {
                PackEnemy e = all[i];
                if (e == null || e.Dead) continue;
                Vector3 to = e.transform.position - transform.position;
                to.y = 0f;
                float d = to.magnitude;
                if (d > range) continue;
                float angle = d > 0.05f ? Vector3.Angle(transform.forward, to) : 0f;
                float score = d * (1f + angle / 60f);
                if (score < bestScore) { bestScore = score; best = e; }
            }
            return best;
        }

    }
}
