using System;
using EncoreOfShadows.Core;
using EncoreOfShadows.Data;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    public enum CombatState
    {
        Locomotion,
        Attack,
        Dash,
        Guard,
        Stunned,
        Rewinding,
        Dead,
    }

    /// <summary>
    /// 현재 본체의 쿼터뷰 이동, 대시, 3단 콤보, 방어/패링입니다.
    /// 모든 상태는 FixedUpdate에서만 바뀌고, 틱이 끝나면 <see cref="FrameSnapshot"/> 하나로 요약됩니다.
    /// 히트박스, 체력, 녹화기는 그 요약만 봅니다.
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class ShadowCombatController : MonoBehaviour, ISnapshotSource, ICombatActor
    {
        private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        private static readonly int DashHash = Animator.StringToHash("Dash");
        private static readonly int GuardHash = Animator.StringToHash("Guard");
        private static readonly int StunHash = Animator.StringToHash("Stun");
        private static readonly int DeathHash = Animator.StringToHash("Death");

        [Header("참조")]
        [SerializeField] private ComboData _combo;
        [SerializeField] private Camera _viewCamera;
        [Tooltip("판정과 분리해 부드럽게 보간할 모델 루트")]
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private SnapshotAnimator _snapshotAnimator = new SnapshotAnimator();

        [Header("이동")]
        [SerializeField, Range(1f, 20f)] private float _moveSpeed = 7.5f;
        [SerializeField, Range(180f, 2160f)] private float _turnSpeed = 1260f;
        [SerializeField, Range(0f, 60f)] private float _gravity = 30f;

        [Header("대시")]
        [SerializeField, Range(1f, 12f)] private float _dashDistance = 4.8f;
        [SerializeField, Range(0.05f, 0.5f)] private float _dashDuration = 0.16f;
        [SerializeField, Range(0f, 3f)] private float _dashCooldown = 0.45f;
        [Tooltip("대시를 시작한 뒤 무적인 시간(초)")]
        [SerializeField, Range(0f, 0.5f)] private float _dashInvulnerability = 0.14f;

        [Header("콤보")]
        [Tooltip("베기가 끝난 뒤 다음 단계로 이어 갈 수 있는 여유 시간(초)")]
        [SerializeField, Range(0f, 1f)] private float _comboGraceSeconds = 0.35f;

        [Header("방어 / 패링")]
        [Tooltip("방어를 누른 직후 패링으로 인정하는 시간(초)")]
        [SerializeField, Range(0.02f, 0.5f)] private float _parryWindow = 0.16f;
        [Tooltip("이 시간 안에 다시 방어하면 패링 없이 방어만 됩니다(연타 방지)")]
        [SerializeField, Range(0f, 1f)] private float _parryRecastSeconds = 0.3f;
        [SerializeField, Range(0f, 1f)] private float _guardMoveMultiplier = 0.35f;

        private CharacterController _controller;
        private ICombatInput _input;
        private QuarterViewAim _aim;
        private FrameSnapshot _snapshot;
        private FixedPoseInterpolator _interpolator;

        private float _stateTime;
        private float _stateDuration;
        private float _dashReadyIn;
        private float _comboGraceLeft;
        private float _parryRecastLeft;
        private float _verticalSpeed;
        private float _planarSpeed;
        private int _comboStep;
        private int _nextComboStep;
        private int _animHash;
        private ushort _swingId;
        private bool _parryArmed;
        private Vector3 _dashDirection;

        public event Action Dashed;
        public event Action<int> SwingStarted;

        public CombatState State { get; private set; } = CombatState.Locomotion;
        public ref readonly FrameSnapshot Current => ref _snapshot;
        public ICombatInput Input => _input;
        public float DashCooldownRemaining => _dashReadyIn;
        public bool CanRewind => State != CombatState.Dead && State != CombatState.Stunned && State != CombatState.Rewinding;

        Transform ICombatActor.Transform => transform;
        public CombatFaction Faction => CombatFaction.EchoLegion;
        public bool IsEcho => false;
        public Vector3 TetherPoint => transform.position + _controller.center;

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _input ??= GetComponent<ICombatInput>();
            _snapshotAnimator.Initialize();
            if (_viewCamera == null)
            {
                _viewCamera = Camera.main;
            }

            if (_combo == null || _input == null)
            {
                Debug.LogError($"{nameof(ShadowCombatController)}: ComboData와 입력({nameof(ICombatInput)})이 필요합니다.", this);
                enabled = false;
                return;
            }

            _aim = new QuarterViewAim(_viewCamera, transform);
            _interpolator.Teleport(transform.position, transform.rotation);
            EnterLocomotion();
            WriteSnapshot();
        }

        private void FixedUpdate()
        {
            if (State == CombatState.Rewinding)
            {
                return;
            }

            float deltaTime = Time.fixedDeltaTime;
            _stateTime += deltaTime;
            _dashReadyIn = Mathf.Max(0f, _dashReadyIn - deltaTime);
            _comboGraceLeft = Mathf.Max(0f, _comboGraceLeft - deltaTime);
            _parryRecastLeft = Mathf.Max(0f, _parryRecastLeft - deltaTime);

            Vector3 planarVelocity = TickState(deltaTime);
            ApplyMotion(planarVelocity, deltaTime);
            WriteSnapshot();
            _interpolator.Push(transform.position, transform.rotation);
        }

        private void Update()
        {
            if (State != CombatState.Rewinding && _visualRoot != null)
            {
                _interpolator.Apply(_visualRoot);
            }

            _snapshotAnimator.Present(in _snapshot);
        }

        /// <summary>테스트, 컷신, AI가 조작을 넘겨받을 때 씁니다.</summary>
        public void SetInput(ICombatInput input) => _input = input;

        public void ReduceDashCooldown(float seconds) => _dashReadyIn = Mathf.Max(0f, _dashReadyIn - seconds);

        /// <summary>인과율 붕괴나 강한 공격으로 잠시 움직이지 못하게 합니다.</summary>
        public void ApplyStun(float seconds)
        {
            if (State == CombatState.Dead || State == CombatState.Rewinding || seconds <= 0f)
            {
                return;
            }

            // 이미 더 긴 경직 중이면 짧은 경직으로 덮어쓰지 않습니다.
            if (State == CombatState.Stunned && _stateDuration - _stateTime >= seconds)
            {
                return;
            }

            _comboGraceLeft = 0f;
            EnterState(CombatState.Stunned, StunHash, seconds);
            WriteSnapshot();
        }

        public void Kill()
        {
            EnterState(CombatState.Dead, DeathHash, 0f);
            WriteSnapshot();
        }

        public void BeginRewind()
        {
            _controller.enabled = false;
            EnterState(CombatState.Rewinding, _animHash, 0f);
            _snapshot.Flags = SnapshotFlags.Invulnerable;
        }

        /// <summary>역행 연출 중에 녹화된 자세를 거꾸로 훑어 보여 줍니다.</summary>
        public void ApplyRewindPose(in FrameSnapshot pose)
        {
            transform.SetPositionAndRotation(pose.Position, pose.Rotation);
            if (_visualRoot != null)
            {
                _visualRoot.SetPositionAndRotation(pose.Position, pose.Rotation);
            }

            _snapshot = pose;
            _snapshot.Flags = SnapshotFlags.Invulnerable;
        }

        public void EndRewind()
        {
            _controller.enabled = true;
            _verticalSpeed = 0f;
            _comboGraceLeft = 0f;
            _interpolator.Teleport(transform.position, transform.rotation);
            EnterLocomotion();
            WriteSnapshot();
        }

        private Vector3 TickState(float deltaTime)
        {
            switch (State)
            {
                case CombatState.Attack:
                    return TickAttack();
                case CombatState.Dash:
                    return TickDash();
                case CombatState.Guard:
                    return TickGuard(deltaTime);
                case CombatState.Stunned:
                    if (_stateTime >= _stateDuration)
                    {
                        EnterLocomotion();
                    }

                    return Vector3.zero;
                case CombatState.Dead:
                    return Vector3.zero;
                default:
                    return TickLocomotion(deltaTime);
            }
        }

        private Vector3 TickLocomotion(float deltaTime)
        {
            Vector3 moveDirection = ReadMoveDirection();
            if (TryStartDash(moveDirection) || TryStartGuard() || TryStartAttack(moveDirection))
            {
                return TickState(0f);
            }

            TurnTowards(moveDirection, _turnSpeed * deltaTime);
            return moveDirection * _moveSpeed;
        }

        private Vector3 TickAttack()
        {
            ComboStep step = _combo[_comboStep];
            Vector3 moveDirection = ReadMoveDirection();
            if (TryStartDash(moveDirection))
            {
                return TickDash();
            }

            if (_stateTime >= step.ActiveEnd && (TryStartGuard() || TryStartAttack(moveDirection)))
            {
                return TickState(0f);
            }

            if (_stateTime >= step.Duration)
            {
                EnterLocomotion();
                return Vector3.zero;
            }

            // 틱을 더한 값의 부동소수점 오차로 한 틱 더 움직이지 않도록 반 틱의 여유를 둡니다.
            return _stateTime < step.ActiveEnd - Time.fixedDeltaTime * 0.5f
                ? transform.forward * (step.LungeDistance / step.ActiveEnd)
                : Vector3.zero;
        }

        private Vector3 TickDash()
        {
            if (_stateTime < _dashDuration - Time.fixedDeltaTime * 0.5f)
            {
                return _dashDirection * (_dashDistance / _dashDuration);
            }

            EnterLocomotion();
            return ReadMoveDirection() * _moveSpeed;
        }

        private Vector3 TickGuard(float deltaTime)
        {
            Vector3 moveDirection = ReadMoveDirection();
            if (TryStartDash(moveDirection))
            {
                // 대시로 방어를 끊어도 패링 연타 방지는 똑같이 적용됩니다.
                _parryRecastLeft = _parryRecastSeconds;
                return TickDash();
            }

            // 짧게 눌러도 패링 판정 시간은 끝까지 보장합니다.
            if (!_input.GuardHeld && _stateTime >= _parryWindow)
            {
                _parryRecastLeft = _parryRecastSeconds;
                EnterLocomotion();
                return moveDirection * _moveSpeed;
            }

            TurnTowards(ReadAimDirection(moveDirection), _turnSpeed * deltaTime);
            return moveDirection * (_moveSpeed * _guardMoveMultiplier);
        }

        private bool TryStartDash(Vector3 moveDirection)
        {
            if (_dashReadyIn > 0f || !_input.TryConsume(CombatButton.Dash))
            {
                return false;
            }

            _dashDirection = moveDirection.sqrMagnitude > 0.01f ? moveDirection.normalized : transform.forward;
            transform.rotation = Quaternion.LookRotation(_dashDirection, Vector3.up);
            _dashReadyIn = _dashDuration + _dashCooldown;
            EnterState(CombatState.Dash, DashHash, _dashDuration);
            Dashed?.Invoke();
            return true;
        }

        private bool TryStartGuard()
        {
            // 대시나 경직이 끝날 때까지 누르고 있었다면 방어로 이어집니다. 다만 패링은 새로 눌러야 나갑니다.
            bool pressed = _input.TryConsume(CombatButton.Guard);
            bool held = State == CombatState.Locomotion && _input.GuardHeld;
            if (!pressed && !held)
            {
                return false;
            }

            _parryArmed = pressed && _parryRecastLeft <= 0f;
            FaceInstantly(ReadAimDirection(Vector3.zero));
            EnterState(CombatState.Guard, GuardHash, 0f);
            return true;
        }

        private bool TryStartAttack(Vector3 moveDirection)
        {
            if (!_input.TryConsume(CombatButton.Attack))
            {
                return false;
            }

            bool continuesCombo = State == CombatState.Attack || _comboGraceLeft > 0f;
            _comboStep = continuesCombo ? _nextComboStep : 0;
            _nextComboStep = (_comboStep + 1) % _combo.StepCount;
            _swingId++;
            FaceInstantly(ReadAimDirection(moveDirection));
            EnterState(CombatState.Attack, _combo.GetStateHash(_comboStep), _combo[_comboStep].Duration);
            _comboGraceLeft = _stateDuration + _comboGraceSeconds;
            SwingStarted?.Invoke(_comboStep);
            return true;
        }

        private void EnterLocomotion() => EnterState(CombatState.Locomotion, LocomotionHash, 0f);

        private void EnterState(CombatState state, int animationHash, float duration)
        {
            State = state;
            _animHash = animationHash;
            _stateTime = 0f;
            _stateDuration = duration;
        }

        private void ApplyMotion(Vector3 planarVelocity, float deltaTime)
        {
            _verticalSpeed = _controller.isGrounded ? -2f : _verticalSpeed - _gravity * deltaTime;
            _planarSpeed = planarVelocity.magnitude;
            _controller.Move((planarVelocity + Vector3.up * _verticalSpeed) * deltaTime);
        }

        private void WriteSnapshot()
        {
            _snapshot.Position = transform.position;
            _snapshot.Rotation = transform.rotation;
            _snapshot.AnimStateHash = _animHash;
            _snapshot.AnimStateTime = _stateTime;
            _snapshot.MoveSpeed = _planarSpeed;
            _snapshot.ComboStep = (byte)_comboStep;
            _snapshot.SwingId = _swingId;
            _snapshot.Flags = EvaluateFlags();
        }

        private SnapshotFlags EvaluateFlags()
        {
            switch (State)
            {
                case CombatState.Attack:
                    ComboStep step = _combo[_comboStep];
                    return _stateTime >= step.Startup && _stateTime < step.ActiveEnd
                        ? SnapshotFlags.HitboxActive
                        : SnapshotFlags.None;
                case CombatState.Dash:
                    return _stateTime < _dashInvulnerability
                        ? SnapshotFlags.Dashing | SnapshotFlags.Invulnerable
                        : SnapshotFlags.Dashing;
                case CombatState.Guard:
                    return _parryArmed && _stateTime < _parryWindow
                        ? SnapshotFlags.Guarding | SnapshotFlags.Parrying
                        : SnapshotFlags.Guarding;
                case CombatState.Rewinding:
                    return SnapshotFlags.Invulnerable;
                default:
                    return SnapshotFlags.None;
            }
        }

        private Vector3 ReadMoveDirection() => _aim.ToWorldMove(_input.Move);

        private Vector3 ReadAimDirection(Vector3 fallback) => _aim.GetAimDirection(_input, fallback);

        private void FaceInstantly(Vector3 direction) =>
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

        private void TurnTowards(Vector3 direction, float maxDegrees)
        {
            if (direction.sqrMagnitude < 0.0001f)
            {
                return;
            }

            transform.rotation = Quaternion.RotateTowards(
                transform.rotation, Quaternion.LookRotation(direction, Vector3.up), maxDegrees);
        }
    }
}
