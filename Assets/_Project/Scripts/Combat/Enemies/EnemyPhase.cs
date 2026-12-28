namespace EncoreOfShadows.Combat
{
    /// <summary>적의 행동 단계입니다. 규칙은 SparringEnemy가 정하고 연출은 이 값만 따라갑니다.</summary>
    public enum EnemyPhase
    {
        Chase,
        Windup,
        Recover,
        Staggered,
        Dead,
    }
}
