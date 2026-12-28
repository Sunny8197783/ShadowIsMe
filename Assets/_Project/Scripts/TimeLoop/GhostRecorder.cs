using UnityEngine;

namespace EncoreOfShadows.TimeLoop
{
    /// <summary>
    /// 본체의 상태를 FixedUpdate마다 한 틱씩 기록합니다.
    /// 컨트롤러(0)와 히트박스(50)가 끝난 뒤(100)에 돌아야 그 틱의 최종 상태가 남습니다.
    /// </summary>
    [DefaultExecutionOrder(100)]
    [DisallowMultipleComponent]
    public sealed class GhostRecorder : MonoBehaviour
    {
        private ISnapshotSource _source;
        private SnapshotRingBuffer _buffer;

        public bool IsRecording { get; private set; }
        public SnapshotRingBuffer Buffer => _buffer;
        public float RecordedSeconds => _buffer == null ? 0f : _buffer.Count * Time.fixedDeltaTime;

        /// <summary>지금 버퍼가 담을 수 있는 최대 시간입니다. 루프 길이를 실행 중에 바꿔도 실제 용량을 알려 줍니다.</summary>
        public float CapacitySeconds => _buffer == null ? 0f : _buffer.Capacity * Time.fixedDeltaTime;

        private void Awake()
        {
            _source = GetComponent<ISnapshotSource>();
            if (_source == null)
            {
                Debug.LogError($"{nameof(GhostRecorder)}: 같은 오브젝트에 {nameof(ISnapshotSource)}가 필요합니다.", this);
                enabled = false;
            }
        }

        private void FixedUpdate()
        {
            if (IsRecording)
            {
                _buffer.Push(in _source.Current);
            }
        }

        /// <summary>새 루프를 비운 상태로 시작합니다. 길이가 바뀌었을 때만 버퍼를 다시 만듭니다.</summary>
        public void BeginLoop(float loopSeconds)
        {
            int capacity = Mathf.Max(1, Mathf.RoundToInt(loopSeconds / Time.fixedDeltaTime));
            if (_buffer == null || _buffer.Capacity != capacity)
            {
                _buffer = new SnapshotRingBuffer(capacity);
            }
            else
            {
                _buffer.Clear();
            }

            IsRecording = true;
        }

        public void Pause() => IsRecording = false;

        public void Resume() => IsRecording = _buffer != null;
    }
}
