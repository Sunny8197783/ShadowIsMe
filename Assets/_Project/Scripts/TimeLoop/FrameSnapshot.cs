using System;
using UnityEngine;

namespace EncoreOfShadows.TimeLoop
{
    [Flags]
    public enum SnapshotFlags : byte
    {
        None = 0,
        HitboxActive = 1 << 0,
        Guarding = 1 << 1,
        Parrying = 1 << 2,
        Dashing = 1 << 3,
        Invulnerable = 1 << 4,
    }

    /// <summary>
    /// 한 물리 틱의 플레이어 상태입니다. 입력이 아니라 결과를 저장하므로
    /// 재생할 때 물리를 다시 계산하지 않고, 따라서 오차가 쌓이지 않습니다.
    /// </summary>
    [Serializable]
    public struct FrameSnapshot
    {
        public Vector3 Position;
        public Quaternion Rotation;

        /// <summary>애니메이터 상태 이름의 해시입니다.</summary>
        public int AnimStateHash;

        /// <summary>현재 애니메이션 상태에 들어온 뒤 흐른 시간(초)입니다.</summary>
        public float AnimStateTime;

        /// <summary>이동 블렌드 트리에 넣는 속도(m/s)입니다.</summary>
        public float MoveSpeed;

        /// <summary>휘두를 때마다 1씩 늘어납니다. 같은 베기가 한 적을 두 번 때리지 않게 구분합니다.</summary>
        public ushort SwingId;

        public byte ComboStep;
        public SnapshotFlags Flags;

        public readonly bool Has(SnapshotFlags flag) => (Flags & flag) != 0;
    }

    /// <summary>
    /// 본체(실시간)와 분신(녹화)이 똑같이 구현합니다. 히트박스와 체력은 이 계약만 보므로
    /// 둘을 구분하는 분기 없이 같은 코드로 판정합니다.
    /// </summary>
    public interface ISnapshotSource
    {
        ref readonly FrameSnapshot Current { get; }
    }
}
