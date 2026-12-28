using UnityEngine;

namespace EncoreOfShadows.Core
{
    /// <summary>
    /// 판정은 FixedUpdate 위치 그대로 두고, 보이는 모델만 두 틱 사이를 보간합니다.
    /// 50Hz 시뮬레이션을 144Hz 화면에서도 떨림 없이 보여 주기 위한 구조체입니다.
    /// </summary>
    public struct FixedPoseInterpolator
    {
        private Vector3 _previousPosition;
        private Vector3 _currentPosition;
        private Quaternion _previousRotation;
        private Quaternion _currentRotation;

        /// <summary>마지막 FixedUpdate 이후 흐른 시간의 비율(0~1)입니다.</summary>
        public static float Alpha =>
            Mathf.Clamp01((Time.time - Time.fixedTime) / Mathf.Max(Time.fixedDeltaTime, 0.0001f));

        public void Teleport(Vector3 position, Quaternion rotation)
        {
            _previousPosition = _currentPosition = position;
            _previousRotation = _currentRotation = rotation;
        }

        public void Push(Vector3 position, Quaternion rotation)
        {
            _previousPosition = _currentPosition;
            _previousRotation = _currentRotation;
            _currentPosition = position;
            _currentRotation = rotation;
        }

        public void Apply(Transform visual)
        {
            float alpha = Alpha;
            visual.SetPositionAndRotation(
                Vector3.LerpUnclamped(_previousPosition, _currentPosition, alpha),
                Quaternion.SlerpUnclamped(_previousRotation, _currentRotation, alpha));
        }
    }
}
