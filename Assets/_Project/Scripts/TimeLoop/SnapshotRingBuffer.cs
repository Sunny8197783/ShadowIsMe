using System;

namespace EncoreOfShadows.TimeLoop
{
    /// <summary>최근 N틱만 남기는 고정 크기 순환 버퍼입니다. 기록 중에는 메모리를 할당하지 않습니다.</summary>
    public sealed class SnapshotRingBuffer
    {
        private readonly FrameSnapshot[] _frames;
        private int _start;

        public SnapshotRingBuffer(int capacity)
        {
            if (capacity <= 0)
            {
                throw new ArgumentOutOfRangeException(nameof(capacity));
            }

            _frames = new FrameSnapshot[capacity];
        }

        public int Capacity => _frames.Length;
        public int Count { get; private set; }

        /// <summary>용량이 차서 덮어쓴 틱 수입니다. 이전 녹화들의 시작점을 같은 만큼 당길 때 씁니다.</summary>
        public int Dropped { get; private set; }

        /// <summary>0이 가장 오래된 틱, Count - 1이 가장 최근 틱입니다.</summary>
        public ref readonly FrameSnapshot this[int index]
        {
            get
            {
                if ((uint)index >= (uint)Count)
                {
                    throw new ArgumentOutOfRangeException(nameof(index));
                }

                return ref _frames[(_start + index) % _frames.Length];
            }
        }

        public void Push(in FrameSnapshot frame)
        {
            if (Count < _frames.Length)
            {
                _frames[(_start + Count) % _frames.Length] = frame;
                Count++;
                return;
            }

            _frames[_start] = frame;
            _start = (_start + 1) % _frames.Length;
            Dropped++;
        }

        public void Clear()
        {
            _start = 0;
            Count = 0;
            Dropped = 0;
        }

        /// <summary>오래된 순서로 펴서 복사합니다.</summary>
        public void CopyTo(FrameSnapshot[] destination)
        {
            int firstPart = Math.Min(Count, _frames.Length - _start);
            Array.Copy(_frames, _start, destination, 0, firstPart);
            Array.Copy(_frames, 0, destination, firstPart, Count - firstPart);
        }
    }

    /// <summary>확정된 루프 한 개입니다. 분신 슬롯이 소유하고, 슬롯이 비면 재사용합니다.</summary>
    public sealed class LoopRecording
    {
        private FrameSnapshot[] _frames;

        public LoopRecording(int capacity) => _frames = new FrameSnapshot[Math.Max(1, capacity)];

        public int Count { get; private set; }
        public float TickInterval { get; private set; }
        public float Duration => Count * TickInterval;

        public ref readonly FrameSnapshot this[int index] => ref _frames[index];

        public void CopyFrom(SnapshotRingBuffer source, float tickInterval)
        {
            if (_frames.Length < source.Count)
            {
                _frames = new FrameSnapshot[source.Capacity];
            }

            source.CopyTo(_frames);
            Count = source.Count;
            TickInterval = tickInterval;
        }

        /// <summary>앞쪽 틱을 버려 재생 시작점을 뒤로 옮깁니다.</summary>
        public void TrimStart(int ticks)
        {
            int removed = Math.Min(Math.Max(0, ticks), Count);
            Array.Copy(_frames, removed, _frames, 0, Count - removed);
            Count -= removed;
        }
    }
}
