using System;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    public enum CombatFaction
    {
        EchoLegion,
        Enemy,
    }

    public enum DamageKind
    {
        Melee,
        Projectile,
        Ensemble,

        /// <summary>인과율 붕괴 역풍입니다. 방어, 패링, 무적을 모두 무시합니다.</summary>
        Paradox,
    }

    public enum DamageOutcome
    {
        Ignored,
        Evaded,
        Guarded,
        Parried,
        Damaged,
        Killed,
    }

    public interface ICombatActor
    {
        Transform Transform { get; }
        CombatFaction Faction { get; }
        bool IsEcho { get; }

        /// <summary>앙상블 연결선이 붙는 위치입니다.</summary>
        Vector3 TetherPoint { get; }
    }

    public interface IDamageable
    {
        ICombatActor Actor { get; }
        bool IsAlive { get; }
        Vector3 AimPoint { get; }
        DamageOutcome ReceiveDamage(in DamageInfo info);
    }

    /// <summary>적이 지금 누구를 위협하는지 알려 줍니다. 인과율 수호 판정에 씁니다.</summary>
    public interface IThreatSource
    {
        Vector3 ThreatPosition { get; }
        ICombatActor CurrentTarget { get; }
        bool IsThreatening { get; }
    }

    public interface IStaggerable
    {
        void Stagger(float seconds);
    }

    public readonly struct DamageInfo
    {
        public readonly float Amount;
        public readonly DamageKind Kind;
        public readonly ICombatActor Attacker;
        public readonly Vector3 Point;

        /// <summary>공격자에서 피격자로 향하는 방향입니다.</summary>
        public readonly Vector3 Direction;

        public DamageInfo(float amount, DamageKind kind, ICombatActor attacker, Vector3 point, Vector3 direction)
        {
            Amount = amount;
            Kind = kind;
            Attacker = attacker;
            Point = point;
            Direction = direction;
        }
    }

    public readonly struct HitReport
    {
        public readonly ICombatActor Attacker;
        public readonly IDamageable Target;
        public readonly Vector3 Point;
        public readonly DamageOutcome Outcome;
        public readonly int ComboStep;

        public HitReport(ICombatActor attacker, IDamageable target, Vector3 point, DamageOutcome outcome, int comboStep)
        {
            Attacker = attacker;
            Target = target;
            Point = point;
            Outcome = outcome;
            ComboStep = comboStep;
        }

        public bool DealtDamage => Outcome == DamageOutcome.Damaged || Outcome == DamageOutcome.Killed;
    }

    /// <summary>처치는 베기, 튕긴 투사체, 앙상블 등 여러 경로로 일어나므로 한곳에서 알립니다.</summary>
    public static class CombatEvents
    {
        /// <summary>피격자의 위협 상태가 지워지기 전에 호출됩니다.</summary>
        public static event Action<IDamageable, DamageInfo> Killed;

        public static void RaiseKilled(IDamageable victim, in DamageInfo info) => Killed?.Invoke(victim, info);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad() => Killed = null;
    }
}
