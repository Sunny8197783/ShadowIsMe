using System;
using System.Collections.Generic;
using EncoreOfShadows.Combat;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Causality
{
    /// <summary>
    /// 본체와 분신의 운명을 묶는 규칙입니다.
    /// 분신이 쓰러지면 인과율이 무너져 본체가 역풍을 맞고(Paradox),
    /// 본체가 위험에 처한 분신을 지켜 내면 쿨타임과 앙상블 게이지로 보상합니다(Guardian).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CausalityHealthSystem : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private ShadowCombatController _player;
        [SerializeField] private CausalityHealth _playerHealth;
        [SerializeField] private TimeLoopManager _timeLoop;
        [SerializeField] private EnsembleSystem _ensemble;

        [Header("인과율 붕괴 (Paradox)")]
        [Tooltip("분신 하나가 쓰러질 때 본체가 받는 데미지. 본체 최대 체력에 대한 비율입니다")]
        [SerializeField, Range(0f, 1f)] private float _paradoxDamageRatio = 0.3f;
        [Tooltip("역풍으로 본체가 굳는 시간(초)")]
        [SerializeField, Range(0f, 2f)] private float _paradoxStunSeconds = 0.45f;
        [Tooltip("끄면 역풍만으로는 죽지 않고 체력 1을 남깁니다")]
        [SerializeField] private bool _paradoxCanKill;

        [Header("인과율 수호 (Guardian)")]
        [Tooltip("위협하는 적이나 패링 지점에서 이 거리 안의 분신을 위험하다고 봅니다")]
        [SerializeField, Range(0.5f, 10f)] private float _guardRadius = 3.5f;
        [SerializeField, Range(0f, 10f)] private float _rewindCooldownReduction = 1.5f;
        [SerializeField, Range(0f, 3f)] private float _dashCooldownReduction = 0.5f;
        [SerializeField, Range(0f, 100f)] private float _ensembleGaugeReward = 20f;
        [Tooltip("패링 직후 처치처럼 연달아 일어난 수호를 한 번으로 묶는 시간(초)")]
        [SerializeField, Range(0f, 2f)] private float _guardianInterval = 0.25f;

        private float _guardianReadyAt;

        /// <summary>인자는 무너진 분신이 있던 위치입니다.</summary>
        public event Action<Vector3> ParadoxTriggered;

        /// <summary>인자는 지켜 낸 분신입니다.</summary>
        public event Action<GhostPlayerReplayer> GuardianTriggered;

        private void Awake()
        {
            if (_player == null || _playerHealth == null || _timeLoop == null || _ensemble == null)
            {
                Debug.LogError($"{nameof(CausalityHealthSystem)}: 참조 네 개를 모두 연결해야 합니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (!HasReferences())
            {
                return;
            }

            _timeLoop.EchoSpawned += HandleEchoSpawned;
            _timeLoop.EchoEnded += HandleEchoEnded;
            _playerHealth.Parried += HandlePlayerParried;
            _playerHealth.Depleted += HandlePlayerDepleted;
            CombatEvents.Killed += HandleKilled;
            foreach (GhostPlayerReplayer echo in _timeLoop.ActiveEchoes)
            {
                HandleEchoSpawned(echo);
            }
        }

        private void OnDisable()
        {
            // 정적 이벤트이므로 다른 참조가 먼저 파괴됐더라도 반드시 해제합니다.
            CombatEvents.Killed -= HandleKilled;
            if (!HasReferences())
            {
                return;
            }

            _timeLoop.EchoSpawned -= HandleEchoSpawned;
            _timeLoop.EchoEnded -= HandleEchoEnded;
            _playerHealth.Parried -= HandlePlayerParried;
            _playerHealth.Depleted -= HandlePlayerDepleted;
            foreach (GhostPlayerReplayer echo in _timeLoop.ActiveEchoes)
            {
                if (echo != null)
                {
                    echo.Health.Depleted -= HandleEchoDepleted;
                }
            }
        }

        private bool HasReferences() =>
            _player != null && _playerHealth != null && _timeLoop != null && _ensemble != null;

        private void HandleEchoSpawned(GhostPlayerReplayer echo) => echo.Health.Depleted += HandleEchoDepleted;

        private void HandleEchoEnded(GhostPlayerReplayer echo, EchoEndReason reason) =>
            echo.Health.Depleted -= HandleEchoDepleted;

        private void HandleEchoDepleted(CausalityHealth health, DamageInfo info)
        {
            if (!(health.Actor is GhostPlayerReplayer echo))
            {
                return;
            }

            Vector3 position = echo.transform.position;
            _timeLoop.CollapseEcho(echo);
            _playerHealth.ReceiveParadox(_playerHealth.MaxHealth * _paradoxDamageRatio, _paradoxCanKill);
            _player.ApplyStun(_paradoxStunSeconds);
            ParadoxTriggered?.Invoke(position);
        }

        private void HandlePlayerDepleted(CausalityHealth health, DamageInfo info) => _player.Kill();

        private void HandlePlayerParried(DamageInfo info)
        {
            // 공격이 실제로 닿았으므로 위협 여부는 따로 묻지 않습니다. 투사체는 쏜 적이 멀리 있을 수 있습니다.
            var threat = info.Attacker as IThreatSource;
            TryReward(FindEchoTargetedBy(threat) ?? FindEchoNear(info.Point));
        }

        private void HandleKilled(IDamageable victim, DamageInfo info)
        {
            if (!ReferenceEquals(info.Attacker, _player) || !(victim is IThreatSource threat))
            {
                return;
            }

            GhostPlayerReplayer saved = FindEchoTargetedBy(threat);
            if (saved == null && threat.IsThreatening)
            {
                saved = FindEchoNear(threat.ThreatPosition);
            }

            TryReward(saved);
        }

        private void TryReward(GhostPlayerReplayer saved)
        {
            if (saved == null || Time.time < _guardianReadyAt)
            {
                return;
            }

            _guardianReadyAt = Time.time + _guardianInterval;
            _timeLoop.ReduceCooldown(_rewindCooldownReduction);
            _player.ReduceDashCooldown(_dashCooldownReduction);
            _ensemble.AddGauge(_ensembleGaugeReward);
            GuardianTriggered?.Invoke(saved);
        }

        private GhostPlayerReplayer FindEchoTargetedBy(IThreatSource threat)
        {
            if (threat == null)
            {
                return null;
            }

            IReadOnlyList<GhostPlayerReplayer> echoes = _timeLoop.ActiveEchoes;
            for (int i = 0; i < echoes.Count; i++)
            {
                if (ReferenceEquals(threat.CurrentTarget, echoes[i]))
                {
                    return echoes[i];
                }
            }

            return null;
        }

        private GhostPlayerReplayer FindEchoNear(Vector3 point)
        {
            IReadOnlyList<GhostPlayerReplayer> echoes = _timeLoop.ActiveEchoes;
            for (int i = 0; i < echoes.Count; i++)
            {
                if (IsWithinGuardRadius(echoes[i], point))
                {
                    return echoes[i];
                }
            }

            return null;
        }

        private bool IsWithinGuardRadius(GhostPlayerReplayer echo, Vector3 point)
        {
            Vector3 offset = echo.transform.position - point;
            offset.y = 0f;
            return offset.sqrMagnitude <= _guardRadius * _guardRadius;
        }
    }
}
