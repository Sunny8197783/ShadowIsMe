using EncoreOfShadows.TimeLoop;
using UnityEngine;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 무대 바닥이 곧 시계입니다. 긴바늘은 이번 루프가 얼마나 지났는지, 짧은바늘은 남겨 둔 분신이 몇인지 가리킵니다.
    /// 역행하면 바늘이 거꾸로 감깁니다. 화면 위에 따로 숫자를 띄우지 않기 위한 장치입니다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageClockDial : MonoBehaviour
    {
        private const float DEGREES_PER_HOUR = 30f;
        private static readonly int EmissionColor = Shader.PropertyToID("_EmissionColor");

        [Header("참조")]
        [SerializeField] private TimeLoopManager _timeLoop;
        [SerializeField] private GhostRecorder _recorder;
        [SerializeField] private Transform _minuteHand;
        [SerializeField] private Transform _hourHand;
        [Tooltip("XII부터 시계 방향으로 12개")]
        [SerializeField] private Renderer[] _numerals = System.Array.Empty<Renderer>();

        [Header("움직임")]
        [Tooltip("역행할 때 지나온 만큼에 더해 거꾸로 도는 바퀴 수")]
        [SerializeField, Range(0, 5)] private int _rewindExtraTurns = 2;
        [SerializeField, Range(1f, 30f)] private float _hourHandResponse = 8f;

        [Header("숫자의 빛")]
        [SerializeField, ColorUsage(false, true)] private Color _litColor = new Color(2.2f, 1.05f, 0.28f);
        [SerializeField, ColorUsage(false, true)] private Color _dimColor = new Color(0.05f, 0.04f, 0.03f);
        [SerializeField, ColorUsage(false, true)] private Color _rewindColor = new Color(0.5f, 0.9f, 3f);
        [SerializeField, Range(1f, 30f)] private float _numeralResponse = 9f;

        private MaterialPropertyBlock _properties;
        private Color[] _numeralColors;
        private float _rewindSeconds;
        private float _rewindElapsed;
        private float _progressAtRewind;
        private float _hourAngle;

        private void Awake()
        {
            _properties = new MaterialPropertyBlock();
            _numeralColors = new Color[_numerals.Length];
            if (_timeLoop == null || _recorder == null)
            {
                enabled = false;
            }
        }

        private void OnEnable()
        {
            if (_timeLoop != null)
            {
                _timeLoop.RewindStarted += HandleRewindStarted;
            }
        }

        private void OnDisable()
        {
            if (_timeLoop != null)
            {
                _timeLoop.RewindStarted -= HandleRewindStarted;
            }
        }

        private void LateUpdate()
        {
            // 역행 중에는 게임 시간이 멈추므로 실제 시간으로 움직입니다.
            float deltaTime = Time.unscaledDeltaTime;
            float progress = GetProgress(deltaTime, out float extraDegrees);
            if (_minuteHand != null)
            {
                _minuteHand.localRotation = Quaternion.Euler(0f, progress * 360f + extraDegrees, 0f);
            }

            if (_hourHand != null)
            {
                _hourAngle = Mathf.Lerp(
                    _hourAngle, _timeLoop.SlotCount * DEGREES_PER_HOUR, 1f - Mathf.Exp(-_hourHandResponse * deltaTime));
                _hourHand.localRotation = Quaternion.Euler(0f, _hourAngle, 0f);
            }

            UpdateNumerals(progress, 1f - Mathf.Exp(-_numeralResponse * deltaTime));
        }

        private float GetProgress(float deltaTime, out float extraDegrees)
        {
            extraDegrees = 0f;
            if (!_timeLoop.IsRewinding)
            {
                return Mathf.Clamp01(_recorder.RecordedSeconds / _timeLoop.LoopDuration);
            }

            _rewindElapsed += deltaTime;
            float left = 1f - Mathf.SmoothStep(0f, 1f, _rewindElapsed / Mathf.Max(0.01f, _rewindSeconds));
            extraDegrees = _rewindExtraTurns * 360f * left;
            return _progressAtRewind * left;
        }

        private void UpdateNumerals(float progress, float blend)
        {
            for (int i = 0; i < _numerals.Length; i++)
            {
                bool isLit = progress * _numerals.Length >= i;
                Color target = _timeLoop.IsRewinding ? _rewindColor : isLit ? _litColor : _dimColor;
                _numeralColors[i] = Color.Lerp(_numeralColors[i], target, blend);
                _properties.SetVector(EmissionColor, _numeralColors[i]);
                _numerals[i].SetPropertyBlock(_properties);
            }
        }

        private void HandleRewindStarted(float duration)
        {
            _rewindSeconds = duration;
            _rewindElapsed = 0f;
            _progressAtRewind = Mathf.Clamp01(_recorder.RecordedSeconds / _timeLoop.LoopDuration);
        }
    }
}
