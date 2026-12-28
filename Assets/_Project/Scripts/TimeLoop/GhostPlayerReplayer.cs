using System;
using EncoreOfShadows.Causality;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Core;
using UnityEngine;

namespace EncoreOfShadows.TimeLoop
{
    /// <summary>
    /// 녹화된 루프 한 개를 분신으로 재생합니다.
    /// 판정 위치는 FixedUpdate마다 녹화된 틱을 하나씩 그대로 쓰고, 모델만 틱 사이를 보간합니다.
    /// </summary>
    [DefaultExecutionOrder(0)]
    [DisallowMultipleComponent]
    public sealed class GhostPlayerReplayer : MonoBehaviour, ISnapshotSource, ICombatActor, IPoolable
    {
        private static readonly int LifeProperty = Shader.PropertyToID("_Life");
        private static readonly int HueShiftProperty = Shader.PropertyToID("_HueShift");

        [Header("참조")]
        [SerializeField] private Transform _visualRoot;
        [SerializeField] private SnapshotAnimator _snapshotAnimator = new SnapshotAnimator();
        [Tooltip("홀로그램 셰이더를 쓰는 렌더러들")]
        [SerializeField] private Renderer[] _ghostRenderers = Array.Empty<Renderer>();

        [Header("표현")]
        [Tooltip("오래된 분신일수록 푸른빛에서 보랏빛으로 옮겨 가는 정도")]
        [SerializeField, Range(0f, 1f)] private float _hueShiftPerSlot = 0.33f;
        [SerializeField, Range(0f, 2f)] private float _tetherHeight = 1f;

        private LoopRecording _recording;
        private MaterialPropertyBlock _properties;
        private FixedPoseInterpolator _interpolator;
        private FrameSnapshot _snapshot;
        private AttackHitbox _hitbox;
        private float _hueShift;
        private int _frame;

        /// <summary>녹화된 마지막 틱까지 재생하면 호출됩니다.</summary>
        public event Action<GhostPlayerReplayer> Finished;

        public bool IsPlaying { get; private set; }
        public int CurrentFrame => _frame;
        public CausalityHealth Health { get; private set; }
        public AttackHitbox Hitbox => _hitbox;
        public ref readonly FrameSnapshot Current => ref _snapshot;

        /// <summary>남은 생존 시간의 비율입니다. 1에서 0으로 줄어듭니다.</summary>
        public float LifeNormalized
        {
            get
            {
                if (_recording == null || _recording.Count == 0)
                {
                    return 0f;
                }

                float played = Mathf.Max(0f, _frame + FixedPoseInterpolator.Alpha);
                return Mathf.Clamp01(1f - played / _recording.Count);
            }
        }

        public float RemainingSeconds => _recording == null ? 0f : LifeNormalized * _recording.Duration;

        Transform ICombatActor.Transform => transform;
        public CombatFaction Faction => CombatFaction.EchoLegion;
        public bool IsEcho => true;
        public Vector3 TetherPoint => transform.position + Vector3.up * _tetherHeight;

        private void Awake()
        {
            _hitbox = GetComponent<AttackHitbox>();
            Health = GetComponent<CausalityHealth>();
            _properties = new MaterialPropertyBlock();
            _snapshotAnimator.Initialize();
        }

        public void OnSpawn()
        {
            IsPlaying = false;
            _snapshot = default;
        }

        public void OnDespawn()
        {
            IsPlaying = false;
            _recording = null;
            _snapshot = default;
            _frame = -1;
        }

        /// <summary>루프의 첫 틱부터 재생합니다. 이미 재생 중이면 처음으로 되감습니다.</summary>
        public void Begin(LoopRecording recording, int slotAge)
        {
            _recording = recording ?? throw new ArgumentNullException(nameof(recording));
            _hueShift = Mathf.Clamp01(slotAge * _hueShiftPerSlot);
            _hitbox.ResetSwing();
            _snapshotAnimator.ResetState();
            Health.Restore();

            // 첫 FixedUpdate가 0번 틱을 재생하도록 -1에서 출발합니다.
            // 본체의 새 녹화도 같은 틱에 0번을 쓰므로 둘의 시간축이 정확히 맞습니다.
            _frame = -1;
            _snapshot = recording[0];
            _snapshot.Flags = SnapshotFlags.None;
            transform.SetPositionAndRotation(_snapshot.Position, _snapshot.Rotation);
            _interpolator.Teleport(_snapshot.Position, _snapshot.Rotation);
            IsPlaying = recording.Count > 0;
            ApplyGhostProperties();
        }

        private void FixedUpdate()
        {
            if (!IsPlaying)
            {
                return;
            }

            _frame++;
            if (_frame >= _recording.Count)
            {
                IsPlaying = false;
                _snapshot.Flags = SnapshotFlags.None;
                Finished?.Invoke(this);
                return;
            }

            _snapshot = _recording[_frame];
            transform.SetPositionAndRotation(_snapshot.Position, _snapshot.Rotation);
            _interpolator.Push(_snapshot.Position, _snapshot.Rotation);
        }

        private void Update()
        {
            if (!IsPlaying)
            {
                return;
            }

            if (_visualRoot != null)
            {
                _interpolator.Apply(_visualRoot);
            }

            _snapshotAnimator.Present(in _snapshot);
            ApplyGhostProperties();
        }

        private void ApplyGhostProperties()
        {
            _properties.SetFloat(LifeProperty, LifeNormalized);
            _properties.SetFloat(HueShiftProperty, _hueShift);
            for (int i = 0; i < _ghostRenderers.Length; i++)
            {
                _ghostRenderers[i].SetPropertyBlock(_properties);
            }
        }
    }
}
