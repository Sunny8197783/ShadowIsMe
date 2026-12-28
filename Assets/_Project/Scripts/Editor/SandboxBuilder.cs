#if !ENCORE_CINEMACHINE_3
using Cinemachine;
#endif
using EncoreOfShadows.Causality;
using EncoreOfShadows.Combat;
using EncoreOfShadows.Juice;
using EncoreOfShadows.TimeLoop;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>모든 시스템을 연결한 연습장 씬을 만듭니다. 메뉴로 다시 만들면 기존 연습장은 덮어씁니다.</summary>
    public static class SandboxBuilder
    {
        private const string SCENE_PATH = "Assets/_Project/Scenes/Sandbox.unity";
        private const float CAMERA_PITCH = 48f;
        private const float CAMERA_YAW = 45f;
        private const float CAMERA_DISTANCE = 15f;
        private const float CAMERA_FOV = 34f;

        [MenuItem("Encore of Shadows/2. Rebuild Sandbox Scene")]
        public static void Build()
        {
            // 플레이 중에는 AddComponent가 곧바로 Awake를 불러, 참조가 비어 꺼진 컴포넌트가 프리팹에 저장됩니다.
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("플레이를 멈춘 뒤에 연습장 씬을 다시 만들어 주세요.");
                return;
            }

            // 열어 둔 씬에 저장하지 않은 작업이 있으면 먼저 물어봅니다.
            if (!Application.isBatchMode && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return;
            }

            ProjectBootstrap.Configure();
            ProjectBootstrap.EnsureFolder("Assets/_Project/Scenes");
            SandboxAssets assets = SandboxAssets.Build();
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            SandboxStage stage = SandboxStage.Build(assets.Materials, CAMERA_YAW);
            SandboxLighting.Build(CAMERA_YAW);
            GameObject player = Spawn(assets.Player, new Vector3(0f, 0.05f, -4f), Quaternion.identity);
            GameObject enemy = Spawn(assets.Enemy, new Vector3(0f, 0.05f, 4f), Quaternion.Euler(0f, 180f, 0f));
            enemy.name = "SparringEnemy";
            Camera camera = BuildCamera(player.transform.Find("VisualRoot"));
            FieldWiring.Assign(player.GetComponent<ShadowCombatController>(), "_viewCamera", camera);
            BuildSystems(assets, player, stage);

            EditorSceneManager.SaveScene(scene, SCENE_PATH);
            AddToBuildSettings();
            AssetDatabase.SaveAssets();
        }

        /// <summary>다른 씬 목록은 그대로 두고 연습장만 더합니다.</summary>
        private static void AddToBuildSettings()
        {
            EditorBuildSettingsScene[] scenes = EditorBuildSettings.scenes;
            if (!System.Array.Exists(scenes, entry => entry.path == SCENE_PATH))
            {
                ArrayUtility.Add(ref scenes, new EditorBuildSettingsScene(SCENE_PATH, true));
                EditorBuildSettings.scenes = scenes;
            }
        }

        private static void BuildSystems(SandboxAssets assets, GameObject player, SandboxStage stage)
        {
            var combat = player.GetComponent<ShadowCombatController>();
            var hitbox = player.GetComponent<AttackHitbox>();
            var health = player.GetComponent<CausalityHealth>();
            var systems = new GameObject("Systems");

            var timeLoop = Child<TimeLoopManager>("TimeLoopManager", systems.transform);
            FieldWiring.Assign(timeLoop, "_player", combat);
            FieldWiring.Assign(timeLoop, "_recorder", player.GetComponent<GhostRecorder>());
            FieldWiring.Assign(timeLoop, "_echoPrefab", assets.Echo.GetComponent<GhostPlayerReplayer>());

            var ensemble = Child<EnsembleSystem>("EnsembleSystem", systems.transform);
            FieldWiring.Assign(ensemble, "_player", combat);
            FieldWiring.Assign(ensemble, "_playerHitbox", hitbox);
            FieldWiring.Assign(ensemble, "_timeLoop", timeLoop);

            var causality = Child<CausalityHealthSystem>("CausalityHealthSystem", systems.transform);
            FieldWiring.Assign(causality, "_player", combat);
            FieldWiring.Assign(causality, "_playerHealth", health);
            FieldWiring.Assign(causality, "_timeLoop", timeLoop);
            FieldWiring.Assign(causality, "_ensemble", ensemble);

            var dial = Child<StageClockDial>("StageClockDial", systems.transform);
            FieldWiring.Assign(dial, "_timeLoop", timeLoop);
            FieldWiring.Assign(dial, "_recorder", player.GetComponent<GhostRecorder>());
            FieldWiring.Assign(dial, "_minuteHand", stage.MinuteHand);
            FieldWiring.Assign(dial, "_hourHand", stage.HourHand);
            FieldWiring.AssignArray(dial, "_numerals", stage.Numerals);

            var juice = Child<LoopJuiceManager>("LoopJuiceManager", systems.transform);
            var audio = juice.gameObject.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            FieldWiring.Assign(juice, "_timeLoop", timeLoop);
            FieldWiring.Assign(juice, "_ensemble", ensemble);
            FieldWiring.Assign(juice, "_causality", causality);
            FieldWiring.Assign(juice, "_playerHealth", health);
            FieldWiring.Assign(juice, "_playerHitbox", hitbox);
            FieldWiring.Assign(juice, "_audioSource", audio);
            FieldWiring.Assign(juice, "_slashBurst", BuildSlashBurst(juice.transform, assets.Materials.SoftGlow));
            FieldWiring.Assign(juice, "_finisherPrefab", assets.Finisher.GetComponent<EnsembleFinisherVfx>());
#if !ENCORE_CINEMACHINE_3
            var impulse = juice.gameObject.AddComponent<CinemachineImpulseSource>();
            impulse.m_ImpulseDefinition.m_ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
            impulse.m_ImpulseDefinition.m_ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Explosion;
            impulse.m_ImpulseDefinition.m_ImpulseDuration = 0.28f;
            FieldWiring.Assign(juice, "_impulseSource", impulse);
#endif
        }

        private static ParticleSystem BuildSlashBurst(Transform parent, Material glow)
        {
            var burst = Child<ParticleSystem>("SlashBurst", parent);
            burst.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            ParticleSystem.MainModule main = burst.main;
            main.playOnAwake = false;
            main.loop = false;
            main.useUnscaledTime = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 1000;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.18f, 0.5f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(6f, 20f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.04f, 0.13f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.4f, 0.08f), new Color(0.22f, 0.4f, 1f));

            ParticleSystem.EmissionModule emission = burst.emission;
            emission.rateOverTime = 0f;
            ParticleSystem.ShapeModule shape = burst.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;
            ParticleSystem.LimitVelocityOverLifetimeModule drag = burst.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 3f;
            ParticleSystem.SizeOverLifetimeModule size = burst.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = burst.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.lengthScale = 2f;
            renderer.velocityScale = 0.06f;
            renderer.sharedMaterial = glow;
            return burst;
        }

        private static Camera BuildCamera(Transform followTarget)
        {
            var holder = new GameObject("Main Camera") { tag = "MainCamera" };
            var camera = holder.AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.012f, 0.015f, 0.028f);
            camera.fieldOfView = CAMERA_FOV;
            holder.AddComponent<AudioListener>();
            var cameraData = holder.AddComponent<UniversalAdditionalCameraData>();
            cameraData.renderPostProcessing = true;
            cameraData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;

            Quaternion angle = Quaternion.Euler(CAMERA_PITCH, CAMERA_YAW, 0f);
            holder.transform.SetPositionAndRotation(followTarget.position - angle * Vector3.forward * CAMERA_DISTANCE, angle);
