using System.Collections;
using System.Collections.Generic;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Core;
using EncoreOfShadows.TimeLoop;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace EncoreOfShadows.Tests
{
    public sealed class CombatRulesTests : SandboxFixture
    {
        private const int STRIKE_TICK = 20;

        [UnityTest]
        public IEnumerator Combo_AdvancesThroughThreeSteps_ThenWraps()
        {
            var steps = new List<int>();
            Player.SwingStarted += steps.Add;
            for (int i = 0; i < 4; i++)
            {
                Input.Press(CombatButton.Attack);
                yield return Until(() => steps.Count == i + 1, $"{i + 1}번째 베기");
            }

            CollectionAssert.AreEqual(new[] { 0, 1, 2, 0 }, steps);
        }

        [UnityTest]
        public IEnumerator Dash_GrantsInvulnerability_AtItsStart()
        {
            DummyTarget attacker = CreateDummy(new Vector3(0f, 0f, 20f));
            Input.Press(CombatButton.Dash);
            yield return Ticks(2);
            Assert.AreEqual(CombatState.Dash, Player.State);
            Assert.AreEqual(DamageOutcome.Evaded, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 10f)));
            Assert.AreEqual(PlayerHealth.MaxHealth, PlayerHealth.CurrentHealth);
        }

        [UnityTest]
        public IEnumerator EchoDeath_CausesParadox_OnTheBody()
        {
            DummyTarget attacker = CreateDummy(new Vector3(0f, 0f, 20f));
            int paradoxes = 0;
            Causality.ParadoxTriggered += _ => paradoxes++;
            yield return Ticks(60);
            yield return Rewind();
            yield return Ticks(3);

            GhostPlayerReplayer echo = TimeLoop.ActiveEchoes[0];
            Assert.AreEqual(DamageOutcome.Killed, echo.Health.ReceiveDamage(MeleeFrom(attacker, 9999f)));
            Assert.AreEqual(1, paradoxes);
            Assert.AreEqual(0, TimeLoop.SlotCount, "무너진 루프는 다시 돌아오지 않습니다.");
            Assert.AreEqual(PlayerHealth.MaxHealth * 0.7f, PlayerHealth.CurrentHealth, 0.01f);
            Assert.AreEqual(CombatState.Stunned, Player.State);
            yield return Until(() => Player.State == CombatState.Locomotion, "경직 해제");
        }

        [UnityTest]
        public IEnumerator Parry_NearThreatenedEcho_GrantsGuardianBonus()
        {
            DummyTarget attacker = CreateDummy(Player.transform.position + Player.transform.forward * 1.5f);
            GhostPlayerReplayer saved = null;
            Causality.GuardianTriggered += echo => saved = echo;
            yield return Ticks(60);
            yield return Rewind();
            attacker.CurrentTarget = TimeLoop.ActiveEchoes[0];
            float cooldown = TimeLoop.CooldownRemaining;
            float gauge = Ensemble.Gauge;

            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => Player.Current.Has(SnapshotFlags.Parrying), "패링 자세");
            cooldown = TimeLoop.CooldownRemaining;
            Assert.AreEqual(DamageOutcome.Parried, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 30f)));
            Assert.AreSame(TimeLoop.ActiveEchoes[0], saved);
            Assert.AreEqual(Mathf.Max(0f, cooldown - 1.5f), TimeLoop.CooldownRemaining, 0.01f);
            Assert.AreEqual(gauge + 20f, Ensemble.Gauge, 0.01f);
            Assert.AreEqual(PlayerHealth.MaxHealth, PlayerHealth.CurrentHealth);
        }

        [UnityTest]
        public IEnumerator Parry_WithNoEchoInDanger_GrantsNothing()
        {
            DummyTarget attacker = CreateDummy(Player.transform.position + Player.transform.forward * 1.5f);
            int bonuses = 0;
            Causality.GuardianTriggered += _ => bonuses++;
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => Player.Current.Has(SnapshotFlags.Parrying), "패링 자세");
            Assert.AreEqual(DamageOutcome.Parried, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 30f)));
            Assert.AreEqual(0, bonuses);
        }

        [UnityTest]
        public IEnumerator Guard_AfterParryWindow_ReducesDamage()
        {
            DummyTarget attacker = CreateDummy(Player.transform.position + Player.transform.forward * 1.5f);
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Ticks(20);
            Assert.AreEqual(DamageOutcome.Guarded, PlayerHealth.ReceiveDamage(MeleeFrom(attacker, 50f)));
            Assert.AreEqual(PlayerHealth.MaxHealth - 10f, PlayerHealth.CurrentHealth, 0.01f);
        }

        [UnityTest]
        public IEnumerator BodyAndFourEchoes_TriggerOneFivePersonEnsemble()
        {
            SetField(TimeLoop, "_rewindCooldown", 0f);
            DummyTarget target = CreateDummy(Player.transform.position + Player.transform.forward * 1.8f);
            var participantCounts = new List<int>();
            float slowest = 1f;
            Ensemble.EnsembleTriggered += result => participantCounts.Add(result.Participants.Count);
            for (int loop = 0; loop < 5; loop++)
            {
                Recorder.BeginLoop(TimeLoop.LoopDuration);
                participantCounts.Clear();
                target.transform.position = Player.transform.position + Player.transform.forward * 1.8f;
                Physics.SyncTransforms();
                yield return Ticks(STRIKE_TICK);
                Input.Press(CombatButton.Attack);
                for (int i = 0; i < 40; i++)
                {
                    yield return null;
                    slowest = Mathf.Min(slowest, Time.timeScale);
                }

                Assert.AreEqual(loop == 0 ? 0 : 1, participantCounts.Count, $"루프 {loop + 1}의 앙상블 횟수");
                if (loop > 0)
                {
                    Assert.AreEqual(loop + 1, participantCounts[0], "본체와 모든 분신이 참여해야 합니다.");
                }

                yield return Until(() => Recorder.RecordedSeconds >= 1f, "최소 녹화 시간");
                if (loop < 4)
                {
                    yield return Rewind();
                }
            }

            Assert.Greater(target.EnsembleDamageTaken, 0f);
            Assert.Less(slowest, 0.05f, "히트스톱이 걸려야 합니다.");
            yield return Until(() => Mathf.Approximately(Time.timeScale, 1f), "히트스톱 해제");
        }

        [UnityTest]
        public IEnumerator StrikesOutsideTheWindow_DoNotTriggerEnsemble()
        {
            DummyTarget target = CreateDummy(Player.transform.position + Player.transform.forward * 1.8f);
            int triggered = 0;
            Ensemble.EnsembleTriggered += _ => triggered++;
            Recorder.BeginLoop(TimeLoop.LoopDuration);
            Input.Press(CombatButton.Attack);
            yield return Ticks(70);
            yield return Rewind();
            yield return Until(() => target.EchoHits > 0, "분신의 타격");
            Assert.AreEqual(1, target.EchoHits);
            yield return Ticks(30);
            Input.Press(CombatButton.Attack);
            yield return Until(() => target.BodyHits == 2, "본체의 늦은 타격");
            yield return Ticks(20);
            Assert.AreEqual(0, triggered);
        }

        [UnityTest]
        public IEnumerator OverlappingFreezes_AlwaysReturnToNormalSpeed()
        {
            yield return Ticks(60);
            Juice.RequestHitStop(0.5f, 0.02f);
            Assert.IsTrue(TimeLoop.TryRewind());
            Assert.AreEqual(0f, Time.timeScale);
            yield return Until(() => !TimeLoop.IsRewinding && !Juice.IsHitStopped, "정지 해제");
            Assert.AreEqual(1f, Time.timeScale);
            Assert.AreEqual(0, TimeScaleService.ActiveRequestCount);
        }

        [UnityTest]
        public IEnumerator ParriedProjectile_FliesBackToItsShooter()
        {
            var prefab = AssetDatabase.LoadAssetAtPath<DeflectableProjectile>(
                "Assets/_Project/Prefabs/P_DeflectableProjectile.prefab");
            Vector3 forward = Player.transform.forward;
            DummyTarget shooter = CreateDummy(Player.transform.position + forward * 6f);
            DeflectableProjectile projectile = Object.Instantiate(prefab);
            bool released = false;
            projectile.Launch(shooter, shooter.AimPoint - forward, -forward, _ => released = true);
            yield return Until(() => Vector3.Distance(projectile.transform.position, Player.TetherPoint) < 1.4f, "투사체 접근");
            Input.GuardHeld = true;
            Input.Press(CombatButton.Guard);
            yield return Until(() => released, "투사체 소멸");
            Assert.AreEqual(1, shooter.BodyHits, "튕긴 투사체는 본체의 공격으로 셉니다.");
            Assert.AreEqual(28f, shooter.DamageTaken, 0.01f);
            Assert.AreEqual(PlayerHealth.MaxHealth, PlayerHealth.CurrentHealth);
        }

        [UnityTest]
        public IEnumerator SparringEnemy_FightsWithoutErrors()
        {
            Enemy.gameObject.SetActive(true);
            yield return Ticks(500);
            Assert.Less(PlayerHealth.CurrentHealth, PlayerHealth.MaxHealth, "가만히 있으면 맞아야 합니다.");
        }

        [Test]
        public void GhostShader_CompilesForThisPlatform()
        {
            Shader shader = Shader.Find("EncoreOfShadows/ShadowEchoGhost");
            Assert.IsNotNull(shader);
            var material = new Material(shader);
            for (int pass = 0; pass < material.passCount; pass++)
            {
                ShaderUtil.CompilePass(material, pass, true);
            }

            Object.DestroyImmediate(material);
            Assert.IsFalse(ShaderUtil.ShaderHasError(shader));
            Assert.AreEqual(0, ShaderUtil.GetShaderMessageCount(shader));
        }
    }
}
