using System;
using System.Collections.Generic;
using EncoreOfShadows.Core;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    /// <summary>
    /// 협공, 패링, 인과율 규칙을 확인하기 위한 연습용 적입니다.
    /// 가까운 본체나 분신을 쫓아가 예고 동작 뒤에 때리고, 멀면 튕겨낼 수 있는 탄을 쏩니다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(CharacterController))]
    public sealed class SparringEnemy : MonoBehaviour, IDamageable, ICombatActor, IThreatSource, IStaggerable
    {
        [Header("체력")]
        [SerializeField, Range(1f, 5000f)] private float _maxHealth = 400f;
        [Tooltip("0이면 다시 살아나지 않습니다")]
        [SerializeField, Range(0f, 20f)] private float _respawnSeconds = 3f;

        [Header("표적")]
        [SerializeField, Range(1f, 50f)] private float _detectionRange = 25f;
        [Tooltip("분신을 실제보다 가깝게 느끼는 정도. 높을수록 분신이 좋은 미끼가 됩니다")]
        [SerializeField, Range(0f, 0.9f)] private float _echoAggroBias = 0.35f;
        [SerializeField, Range(0.1f, 3f)] private float _retargetInterval = 0.5f;

        [Header("근접 공격")]
        [SerializeField, Range(0f, 10f)] private float _moveSpeed = 3f;
        [SerializeField, Range(0.5f, 6f)] private float _meleeRange = 2.2f;
        [SerializeField, Range(0.5f, 6f)] private float _strikeRadius = 1.7f;
        [SerializeField, Range(1f, 200f)] private float _meleeDamage = 20f;
        [Tooltip("공격 예고 시간(초)")]
        [SerializeField, Range(0.1f, 2f)] private float _windupSeconds = 0.6f;
        [SerializeField, Range(0.1f, 3f)] private float _recoverSeconds = 0.8f;

        [Header("원거리 공격 (프리팹이 없으면 쓰지 않음)")]
        [SerializeField] private DeflectableProjectile _projectilePrefab;
        [SerializeField, Range(3f, 30f)] private float _rangedRange = 9f;
        [SerializeField, Range(0f, 10f)] private float _rangedCooldown = 2.5f;

        private readonly Collider[] _overlaps = new Collider[16];
        private readonly HashSet<IDamageable> _struck = new HashSet<IDamageable>();
        private ComponentPool<DeflectableProjectile> _projectiles;
        private Action<DeflectableProjectile> _releaseProjectile;
        private CharacterController _controller;
        private Collider[] _colliders;
        private IDamageable _target;
        private EnemyPhase _phase;
        private float _phaseLeft;
        private float _retargetLeft;
        private float _rangedReadyIn;

        public event Action<float, float> HealthChanged;

        /// <summary>인자는 새 단계와 그 단계가 이어지는 시간(초)입니다. 연출은 이 이벤트만 듣습니다.</summary>
        public event Action<EnemyPhase, float> PhaseChanged;

        /// <summary>지금 준비하거나 방금 쓴 공격이 원거리인지 여부입니다.</summary>
        public bool AttackIsRanged { get; private set; }
        public float MoveSpeed { get; private set; }

        public float CurrentHealth { get; private set; }
        public ICombatActor Actor => this;
        public bool IsAlive => CurrentHealth > 0f;
        public Vector3 AimPoint => transform.position + _controller.center;
        public Transform Transform => transform;
        public CombatFaction Faction => CombatFaction.Enemy;
        public bool IsEcho => false;
        public Vector3 TetherPoint => AimPoint;
        public Vector3 ThreatPosition => transform.position;
        public ICombatActor CurrentTarget => _target?.Actor;
        public bool IsThreatening => _phase == EnemyPhase.Windup;
        public float StrikeRadius => _strikeRadius;
        public Vector3 StrikeCenter => AimPoint + transform.forward * (_strikeRadius * 0.75f);

        private void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _colliders = GetComponentsInChildren<Collider>(true);
            CurrentHealth = _maxHealth;
            if (_projectilePrefab != null)
            {
                _projectiles = new ComponentPool<DeflectableProjectile>(_projectilePrefab, null, 4);
                _releaseProjectile = _projectiles.Release;
            }
        }

        private void OnEnable()
        {
            DamageableRegistry.Register(this, _colliders);
            EnterPhase(EnemyPhase.Chase, 0f);
        }

        private void OnDisable() => DamageableRegistry.Unregister(this, _colliders);

        private void OnDestroy() => _projectiles?.Dispose();

        private void FixedUpdate()
        {
            float deltaTime = Time.fixedDeltaTime;
            _phaseLeft -= deltaTime;
            _rangedReadyIn -= deltaTime;
            MoveSpeed = 0f;
            switch (_phase)
            {
                case EnemyPhase.Chase:
                    TickChase(deltaTime);
                    break;
                case EnemyPhase.Windup:
                    if (_phaseLeft <= 0f)
                    {
                        ReleaseAttack();
                    }

                    break;
                case EnemyPhase.Recover:
                case EnemyPhase.Staggered:
                    if (_phaseLeft <= 0f)
                    {
                        EnterPhase(EnemyPhase.Chase, 0f);
                    }

                    break;
                case EnemyPhase.Dead:
                    if (_respawnSeconds > 0f && _phaseLeft <= 0f)
                    {
                        Revive();
                    }

                    break;
            }
        }

        public DamageOutcome ReceiveDamage(in DamageInfo info)
        {
            if (!IsAlive || info.Amount <= 0f)
            {
                return DamageOutcome.Ignored;
            }

            CurrentHealth = Mathf.Max(0f, CurrentHealth - info.Amount);
            HealthChanged?.Invoke(CurrentHealth, _maxHealth);
            if (IsAlive)
            {
                if (info.Kind == DamageKind.Ensemble)
                {
                    Stagger(_recoverSeconds);
                }

                return DamageOutcome.Damaged;
            }

            // 위협 상태를 지우기 전에 알려야 인과율 수호를 판정할 수 있습니다.
            CombatEvents.RaiseKilled(this, in info);
            _target = null;
            EnterPhase(EnemyPhase.Dead, _respawnSeconds);
            return DamageOutcome.Killed;
        }

        public void Stagger(float seconds)
        {
            if (IsAlive)
            {
                EnterPhase(EnemyPhase.Staggered, seconds);
            }
        }

        public void Revive()
        {
            CurrentHealth = _maxHealth;
            HealthChanged?.Invoke(CurrentHealth, _maxHealth);
            EnterPhase(EnemyPhase.Chase, 0f);
        }

        private void TickChase(float deltaTime)
        {
            _retargetLeft -= deltaTime;
            if (_retargetLeft <= 0f || !IsTargetValid())
            {
                _retargetLeft = _retargetInterval;
                _target = FindTarget();
            }

            if (_target == null)
            {
                return;
            }

            Vector3 toTarget = _target.AimPoint - transform.position;
            toTarget.y = 0f;
            float distance = toTarget.magnitude;
            Vector3 direction = distance > 0.01f ? toTarget / distance : transform.forward;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);

            bool inMelee = distance <= _meleeRange;
            bool canShoot = !inMelee && _projectiles != null && distance <= _rangedRange && _rangedReadyIn <= 0f;
            if (inMelee || canShoot)
            {
                AttackIsRanged = canShoot;
                EnterPhase(EnemyPhase.Windup, _windupSeconds);
                return;
            }

            if (_moveSpeed > 0f)
            {
                MoveSpeed = _moveSpeed;
                _controller.Move((direction * _moveSpeed + Vector3.down * 2f) * deltaTime);
            }
        }

        private void ReleaseAttack()
        {
            if (AttackIsRanged)
            {
                _rangedReadyIn = _rangedCooldown;
                Vector3 muzzle = AimPoint + transform.forward * (_controller.radius + 0.4f);
                _projectiles.Get().Launch(this, muzzle, transform.forward, _releaseProjectile);
            }
            else
            {
                StrikeMelee();
            }

            // 패링당해 이미 비틀거리는 중이라면 그 상태를 지킵니다.
            if (_phase == EnemyPhase.Windup)
            {
                EnterPhase(EnemyPhase.Recover, _recoverSeconds);
            }
        }

        private void StrikeMelee()
        {
            _struck.Clear();
            int count = Physics.OverlapSphereNonAlloc(
                StrikeCenter, _strikeRadius, _overlaps, ~0, QueryTriggerInteraction.Collide);

            for (int order = 0; order < StrikeOrder.COUNT; order++)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!DamageableRegistry.TryGet(_overlaps[i], out IDamageable victim)
                        || victim.Actor.Faction == Faction
                        || StrikeOrder.Of(victim.Actor) != order
                        || !_struck.Add(victim))
                    {
                        continue;
                    }

                    Vector3 direction = victim.AimPoint - AimPoint;
                    direction.y = 0f;
                    direction = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
                    victim.ReceiveDamage(new DamageInfo(_meleeDamage, DamageKind.Melee, this, victim.AimPoint, direction));
                    if (_phase != EnemyPhase.Windup)
                    {
                        return;
                    }
                }
            }
        }

        private bool IsTargetValid() => _target != null && _target.IsAlive && IsActiveTarget(_target);

        private IDamageable FindTarget()
        {
            IReadOnlyList<IDamageable> candidates = DamageableRegistry.All;
            IDamageable best = null;
            float bestScore = _detectionRange;
            for (int i = 0; i < candidates.Count; i++)
            {
                IDamageable candidate = candidates[i];
                if (!candidate.IsAlive || candidate.Actor.Faction == Faction)
                {
                    continue;
                }

                float distance = Vector3.Distance(candidate.AimPoint, transform.position);
                float score = candidate.Actor.IsEcho ? distance * (1f - _echoAggroBias) : distance;
                if (distance <= _detectionRange && score < bestScore)
                {
                    best = candidate;
                    bestScore = score;
                }
            }

            return best;
        }

        /// <summary>풀로 돌아간 분신은 등록부에서 빠지므로 표적에서도 놓아줍니다.</summary>
        private static bool IsActiveTarget(IDamageable target) => target.Actor.Transform.gameObject.activeInHierarchy;

        private void EnterPhase(EnemyPhase phase, float seconds)
        {
            _phase = phase;
            _phaseLeft = seconds;
            _controller.enabled = phase != EnemyPhase.Dead;
            PhaseChanged?.Invoke(phase, seconds);
        }
    }
}
