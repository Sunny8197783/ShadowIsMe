using System;
using System.Linq;
using EncoreOfShadows.Causality;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Data;
using EncoreOfShadows.Juice;
using EncoreOfShadows.TimeLoop;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>모델과 재질을 규칙 컴포넌트에 연결해 프리팹을 만듭니다.</summary>
    internal sealed class SandboxAssets
    {
        private const string PREFABS = "Assets/_Project/Prefabs";
        private const string COMBO_PATH = "Assets/_Project/Settings/ComboData_Shadow.asset";
        private const float RUN_SPEED = 7.5f;
        private const float SENTINEL_WALK_SPEED = 2.4f;
        private const float SENTINEL_SCALE = 0.9f;

        public ComboData Combo { get; private set; }
        public SandboxMaterials Materials { get; private set; }
        public GameObject Player { get; private set; }
        public GameObject Echo { get; private set; }
        public GameObject Enemy { get; private set; }
        public GameObject Finisher { get; private set; }

        private AnimatorController _heroAnimator;

        public static SandboxAssets Build()
        {
            ProjectBootstrap.EnsureFolder(PREFABS);
            var assets = new SandboxAssets { Combo = LoadOrCreateCombo(), Materials = SandboxMaterials.Build() };
            assets._heroAnimator = CharacterAnimators.BuildHero(RUN_SPEED);
            BladePathBaker.Validate(assets.Combo, assets._heroAnimator);
            assets.Finisher = assets.BuildFinisher();
            assets.Player = assets.BuildPlayer();
            assets.Echo = assets.BuildEcho();
            assets.Enemy = assets.BuildEnemy(assets.BuildProjectile());
            return assets;
        }

        private static ComboData LoadOrCreateCombo()
        {
            var combo = AssetDatabase.LoadAssetAtPath<ComboData>(COMBO_PATH);
            if (combo == null)
            {
                combo = ScriptableObject.CreateInstance<ComboData>();
                AssetDatabase.CreateAsset(combo, COMBO_PATH);
            }

            return combo;
        }

        private GameObject BuildPlayer()
        {
            var root = new GameObject("P_Player");
            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 0.97f, 0f);
            controller.height = 1.9f;
            controller.radius = 0.35f;
            root.AddComponent<PlayerInputReader>();
            var combat = root.AddComponent<ShadowCombatController>();
            root.AddComponent<GhostRecorder>();
            root.AddComponent<CausalityHealth>();
            var hitbox = root.AddComponent<AttackHitbox>();

            Transform visual = BuildHeroVisual(root.transform, out Animator animator, out Renderer body);
            FieldWiring.Assign(combat, "_combo", Combo);
            FieldWiring.Assign(combat, "_visualRoot", visual);
            FieldWiring.Assign(combat, "_snapshotAnimator._animator", animator);
            FieldWiring.AssignFloat(combat, "_moveSpeed", RUN_SPEED);
            FieldWiring.Assign(hitbox, "_combo", Combo);
            AddSwing(root, visual, animator, new Color(1f, 0.22f, 0.03f, 1f), new Color(0.9f, 0.02f, 0.01f, 0f));
            root.AddComponent<BodyPresence>();
            AddAccent((SkinnedMeshRenderer)body, Materials.BodyAccent);
            AddAfterimage(root, body, Materials.PlayerAfterimage, 0.2f);

            // 어두운 무대에서도 본체의 실루엣이 먼저 눈에 들어오도록 따라다니는 따뜻한 빛입니다.
            AddLight(visual, "KeyLight", new Vector3(0.5f, 2.6f, 0.4f), new Color(1f, 0.74f, 0.5f), 12f, 5.5f);
            return Save(root);
        }

        private GameObject BuildEcho()
        {
            var root = new GameObject("P_ShadowClone");
            var rigidbody = root.AddComponent<Rigidbody>();
            rigidbody.isKinematic = true;
            rigidbody.useGravity = false;
            var capsule = root.AddComponent<CapsuleCollider>();
            capsule.center = new Vector3(0f, 0.97f, 0f);
            capsule.height = 1.9f;
            capsule.radius = 0.35f;
            capsule.isTrigger = true;
            var replayer = root.AddComponent<GhostPlayerReplayer>();
            var health = root.AddComponent<CausalityHealth>();
            var hitbox = root.AddComponent<AttackHitbox>();

            Transform visual = BuildHeroVisual(root.transform, out Animator animator, out Renderer body);
            body.sharedMaterials = Enumerable.Repeat(Materials.Ghost, body.sharedMaterials.Length).ToArray();
            body.shadowCastingMode = ShadowCastingMode.Off;
            body.receiveShadows = false;
            FieldWiring.Assign(replayer, "_visualRoot", visual);
            FieldWiring.Assign(replayer, "_snapshotAnimator._animator", animator);
            FieldWiring.AssignArray(replayer, "_ghostRenderers", body);
            FieldWiring.AssignFloat(health, "_maxHealth", 40f);
            FieldWiring.Assign(hitbox, "_combo", Combo);
            FieldWiring.AssignFloat(hitbox, "_damageMultiplier", 0.6f);
            AddSwing(root, visual, animator, new Color(0.24f, 0.56f, 1f, 0.8f), new Color(0.45f, 0.1f, 1f, 0f));
            AddAfterimage(root, body, Materials.Ghost, 0.24f);
            AddLight(visual, "EchoLight", new Vector3(0f, 1.1f, 0f), new Color(0.3f, 0.45f, 1f), 1.8f, 3.6f);
            return Save(root);
        }

        private GameObject BuildEnemy(GameObject projectile)
        {
            var root = new GameObject("P_SparringEnemy");
            var controller = root.AddComponent<CharacterController>();
            controller.center = new Vector3(0f, 1.25f, 0f);
            controller.height = 2.4f;
            controller.radius = 0.75f;
            var enemy = root.AddComponent<SparringEnemy>();
            var presenter = root.AddComponent<EnemyPresenter>();

            GameObject model = Model("SK_BellSentinel", root.transform, CharacterAnimators.BuildSentinel(SENTINEL_WALK_SPEED));
            model.transform.localScale *= SENTINEL_SCALE;
            FieldWiring.Assign(presenter, "_animator", model.GetComponent<Animator>());
            FieldWiring.Assign(presenter, "_bodyRenderer", model.GetComponentInChildren<SkinnedMeshRenderer>());
            AddAccent(model.GetComponentInChildren<SkinnedMeshRenderer>(), Materials.EnemyAccent);
            FieldWiring.AssignFloat(enemy, "_moveSpeed", SENTINEL_WALK_SPEED);
            FieldWiring.AssignFloat(enemy, "_meleeRange", 2.6f);
            FieldWiring.AssignFloat(enemy, "_strikeRadius", 1.9f);
            AddTelegraph(root);
            FieldWiring.Assign(enemy, "_projectilePrefab", projectile.GetComponent<DeflectableProjectile>());
            return Save(root);
        }

        private GameObject BuildProjectile()
        {
            var root = new GameObject("P_DeflectableProjectile");
            root.AddComponent<DeflectableProjectile>();
            GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            orb.name = "Orb";
            Object.DestroyImmediate(orb.GetComponent<Collider>());
            orb.transform.SetParent(root.transform, false);
            orb.transform.localScale = new Vector3(0.38f, 0.38f, 0.52f);
            var core = orb.GetComponent<Renderer>();
            core.sharedMaterial = Materials.Projectile;
            core.shadowCastingMode = ShadowCastingMode.Off;

            var trail = root.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Materials.EnergyLine;
            trail.time = 0.28f;
            trail.widthMultiplier = 0.5f;
            trail.widthCurve = AnimationCurve.EaseInOut(0f, 1f, 1f, 0f);
            trail.minVertexDistance = 0.12f;
            trail.shadowCastingMode = ShadowCastingMode.Off;

            var presenter = root.AddComponent<ProjectilePresenter>();
            FieldWiring.Assign(presenter, "_core", core);
            FieldWiring.Assign(presenter, "_trail", trail);
            FieldWiring.Assign(
                presenter, "_light", AddLight(root.transform, "Glow", Vector3.zero, new Color(0.3f, 1f, 0.2f), 5f, 4f));
            return Save(root);
        }

        private GameObject BuildFinisher()
        {
            var root = new GameObject("P_EnsembleFinisher");
            var finisher = root.AddComponent<EnsembleFinisherVfx>();
            FieldWiring.Assign(finisher, "_lineMaterial", Materials.EnergyLine);
            FieldWiring.Assign(finisher, "_runeMaterial", Materials.RuneRing);
            FieldWiring.AssignFloat(finisher, "_tetherWidth", 0.26f);
            FieldWiring.AssignFloat(finisher, "_circleWidth", 0.22f);
            return Save(root);
        }

        private Transform BuildHeroVisual(Transform root, out Animator animator, out Renderer body)
        {
            Transform visual = new GameObject("VisualRoot").transform;
            visual.SetParent(root, false);
            GameObject model = Model("SK_Encore", visual, _heroAnimator);
            animator = model.GetComponent<Animator>();
            body = model.GetComponentInChildren<SkinnedMeshRenderer>();
            return visual;
        }

        /// <summary>같은 뼈를 쓰는 렌더러를 하나 더 두어 윤곽광을 덧그립니다. 재질을 덧붙이면 마지막 부위에만 칠해집니다.</summary>
        private static void AddAccent(SkinnedMeshRenderer body, Material material)
        {
            var holder = new GameObject("Accent");
            holder.transform.SetParent(body.transform.parent, false);
            holder.transform.SetLocalPositionAndRotation(body.transform.localPosition, body.transform.localRotation);
            holder.transform.localScale = body.transform.localScale;
            var accent = holder.AddComponent<SkinnedMeshRenderer>();
            accent.sharedMesh = body.sharedMesh;
            accent.bones = body.bones;
            accent.rootBone = body.rootBone;
            accent.localBounds = body.localBounds;
            accent.sharedMaterials = Enumerable.Repeat(material, body.sharedMaterials.Length).ToArray();
            accent.shadowCastingMode = ShadowCastingMode.Off;
            accent.receiveShadows = false;
        }

        private static GameObject Model(string name, Transform parent, AnimatorController controller)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{SandboxMaterials.MODELS}/{name}.fbx");
            if (source == null)
            {
                throw new InvalidOperationException($"모델을 찾을 수 없습니다: {name}");
            }

            var model = (GameObject)PrefabUtility.InstantiatePrefab(source);
            model.transform.SetParent(parent, false);
            Animator animator = model.TryGetComponent(out Animator existing) ? existing : model.AddComponent<Animator>();
            animator.runtimeAnimatorController = controller;
            animator.applyRootMotion = false;
            return model;
        }

        private void AddSwing(GameObject root, Transform visual, Animator animator, Color head, Color tail)
        {
            var holder = new GameObject("SlashTrail");
            holder.transform.SetParent(visual, false);
            var trail = holder.AddComponent<MeshFilter>();
            var renderer = holder.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = Materials.SlashLine;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            var presenter = root.AddComponent<WeaponSwingPresenter>();
            FieldWiring.Assign(presenter, "_combo", Combo);
            FieldWiring.Assign(presenter, "_trail", trail);
            FieldWiring.Assign(presenter, "_animator", animator);
            FieldWiring.AssignColor(presenter, "_headColor", head);
            FieldWiring.AssignColor(presenter, "_tailColor", tail);
            BladePathBaker.Bake(presenter, Combo, _heroAnimator, animator.gameObject, visual);
        }

        /// <summary>내려치기 예고 원과 바닥 먼지입니다.</summary>
        private void AddTelegraph(GameObject root)
        {
            GameObject decal = GameObject.CreatePrimitive(PrimitiveType.Quad);
            decal.name = "StrikeTelegraph";
            Object.DestroyImmediate(decal.GetComponent<Collider>());
            decal.transform.SetParent(root.transform, false);
            decal.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var renderer = decal.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = Materials.Telegraph;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.enabled = false;

            var telegraph = root.AddComponent<MeleeTelegraph>();
            FieldWiring.Assign(telegraph, "_decal", renderer);
            FieldWiring.Assign(telegraph, "_dust", BuildSlamDust(root.transform));
        }

        private ParticleSystem BuildSlamDust(Transform parent)
        {
            var dust = new GameObject("SlamDust").AddComponent<ParticleSystem>();
            dust.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            dust.transform.SetParent(parent, false);
            ParticleSystem.MainModule main = dust.main;
            main.loop = false;
            main.playOnAwake = false;
            main.duration = 0.5f;
            main.maxParticles = 60;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2.5f, 6.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.35f, 1f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.3f, 0.33f, 0.42f, 0.16f), new Color(0.35f, 0.6f, 0.15f, 0.2f));
            ParticleSystem.EmissionModule emission = dust.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 42) });
            ParticleSystem.ShapeModule shape = dust.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.rotation = new Vector3(90f, 0f, 0f);
            shape.radius = 0.6f;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = dust.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.limit = 0.4f;
            drag.dampen = 0.14f;
            ParticleSystem.SizeOverLifetimeModule size = dust.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(0.4f, 1f), new Keyframe(1f, 0f)));
            dust.GetComponent<ParticleSystemRenderer>().sharedMaterial = Materials.SoftGlow;
            return dust;
        }

        private static void AddAfterimage(GameObject root, Renderer source, Material material, float lifetime)
        {
            var emitter = root.AddComponent<DashAfterimageEmitter>();
            FieldWiring.AssignArray(emitter, "_sources", source);
            FieldWiring.Assign(emitter, "_ghostMaterial", material);
            FieldWiring.AssignFloat(emitter, "_lifetime", lifetime);
        }

        private static Light AddLight(Transform parent, string name, Vector3 position, Color color, float intensity, float range)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.transform.localPosition = position;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = LightShadows.None;
            return light;
        }

        private static GameObject Save(GameObject root)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, $"{PREFABS}/{root.name}.prefab");
            Object.DestroyImmediate(root);
            return prefab;
        }
    }
}
