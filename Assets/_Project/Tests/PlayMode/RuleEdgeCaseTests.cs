using System.Collections;
using EncoreOfShadows.Combat;
using EncoreOfShadows.TimeLoop;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace EncoreOfShadows.Tests
{
    /// <summary>코드 검수에서 찾은 문제가 다시 생기지 않는지 지켜봅니다.</summary>
    public sealed class RuleEdgeCaseTests : SandboxFixture
    {
        [UnityTest]
        public IEnumerator LoopLongerThanCapacity_KeepsOlderEchoInSync()
        {
            SetField(TimeLoop, "_rewindCooldown", 0f);
            SetField(TimeLoop, "_loopDuration", 1f);
            SetField(TimeLoop, "_minimumLoopSeconds", 0.5f);
            Recorder.BeginLoop(1f);
            yield return Ticks(45);
            yield return Rewind();

            // 1초짜리 버퍼에 1.5초를 녹화하면 새 루프의 앞 0.5초가 사라집니다.
            yield return Ticks(75);
            int dropped = Recorder.Buffer.Dropped;
            Assert.Greater(dropped, 20);
            float expected = TimeLoop.ActiveEchoes.Count > 0 ? 0f : (45 - dropped) * Time.fixedDeltaTime;
            yield return Rewind();
            Assert.AreEqual(2, TimeLoop.ActiveEchoes.Count);
            float shorter = Mathf.Min(TimeLoop.ActiveEchoes[0].RemainingSeconds, TimeLoop.ActiveEchoes[1].RemainingSeconds);
            Assert.AreEqual(expected, shorter, 0.08f, "먼저 만든 분신도 같은 시각부터 시작해야 합니다.");
        }

        [UnityTest]
        public IEnumerator UnusedCooldownReduction_CarriesToNextRewind()
        {
            yield return Ticks(60);
            Assert.AreEqual(0f, TimeLoop.CooldownRemaining);
            TimeLoop.ReduceCooldown(0.4f);
            yield return Rewind();
            float reduced = TimeLoop.CooldownRemaining;
            yield return Until(() => TimeLoop.CanRewind, "다음 역행");
            yield return Rewind();
            Assert.AreEqual(0.4f, TimeLoop.CooldownRemaining - reduced, 0.05f, "남은 감소량은 한 번만 쓰입니다.");
        }

        [UnityTest]
        public IEnumerator StrikeBeforeRewind_DoesNotPairWithStrikeAfter()
        {
            DummyTarget target = CreateDummy(Player.transform.position + Player.transform.forward * 1.8f);
            int triggered = 0;
            Ensemble.EnsembleTriggered += _ => triggered++;
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            Input.Press(CombatButton.Attack);
            yield return Ticks(60);
            yield return Rewind();
            yield return Until(() => target.EchoHits == 1, "분신의 타격");
            SetField(TimeLoop, "_rewindCooldown", 0f);
            SetField(TimeLoop, "_cooldownReadyAt", 0f);
            SetField(TimeLoop, "_minimumLoopSeconds", 0.02f);
            yield return Rewind();

            // 두 분신이 다시 때리기 전에 본체만 먼저 때립니다.
            int echoHits = target.EchoHits;
            int bodyHits = target.BodyHits;
            foreach (GhostPlayerReplayer echo in TimeLoop.ActiveEchoes)
            {
                echo.Hitbox.enabled = false;
            }

            Input.Press(CombatButton.Attack);
            yield return Until(() => target.BodyHits > bodyHits, "본체의 타격");
            Assert.AreEqual(echoHits, target.EchoHits);
            Assert.AreEqual(0, triggered, "역행 전의 타격은 잊혀야 합니다.");
        }

        [UnityTest]
        public IEnumerator Dash_TravelsItsExactDistance()
        {
            Vector3 start = Player.transform.position;
            Input.Press(CombatButton.Dash);
            yield return Until(() => Player.State == CombatState.Dash, "대시 시작");
            yield return Until(() => Player.State != CombatState.Dash, "대시 끝");
            Vector3 moved = Player.transform.position - start;
            moved.y = 0f;
            Assert.AreEqual(4.8f, moved.magnitude, 0.05f);
        }

        [UnityTest]
        public IEnumerator HeldGuard_ResumesAfterDash_WithoutParry()
        {
            Input.GuardHeld = true;
            Input.Press(CombatButton.Dash);
            yield return Until(() => Player.State == CombatState.Dash, "대시 시작");
            yield return Until(() => Player.State != CombatState.Dash, "대시 끝");
            yield return Ticks(2);
            Assert.IsTrue(Player.Current.Has(SnapshotFlags.Guarding));
            Assert.IsFalse(Player.Current.Has(SnapshotFlags.Parrying), "패링은 새로 눌러야 나갑니다.");
        }

        [UnityTest]
        public IEnumerator Parry_WorksDuringPostHitInvulnerability()
        {
            DummyTarget attacker = CreateDummy(Player.transform.position + Player.transform.forward * 1.5f);
            Assert.AreEqual(DamageOutcome.Damaged, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 5f)));
            Assert.AreEqual(DamageOutcome.Evaded, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 5f)));
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => Player.Current.Has(SnapshotFlags.Parrying), "패링 자세");
            Assert.AreEqual(DamageOutcome.Parried, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 5f)));
        }

        [UnityTest]
        public IEnumerator ReenabledCausality_StillHearsLivingEchoesOnce()
        {
            DummyTarget attacker = CreateDummy(new Vector3(0f, 0f, 20f));
            int paradoxes = 0;
            Causality.ParadoxTriggered += _ => paradoxes++;
            yield return Ticks(60);
            yield return Rewind();
            Causality.enabled = false;
            Causality.enabled = true;
            yield return Ticks(3);
            TimeLoop.ActiveEchoes[0].Health.ReceiveDamage(MeleeFrom(attacker, 9999f));
            Assert.AreEqual(1, paradoxes);
        }

        [UnityTest]
        public IEnumerator SlashTrail_FadesWhileTimeIsStopped()
        {
            Renderer trail = System.Array.Find(
                Player.GetComponentsInChildren<Renderer>(true), candidate => candidate.name == "SlashTrail");
            Assert.IsNotNull(trail);
            yield return Ticks(60);
            Input.Press(CombatButton.Attack);
            yield return Until(() => trail.enabled, "검기 등장");
            yield return Until(() => !Player.Current.Has(SnapshotFlags.HitboxActive), "판정 종료");
            Assert.IsTrue(trail.enabled, "판정이 끝난 직후에는 검기가 남아 있어야 합니다.");
            Core.TimeScaleService.SetRequest(Juice, 0f);
            float deadline = Time.realtimeSinceStartup + 2f;
            while (trail.enabled && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }

            Core.TimeScaleService.ClearRequest(Juice);
            Assert.IsFalse(trail.enabled, "시간이 멈춰도 검기는 사라져야 합니다.");
        }

        [UnityTest]
        public IEnumerator MeleeTelegraph_SurvivesATimeStopOnItsFirstFrame()
        {
            Renderer decal = System.Array.Find(
                Enemy.GetComponentsInChildren<Renderer>(true), candidate => candidate.name == "StrikeTelegraph");
            Enemy.transform.position = Player.transform.position + new Vector3(2f, 0f, 0f);
            Enemy.PhaseChanged += (phase, _) =>
            {
                if (phase == EnemyPhase.Windup)
                {
                    Core.TimeScaleService.SetRequest(Juice, 0f);
                }
            };
            Enemy.gameObject.SetActive(true);
            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            for (int i = 0; i < 5; i++)
            {
                yield return null;
            }

            Core.TimeScaleService.ClearRequest(Juice);
            yield return Ticks(5);
            Assert.IsTrue(Enemy.IsThreatening);
            Assert.IsTrue(decal.enabled, "시간이 멈춘 프레임에 시작한 예고도 보여야 합니다.");
        }

        [UnityTest]
        public IEnumerator MeleeTelegraph_ShowsOnlyBeforeASlam()
        {
            Renderer decal = System.Array.Find(
                Enemy.GetComponentsInChildren<Renderer>(true), candidate => candidate.name == "StrikeTelegraph");
            Assert.IsNotNull(decal);
            Enemy.transform.position = Player.transform.position + new Vector3(6f, 0f, 0f);
            Enemy.gameObject.SetActive(true);
            yield return Until(() => Enemy.IsThreatening && Enemy.AttackIsRanged, "원거리 공격 예고");
            yield return Ticks(5);
            Assert.IsFalse(decal.enabled, "탄을 쏠 때는 바닥 예고가 없어야 합니다.");
            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            yield return Ticks(5);
            Assert.IsTrue(decal.enabled);
            Enemy.Stagger(1f);
            yield return Ticks(15);
            Assert.IsFalse(decal.enabled, "공격이 끊기면 예고도 사라져야 합니다.");
        }

        [UnityTest]
        public IEnumerator CancelledTelegraph_DoesNotLookLikeAStrike()
        {
            Renderer decal = System.Array.Find(
                Enemy.GetComponentsInChildren<Renderer>(true), candidate => candidate.name == "StrikeTelegraph");
            Enemy.transform.position = Player.transform.position + new Vector3(2f, 0f, 0f);
            Enemy.gameObject.SetActive(true);
            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            yield return Ticks(8);
            Enemy.Stagger(1f);
            yield return null;
            yield return null;
            var properties = new MaterialPropertyBlock();
            decal.GetPropertyBlock(properties);
            Assert.IsTrue(decal.enabled);
            Assert.Less(properties.GetFloat("_Fill"), 0.6f, "끊긴 예고가 가득 차 보이면 안 됩니다.");
        }

        [UnityTest]
        public IEnumerator EchoSlash_DoesNotFollowItThroughARewind()
        {
            SetField(TimeLoop, "_rewindCooldown", 0f);
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(20);
            Input.Press(CombatButton.Attack);
            yield return Ticks(60);
            yield return Rewind();
            SetField(TimeLoop, "_minimumLoopSeconds", 0.02f);
            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            Renderer trail = System.Array.Find(
                echo.GetComponentsInChildren<Renderer>(true), candidate => candidate.name == "SlashTrail");
            yield return Until(() => echo.Current.Has(SnapshotFlags.HitboxActive) && trail.enabled, "분신의 검기");
            yield return Rewind();
            Assert.AreSame(echo, TimeLoop.ActiveEchoes[0]);
            Assert.IsFalse(trail.enabled, "루프 시작 자리에 검기가 다시 나타나면 안 됩니다.");
        }

        [UnityTest]
        public IEnumerator ExpiredEchoes_AreNotCounted()
        {
            SetField(TimeLoop, "_recallGraceSeconds", 0.4f);
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(60);
            yield return Rewind();
            yield return Until(() => TimeLoop.ActiveEchoes.Count == 0, "재생 종료");
            Assert.AreEqual(1, TimeLoop.SlotCount, "여유 시간 안에는 다시 불러올 수 있습니다.");
            yield return Ticks(30);
            Assert.AreEqual(0, TimeLoop.SlotCount);
        }

        [UnityTest]
        public IEnumerator DashOutOfGuard_KeepsParryRecastDelay()
        {
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => Player.Current.Has(SnapshotFlags.Parrying), "패링");
            Input.GuardHeld = false;
            Input.Press(CombatButton.Dash);
            yield return Until(() => Player.State == CombatState.Dash, "대시");
            yield return Until(() => Player.State == CombatState.Locomotion, "대시 종료");
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => Player.State == CombatState.Guard, "다시 방어");
            yield return Ticks(2);
            Assert.IsFalse(Player.Current.Has(SnapshotFlags.Parrying), "대시로 끊어도 연달아 패링할 수 없습니다.");
        }

        [UnityTest]
        public IEnumerator Ensemble_WaitsForEchoesThatHaveNotStruckYet()
        {
            CreateDummy(Player.transform.position + Player.transform.forward * 1.8f);
            SetField(TimeLoop, "_rewindCooldown", 0f);
            int participants = 0;
            Ensemble.EnsembleTriggered += result => participants = result.Participants.Count;

            // 늦게 때리는 긴 분신
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(60);
            Input.Press(CombatButton.Attack);
            yield return Ticks(60);
            yield return Rewind();

            // 먼저 때리고 곧 끝나는 짧은 분신
            yield return Ticks(48);
            Input.Press(CombatButton.Attack);
            yield return Ticks(8);
            yield return Rewind();
            Assert.AreEqual(0, participants);

            // 짧은 분신이 사라진 뒤, 긴 분신보다 조금 먼저 본체가 때립니다.
            yield return Ticks(58);
            Assert.AreEqual(1, TimeLoop.ActiveEchoes.Count);
            Input.Press(CombatButton.Attack);
            yield return Until(() => participants > 0, "앙상블");
            Assert.AreEqual(3, participants);
        }

        [UnityTest]
        public IEnumerator GuardingBody_IsStruckBeforeTheEchoCollapses()
        {
            DummyTarget attacker = CreateDummy(new Vector3(0f, 0f, 20f));
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(200);
            yield return Rewind();
            TimeLoop.ActiveEchoes[0].Health.ReceiveDamage(MeleeFrom(attacker, 25f));
            Enemy.transform.position = Player.transform.position + Player.transform.forward * 1.6f;
            Enemy.gameObject.SetActive(true);
            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            Player.transform.rotation = Quaternion.LookRotation(Enemy.transform.position - Player.transform.position);
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => !Enemy.IsThreatening, "타격");
            Assert.AreEqual(0, TimeLoop.ActiveEchoes.Count, "분신은 쓰러져야 합니다.");
            Assert.AreEqual(34f, PlayerHealth.MaxHealth - PlayerHealth.CurrentHealth, 0.01f, "막은 피해 4와 역풍 30입니다.");
        }

        [UnityTest]
        public IEnumerator ParryingBody_DeflectsAProjectileThatAlsoTouchesAnEcho()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<DeflectableProjectile>(
                "Assets/_Project/Prefabs/P_DeflectableProjectile.prefab");
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(200);
            yield return Rewind();
            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            Vector3 forward = Player.transform.forward;
            DummyTarget shooter = CreateDummy(Player.transform.position + forward * 6f);
            DeflectableProjectile projectile = Object.Instantiate(prefab);
            bool released = false;
            projectile.Launch(shooter, shooter.AimPoint - forward, -forward, _ => released = true);
            yield return Until(() => Vector3.Distance(projectile.transform.position, Player.TetherPoint) < 1.4f, "투사체 접근");
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => released, "투사체 소멸");
            Assert.AreEqual(1, shooter.BodyHits);
            Assert.AreEqual(echo.Health.MaxHealth, echo.Health.CurrentHealth, "겹쳐 선 분신이 대신 맞으면 안 됩니다.");
        }

        [UnityTest]
        public IEnumerator ParryingBody_ShieldsTheEchoBesideIt()
        {
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            yield return Ticks(200);
            yield return Rewind();
            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            float echoHealth = echo.Health.CurrentHealth;
            Enemy.transform.position = Player.transform.position + Player.transform.forward * 1.6f;
            Enemy.gameObject.SetActive(true);
            yield return Until(() => Enemy.IsThreatening && !Enemy.AttackIsRanged, "근접 공격 예고");
            Player.transform.rotation = Quaternion.LookRotation(Enemy.transform.position - Player.transform.position);
            yield return Ticks(26);
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => !Enemy.IsThreatening, "타격");
            Assert.IsTrue(echo.IsPlaying);
            Assert.AreEqual(echoHealth, echo.Health.CurrentHealth, "본체의 패링이 분신까지 지켜야 합니다.");
            Assert.AreEqual(PlayerHealth.MaxHealth, PlayerHealth.CurrentHealth);
        }
    }
}
