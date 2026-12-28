using System;
using EncoreOfShadows.Core;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    /// <summary>패링하면 주인이 바뀌어 쏜 적에게 되돌아가는 투사체입니다.</summary>
    [DisallowMultipleComponent]
    public sealed class DeflectableProjectile : MonoBehaviour, IPoolable
    {
        private const int MAX_OVERLAPS = 16;

        [Header("투사체")]
        [SerializeField, Range(1f, 40f)] private float _speed = 13f;
        [SerializeField, Range(0.05f, 1f)] private float _radius = 0.25f;
        [SerializeField, Range(0.5f, 10f)] private float _lifetime = 4f;
        [SerializeField, Range(1f, 200f)] private float _damage = 14f;
        [SerializeField] private LayerMask _hitMask = ~0;

        [Header("튕겨내기")]
        [Tooltip("패링 중인 대상에게는 이만큼 먼저 닿은 것으로 봅니다 (m)")]
        [SerializeField, Range(0f, 0.5f)] private float _parryReach = 0.15f;
        [SerializeField, Range(1f, 5f)] private float _deflectedDamageMultiplier = 2f;
        [SerializeField, Range(1f, 3f)] private float _deflectedSpeedMultiplier = 1.5f;

        private readonly Collider[] _overlaps = new Collider[MAX_OVERLAPS];
        private Action<DeflectableProjectile> _release;
        private ICombatActor _owner;
        private ICombatActor _shooter;
        private Vector3 _velocity;
        private float _currentDamage;
        private float _timeLeft;

        public event Action Launched;
        public event Action Deflected;

        public ICombatActor Owner => _owner;

        public void OnSpawn() => _timeLeft = 0f;

        public void OnDespawn()
        {
            _owner = null;
            _shooter = null;
            _velocity = Vector3.zero;
            _timeLeft = 0f;
        }

        public void Launch(ICombatActor shooter, Vector3 position, Vector3 direction, Action<DeflectableProjectile> release)
        {
            _owner = shooter;
            _shooter = shooter;
            _release = release;
            _currentDamage = _damage;
            _timeLeft = _lifetime;
            _velocity = direction.normalized * _speed;
            transform.SetPositionAndRotation(position, Quaternion.LookRotation(direction, Vector3.up));
            Launched?.Invoke();
        }

        private void FixedUpdate()
        {
            if (_owner == null)
            {
                return;
            }

            _timeLeft -= Time.fixedDeltaTime;
            transform.position += _velocity * Time.fixedDeltaTime;
            if (_timeLeft <= 0f || HitSomething())
            {
                _release(this);
            }
        }

        /// <summary>사라져야 하면 true입니다.</summary>
        private bool HitSomething()
        {
            // CharacterController의 물리 형태는 설정한 반지름보다 작아서, 같은 자리에 선 분신이 본체보다 한 틱 먼저 닿습니다.
            // 패링만 조금 더 멀리서 받아 주면 막아 선 본체가 늘 먼저 쳐 냅니다.
            if (TryStrike(FindOverlaps(_radius + _parryReach), 0, StrikeOrder.FIRST_OPEN, out bool absorbed))
            {
                return absorbed;
            }

            int count = FindOverlaps(_radius);
            return TryStrike(count, StrikeOrder.FIRST_OPEN, StrikeOrder.COUNT, out absorbed) ? absorbed : TouchesWall(count);
        }

        private int FindOverlaps(float radius) =>
            Physics.OverlapSphereNonAlloc(transform.position, radius, _overlaps, _hitMask, QueryTriggerInteraction.Collide);

        /// <summary>정해진 순서 구간의 대상 하나를 때립니다. 패링당하면 튕겨 나가고 absorbed는 false입니다.</summary>
        private bool TryStrike(int count, int firstOrder, int endOrder, out bool absorbed)
        {
            absorbed = false;
            for (int order = firstOrder; order < endOrder; order++)
            {
                for (int i = 0; i < count; i++)
                {
                    if (!DamageableRegistry.TryGet(_overlaps[i], out IDamageable target)
                        || !target.IsAlive
                        || target.Actor.Faction == _owner.Faction
                        || StrikeOrder.Of(target.Actor) != order)
                    {
                        continue;
                    }

                    var info = new DamageInfo(
                        _currentDamage, DamageKind.Projectile, _owner, transform.position, _velocity.normalized);
                    DamageOutcome outcome = target.ReceiveDamage(in info);
                    if (outcome == DamageOutcome.Ignored || outcome == DamageOutcome.Evaded)
                    {
                        continue;
                    }

                    absorbed = outcome != DamageOutcome.Parried;
                    if (!absorbed)
                    {
                        Deflect(target.Actor);
                    }

                    return true;
                }
            }

            return false;
        }

        private bool TouchesWall(int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (!_overlaps[i].isTrigger && !DamageableRegistry.TryGet(_overlaps[i], out _))
                {
                    return true;
                }
            }

            return false;
        }

        private void Deflect(ICombatActor newOwner)
        {
            // 쏜 적이 그사이 사라졌다면 온 길을 되돌아갑니다.
            bool shooterExists = _shooter is UnityEngine.Object shooter && shooter != null;
            Vector3 toShooter = shooterExists ? _shooter.Transform.position - transform.position : Vector3.zero;
            toShooter.y = 0f;
            Vector3 direction = toShooter.sqrMagnitude > 0.01f ? toShooter.normalized : -_velocity.normalized;
            _owner = newOwner;
            _velocity = direction * (_speed * _deflectedSpeedMultiplier);
            _currentDamage = _damage * _deflectedDamageMultiplier;
            _timeLeft = _lifetime;
            transform.rotation = Quaternion.LookRotation(direction, Vector3.up);
            Deflected?.Invoke();
        }
    }
}
