using EncoreOfShadows.Combat;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>탄의 꼬리와 빛입니다. 튕겨 내면 적의 초록빛이 본체의 금빛으로 바뀌어 누구의 탄인지 바로 보입니다.</summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(DeflectableProjectile))]
    public sealed class ProjectilePresenter : MonoBehaviour
    {
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [SerializeField] private Renderer _core;
        [SerializeField] private TrailRenderer _trail;
        [SerializeField] private Light _light;
        [SerializeField, ColorUsage(false, true)] private Color _hostileColor = new Color(0.42f, 1.9f, 0.04f);
        [SerializeField, ColorUsage(false, true)] private Color _deflectedColor = new Color(3.4f, 1.3f, 0.25f);

        private DeflectableProjectile _projectile;
        private MaterialPropertyBlock _properties;

        private void Awake()
        {
            _projectile = GetComponent<DeflectableProjectile>();
            _properties = new MaterialPropertyBlock();
        }

        private void OnEnable()
        {
            _projectile.Launched += HandleLaunched;
            _projectile.Deflected += HandleDeflected;
        }

        private void OnDisable()
        {
            _projectile.Launched -= HandleLaunched;
            _projectile.Deflected -= HandleDeflected;
        }

        private void HandleLaunched()
        {
            // 풀에서 다시 나온 탄이 지난번 위치에서부터 꼬리를 끌고 오지 않게 합니다.
            if (_trail != null)
            {
                _trail.Clear();
            }

            Paint(_hostileColor);
        }

        private void HandleDeflected() => Paint(_deflectedColor);

        private void Paint(Color color)
        {
            Color normalized = color / Mathf.Max(1f, color.maxColorComponent);
            if (_core != null)
            {
                _properties.SetVector(EmissionColor, color);
                _core.SetPropertyBlock(_properties);
            }

            if (_light != null)
            {
                _light.color = normalized;
            }

            if (_trail != null)
            {
                _trail.startColor = new Color(normalized.r, normalized.g, normalized.b, 0.9f);
                _trail.endColor = new Color(normalized.r, normalized.g, normalized.b, 0f);
            }
        }
    }
}
