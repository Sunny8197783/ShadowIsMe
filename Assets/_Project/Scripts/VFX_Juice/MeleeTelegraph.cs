using EncoreOfShadows.Combat;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 적이 내려칠 자리를 바닥에 미리 보여 줍니다. 안쪽이 다 차는 순간이 곧 타격 순간이므로,
    /// 언제 피하거나 막아야 하는지 눈으로 셀 수 있습니다. 패링당하면 터지지 않고 사라집니다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SparringEnemy))]
    public sealed class MeleeTelegraph : MonoBehaviour
    {
        private const float GROUND_OFFSET = 0.05f;

        private static readonly int FillProperty = Shader.PropertyToID("_Fill");
        private static readonly int BurstProperty = Shader.PropertyToID("_Burst");
        private static readonly int StrengthProperty = Shader.PropertyToID("_Strength");
        private static readonly int ReachProperty = Shader.PropertyToID("_Reach");

        [Header("참조")]
        [Tooltip("바닥에 눕힌 가로세로 1m 판")]
        [SerializeField] private Renderer _decal;
        [SerializeField] private ParticleSystem _dust;

        [Header("시간")]
        [SerializeField, Range(0.01f, 0.5f)] private float _appearSeconds = 0.08f;
        [SerializeField, Range(0.05f, 1f)] private float _burstSeconds = 0.32f;
        [SerializeField, Range(0.01f, 0.5f)] private float _cancelSeconds = 0.1f;

        [Header("크기")]
        [Tooltip("터질 때 고리가 판정보다 얼마나 더 퍼지는지. 크게 하면 맞지 않는 자리까지 위험해 보입니다")]
        [SerializeField, Range(1f, 3f)] private float _burstReach = 1.15f;

        private SparringEnemy _enemy;
        private MaterialPropertyBlock _properties;
        private EnemyPhase _phase;
        private float _phaseSeconds;
        private float _elapsed;
        private float _strength;
        private float _fill;
        private float _burst;
        private bool _isBursting;

        private void Awake()
        {
            _enemy = GetComponent<SparringEnemy>();
            _properties = new MaterialPropertyBlock();
            if (_decal == null)
            {
                enabled = false;
            }
        }

        private void OnEnable()
        {
            _enemy.PhaseChanged += HandlePhaseChanged;
            Hide();
        }

        private void OnDisable()
        {
            _enemy.PhaseChanged -= HandlePhaseChanged;
            Hide();
        }

        private void LateUpdate()
        {
            if (!_decal.enabled)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            _elapsed += deltaTime;
            if (_phase == EnemyPhase.Windup)
            {
                _fill = Mathf.Clamp01(_elapsed / Mathf.Max(0.01f, _phaseSeconds));
                _strength = Mathf.Min(1f, _strength + deltaTime / _appearSeconds);
            }
            else if (_isBursting)
            {
                _burst = Mathf.Clamp01(_elapsed / _burstSeconds);
                _strength = Mathf.Max(0f, _strength - deltaTime / _burstSeconds);
            }
            else
            {
                // 끊긴 예고는 차오르던 모습 그대로 사라집니다. 가득 찬 원을 보여 주면 타격으로 읽힙니다.
                _strength = Mathf.Max(0f, _strength - deltaTime / _cancelSeconds);
            }

            // 시간이 멈춘 프레임에 예고가 시작되면 세기가 아직 0입니다. 그때 꺼 버리면 다시 켜지지 않습니다.
            _decal.enabled = _phase == EnemyPhase.Windup || _strength > 0f;
            _properties.SetFloat(FillProperty, _fill);
            _properties.SetFloat(BurstProperty, _burst);
            _properties.SetFloat(StrengthProperty, _strength);
            _properties.SetFloat(ReachProperty, _burstReach);
            _decal.SetPropertyBlock(_properties);
        }

        private void HandlePhaseChanged(EnemyPhase phase, float seconds)
        {
            bool wasMeleeWindup = _phase == EnemyPhase.Windup && _decal.enabled;
            _phase = phase;
            if (phase == EnemyPhase.Windup)
            {
                _isBursting = false;
                _phaseSeconds = seconds;
                _elapsed = 0f;
                _fill = 0f;
                _burst = 0f;
                _strength = 0f;
                _decal.enabled = !_enemy.AttackIsRanged;
                if (_decal.enabled)
                {
                    Place();
                }
            }
            else if (phase == EnemyPhase.Recover && wasMeleeWindup)
            {
                _isBursting = true;
                _elapsed = 0f;
                _fill = 1f;
                _strength = 1f;
                if (_dust != null)
                {
                    _dust.Play(true);
                }
            }
        }

        private void Place()
        {
            Vector3 center = _enemy.StrikeCenter;
            center.y = transform.position.y + GROUND_OFFSET;
            Transform decal = _decal.transform;
            decal.position = center;
            decal.localScale = Vector3.one * (_enemy.StrikeRadius * 2f * _burstReach);
            if (_dust != null)
            {
                _dust.transform.position = center;
            }
        }

        private void Hide()
        {
            _strength = 0f;
            if (_decal != null)
            {
                _decal.enabled = false;
            }
        }
    }
}
