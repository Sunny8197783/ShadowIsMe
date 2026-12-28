using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>화로의 불빛처럼 밝기를 불규칙하게 흔듭니다.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Light))]
    public sealed class LightFlicker : MonoBehaviour
    {
        [SerializeField, Range(0f, 1f)] private float _amount = 0.28f;
        [SerializeField, Range(0.1f, 20f)] private float _speed = 5f;

        private Light _light;
        private float _baseIntensity;
        private float _seed;

        private void Awake()
        {
            _light = GetComponent<Light>();
            _baseIntensity = _light.intensity;
            _seed = transform.position.x * 3.7f + transform.position.z * 1.3f;
        }

        private void Update()
        {
            float noise = Mathf.PerlinNoise(_seed, Time.time * _speed);
            _light.intensity = _baseIntensity * (1f + (noise - 0.5f) * 2f * _amount);
        }
    }
}
