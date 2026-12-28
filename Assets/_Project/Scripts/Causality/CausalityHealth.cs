using System;
using EncoreOfShadows.Combat;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Causality
{
    /// <summary>
    /// 본체와 분신이 함께 쓰는 체력입니다. 방어, 패링, 무적은 스냅샷 플래그로 판단하므로
    /// 과거에 패링했던 분신은 재생 중에도 같은 틱에 패링합니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CausalityHealth : MonoBehaviour, IDamageable
    {
        [Header("체력")]
        [SerializeField, Range(1f, 1000f)] private float _maxHealth = 100f;
        [Tooltip("맞은 직후 다시 맞지 않는 시간(초)")]
        [SerializeField, Range(0f, 2f)] private float _postHitInvulnerability = 0.35f;
        [SerializeField, Range(0f, 2f)] private float _aimHeight = 1f;

        [Header("방어 / 패링")]
        [Tooltip("방어 중 실제로 들어오는 데미지 비율")]
        [SerializeField, Range(0f, 1f)] private float _guardDamageMultiplier = 0.2f;
        [Tooltip("정면에서 이 각도 안의 공격만 막습니다")]
        [SerializeField, Range(30f, 360f)] private float _guardArcDegrees = 200f;
        [Tooltip("근접 공격을 패링당한 적이 비틀거리는 시간(초)")]
        [SerializeField, Range(0f, 3f)] private float _parryStaggerSeconds = 0.9f;

        private ISnapshotSource _source;
        private Collider[] _colliders;
        private float _invulnerableUntil;

        public event Action<float, float> HealthChanged;
        public event Action<DamageInfo> Damaged;
        public event Action<DamageInfo> Parried;
        public event Action<CausalityHealth, DamageInfo> Depleted;

        public ICombatActor Actor { get; private set; }
        public float CurrentHealth { get; private set; }
        public float MaxHealth => _maxHealth;
        public bool IsAlive => CurrentHealth > 0f;
        public Vector3 AimPoint => transform.position + Vector3.up * _aimHeight;

        private void Awake()
        {
            _source = GetComponent<ISnapshotSource>();
            Actor = GetComponent<ICombatActor>();
            _colliders = GetComponentsInChildren<Collider>(true);
            CurrentHealth = _maxHealth;
            if (_source == null || Actor == null || _colliders.Length == 0)
            {
                Debug.LogError($"{nameof(CausalityHealth)}: 스냅샷 소스, 전투 주체, 콜라이더가 필요합니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (Actor != null)
            {
                DamageableRegistry.Register(this, _colliders);
            }
        }

        private void OnDisable() => DamageableRegistry.Unregister(this, _colliders);

        public void Restore()
        {
            CurrentHealth = _maxHealth;
            _invulnerableUntil = 0f;
            HealthChanged?.Invoke(CurrentHealth, _maxHealth);
        }

        public DamageOutcome ReceiveDamage(in DamageInfo info)
        {
            if (!IsAlive || info.Amount <= 0f || (info.Attacker != null && info.Attacker.Faction == Actor.Faction))
            {
                return DamageOutcome.Ignored;
            }

            ref readonly FrameSnapshot snapshot = ref _source.Current;
            if (snapshot.Has(SnapshotFlags.Invulnerable))
            {
                return DamageOutcome.Evaded;
            }

            bool facesAttack = IsFacing(in snapshot, info.Direction);
            if (facesAttack && snapshot.Has(SnapshotFlags.Parrying))
            {
                // 공격자의 위협 상태를 읽을 수 있도록 비틀거리게 하기 전에 알립니다.
                Parried?.Invoke(info);
                if (info.Kind == DamageKind.Melee && info.Attacker is IStaggerable staggerable)
                {
                    staggerable.Stagger(_parryStaggerSeconds);
                }

                return DamageOutcome.Parried;
            }

            // 피격 직후의 무적보다 패링을 먼저 봐야, 맞은 직후에 성공한 패링이 사라지지 않습니다.
            if (Time.time < _invulnerableUntil)
            {
                return DamageOutcome.Evaded;
            }

            bool guarded = facesAttack && snapshot.Has(SnapshotFlags.Guarding);
            float amount = guarded ? info.Amount * _guardDamageMultiplier : info.Amount;
            _invulnerableUntil = Time.time + _postHitInvulnerability;
            return Apply(amount, in info, guarded ? DamageOutcome.Guarded : DamageOutcome.Damaged);
        }

        /// <summary>인과율 역풍입니다. 방어와 무적을 무시합니다.</summary>
        public DamageOutcome ReceiveParadox(float amount, bool canKill)
        {
            if (!IsAlive)
            {
                return DamageOutcome.Ignored;
            }

            float applied = canKill ? amount : Mathf.Min(amount, CurrentHealth - 1f);
            var info = new DamageInfo(applied, DamageKind.Paradox, null, AimPoint, Vector3.down);
            return applied <= 0f ? DamageOutcome.Ignored : Apply(applied, in info, DamageOutcome.Damaged);
        }

        private DamageOutcome Apply(float amount, in DamageInfo info, DamageOutcome outcome)
        {
            CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
            HealthChanged?.Invoke(CurrentHealth, _maxHealth);
            Damaged?.Invoke(info);
            if (IsAlive)
            {
                return outcome;
            }

            CombatEvents.RaiseKilled(this, in info);
            Depleted?.Invoke(this, info);
            return DamageOutcome.Killed;
        }

        private bool IsFacing(in FrameSnapshot snapshot, Vector3 attackDirection)
        {
            attackDirection.y = 0f;
            if (attackDirection.sqrMagnitude < 0.0001f)
            {
                return true;
            }

            return Vector3.Angle(snapshot.Rotation * Vector3.forward, -attackDirection) <= _guardArcDegrees * 0.5f;
        }
    }
}
