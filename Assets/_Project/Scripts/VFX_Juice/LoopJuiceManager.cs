using System;
using EncoreOfShadows.Causality;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Core;
using EncoreOfShadows.TimeLoop;
using UnityEngine;
#if ENCORE_CINEMACHINE_3
using Unity.Cinemachine;
#else
using Cinemachine;
#endif

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 역행, 앙상블, 패링, 인과율 사건을 구독해 화면, 소리, 카메라, 히트스톱으로 바꿉니다.
    /// 게임 규칙은 이 클래스를 모르므로 꺼도 전투는 그대로 돌아갑니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class LoopJuiceManager : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private TimeLoopManager _timeLoop;
        [SerializeField] private EnsembleSystem _ensemble;
        [SerializeField] private CausalityHealthSystem _causality;
        [SerializeField] private CausalityHealth _playerHealth;
        [SerializeField] private AttackHitbox _playerHitbox;

        [Header("시간 역행 화면 효과")]
        [SerializeField, Range(0f, 1f)] private float _chromaticAberration = 0.6f;
        [SerializeField, Range(-1f, 1f)] private float _lensDistortion = -0.55f;
        [Tooltip("흑백 반전의 세기")]
        [SerializeField, Range(0f, 1f)] private float _flickerStrength = 1f;
        [Tooltip("역행하는 동안 반전이 깜빡이는 횟수")]
        [SerializeField, Range(0, 8)] private int _flickerCount = 3;
        [Tooltip("광과민성 보호. 켜면 반전 깜빡임을 쓰지 않습니다")]
        [SerializeField] private bool _reduceFlashing;

        [Header("시간 역행 소리")]
        [SerializeField] private AudioSource _audioSource;
        [Tooltip("비워 두면 테이프 되감기 소리를 코드로 합성합니다")]
        [SerializeField] private AudioClip _rewindClip;
        [SerializeField, Range(0f, 1f)] private float _rewindVolume = 0.7f;

        [Header("히트스톱")]
        [Tooltip("앙상블이 터질 때 멈추는 시간(실제 초)")]
        [SerializeField, Range(0f, 0.4f)] private float _ensembleHitStop = 0.1f;
        [SerializeField, Range(0f, 0.1f)] private float _hitStopPerExtraEcho = 0.025f;
        [Tooltip("히트스톱 중의 시간 배속. 0이면 완전히 멈춥니다")]
        [SerializeField, Range(0f, 1f)] private float _hitStopTimeScale = 0.02f;
        [SerializeField, Range(0f, 0.1f)] private float _lightHitStop = 0.03f;
        [SerializeField, Range(0f, 0.3f)] private float _parryHitStop = 0.07f;

        [Header("카메라 흔들림")]
        [SerializeField] private CinemachineImpulseSource _impulseSource;
        [SerializeField, Range(0f, 5f)] private float _ensembleShake = 1.1f;
        [SerializeField, Range(0f, 2f)] private float _shakePerExtraEcho = 0.35f;
        [SerializeField, Range(0f, 3f)] private float _parryShake = 0.35f;
        [SerializeField, Range(0f, 3f)] private float _paradoxShake = 1.3f;

        [Header("검기 파티클")]
        [SerializeField] private ParticleSystem _slashBurst;
        [SerializeField, Range(0, 300)] private int _burstCount = 45;
        [SerializeField, Range(0, 200)] private int _burstPerExtraEcho = 30;

        [Header("앙상블 연결선 / 마법진")]
        [SerializeField] private EnsembleFinisherVfx _finisherPrefab;
        [SerializeField, Range(1, 8)] private int _finisherPrewarm = 2;

        private ComponentPool<EnsembleFinisherVfx> _finishers;
        private Action<EnsembleFinisherVfx> _releaseFinisher;
        private RewindScreenFx _screenFx;
        private AudioClip _synthesizedClip;
        private float _rewindDuration;
        private float _rewindElapsed;
        private float _hitStopLeft;
        private int _hitStopFrame = -1;
        private float _hitStopScale;
        private bool _isRewinding;

        public bool IsHitStopped => _hitStopLeft > 0f;

        private void Awake()
        {
            _screenFx = new RewindScreenFx(transform, gameObject.layer);
            if (_rewindClip == null)
            {
                _synthesizedClip = TapeRewindSynth.Create();
                _rewindClip = _synthesizedClip;
            }

            if (_finisherPrefab != null)
            {
                _finishers = new ComponentPool<EnsembleFinisherVfx>(_finisherPrefab, transform, _finisherPrewarm);
                _releaseFinisher = _finishers.Release;
            }

            // 히트스톱 중에도 흔들림이 계속 진행되게 합니다.
            CinemachineImpulseManager.Instance.IgnoreTimeScale = true;
        }

        private void OnEnable()
        {
            if (_timeLoop != null)
            {
                _timeLoop.RewindStarted += HandleRewindStarted;
                _timeLoop.RewindFinished += HandleRewindFinished;
            }

            if (_ensemble != null)
            {
                _ensemble.EnsembleTriggered += HandleEnsemble;
            }

            if (_causality != null)
            {
                _causality.ParadoxTriggered += HandleParadox;
            }

            if (_playerHealth != null)
            {
                _playerHealth.Parried += HandleParried;
            }

            if (_playerHitbox != null)
            {
                _playerHitbox.HitLanded += HandlePlayerHit;
            }
        }

        private void OnDisable()
        {
            if (_timeLoop != null)
            {
                _timeLoop.RewindStarted -= HandleRewindStarted;
                _timeLoop.RewindFinished -= HandleRewindFinished;
            }

            if (_ensemble != null)
            {
                _ensemble.EnsembleTriggered -= HandleEnsemble;
            }

            if (_causality != null)
            {
                _causality.ParadoxTriggered -= HandleParadox;
            }

            if (_playerHealth != null)
            {
                _playerHealth.Parried -= HandleParried;
            }

            if (_playerHitbox != null)
            {
                _playerHitbox.HitLanded -= HandlePlayerHit;
            }

            // 멈춘 채로 꺼지면 게임이 계속 느려지므로 반드시 풀어 줍니다.
            _hitStopLeft = 0f;
            TimeScaleService.ClearRequest(this);
            HandleRewindFinished();
        }

        private void OnDestroy()
        {
            _screenFx?.Dispose();
            _finishers?.Dispose();
            if (_synthesizedClip != null)
            {
                Destroy(_synthesizedClip);
            }
        }

        private void Update()
        {
            // 요청한 프레임의 deltaTime은 멈추기 전에 흐른 시간이므로 빼지 않습니다.
            if (_hitStopLeft > 0f && Time.frameCount != _hitStopFrame)
            {
                _hitStopLeft -= Time.unscaledDeltaTime;
                if (_hitStopLeft <= 0f)
                {
                    TimeScaleService.ClearRequest(this);
                }
            }

            if (_isRewinding)
            {
                _rewindElapsed += Time.unscaledDeltaTime;
                float progress = Mathf.Clamp01(_rewindElapsed / _rewindDuration);
                _screenFx.Apply(progress, _chromaticAberration, _lensDistortion, EvaluateFlicker(progress));
            }
        }

        /// <summary>겹쳐 부르면 더 긴 시간과 더 느린 배속이 남습니다. 시간이 더해지지는 않습니다.</summary>
        public void RequestHitStop(float seconds, float timeScale)
        {
            if (seconds <= 0f)
            {
                return;
            }

            _hitStopScale = _hitStopLeft > 0f ? Mathf.Min(_hitStopScale, timeScale) : timeScale;
            _hitStopLeft = Mathf.Max(_hitStopLeft, seconds);
            _hitStopFrame = Time.frameCount;
            TimeScaleService.SetRequest(this, _hitStopScale);
        }

        private float EvaluateFlicker(float progress)
        {
            if (_reduceFlashing || _flickerCount == 0 || progress >= 1f)
            {
                return 0f;
            }

            return Mathf.Repeat(progress * _flickerCount, 1f) < 0.5f ? _flickerStrength : 0f;
        }

        private void HandleRewindStarted(float duration)
        {
            _isRewinding = true;
            _rewindElapsed = 0f;
            _rewindDuration = Mathf.Max(0.01f, duration);
            if (_audioSource != null)
            {
                _audioSource.PlayOneShot(_rewindClip, _rewindVolume);
            }
        }

        private void HandleRewindFinished()
        {
            _isRewinding = false;
            _screenFx?.Clear();
        }

        private void HandleEnsemble(EnsembleResult result)
        {
            int extraEchoes = Mathf.Max(0, result.Participants.Count - 2);
            RequestHitStop(_ensembleHitStop + _hitStopPerExtraEcho * extraEchoes, _hitStopTimeScale);
            Shake(result.ImpactPoint, _ensembleShake + _shakePerExtraEcho * extraEchoes);
            EmitBurst(result.ImpactPoint, _burstCount + _burstPerExtraEcho * extraEchoes);
            _finishers?.Get().Play(in result, _releaseFinisher);
        }

        private void HandleParried(DamageInfo info)
        {
            RequestHitStop(_parryHitStop, _hitStopTimeScale);
            Shake(info.Point, _parryShake);
            EmitBurst(info.Point, _burstCount / 3);
        }

        private void HandlePlayerHit(HitReport report)
        {
            if (report.DealtDamage)
            {
                RequestHitStop(_lightHitStop, _hitStopTimeScale);
            }
        }

        private void HandleParadox(Vector3 position)
        {
            Shake(position, _paradoxShake);
            EmitBurst(position + Vector3.up, _burstCount);
        }

        private void Shake(Vector3 position, float force)
        {
            if (_impulseSource != null && force > 0f)
            {
                _impulseSource.GenerateImpulseAtPositionWithVelocity(position, UnityEngine.Random.onUnitSphere * force);
            }
        }

        private void EmitBurst(Vector3 position, int count)
        {
            if (_slashBurst == null || count <= 0)
            {
                return;
            }

            _slashBurst.transform.position = position;
            _slashBurst.Emit(count);
        }
    }
}
