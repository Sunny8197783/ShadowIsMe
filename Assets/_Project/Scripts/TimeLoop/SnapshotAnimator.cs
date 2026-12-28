using System;
using UnityEngine;

namespace EncoreOfShadows.TimeLoop
{
    /// <summary>
    /// 스냅샷의 상태 해시와 경과 시간을 Animator에 옮깁니다. 본체와 분신이 같이 씁니다.
    /// Animator가 없거나 해당 상태가 없으면 조용히 건너뜁니다.
    /// </summary>
    [Serializable]
    public sealed class SnapshotAnimator
    {
        private static readonly int MoveSpeedParameter = Animator.StringToHash("MoveSpeed");

        [SerializeField] private Animator _animator;
        [Tooltip("상태가 바뀔 때 섞는 시간(초)")]
        [SerializeField, Range(0f, 0.3f)] private float _crossFadeSeconds = 0.05f;

        private int _currentHash;
        private ushort _currentSwing;
        private bool _hasMoveSpeed;
        private bool _ready;

        public void Initialize()
        {
            _ready = _animator != null && _animator.runtimeAnimatorController != null;
            _hasMoveSpeed = false;
            if (!_ready)
            {
                return;
            }

            // 위치는 스냅샷이 정하므로 루트 모션이 덧붙지 않게 합니다.
            _animator.applyRootMotion = false;
            foreach (AnimatorControllerParameter parameter in _animator.parameters)
            {
                _hasMoveSpeed |= parameter.nameHash == MoveSpeedParameter;
            }
        }

        /// <summary>다음 Present에서 상태를 처음부터 다시 맞추게 합니다.</summary>
        public void ResetState() => _currentHash = 0;

        public void Present(in FrameSnapshot snapshot)
        {
            if (!_ready || !_animator.isActiveAndEnabled)
            {
                return;
            }

            if (_hasMoveSpeed)
            {
                _animator.SetFloat(MoveSpeedParameter, snapshot.MoveSpeed);
            }

            // 같은 베기를 연달아 해도 SwingId가 달라지므로 다시 재생됩니다.
            if (snapshot.AnimStateHash == _currentHash && snapshot.SwingId == _currentSwing)
            {
                return;
            }

            _currentHash = snapshot.AnimStateHash;
            _currentSwing = snapshot.SwingId;
            if (_animator.HasState(0, _currentHash))
            {
                _animator.CrossFadeInFixedTime(_currentHash, _crossFadeSeconds, 0, snapshot.AnimStateTime);
            }
        }
    }
}
