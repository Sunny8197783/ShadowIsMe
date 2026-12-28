using System.Collections.Generic;
using UnityEngine;

namespace EncoreOfShadows.Core
{
    /// <summary>
    /// Time.timeScale을 바꾸는 유일한 창구입니다. 역행 정지와 히트스톱이 겹쳐도
    /// 가장 느린 요청이 이기고, 모두 풀리면 반드시 <see cref="BaseScale"/>로 돌아옵니다.
    /// </summary>
    public static class TimeScaleService
    {
        private struct Request
        {
            public object Owner;
            public float Scale;
        }

        private static readonly List<Request> ActiveRequests = new List<Request>(4);
        private static float _baseScale = 1f;

        /// <summary>일시정지 메뉴나 슬로모션 옵션이 쓰는 기본 배속입니다.</summary>
        public static float BaseScale
        {
            get => _baseScale;
            set
            {
                _baseScale = Mathf.Max(0f, value);
                Apply();
            }
        }

        public static int ActiveRequestCount => ActiveRequests.Count;

        /// <summary>같은 owner가 다시 부르면 값만 갱신합니다.</summary>
        public static void SetRequest(object owner, float scale)
        {
            var request = new Request { Owner = owner, Scale = Mathf.Clamp01(scale) };
            int index = IndexOf(owner);
            if (index >= 0)
            {
                ActiveRequests[index] = request;
            }
            else
            {
                ActiveRequests.Add(request);
            }

            Apply();
        }

        public static void ClearRequest(object owner)
        {
            int index = IndexOf(owner);
            if (index < 0)
            {
                return;
            }

            ActiveRequests.RemoveAt(index);
            Apply();
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetOnLoad()
        {
            ActiveRequests.Clear();
            _baseScale = 1f;
            Time.timeScale = 1f;
        }

        private static int IndexOf(object owner)
        {
            for (int i = 0; i < ActiveRequests.Count; i++)
            {
                if (ReferenceEquals(ActiveRequests[i].Owner, owner))
                {
                    return i;
                }
            }

            return -1;
        }

        private static void Apply()
        {
            float scale = 1f;
            for (int i = 0; i < ActiveRequests.Count; i++)
            {
                scale = Mathf.Min(scale, ActiveRequests[i].Scale);
            }

            Time.timeScale = _baseScale * scale;
        }
    }
}
