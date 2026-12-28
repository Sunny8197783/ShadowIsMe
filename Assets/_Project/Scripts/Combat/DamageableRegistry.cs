using System.Collections.Generic;
using UnityEngine;

namespace EncoreOfShadows.Combat
{
    /// <summary>
    /// 콜라이더에서 피격 대상을 바로 찾습니다. 전투 루프에서 GetComponent와 오브젝트 검색을 없애고,
    /// 적이 가장 가까운 표적(본체 또는 미끼 분신)을 고를 때도 씁니다.
    /// </summary>
    public static class DamageableRegistry
    {
        private static readonly Dictionary<Collider, IDamageable> ByCollider = new Dictionary<Collider, IDamageable>(64);
        private static readonly List<IDamageable> Active = new List<IDamageable>(32);

        public static IReadOnlyList<IDamageable> All => Active;

        public static void Register(IDamageable damageable, Collider[] colliders)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                ByCollider[colliders[i]] = damageable;
            }

            if (!Active.Contains(damageable))
            {
                Active.Add(damageable);
            }
        }

        public static void Unregister(IDamageable damageable, Collider[] colliders)
        {
            for (int i = 0; i < colliders.Length; i++)
            {
                ByCollider.Remove(colliders[i]);
            }

            Active.Remove(damageable);
        }

        public static bool TryGet(Collider collider, out IDamageable damageable) =>
            ByCollider.TryGetValue(collider, out damageable);

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad()
        {
            ByCollider.Clear();
            Active.Clear();
        }
    }
}
