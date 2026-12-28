using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>URP, 색 공간, 입력 방식처럼 프로젝트마다 한 번만 맞추는 설정입니다.</summary>
    public static class ProjectBootstrap
    {
        private const string SETTINGS_FOLDER = "Assets/_Project/Settings";
        private const string PIPELINE_PATH = SETTINGS_FOLDER + "/URP_Encore.asset";
        private const string RENDERER_PATH = SETTINGS_FOLDER + "/URP_EncoreRenderer.asset";
        private const string SSAO_TYPE = "ScreenSpaceAmbientOcclusion";
        private const string POST_PROCESS_DATA_PATH =
            "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
        private const int INPUT_SYSTEM_ONLY = 1;

        [MenuItem("Encore of Shadows/1. Configure Project")]
        public static void Configure()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
            {
                Debug.LogWarning("플레이를 멈춘 뒤에 프로젝트 설정을 적용해 주세요.");
                return;
            }

            EnsureFolder(SETTINGS_FOLDER);
            PlayerSettings.companyName = "Encore Team";
            PlayerSettings.productName = "Encore of Shadows";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            UseInputSystem();
            AssignPipeline(LoadOrCreatePipeline());
            ConfigureRenderer();
            AssetDatabase.SaveAssets();
            MoveGeneratedSettings("DefaultVolumeProfile.asset");
            MoveGeneratedSettings("UniversalRenderPipelineGlobalSettings.asset");
        }

        /// <summary>URP가 Assets 바로 아래에 만드는 설정 파일을 프로젝트 폴더로 옮깁니다.</summary>
        private static void MoveGeneratedSettings(string fileName)
        {
            string source = $"Assets/{fileName}";
            if (AssetDatabase.LoadMainAssetAtPath(source) != null)
            {
                AssetDatabase.MoveAsset(source, $"{SETTINGS_FOLDER}/{fileName}");
            }
        }

        public static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        private static UniversalRenderPipelineAsset LoadOrCreatePipeline()
        {
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PIPELINE_PATH);
            if (pipeline != null)
            {
                return pipeline;
            }

            var renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            renderer.postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(POST_PROCESS_DATA_PATH);
            AssetDatabase.CreateAsset(renderer, RENDERER_PATH);

            pipeline = UniversalRenderPipelineAsset.Create(renderer);
            pipeline.supportsHDR = true;
            pipeline.msaaSampleCount = 4;
            pipeline.shadowDistance = 36f;
            pipeline.shadowCascadeCount = 2;
            pipeline.mainLightShadowmapResolution = 4096;
            AssetDatabase.CreateAsset(pipeline, PIPELINE_PATH);
            return pipeline;
        }

        /// <summary>화로와 분신마다 빛이 있으므로 개수 제한이 없는 Forward+를 쓰고, 돌 틈이 어두워지도록 SSAO를 켭니다.</summary>
        private static void ConfigureRenderer()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RENDERER_PATH);
            renderer.renderingMode = RenderingMode.ForwardPlus;
            if (!renderer.rendererFeatures.Exists(feature => feature != null && feature.GetType().Name == SSAO_TYPE))
            {
                // SSAO 클래스가 공개되지 않은 URP 버전이 있어 이름으로 찾습니다.
                System.Type type = typeof(UniversalRendererData).Assembly.GetType($"UnityEngine.Rendering.Universal.{SSAO_TYPE}");
                var feature = (ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
                feature.name = SSAO_TYPE;
                AssetDatabase.AddObjectToAsset(feature, renderer);
                renderer.rendererFeatures.Add(feature);
                var serialized = new SerializedObject(feature);
                serialized.FindProperty("m_Settings.Intensity").floatValue = 1.6f;
                serialized.FindProperty("m_Settings.Radius").floatValue = 0.35f;
                serialized.FindProperty("m_Settings.DirectLightingStrength").floatValue = 0.35f;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }

            EditorUtility.SetDirty(renderer);
        }

        private static void AssignPipeline(RenderPipelineAsset pipeline)
        {
            GraphicsSettings.defaultRenderPipeline = pipeline;
            int current = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                QualitySettings.renderPipeline = null;
            }

            QualitySettings.SetQualityLevel(current, false);
        }

        private static void UseInputSystem()
        {
            Object settings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0];
            var serialized = new SerializedObject(settings);
            SerializedProperty handler = serialized.FindProperty("activeInputHandler");
            if (handler != null && handler.intValue != INPUT_SYSTEM_ONLY)
            {
                handler.intValue = INPUT_SYSTEM_ONLY;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
        }
    }
}
