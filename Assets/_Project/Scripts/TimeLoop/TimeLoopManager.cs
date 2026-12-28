using System;
using System.Collections.Generic;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Core;
using UnityEngine;

namespace EncoreOfShadows.TimeLoop
{
    public enum EchoEndReason
    {
        /// <summary>녹화 끝까지 재생했습니다.</summary>
        Expired,

        /// <summary>새 루프가 들어와 가장 오래된 슬롯이 밀려났습니다.</summary>
        Evicted,

        /// <summary>HP가 0이 되어 인과율이 무너졌습니다.</summary>
        Collapsed,
    }

    /// <summary>
    /// 최근 10초를 녹화하고, 역행하면 그 기록을 분신으로 바꿉니다.
    /// 역행할 때마다 살아 있는 분신도 모두 첫 틱으로 돌아가므로 최대 5인이 같은 시간축에서 협공합니다.
    /// 적과 적의 체력은 되감지 않습니다.
    /// </summary>
    [DefaultExecutionOrder(-50)]
    [DisallowMultipleComponent]
    public sealed class TimeLoopManager : MonoBehaviour
    {
        private sealed class LoopSlot
        {
            public LoopRecording Recording;
            public GhostPlayerReplayer Echo;
            public float FinishedAt;
            public bool Collapsed;
        }

        [Header("참조")]
        [SerializeField] private ShadowCombatController _player;
        [SerializeField] private GhostRecorder _recorder;
        [SerializeField] private GhostPlayerReplayer _echoPrefab;

        [Header("루프")]
        [Tooltip("한 번에 되감는 시간(초). 50Hz에서 10초는 500틱입니다")]
        [SerializeField, Range(1f, 30f)] private float _loopDuration = 10f;
        [Tooltip("이보다 짧은 기록으로는 역행할 수 없습니다")]
        [SerializeField, Range(0.1f, 5f)] private float _minimumLoopSeconds = 1f;

        [Header("역행")]
        [SerializeField, Range(0.05f, 1.5f)] private float _rewindDuration = 0.3f;
        [SerializeField, Range(0f, 20f)] private float _rewindCooldown = 2f;
        [Tooltip("켜면 본체도 루프 시작 위치로 돌아갑니다. 끄면 제자리에 남고 분신만 과거에서 출발합니다")]
        [SerializeField] private bool _returnBodyToLoopStart = true;
        [SerializeField] private AnimationCurve _rewindCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("분신 슬롯")]
        [Tooltip("동시에 유지하는 과거 분신 수. 본체까지 더하면 기본 5인입니다")]
        [SerializeField, Range(1, 8)] private int _maxEchoes = 4;
        [Tooltip("재생이 끝난 분신을 다음 역행에서 다시 불러올 수 있는 여유 시간(초)")]
        [SerializeField, Range(0f, 15f)] private float _recallGraceSeconds = 3f;

        private readonly Queue<LoopSlot> _slots = new Queue<LoopSlot>(8);
        private readonly Stack<LoopSlot> _freeSlots = new Stack<LoopSlot>(8);
        private readonly List<GhostPlayerReplayer> _activeEchoes = new List<GhostPlayerReplayer>(8);
        private ComponentPool<GhostPlayerReplayer> _echoPool;
        private float _rewindElapsed;
        private float _cooldownReadyAt;
        private float _cooldownCredit;

        /// <summary>인자는 역행 연출 시간(실제 초)입니다.</summary>
        public event Action<float> RewindStarted;
        public event Action RewindFinished;
        public event Action<GhostPlayerReplayer> EchoSpawned;
        public event Action<GhostPlayerReplayer, EchoEndReason> EchoEnded;

        public bool IsRewinding { get; private set; }

        /// <summary>다음 역행에 돌아올 수 있는 분신 수입니다. 여유 시간이 지난 슬롯은 세지 않습니다.</summary>
        public int SlotCount
        {
            get
            {
                int count = 0;
                foreach (LoopSlot slot in _slots)
                {
                    count += IsUsable(slot) ? 1 : 0;
                }

                return count;
            }
        }

        public int MaxEchoes => _maxEchoes;
        public float LoopDuration => _loopDuration;
        public float CooldownRemaining => Mathf.Max(0f, _cooldownReadyAt - Time.time);
        public IReadOnlyList<GhostPlayerReplayer> ActiveEchoes => _activeEchoes;

