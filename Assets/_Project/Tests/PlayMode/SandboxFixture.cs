using System;
using System.Collections;
using System.Reflection;
using EncoreOfShadows.Causality;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Juice;
using EncoreOfShadows.TimeLoop;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.Tests
{
    /// <summary>실제 연습장 씬을 불러와 입력만 대본으로 바꿔 끼웁니다. 배선 오류도 함께 잡힙니다.</summary>
    public abstract class SandboxFixture
    {
        private const string SCENE_PATH = "Assets/_Project/Scenes/Sandbox.unity";
        private const float TIMEOUT_REALTIME = 20f;

        protected ShadowCombatController Player;
        protected CausalityHealth PlayerHealth;
        protected GhostRecorder Recorder;
        protected TimeLoopManager TimeLoop;
        protected EnsembleSystem Ensemble;
        protected CausalityHealthSystem Causality;
        protected LoopJuiceManager Juice;
        protected SparringEnemy Enemy;
        protected ScriptedInput Input;
        protected TickProbe Probe;

        [UnitySetUp]
        public IEnumerator LoadSandbox()
        {
            // 한 프레임을 물리 한 틱으로 고정해 실제 시간보다 빠르게, 그리고 매번 똑같이 돌립니다.
            Time.captureDeltaTime = Time.fixedDeltaTime;
            yield return EditorSceneManager.LoadSceneAsyncInPlayMode(
                SCENE_PATH, new LoadSceneParameters(LoadSceneMode.Single));

            Player = Object.FindFirstObjectByType<ShadowCombatController>();
            PlayerHealth = Player.GetComponent<CausalityHealth>();
            Recorder = Player.GetComponent<GhostRecorder>();
            TimeLoop = Object.FindFirstObjectByType<TimeLoopManager>();
            Ensemble = Object.FindFirstObjectByType<EnsembleSystem>();
            Causality = Object.FindFirstObjectByType<CausalityHealthSystem>();
            Juice = Object.FindFirstObjectByType<LoopJuiceManager>();
            Enemy = Object.FindFirstObjectByType<SparringEnemy>();
            Enemy.gameObject.SetActive(false);

            Input = new ScriptedInput();
            Player.GetComponent<PlayerInputReader>().enabled = false;
            Player.SetInput(Input);
            Probe = new GameObject("TickProbe").AddComponent<TickProbe>();
            yield return Ticks(5);
        }

        [TearDown]
        public void RestoreTime()
        {
            Time.captureDeltaTime = 0f;
            Core.TimeScaleService.ClearRequest(TimeLoop);
            Core.TimeScaleService.ClearRequest(Juice);
        }

        protected static IEnumerator Ticks(int count)
        {
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForFixedUpdate();
            }
        }

        protected static IEnumerator Until(Func<bool> condition, string what)
        {
            float deadline = Time.realtimeSinceStartup + TIMEOUT_REALTIME;
            while (!condition())
            {
                Assert.Less(Time.realtimeSinceStartup, deadline, $"시간 초과: {what}");
                yield return null;
            }
        }

        /// <summary>역행을 시작하고 끝날 때까지 기다립니다.</summary>
        protected IEnumerator Rewind()
        {
            Assert.IsTrue(TimeLoop.TryRewind(), "역행을 시작할 수 있어야 합니다.");
            yield return Until(() => !TimeLoop.IsRewinding, "역행 종료");
        }

        protected static void SetField(object target, string name, object value)
        {
            FieldInfo field = target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(field, $"{target.GetType().Name}.{name}");
            field.SetValue(target, value);
        }

        protected DamageInfo MeleeFrom(DummyTarget attacker, float amount)
        {
            Vector3 direction = Player.transform.position - attacker.transform.position;
            direction.y = 0f;
            return new DamageInfo(amount, DamageKind.Melee, attacker, attacker.AimPoint, direction.normalized);
        }

        protected static DummyTarget CreateDummy(Vector3 position)
        {
            var holder = new GameObject("Dummy");
            holder.transform.position = position;
            var box = holder.AddComponent<BoxCollider>();
            box.center = Vector3.up;
            box.size = new Vector3(1f, 2f, 1f);
            box.isTrigger = true;
            Physics.SyncTransforms();
            return holder.AddComponent<DummyTarget>();
        }
    }

    public sealed class ScriptedInput : ICombatInput
    {
        private readonly bool[] _pressed = new bool[4];

        public Vector2 Move { get; set; }
        public bool GuardHeld { get; set; }

        public void Press(CombatButton button) => _pressed[(int)button] = true;

        public bool TryConsume(CombatButton button)
        {
            bool pressed = _pressed[(int)button];
            _pressed[(int)button] = false;
            return pressed;
        }

        public bool TryGetPointer(out Vector2 screenPosition)
        {
            screenPosition = default;
            return false;
        }
    }

    /// <summary>모든 시스템이 끝난 뒤 틱마다 호출됩니다.</summary>
    [DefaultExecutionOrder(1000)]
    public sealed class TickProbe : MonoBehaviour
    {
        public event Action Ticked;

        private void FixedUpdate() => Ticked?.Invoke();
    }

    public sealed class DummyTarget : MonoBehaviour, IDamageable, ICombatActor, IThreatSource
    {
        private Collider[] _colliders;

        public float DamageTaken { get; private set; }
        public float EnsembleDamageTaken { get; private set; }
        public int EchoHits { get; private set; }
        public int BodyHits { get; private set; }
        public ICombatActor CurrentTarget { get; set; }
        public bool IsThreatening { get; set; }
        public Vector3 ThreatPosition => transform.position;
        public ICombatActor Actor => this;
        public bool IsAlive => true;
        public Vector3 AimPoint => transform.position + Vector3.up;
        public Transform Transform => transform;
        public CombatFaction Faction => CombatFaction.Enemy;
        public bool IsEcho => false;
        public Vector3 TetherPoint => AimPoint;

        private void OnEnable()
        {
            _colliders = GetComponents<Collider>();
            DamageableRegistry.Register(this, _colliders);
        }

        private void OnDisable() => DamageableRegistry.Unregister(this, _colliders);

        public DamageOutcome ReceiveDamage(in DamageInfo info)
        {
            DamageTaken += info.Amount;
            if (info.Kind == DamageKind.Ensemble)
            {
                EnsembleDamageTaken += info.Amount;
            }
            else if (info.Attacker.IsEcho)
            {
                EchoHits++;
            }
            else
            {
                BodyHits++;
            }

            return DamageOutcome.Damaged;
        }
    }
}
