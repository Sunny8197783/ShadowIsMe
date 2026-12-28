using System;
using System.Collections.Generic;
using EncoreOfShadows.Data;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    /// <summary>
    /// 스냅샷에서 히트박스가 켜진 틱마다 부채꼴 판정을 합니다.
    /// 본체에도 분신에도 같은 컴포넌트가 붙으므로 과거의 베기가 같은 틱, 같은 범위로 재현됩니다.
    /// </summary>
    [DefaultExecutionOrder(50)]
    [DisallowMultipleComponent]
    public sealed class AttackHitbox : MonoBehaviour
    {
        private const int MAX_OVERLAPS = 32;

        [Header("판정")]
        [SerializeField] private ComboData _combo;
        [SerializeField] private LayerMask _targetMask = ~0;
        [Tooltip("분신은 본체보다 약하게 때리도록 낮춥니다")]
        [SerializeField, Range(0f, 3f)] private float _damageMultiplier = 1f;
        [Tooltip("판정 중심의 높이(m)")]
        [SerializeField, Range(0f, 2f)] private float _heightOffset = 1f;

        private readonly Collider[] _overlaps = new Collider[MAX_OVERLAPS];
        private readonly HashSet<IDamageable> _alreadyHit = new HashSet<IDamageable>();
        private ISnapshotSource _source;
        private ICombatActor _actor;
        private ushort _activeSwing;
        private bool _hasActiveSwing;

        public event Action<HitReport> HitLanded;

        private void Awake()
        {
            _source = GetComponent<ISnapshotSource>();
            _actor = GetComponent<ICombatActor>();
            if (_source == null || _actor == null || _combo == null)
            {
                Debug.LogError($"{nameof(AttackHitbox)}: 스냅샷 소스, 전투 주체, ComboData가 모두 필요합니다.", this);
                enabled = false;
            }
        }

        private void FixedUpdate()
        {
            ref readonly FrameSnapshot snapshot = ref _source.Current;
            if (!snapshot.Has(SnapshotFlags.HitboxActive))
            {
                return;
            }

            if (!_hasActiveSwing || snapshot.SwingId != _activeSwing)
            {
                _hasActiveSwing = true;
                _activeSwing = snapshot.SwingId;
                _alreadyHit.Clear();
            }

            Sweep(in snapshot);
        }

        /// <summary>루프가 처음으로 돌아갈 때 이전 재생의 타격 기록을 지웁니다.</summary>
        public void ResetSwing()
        {
            _hasActiveSwing = false;
            _alreadyHit.Clear();
        }

        private void Sweep(in FrameSnapshot snapshot)
        {
            ComboStep step = _combo[snapshot.ComboStep];
            Vector3 forward = snapshot.Rotation * Vector3.forward;
            Vector3 origin = snapshot.Position + Vector3.up * _heightOffset;
            Vector3 center = origin + forward * step.ForwardOffset;
            int count = Physics.OverlapSphereNonAlloc(
                center, step.Radius, _overlaps, _targetMask, QueryTriggerInteraction.Collide);

            for (int i = 0; i < count; i++)
            {
                if (!DamageableRegistry.TryGet(_overlaps[i], out IDamageable target)
                    || !target.IsAlive
                    || target.Actor.Faction == _actor.Faction
                    || _alreadyHit.Contains(target))
                {
                    continue;
                }

                Vector3 toTarget = target.AimPoint - origin;
                toTarget.y = 0f;
                if (toTarget.sqrMagnitude > 0.01f && Vector3.Angle(forward, toTarget) > step.ArcDegrees * 0.5f)
                {
                    continue;
                }

                _alreadyHit.Add(target);
                Strike(target, step, snapshot.ComboStep, origin, toTarget.sqrMagnitude > 0.01f ? toTarget.normalized : forward);
            }
        }

        private void Strike(IDamageable target, ComboStep step, int comboStep, Vector3 origin, Vector3 direction)
        {
            Vector3 aimPoint = target.AimPoint;
            Vector3 point = Vector3.MoveTowards(aimPoint, origin, 0.4f);
            var info = new DamageInfo(step.Damage * _damageMultiplier, DamageKind.Melee, _actor, point, direction);
            DamageOutcome outcome = target.ReceiveDamage(in info);
            if (outcome != DamageOutcome.Ignored)
            {
                HitLanded?.Invoke(new HitReport(_actor, target, point, outcome, comboStep));
            }
        }
    }
}