        public bool CanRewind =>
            !IsRewinding
            && CooldownRemaining <= 0f
            && _player.CanRewind
            && _recorder.CapacitySeconds > 0f
            && _recorder.RecordedSeconds >= Mathf.Min(_minimumLoopSeconds, _recorder.CapacitySeconds) - 0.0001f;

        private void Awake()
        {
            if (_player == null || _recorder == null || _echoPrefab == null)
            {
                Debug.LogError($"{nameof(TimeLoopManager)}: 본체, 녹화기, 분신 프리팹을 모두 연결해야 합니다.", this);
                enabled = false;
                return;
            }

            _echoPool = new ComponentPool<GhostPlayerReplayer>(_echoPrefab, transform, _maxEchoes);
        }

        private void Start() => _recorder.BeginLoop(_loopDuration);

        private void OnDisable()
        {
            if (!IsRewinding)
            {
                return;
            }

            // 씬이 내려가는 중일 수 있으므로 분신을 만들지 않고 역행만 취소합니다.
            IsRewinding = false;
            TimeScaleService.ClearRequest(this);
            if (_player != null && _recorder != null)
            {
                _player.EndRewind();
                _recorder.BeginLoop(_loopDuration);
            }

            RewindFinished?.Invoke();
        }

        private void OnDestroy()
        {
            TimeScaleService.ClearRequest(this);
            _echoPool?.Dispose();
        }

        private void Update()
        {
            if (IsRewinding)
            {
                AdvanceRewind();
                return;
            }

            // 쿨타임이 막 끝나는 순간에 미리 누른 입력도 버퍼 덕분에 인정됩니다.
            if (CanRewind && _player.Input != null && _player.Input.TryConsume(CombatButton.Rewind))
            {
                TryRewind();
            }
        }

        public bool TryRewind()
        {
            if (!CanRewind)
            {
                return false;
            }

            IsRewinding = true;
            _rewindElapsed = 0f;
            _recorder.Pause();
            _player.BeginRewind();
            TimeScaleService.SetRequest(this, 0f);
            RewindStarted?.Invoke(_rewindDuration);
            return true;
        }

        /// <summary>인과율 수호 보너스가 부릅니다. 이미 끝난 쿨타임에서 남는 몫은 다음 역행의 쿨타임에서 뺍니다.</summary>
        public void ReduceCooldown(float seconds)
        {
            float reduction = Mathf.Max(0f, seconds);
            float unused = Mathf.Max(0f, reduction - CooldownRemaining);
            _cooldownCredit = Mathf.Min(_rewindCooldown, _cooldownCredit + unused);
            _cooldownReadyAt -= reduction - unused;
        }

        /// <summary>인과율이 무너진 분신을 없앱니다. 녹화도 버리므로 다음 역행에 돌아오지 않습니다.</summary>
        public void CollapseEcho(GhostPlayerReplayer echo)
        {
            LoopSlot slot = FindSlot(echo);
            if (slot == null)
            {
                return;
            }

            slot.Collapsed = true;
            ReleaseEcho(slot, EchoEndReason.Collapsed);
            RemoveUnusableSlots();
        }

        private void AdvanceRewind()
        {
            _rewindElapsed += Time.unscaledDeltaTime;
            float progress = Mathf.Clamp01(_rewindElapsed / _rewindDuration);
            if (_returnBodyToLoopStart)
            {
                SnapshotRingBuffer buffer = _recorder.Buffer;
                float eased = Mathf.Clamp01(_rewindCurve.Evaluate(progress));
                int index = Mathf.RoundToInt((1f - eased) * (buffer.Count - 1));
                _player.ApplyRewindPose(in buffer[index]);
            }

            if (progress >= 1f)
            {
                FinishRewind();
            }
        }

        private void FinishRewind()
        {
            if (_returnBodyToLoopStart)
            {
                _player.ApplyRewindPose(in _recorder.Buffer[0]);
            }

            CommitLoop();
            RestartEchoes();
            _player.EndRewind();

            // 첫 틱의 판정이 옛 위치의 콜라이더를 맞히지 않게 합니다.
            Physics.SyncTransforms();
            _recorder.BeginLoop(_loopDuration);
            _cooldownReadyAt = Time.time + Mathf.Max(0f, _rewindCooldown - _cooldownCredit);
            _cooldownCredit = 0f;
            IsRewinding = false;
            TimeScaleService.ClearRequest(this);
            RewindFinished?.Invoke();
        }

