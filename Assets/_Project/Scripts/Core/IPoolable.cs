namespace EncoreOfShadows.Core
{
    /// <summary>풀에서 꺼내고 되돌릴 때 이전 상태를 지우기 위한 계약입니다.</summary>
    public interface IPoolable
    {
        void OnSpawn();
        void OnDespawn();
    }
}
