using System;
using System.Collections.Generic;
using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    public readonly struct EnsembleResult
    {
        /// <summary>본체와 분신 목록입니다. 재사용하는 버퍼이므로 콜백 안에서만 읽어야 합니다.</summary>
        public readonly IReadOnlyList<ICombatActor> Participants;
        public readonly Vector3 ImpactPoint;
        public readonly Vector3 GroundPoint;
        public readonly float Radius;
        public readonly float Damage;

        /// <summary>게이지를 모두 써서 강해진 앙상블입니다.</summary>
        public readonly bool IsFinale;

        public EnsembleResult(
            IReadOnlyList<ICombatActor> participants, Vector3 impactPoint, Vector3 groundPoint,
            float radius, float damage, bool isFinale)
        {
            Participants = participants;
            ImpactPoint = impactPoint;
            GroundPoint = groundPoint;
            Radius = radius;
            Damage = damage;
            IsFinale = isFinale;
        }
    }

    /// <summary>
    /// 본체와 분신이 같은 적을 짧은 시간 안에 함께 때렸는지 감지하고 합동 피니시를 터뜨립니다.
    /// 시간은 물리 시간으로 재므로 히트스톱이 판정 시간을 깎아 먹지 않습니다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class EnsembleSystem : MonoBehaviour
    {
        private struct Strike
        {
            public ICombatActor Attacker;
            public Vector3 Point;
            public float Time;
        }

        private sealed class TargetWindow
        {
            public readonly List<Strike> Strikes = new List<Strike>(8);
            public IDamageable Target;
            public bool Armed;
            public float FireAt;
            public float ReadyAt;
        }

        private const int MAX_OVERLAPS = 64;

        [Header("참조")]
        [SerializeField] private ShadowCombatController _player;
        [SerializeField] private AttackHitbox _playerHitbox;
        [SerializeField] private TimeLoopManager _timeLoop;

        [Header("동시 타격 판정")]
        [Tooltip("본체와 분신의 타격이 이 시간(초) 안에 겹치면 앙상블입니다")]
        [SerializeField, Range(0.05f, 1.5f)] private float _syncWindow = 0.4f;
        [Tooltip("조건이 맞은 뒤 늦게 때리는 분신을 더 기다리는 시간(초)")]
        [SerializeField, Range(0f, 0.4f)] private float _gatherSeconds = 0.08f;
        [SerializeField, Range(1, 4)] private int _minimumEchoes = 1;
        [Tooltip("같은 적에게 다시 터지기까지의 간격(초)")]
        [SerializeField, Range(0f, 5f)] private float _perTargetCooldown = 0.6f;

        [Header("합동 피니시")]
        [SerializeField, Range(1f, 500f)] private float _baseDamage = 45f;
        [Tooltip("분신이 한 명 늘 때마다 더해지는 데미지 비율")]
        [SerializeField, Range(0f, 2f)] private float _damagePerExtraEcho = 0.6f;
        [SerializeField, Range(1f, 15f)] private float _baseRadius = 4f;
        [SerializeField, Range(0f, 3f)] private float _radiusPerExtraEcho = 0.7f;
        [SerializeField] private LayerMask _targetMask = ~0;

        [Header("앙상블 게이지")]
        [SerializeField, Range(10f, 500f)] private float _gaugeMax = 100f;
        [SerializeField, Range(0f, 100f)] private float _gaugePerEnsemble = 15f;
        [Tooltip("게이지가 가득 찬 앙상블의 데미지 배율")]
        [SerializeField, Range(1f, 5f)] private float _finaleDamageMultiplier = 2f;
        [SerializeField, Range(1f, 3f)] private float _finaleRadiusMultiplier = 1.4f;

        private readonly List<TargetWindow> _windows = new List<TargetWindow>(16);
        private readonly Stack<TargetWindow> _freeWindows = new Stack<TargetWindow>(16);
        private readonly List<ICombatActor> _participants = new List<ICombatActor>(8);
        private readonly HashSet<IDamageable> _burstVictims = new HashSet<IDamageable>();
        private readonly Collider[] _overlaps = new Collider[MAX_OVERLAPS];

        public event Action<EnsembleResult> EnsembleTriggered;
        public event Action<float, float> GaugeChanged;

        public float Gauge { get; private set; }
        public float GaugeMax => _gaugeMax;

        private void Awake()
        {
            if (!HasReferences())
            {
                Debug.LogError($"{nameof(EnsembleSystem)}: 본체, 본체 히트박스, TimeLoopManager를 연결해야 합니다.", this);
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (!HasReferences())
            {
                return;
            }

            _playerHitbox.HitLanded += HandleHitLanded;
            _timeLoop.EchoSpawned += HandleEchoSpawned;
            _timeLoop.EchoEnded += HandleEchoEnded;
            _timeLoop.RewindStarted += HandleRewindStarted;
            foreach (GhostPlayerReplayer echo in _timeLoop.ActiveEchoes)
            {
                HandleEchoSpawned(echo);
            }
        }

        private void OnDisable()
        {
            if (!HasReferences())
            {
                return;
            }

            _playerHitbox.HitLanded -= HandleHitLanded;
            _timeLoop.EchoSpawned -= HandleEchoSpawned;
            _timeLoop.EchoEnded -= HandleEchoEnded;
            _timeLoop.RewindStarted -= HandleRewindStarted;
            foreach (GhostPlayerReplayer echo in _timeLoop.ActiveEchoes)
            {
                if (echo != null)
                {
                    echo.Hitbox.HitLanded -= HandleHitLanded;
                }
            }
        }

        private void FixedUpdate()
        {
            float now = Time.fixedTime;
            for (int i = _windows.Count - 1; i >= 0; i--)
            {
                TargetWindow window = _windows[i];
                if (window.Armed)
                {
                    if (now >= window.FireAt || HasEveryEchoStruck(window))
                    {
                        Fire(window, now);
                    }

                    continue;
                }

                RemoveStaleStrikes(window, now);
                if (window.Strikes.Count == 0 && now >= window.ReadyAt)
                {
                    window.Target = null;
                    _windows.RemoveAt(i);
                    _freeWindows.Push(window);
                }
            }
        }

        public void AddGauge(float amount)
        {
            Gauge = Mathf.Clamp(Gauge + amount, 0f, _gaugeMax);
            GaugeChanged?.Invoke(Gauge, _gaugeMax);
        }

        private bool HasReferences() => _player != null && _playerHitbox != null && _timeLoop != null;

        private void HandleEchoSpawned(GhostPlayerReplayer echo) => echo.Hitbox.HitLanded += HandleHitLanded;

        private void HandleEchoEnded(GhostPlayerReplayer echo, EchoEndReason reason) =>
            echo.Hitbox.HitLanded -= HandleHitLanded;

        /// <summary>
        /// 역행 중에는 게임 시간이 멈추므로 그대로 두면 역행 전의 타격이 역행 후의 타격과 짝지어집니다.
        /// 이미 성립한 앙상블은 지금 터뜨리고, 나머지 타격은 잊습니다.
        /// </summary>
        private void HandleRewindStarted(float duration)
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                TargetWindow window = _windows[i];
                if (window.Armed)
                {
                    Fire(window, Time.fixedTime);
                }
                else
                {
                    window.Strikes.Clear();
                }
            }
        }

        private void HandleHitLanded(HitReport report)
        {
            if (!report.DealtDamage)
            {
                return;
            }

            float now = Time.fixedTime;
            TargetWindow window = GetWindow(report.Target);
            if (now < window.ReadyAt)
            {
                return;
            }

            if (!window.Armed)
            {
                RemoveStaleStrikes(window, now);
            }

            RecordStrike(window, in report, now);
            if (!window.Armed && IsSynchronized(window))
            {
                window.Armed = true;
                window.FireAt = now + _gatherSeconds;
            }
        }

        private TargetWindow GetWindow(IDamageable target)
        {
            for (int i = 0; i < _windows.Count; i++)
            {
                if (ReferenceEquals(_windows[i].Target, target))
                {
                    return _windows[i];
                }
            }

            TargetWindow window = _freeWindows.Count > 0 ? _freeWindows.Pop() : new TargetWindow();
            window.Target = target;
            window.Armed = false;
            window.ReadyAt = 0f;
            window.Strikes.Clear();
            _windows.Add(window);
            return window;
        }

        private static void RecordStrike(TargetWindow window, in HitReport report, float now)
        {
            var strike = new Strike { Attacker = report.Attacker, Point = report.Point, Time = now };
            for (int i = 0; i < window.Strikes.Count; i++)
            {
                if (ReferenceEquals(window.Strikes[i].Attacker, report.Attacker))
                {
                    window.Strikes[i] = strike;
                    return;
                }
            }

            window.Strikes.Add(strike);
        }

        private void RemoveStaleStrikes(TargetWindow window, float now)
        {
            for (int i = window.Strikes.Count - 1; i >= 0; i--)
            {
                if (now - window.Strikes[i].Time > _syncWindow)
                {
                    window.Strikes.RemoveAt(i);
                }
            }
        }

        /// <summary>
        /// 더 기다릴 분신이 없는지 봅니다. 때린 뒤 재생이 끝난 분신도 Strikes에 남으므로 개수만 비교하면
        /// 아직 때리지 않은 분신을 놓칩니다.
        /// </summary>
        private bool HasEveryEchoStruck(TargetWindow window)
        {
            for (int e = 0; e < _timeLoop.ActiveEchoes.Count; e++)
            {
                GhostPlayerReplayer echo = _timeLoop.ActiveEchoes[e];
                bool struck = false;
                for (int i = 0; i < window.Strikes.Count && !struck; i++)
                {
                    struck = ReferenceEquals(window.Strikes[i].Attacker, echo);
                }

                if (!struck)
                {
                    return false;
                }
            }

            return true;
        }

        private bool IsSynchronized(TargetWindow window)
        {
            bool bodyStruck = false;
            int echoes = 0;
            for (int i = 0; i < window.Strikes.Count; i++)
            {
                if (window.Strikes[i].Attacker.IsEcho)
                {
                    echoes++;
                }
                else
                {
                    bodyStruck = true;
                }
            }

            return bodyStruck && echoes >= _minimumEchoes;
        }

        private void Fire(TargetWindow window, float now)
        {
            Vector3 impactPoint = Vector3.zero;
            _participants.Clear();
            for (int i = 0; i < window.Strikes.Count; i++)
            {
                _participants.Add(window.Strikes[i].Attacker);
                impactPoint += window.Strikes[i].Point;
            }

            impactPoint /= window.Strikes.Count;
            IDamageable target = window.Target;
            window.Strikes.Clear();
            window.Armed = false;
            window.ReadyAt = now + _perTargetCooldown;

            bool isFinale = Gauge >= _gaugeMax;
            int extraEchoes = Mathf.Max(0, _participants.Count - 2);
            float damage = _baseDamage * (1f + _damagePerExtraEcho * extraEchoes) * (isFinale ? _finaleDamageMultiplier : 1f);
            float radius = (_baseRadius + _radiusPerExtraEcho * extraEchoes) * (isFinale ? _finaleRadiusMultiplier : 1f);
            AddGauge(isFinale ? -_gaugeMax : _gaugePerEnsemble);

            var groundPoint = new Vector3(impactPoint.x, _player.transform.position.y, impactPoint.z);

            // 연출이 먼저 시작돼야 폭발로 적이 사라져도 연결선이 제자리에 그려집니다.
            EnsembleTriggered?.Invoke(new EnsembleResult(_participants, impactPoint, groundPoint, radius, damage, isFinale));
            Burst(target, impactPoint, radius, damage);
        }

        private void Burst(IDamageable mainTarget, Vector3 center, float radius, float damage)
        {
            _burstVictims.Clear();
            DealBurstDamage(mainTarget, center, damage);
            int count = Physics.OverlapSphereNonAlloc(center, radius, _overlaps, _targetMask, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (DamageableRegistry.TryGet(_overlaps[i], out IDamageable victim))
                {
                    DealBurstDamage(victim, center, damage);
                }
            }
        }

        private void DealBurstDamage(IDamageable victim, Vector3 center, float damage)
        {
            if (!victim.IsAlive || victim.Actor.Faction == _player.Faction || !_burstVictims.Add(victim))
            {
                return;
            }

            Vector3 direction = victim.AimPoint - center;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.001f ? direction.normalized : _player.transform.forward;
            victim.ReceiveDamage(new DamageInfo(damage, DamageKind.Ensemble, _player, victim.AimPoint, direction));
        }
    }
}
