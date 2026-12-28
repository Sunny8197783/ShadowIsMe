using System;
using UnityEngine;

namespace EncoreOfShadows.Data
{
    /// <summary>베기 한 번의 수치입니다. 본체와 분신이 같은 에셋을 봅니다.</summary>
    [Serializable]
    public sealed class ComboStep
    {
        [Tooltip("애니메이터 상태 이름")]
        public string AnimationState = "Attack1";

        [Header("타이밍(초)")]
        [Range(0f, 0.5f)] public float Startup = 0.06f;
        [Range(0.04f, 0.5f)] public float Active = 0.1f;
        [Range(0f, 0.8f)] public float Recovery = 0.16f;

        [Header("판정")]
        [Range(1f, 200f)] public float Damage = 12f;
        [Range(0.5f, 6f)] public float Radius = 2.2f;
        [Range(30f, 360f)] public float ArcDegrees = 150f;
        [Range(0f, 3f)] public float ForwardOffset = 0.6f;

        [Header("이동")]
        [Range(0f, 4f)] public float LungeDistance = 0.8f;

        public float ActiveEnd => Startup + Active;
        public float Duration => Startup + Active + Recovery;
    }

    [CreateAssetMenu(fileName = "ComboData", menuName = "Encore of Shadows/Combo Data")]
    public sealed class ComboData : ScriptableObject
    {
        [SerializeField] private ComboStep[] _steps =
        {
            new ComboStep { AnimationState = "Attack1" },
            new ComboStep { AnimationState = "Attack2", Damage = 14f, LungeDistance = 0.9f },
            new ComboStep
            {
                AnimationState = "Attack3", Startup = 0.1f, Active = 0.12f, Recovery = 0.26f,
                Damage = 26f, Radius = 2.8f, ArcDegrees = 220f, LungeDistance = 1.4f,
            },
        };

        private int[] _stateHashes;

        public int StepCount => _steps.Length;

        public ComboStep this[int index] => _steps[Mathf.Clamp(index, 0, _steps.Length - 1)];

        public int GetStateHash(int index)
        {
            if (_stateHashes == null || _stateHashes.Length != _steps.Length)
            {
                CacheHashes();
            }

            return _stateHashes[Mathf.Clamp(index, 0, _stateHashes.Length - 1)];
        }

        private void OnEnable() => CacheHashes();

        private void OnValidate() => CacheHashes();

        private void CacheHashes()
        {
            _stateHashes = new int[_steps.Length];
            for (int i = 0; i < _steps.Length; i++)
            {
                _stateHashes[i] = Animator.StringToHash(_steps[i].AnimationState);
            }
        }
    }
}
