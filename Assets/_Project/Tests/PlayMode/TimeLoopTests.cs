using System.Collections;
using System.Collections.Generic;
using EncoreOfShadows.Combat;
using EncoreOfShadows.TimeLoop;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

namespace EncoreOfShadows.Tests
{
    public sealed class TimeLoopTests : SandboxFixture
    {
        [Test]
        public void RingBuffer_OverwritesOldest_AndCopiesInOrder()
        {
            var buffer = new SnapshotRingBuffer(4);
            for (ushort i = 0; i < 7; i++)
            {
                buffer.Push(new FrameSnapshot { SwingId = i });
            }

            var recording = new LoopRecording(1);
            recording.CopyFrom(buffer, 0.02f);
            Assert.AreEqual(4, recording.Count);
            for (int i = 0; i < 4; i++)
            {
                Assert.AreEqual(3 + i, buffer[i].SwingId);
                Assert.AreEqual(3 + i, recording[i].SwingId);
            }
        }

        [UnityTest]
        public IEnumerator Recorder_KeepsOnlyTheLastTenSeconds()
        {
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            var positions = new List<Vector3>();
            Probe.Ticked += () => positions.Add(Player.transform.position);
            Input.Move = new Vector2(0.3f, 0f);
            yield return Ticks(560);

            Assert.AreEqual(500, Recorder.Buffer.Capacity, "50Hz에서 10초는 500틱입니다.");
            Assert.AreEqual(500, Recorder.Buffer.Count);
            Assert.AreEqual(positions[positions.Count - 1], Recorder.Buffer[499].Position);
            Assert.AreEqual(positions[positions.Count - 500], Recorder.Buffer[0].Position);
        }

        [UnityTest]
        public IEnumerator Echo_ReplaysEveryTickExactly()
        {
            var expected = new List<FrameSnapshot>();
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            void Record()
            {
                if (Recorder.IsRecording)
                {
                    expected.Add(Player.Current);
                }
            }

            Probe.Ticked += Record;
            yield return PerformRoutine();
            Probe.Ticked -= Record;

            Input.Move = Vector2.zero;
            yield return Rewind();
            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            int compared = 0;
            int hitboxTicks = 0;
            float worstError = 0f;
            Probe.Ticked += () =>
            {
                if (!echo.IsPlaying)
                {
                    return;
                }

                FrameSnapshot want = expected[echo.CurrentFrame];
                worstError = Mathf.Max(worstError, Vector3.Distance(want.Position, echo.transform.position));
                Assert.AreEqual(want.Flags, echo.Current.Flags, $"틱 {echo.CurrentFrame}의 판정 상태");
                Assert.AreEqual(want.AnimStateHash, echo.Current.AnimStateHash);
                hitboxTicks += echo.Current.Has(SnapshotFlags.HitboxActive) ? 1 : 0;
                compared++;
            };

            yield return Until(() => TimeLoop.ActiveEchoes.Count == 0, "분신 재생 종료");
            Assert.AreEqual(expected.Count, compared, "녹화한 틱을 하나도 빠뜨리지 않아야 합니다.");
            Assert.AreEqual(0f, worstError, "위치 오차가 없어야 합니다.");
            Assert.Greater(hitboxTicks, 0, "베기 판정이 재생되어야 합니다.");
        }

        [UnityTest]
        public IEnumerator Rewind_ReturnsBodyToLoopStart_AndRestoresTimeScale()
        {
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(2);
            Vector3 start = Recorder.Buffer[0].Position;
            Input.Move = new Vector2(1f, 0f);
            yield return Ticks(60);
            Input.Move = Vector2.zero;
            Assert.Greater(Vector3.Distance(start, Player.transform.position), 3f);

            Assert.IsTrue(TimeLoop.TryRewind());
            Assert.AreEqual(0f, Time.timeScale, "역행하는 동안 세계가 멈춰야 합니다.");
            yield return Until(() => !TimeLoop.IsRewinding, "역행 종료");
            Assert.AreEqual(1f, Time.timeScale);
            Assert.Less(Vector3.Distance(start, Player.transform.position), 0.1f);
        }

        [UnityTest]
        public IEnumerator FifthLoop_EvictsTheOldestEcho()
        {
            SetField(TimeLoop, "_rewindCooldown", 0f);
            var evicted = new List<GhostPlayerReplayer>();
            TimeLoop.EchoEnded += (echo, reason) =>
            {
                if (reason == EchoEndReason.Evicted)
                {
                    evicted.Add(echo);
                }
            };

            GhostPlayerReplayer first = null;
            for (int i = 0; i < 5; i++)
            {
                yield return Ticks(55 + i);
                yield return Rewind();
                first ??= TimeLoop.ActiveEchoes[0];
                Assert.AreEqual(Mathf.Min(i + 1, 4), TimeLoop.SlotCount);
            }

            Assert.AreEqual(4, TimeLoop.ActiveEchoes.Count, "본체까지 5인이 최대입니다.");
            Assert.AreEqual(1, evicted.Count);
            Assert.AreSame(first, evicted[0], "가장 오래된 분신이 사라져야 합니다.");
        }

        [UnityTest]
        public IEnumerator Echo_LifeFadesFromOneToZero_ThenDisappears()
        {
            yield return Ticks(80);
            yield return Rewind();
            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            float previous = echo.LifeNormalized;
            Assert.Greater(previous, 0.95f);
            while (echo.IsPlaying)
            {
                yield return new WaitForFixedUpdate();
                if (echo.IsPlaying)
                {
                    Assert.LessOrEqual(echo.LifeNormalized, previous + 0.0001f);
                    previous = echo.LifeNormalized;
                }
            }

            Assert.Less(previous, 0.05f);
            Assert.AreEqual(0, TimeLoop.ActiveEchoes.Count);
            Assert.IsFalse(echo.gameObject.activeSelf);
        }

        [UnityTest]
        public IEnumerator ExpiredEcho_CanBeRecalledWithinGrace()
        {
            SetField(TimeLoop, "_rewindCooldown", 0f);
            yield return Ticks(55);
            yield return Rewind();
            yield return Until(() => TimeLoop.ActiveEchoes.Count == 0, "분신 재생 종료");
            yield return Ticks(20);
            yield return Rewind();
            Assert.AreEqual(2, TimeLoop.ActiveEchoes.Count, "여유 시간 안에는 이전 루프도 함께 돌아옵니다.");
        }

        [UnityTest]
        public IEnumerator Rewind_IsBlocked_WhileCoolingDownOrTooShort()
        {
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(10);
            Assert.IsFalse(TimeLoop.TryRewind(), "기록이 너무 짧으면 역행할 수 없습니다.");
            yield return Ticks(50);
            yield return Rewind();
            yield return Ticks(55);
            Assert.Greater(TimeLoop.CooldownRemaining, 0f);
            Assert.IsFalse(TimeLoop.TryRewind(), "쿨타임 중에는 역행할 수 없습니다.");
        }

        /// <summary>이동, 3단 베기, 대시, 패링을 섞은 약 3초짜리 동작입니다.</summary>
        private IEnumerator PerformRoutine()
        {
            Input.Move = new Vector2(1f, 0.4f);
            yield return Ticks(25);
            for (int i = 0; i < 3; i++)
            {
                Input.Press(CombatButton.Attack);
                yield return Ticks(14);
            }

            yield return Ticks(20);
            Input.Move = new Vector2(-0.5f, 1f);
            Input.Press(CombatButton.Dash);
            yield return Ticks(20);
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Ticks(20);
            Input.GuardHeld = false;
            yield return Ticks(25);
        }
    }
}