#if ENCORE_CINEMACHINE_3
            Debug.LogWarning("Cinemachine 3에서는 CinemachineCamera와 Impulse Source를 직접 연결해 주세요.");
#else
            var brain = holder.AddComponent<CinemachineBrain>();
            brain.m_UpdateMethod = CinemachineBrain.UpdateMethod.LateUpdate;

            // 역행하는 동안 게임 시간은 멈춰 있지만, 카메라는 거꾸로 달리는 본체를 따라가야 합니다.
            brain.m_IgnoreTimeScale = true;
            var virtualCamera = new GameObject("CM_QuarterView").AddComponent<CinemachineVirtualCamera>();
            virtualCamera.transform.rotation = angle;
            virtualCamera.Follow = followTarget;
            virtualCamera.m_Lens.FieldOfView = CAMERA_FOV;
            var framing = virtualCamera.AddCinemachineComponent<CinemachineFramingTransposer>();
            framing.m_CameraDistance = CAMERA_DISTANCE;

            // 적은 대개 화면 위쪽에서 다가오므로, 주인공을 조금 아래에 두고 위를 넓게 보여 줍니다.
            framing.m_ScreenY = 0.6f;
            framing.m_XDamping = 0.35f;
            framing.m_YDamping = 0.35f;
            framing.m_ZDamping = 0.35f;
            framing.m_DeadZoneWidth = 0.04f;
            framing.m_DeadZoneHeight = 0.04f;
            virtualCamera.gameObject.AddComponent<CinemachineImpulseListener>();
#endif
            return camera;
        }

        private static GameObject Spawn(GameObject prefab, Vector3 position, Quaternion rotation)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.transform.SetPositionAndRotation(position, rotation);
            return instance;
        }

        private static T Child<T>(string name, Transform parent) where T : Component
        {
            var holder = new GameObject(name);
            holder.transform.SetParent(parent, false);
            return holder.AddComponent<T>();
        }
    }
}
