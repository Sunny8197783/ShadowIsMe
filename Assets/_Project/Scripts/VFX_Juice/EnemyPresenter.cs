using EncoreOfShadows.Combat;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 적의 단계 변화를 애니메이션과 몸의 빛으로 옮깁니다.
    /// 공격 예고 동안 균열의 빛이 차오르므로, 색만 보고도 언제 막아야 하는지 알 수 있습니다.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(SparringEnemy))]
    public sealed class EnemyPresenter : MonoBehaviour
    {
        private static readonly int LocomotionHash = Animator.StringToHash("Locomotion");
        private static readonly int MeleeHash = Animator.StringToHash("AttackMelee");
        private static readonly int RangedHash = Animator.StringToHash("AttackRanged");
        private static readonly int StaggerHash = Animator.StringToHash("Stagger");
        private static readonly int DeathHash = Animator.StringToHash("Death");
        private static readonly int MoveSpeedParameter = Animator.StringToHash("MoveSpeed");
        private static readonly int AttackSpeedParameter = Animator.StringToHash("AttackSpeed");
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");
        private static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        [Header("대상")]
        [SerializeField] private Animator _animator;
        [SerializeField] private Renderer _bodyRenderer;

        [Header("동작")]
        [Tooltip("공격 클립에서 타격이 닿는 시각(초). 예고 시간이 달라도 이 순간에 맞춰 재생 속도를 조절합니다")]
        [SerializeField, Range(0.1f, 2f)] private float _clipStrikeSeconds = 0.6f;
        [SerializeField, Range(0f, 0.5f)] private float _crossFadeSeconds = 0.12f;
        [SerializeField, Range(0f, 0.5f)] private float _speedDamping = 0.12f;

        [Header("균열의 빛")]
        [SerializeField, ColorUsage(false, true)] private Color _glowColor = new Color(0.45f, 1.6f, 0.3f);
        [SerializeField, Range(0f, 10f)] private float _idleGlow = 1f;
        [SerializeField, Range(0f, 20f)] private float _windupGlow = 7f;
        [SerializeField, Range(0f, 10f)] private float _staggerGlow = 0.25f;
        [SerializeField, Range(1f, 40f)] private float _glowResponse = 14f;

        [Header("피격 번쩍임")]
        [SerializeField, Range(1f, 6f)] private float _flashBrightness = 2.6f;
        [SerializeField, Range(0.02f, 0.5f)] private float _flashSeconds = 0.12f;

        private SparringEnemy _enemy;
        private MaterialPropertyBlock _properties;
        private EnemyPhase _phase;
        private float _phaseSeconds;
        private float _phaseElapsed;
        private float _glow;
        private float _flash;
        private float _lastHealth;

        private void Awake()
        {
            _enemy = GetComponent<SparringEnemy>();
            _properties = new MaterialPropertyBlock();
            _glow = _idleGlow;
        }

        private void OnEnable()
        {
            _enemy.PhaseChanged += HandlePhaseChanged;
            _enemy.HealthChanged += HandleHealthChanged;
            _lastHealth = _enemy.CurrentHealth;
        }

        private void OnDisable()
        {
            _enemy.PhaseChanged -= HandlePhaseChanged;
            _enemy.HealthChanged -= HandleHealthChanged;
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;
            _phaseElapsed += deltaTime;
            if (_animator != null)
            {
                _animator.SetFloat(MoveSpeedParameter, _enemy.MoveSpeed, _speedDamping, deltaTime);
            }

            if (_bodyRenderer == null)
            {
                return;
            }

            _glow = Mathf.Lerp(_glow, GetTargetGlow(), 1f - Mathf.Exp(-_glowResponse * deltaTime));
            _flash = Mathf.Max(0f, _flash - deltaTime / _flashSeconds);
            // 블록의 SetColor는 색을 감마 값으로 보고 한 번 더 변환하므로, HDR 값은 벡터로 넘깁니다.
            _properties.SetVector(EmissionColor, _glowColor * _glow);
            _properties.SetVector(BaseColor, Color.white * Mathf.Lerp(1f, _flashBrightness, _flash));
            _bodyRenderer.SetPropertyBlock(_properties);
        }

        private float GetTargetGlow()
        {
            switch (_phase)
            {
                case EnemyPhase.Windup:
                    float progress = _phaseSeconds > 0f ? Mathf.Clamp01(_phaseElapsed / _phaseSeconds) : 1f;
                    return Mathf.Lerp(_idleGlow, _windupGlow, progress * progress);
                case EnemyPhase.Staggered:
                    return _staggerGlow;
                case EnemyPhase.Dead:
                    return 0f;
                default:
                    return _idleGlow;
            }
        }

        private void HandlePhaseChanged(EnemyPhase phase, float seconds)
        {
            _phase = phase;
            _phaseSeconds = seconds;
            _phaseElapsed = 0f;
            if (_animator == null)
            {
                return;
            }

            switch (phase)
            {
                case EnemyPhase.Chase:
                    Play(LocomotionHash);
                    break;
                case EnemyPhase.Windup:
                    _animator.SetFloat(AttackSpeedParameter, _clipStrikeSeconds / Mathf.Max(0.05f, seconds));
                    Play(_enemy.AttackIsRanged ? RangedHash : MeleeHash);
                    break;
                case EnemyPhase.Recover:
                    // 같은 클립의 뒷부분이 그대로 이어집니다.
                    _animator.SetFloat(AttackSpeedParameter, 1f);
                    break;
                case EnemyPhase.Staggered:
                    Play(StaggerHash);
                    break;
                case EnemyPhase.Dead:
                    Play(DeathHash);
                    break;
            }
        }

        private void HandleHealthChanged(float current, float max)
        {
            if (current < _lastHealth)
            {
                _flash = 1f;
            }

            _lastHealth = current;
        }

        private void Play(int stateHash) => _animator.CrossFadeInFixedTime(stateHash, _crossFadeSeconds, 0, 0f);
    }
}