        /// <summary>방금 녹화한 루프를 큐 끝에 넣고, 자리가 없으면 가장 오래된 루프를 밀어냅니다.</summary>
        private void CommitLoop()
        {
            RemoveUnusableSlots();
            AlignOlderLoops(_recorder.Buffer.Dropped);
            while (_slots.Count >= _maxEchoes)
            {
                LoopSlot oldest = _slots.Dequeue();
                ReleaseEcho(oldest, EchoEndReason.Evicted);
                _freeSlots.Push(oldest);
            }

            LoopSlot slot = _freeSlots.Count > 0
                ? _freeSlots.Pop()
                : new LoopSlot { Recording = new LoopRecording(_recorder.Buffer.Capacity) };
            slot.Collapsed = false;
            slot.Recording.CopyFrom(_recorder.Buffer, Time.fixedDeltaTime);
            _slots.Enqueue(slot);
        }

        /// <summary>
        /// 루프가 최대 길이를 넘기면 새 녹화는 앞부분이 잘린 채 시작합니다.
        /// 이전 녹화도 같은 틱만큼 잘라야 모든 분신이 같은 시간축에 머뭅니다.
        /// </summary>
        private void AlignOlderLoops(int droppedTicks)
        {
            if (droppedTicks <= 0)
            {
                return;
            }

            for (int i = _slots.Count; i > 0; i--)
            {
                LoopSlot slot = _slots.Dequeue();
                if (droppedTicks >= slot.Recording.Count)
                {
                    ReleaseEcho(slot, EchoEndReason.Expired);
                    _freeSlots.Push(slot);
                    continue;
                }

                slot.Recording.TrimStart(droppedTicks);
                _slots.Enqueue(slot);
            }
        }

        private void RestartEchoes()
        {
            int age = _slots.Count;
            foreach (LoopSlot slot in _slots)
            {
                age--;
                bool isNew = slot.Echo == null;
                if (isNew)
                {
                    slot.Echo = _echoPool.Get();
                    slot.Echo.Finished += HandleEchoFinished;
                    _activeEchoes.Add(slot.Echo);
                }

                slot.Echo.Begin(slot.Recording, age);
                if (isNew)
                {
                    EchoSpawned?.Invoke(slot.Echo);
                }
            }
        }

        private void HandleEchoFinished(GhostPlayerReplayer echo)
        {
            LoopSlot slot = FindSlot(echo);
            if (slot != null)
            {
                ReleaseEcho(slot, EchoEndReason.Expired);
            }
        }

        private LoopSlot FindSlot(GhostPlayerReplayer echo)
        {
            foreach (LoopSlot slot in _slots)
            {
                if (slot.Echo == echo)
                {
                    return slot;
                }
            }

            return null;
        }

        private void ReleaseEcho(LoopSlot slot, EchoEndReason reason)
        {
            GhostPlayerReplayer echo = slot.Echo;
            if (echo == null)
            {
                return;
            }

            slot.Echo = null;
            slot.FinishedAt = Time.time;
            echo.Finished -= HandleEchoFinished;
            _activeEchoes.Remove(echo);

            // 구독자가 분신의 위치를 읽을 수 있도록 풀에 돌려주기 전에 알립니다.
            EchoEnded?.Invoke(echo, reason);
            _echoPool.Release(echo);
        }

        /// <summary>무너졌거나 여유 시간이 지난 슬롯을 순서를 지키며 큐에서 뺍니다.</summary>
        private void RemoveUnusableSlots()
        {
            for (int i = _slots.Count; i > 0; i--)
            {
                LoopSlot slot = _slots.Dequeue();
                if (IsUsable(slot))
                {
                    _slots.Enqueue(slot);
                }
                else
                {
                    _freeSlots.Push(slot);
                }
            }
        }

        private bool IsUsable(LoopSlot slot) =>
            !slot.Collapsed && (slot.Echo != null || Time.time - slot.FinishedAt <= _recallGraceSeconds);
    }
}
