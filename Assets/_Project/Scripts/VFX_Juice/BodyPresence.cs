using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 본체의 위치를 분신 셰이더에 알려 줍니다. 분신은 본체와 겹치는 만큼 옅어지므로,
    /// 다섯이 한곳에 모여도 조작하는 인물이 누구인지 잃어버리지 않습니다.
    /// </summary>
    [DefaultExecutionOrder(200)]
    [DisallowMultipleComponent]
    public sealed class BodyPresence : MonoBehaviour
    {
        private static readonly int BodyPresenceProperty = Shader.PropertyToID("_EncoreBodyPresence");

        [Tooltip("분신이 옅어지기 시작하는 거리(m)")]
        [SerializeField, Range(0f, 4f)] private float _clearRadius = 1.3f;

        private void LateUpdate()
        {
            Vector4 presence = transform.position;
            presence.w = _clearRadius;
            Shader.SetGlobalVector(BodyPresenceProperty, presence);
        }

        private void OnDisable() => Shader.SetGlobalVector(BodyPresenceProperty, Vector4.zero);
    }
}
