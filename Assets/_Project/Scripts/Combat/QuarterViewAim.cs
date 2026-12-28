using UnityEngine;

namespace EncoreOfShadows.Combat
{
    /// <summary>쿼터뷰 카메라 기준으로 이동 입력과 마우스 커서를 지면 방향으로 바꿉니다.</summary>
    public readonly struct QuarterViewAim
    {
        private const float MIN_CURSOR_DISTANCE_SQR = 0.04f;

        private readonly Camera _camera;
        private readonly Transform _origin;

        public QuarterViewAim(Camera camera, Transform origin)
        {
            _camera = camera;
            _origin = origin;
        }

        /// <summary>화면 위쪽을 누르면 카메라가 보는 쪽으로 갑니다. 크기는 입력 세기(0~1)를 유지합니다.</summary>
        public Vector3 ToWorldMove(Vector2 move)
        {
            if (move.sqrMagnitude < 0.0001f)
            {
                return Vector3.zero;
            }

            Quaternion yaw = _camera != null
                ? Quaternion.Euler(0f, _camera.transform.eulerAngles.y, 0f)
                : Quaternion.identity;
            return yaw * new Vector3(move.x, 0f, move.y);
        }

        /// <summary>마우스가 있으면 커서 쪽을, 없으면 이동 방향이나 지금 보는 쪽을 돌려줍니다.</summary>
        public Vector3 GetAimDirection(ICombatInput input, Vector3 fallback)
        {
            if (_camera != null && input.TryGetPointer(out Vector2 pointer))
            {
                Ray ray = _camera.ScreenPointToRay(pointer);
                var ground = new Plane(Vector3.up, _origin.position);
                if (ground.Raycast(ray, out float distance))
                {
                    Vector3 toCursor = ray.GetPoint(distance) - _origin.position;
                    toCursor.y = 0f;
                    if (toCursor.sqrMagnitude > MIN_CURSOR_DISTANCE_SQR)
                    {
                        return toCursor.normalized;
                    }
                }
            }

            return fallback.sqrMagnitude > 0.01f ? fallback.normalized : _origin.forward;
        }
    }
}
