using System;
using EncoreOfShadows.Juice;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>
    /// "멈춘 시계 극장" 무대를 짓습니다. 배치 좌표는 Blender 장면과 같고(위쪽이 무대 안쪽), 여기서 Unity 방향으로 바꿉니다.
    /// </summary>
    internal sealed class SandboxStage
    {
        private const float WALL_APOTHEM = 9.7f;
        private const int WALL_SIDES = 24;
        private const float NUMERAL_RADIUS = 5.4f;

        private readonly SandboxMaterials _materials;
        private readonly Transform _root;

        public Transform MinuteHand { get; private set; }
        public Transform HourHand { get; private set; }
        public Object[] Numerals { get; } = new Object[12];

        private SandboxStage(SandboxMaterials materials, float cameraYaw)
        {
            _materials = materials;
            _root = new GameObject("Theatre").transform;

            // 모델의 안쪽은 -Z이므로, 카메라가 바라보는 쪽에 객석과 종탑이 오도록 돌립니다.
            _root.rotation = Quaternion.Euler(0f, cameraYaw + 180f, 0f);
        }

        public static SandboxStage Build(SandboxMaterials materials, float cameraYaw)
        {
            var stage = new SandboxStage(materials, cameraYaw);
            stage.BuildGround();
            stage.BuildClock();
            stage.BuildAudience();
            stage.BuildProps();
            stage.BuildAbyss();
            return stage;
        }

        private void BuildGround()
        {
            Place("SM_Stage", 0f, 0f);
            Place("SM_StageRings", 0f, 0f, castShadows: false);
            Place("SM_StageRock", 0f, 0f);

            var ground = new GameObject("GroundCollider");
            ground.transform.SetParent(_root, false);
            var floor = ground.AddComponent<BoxCollider>();
            floor.center = new Vector3(0f, -0.5f, 0f);
            floor.size = new Vector3(30f, 1f, 30f);

            // 무대 밖으로 떨어지지 않게 둘러싼 보이지 않는 벽입니다.
            for (int i = 0; i < WALL_SIDES; i++)
            {
                var wall = new GameObject("BoundaryWall");
                wall.transform.SetParent(ground.transform, false);
                wall.transform.localRotation = Quaternion.Euler(0f, i * 360f / WALL_SIDES, 0f);
                var box = wall.AddComponent<BoxCollider>();
                box.center = new Vector3(0f, 2.5f, WALL_APOTHEM + 0.5f);
                box.size = new Vector3(3.2f, 5f, 1f);
            }
        }

        private void BuildClock()
        {
            for (int hour = 0; hour < Numerals.Length; hour++)
            {
                float degrees = 90f - 30f * hour;
                float radians = degrees * Mathf.Deg2Rad;
                GameObject numeral = Place(
                    $"SM_Numeral_{hour:00}", Mathf.Cos(radians) * NUMERAL_RADIUS, Mathf.Sin(radians) * NUMERAL_RADIUS,
                    0.012f, degrees - 90f, false);
                var renderer = numeral.GetComponentInChildren<MeshRenderer>();
                renderer.sharedMaterial = _materials.Numeral;
                Numerals[hour] = renderer;
            }

            Place("SM_ClockHub", 0f, 0f);
            HourHand = BuildHand("HourHand", "SM_ClockHand_Hour", 0.015f, _materials.EchoHand);
            MinuteHand = BuildHand("MinuteHand", "SM_ClockHand_Minute", 0.045f, _materials.Hand);
        }

        /// <summary>회전값 0이 XII를 가리키도록 빈 축 아래에 바늘을 답니다.</summary>
        private Transform BuildHand(string name, string model, float height, Material material)
        {
            Transform pivot = new GameObject(name).transform;
            pivot.SetParent(_root, false);
            pivot.localPosition = new Vector3(0f, height, 0f);
            GameObject hand = Place(model, 0f, 0f, 0f, 0f, true, pivot);
            hand.GetComponentInChildren<MeshRenderer>().sharedMaterial = material;
            return pivot;
        }

        private void BuildAudience()
        {
            for (int i = 0; i < 5; i++)
            {
                Place(i % 2 == 0 ? "SM_Tier_B" : "SM_Tier_A", 0f, 0f, 0f, -60f + i * 30f);
            }

            Place("SM_BellGate", 0f, 10.4f);
            Place("SM_Bell", 0f, 10.4f, 4f, 20f);
            AddPointLight(new Vector3(0f, 3.1f, -9.4f), new Color(0.45f, 0.55f, 1f), 16f, 9f, false);
        }

        private void BuildProps()
        {
            (string Model, float Degrees)[] columns =
            {
                ("SM_Column_A", 128f), ("SM_Column_B", 150f), ("SM_Column_A", 52f),
                ("SM_Column_C", 28f), ("SM_Column_B", 5f), ("SM_Column_C", 178f),
            };
            foreach ((string model, float degrees) in columns)
            {
                float radians = degrees * Mathf.Deg2Rad;
                Place(model, Mathf.Cos(radians) * 10.6f, Mathf.Sin(radians) * 10.6f, 0f, degrees);
            }

            AddObstacle(Place("SM_ColumnDrum", -7.6f, 4.2f, 0f, 30f), 0.85f, 1.2f);
            Place("SM_Rubble", 7.4f, 3.6f);
            Place("SM_Rubble", -5.6f, 7.6f, 0f, 70f);
            Place("SM_Drape_A", -4.9f, 9.9f, 4.6f, 20f);
            Place("SM_Drape_B", 4.9f, 9.9f, 4.4f, -20f);
            Place("SM_FloatRock_A", 13.5f, 3f, 1f);
            Place("SM_FloatRock_B", -13.5f, 1f, 2.2f);
            Place("SM_FloatRock_C", -12.6f, -3.5f, 0.6f);
            BuildBrazier(3.9f, 8.6f);
            BuildBrazier(-3.9f, 8.6f);
            BuildBrazier(8.9f, -2.6f);
            BuildBrazier(-8.9f, -2.6f);
        }

        private void BuildBrazier(float x, float y)
        {
            AddObstacle(Place("SM_Brazier", x, y), 0.55f, 1.4f);
            Light fire = AddPointLight(new Vector3(-x, 3.3f, -y), new Color(1f, 0.46f, 0.16f), 13f, 9.5f, true);
            fire.gameObject.AddComponent<LightFlicker>();

            ParticleSystem flame = AddParticles("Flame", new Vector3(-x, 1.3f, -y), 140, 110f);
            ParticleSystem.MainModule main = flame.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.5f, 1.05f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.1f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.4f, 0.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.4f, 0.07f, 0.24f), new Color(1f, 0.15f, 0.02f, 0.2f));
            ParticleSystem.ShapeModule shape = flame.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 7f;
            shape.radius = 0.26f;
            shape.rotation = new Vector3(-90f, 0f, 0f);
            ParticleSystem.SizeOverLifetimeModule size = flame.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(
                1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.35f, 0.85f), new Keyframe(1f, 0.1f)));

            // 불길이 위로 길게 늘어지도록 움직이는 방향으로 늘여 그립니다.
            var renderer = flame.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.12f;
            renderer.lengthScale = 1.3f;
        }

        private void BuildAbyss()
        {
            GameObject vortex = GameObject.CreatePrimitive(PrimitiveType.Plane);
            vortex.name = "AbyssVortex";
            Object.DestroyImmediate(vortex.GetComponent<Collider>());
            vortex.transform.SetParent(_root, false);
            vortex.transform.localPosition = new Vector3(0f, -11f, 0f);
            vortex.transform.localScale = Vector3.one * 16f;
            var renderer = vortex.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _materials.Abyss;
            renderer.shadowCastingMode = ShadowCastingMode.Off;

            ParticleSystem motes = AddParticles("TimeDust", new Vector3(0f, 2.2f, 0f), 260, 24f);
            ParticleSystem.MainModule main = motes.main;
            main.startLifetime = new ParticleSystem.MinMaxCurve(6f, 11f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.025f, 0.075f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(0.45f, 0.6f, 1f, 0.55f), new Color(1f, 0.7f, 0.35f, 0.5f));
            main.prewarm = true;
            ParticleSystem.ShapeModule shape = motes.shape;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(24f, 5f, 24f);
            ParticleSystem.NoiseModule noise = motes.noise;
            noise.enabled = true;
            noise.strength = 0.18f;
            noise.frequency = 0.3f;
            ParticleSystem.ColorOverLifetimeModule fade = motes.colorOverLifetime;
            fade.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = gradient;
        }

        private ParticleSystem AddParticles(string name, Vector3 localPosition, int maxCount, float rate)
        {
            var particles = new GameObject(name).AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            particles.transform.SetParent(_root, false);
            particles.transform.localPosition = localPosition;
            ParticleSystem.MainModule main = particles.main;
            main.maxParticles = maxCount;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = rate;
            particles.GetComponent<ParticleSystemRenderer>().sharedMaterial = _materials.SoftGlow;
            return particles;
        }

        private Light AddPointLight(Vector3 localPosition, Color color, float intensity, float range, bool shadows)
        {
            var light = new GameObject("PointLight").AddComponent<Light>();
            light.transform.SetParent(_root, false);
            light.transform.localPosition = localPosition;
            light.type = LightType.Point;
            light.color = color;
            light.intensity = intensity;
            light.range = range;
            light.shadows = shadows ? LightShadows.Soft : LightShadows.None;
            return light;
        }

        private static void AddObstacle(GameObject target, float radius, float height)
        {
            var capsule = target.AddComponent<CapsuleCollider>();
            capsule.radius = radius;
            capsule.height = Mathf.Max(height, radius * 2f);
            capsule.center = new Vector3(0f, height * 0.5f, 0f);
        }

        private GameObject Place(
            string model, float x, float y, float height = 0f, float degrees = 0f, bool castShadows = true, Transform parent = null)
        {
            var source = AssetDatabase.LoadAssetAtPath<GameObject>($"{SandboxMaterials.MODELS}/{model}.fbx");
            if (source == null)
            {
                throw new InvalidOperationException($"모델을 찾을 수 없습니다: {model}");
            }

            var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
            Quaternion importRotation = instance.transform.localRotation;
            instance.transform.SetParent(parent != null ? parent : _root, false);
            instance.transform.localPosition = new Vector3(-x, height, -y);
            instance.transform.localRotation = Quaternion.Euler(0f, -degrees, 0f) * importRotation;
            foreach (MeshRenderer renderer in instance.GetComponentsInChildren<MeshRenderer>())
            {
                renderer.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            }

            return instance;
        }
    }
}
