using System;
using UnityEngine;
using UnityEngine.Pool;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.Core
{
    /// <summary>
    /// <see cref="ObjectPool{T}"/>에 prewarm과 <see cref="IPoolable"/> 호출을 붙인 얇은 래퍼입니다.
    /// </summary>
    public sealed class ComponentPool<T> : IDisposable where T : Component, IPoolable
    {
        private readonly T _prefab;
        private readonly Transform _root;
        private readonly ObjectPool<T> _pool;

        public ComponentPool(T prefab, Transform root, int prewarmCount, int maxSize = 64)
        {
            _prefab = prefab != null ? prefab : throw new ArgumentNullException(nameof(prefab));
            _root = root;
            _pool = new ObjectPool<T>(Create, OnGet, OnRelease, OnDestroyItem, true, Mathf.Max(1, prewarmCount), Mathf.Max(1, maxSize));
            Prewarm(prewarmCount);
        }

        public T Get() => _pool.Get();

        public void Release(T item) => _pool.Release(item);

        public void Dispose() => _pool.Dispose();

        private void Prewarm(int count)
        {
            if (count <= 0)
            {
                return;
            }

            var warmed = new T[count];
            for (int i = 0; i < count; i++)
            {
                warmed[i] = _pool.Get();
            }

            for (int i = 0; i < count; i++)
            {
                _pool.Release(warmed[i]);
            }
        }

        private T Create() => Object.Instantiate(_prefab, _root);

        private static void OnGet(T item)
        {
            item.gameObject.SetActive(true);
            item.OnSpawn();
        }

        private static void OnRelease(T item)
        {
            item.OnDespawn();
            item.gameObject.SetActive(false);
        }

        private static void OnDestroyItem(T item)
        {
            if (item != null)
            {
                Object.Destroy(item.gameObject);
            }
        }
    }
}
