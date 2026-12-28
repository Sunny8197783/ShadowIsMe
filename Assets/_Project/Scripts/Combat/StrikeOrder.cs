using EncoreOfShadows.TimeLoop;

namespace EncoreOfShadows.Combat
{
    /// <summary>
    /// 적의 공격 한 번이 여럿에게 동시에 닿았을 때 판정하는 순서입니다. 물리 겹침 결과의 순서는 정해져 있지 않으므로
    /// 그대로 쓰면 같은 조작에도 결과가 달라집니다.
    /// 패링이 옆의 분신을 지켜 내도록 패링 중인 쪽을 먼저, 분신이 쓰러지며 생긴 역풍이 본체의 방어를
    /// 풀어 버리기 전에 본체를 먼저 봅니다.
    /// </summary>
    internal static class StrikeOrder
    {
        /// <summary>패링 중인 본체, 패링 중인 분신, 본체, 분신 순입니다.</summary>
        public const int COUNT = 4;

        /// <summary>패링하지 않는 대상이 시작되는 순서입니다.</summary>
        public const int FIRST_OPEN = 2;

        public static int Of(ICombatActor actor)
        {
            bool isParrying = actor is ISnapshotSource source && source.Current.Has(SnapshotFlags.Parrying);
            return (isParrying ? 0 : FIRST_OPEN) + (actor.IsEcho ? 1 : 0);
        }
    }
}
