using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>
    /// 달빛이 무대 안쪽에서 카메라 쪽으로 비스듬히 들어와 인물의 윤곽을 밝힙니다.
    /// 정면은 약한 보랏빛으로만 채우고, 색은 화로와 분신과 검기가 맡습니다.
    /// </summary>
    internal static class SandboxLighting
    {
        private const string PROFILE_PATH = "Assets/_Project/Settings/VP_NeonNoir.asset";
        private const string REFLECTION_PATH = "Assets/_Project/Art/Textures/T_NightReflection.asset";
        private const int REFLECTION_SIZE = 32;

        public static void Build(float cameraYaw)
        {
            RenderSettings.skybox = null;
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = new Color(0.17f, 0.195f, 0.27f);
            RenderSettings.ambientEquatorColor = new Color(0.115f, 0.11f, 0.15f);
            RenderSettings.ambientGroundColor = new Color(0.05f, 0.043f, 0.06f);
            RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
            RenderSettings.customReflectionTexture = LoadOrCreateReflection();
            RenderSettings.reflectionIntensity = 1f;
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogStartDistance = 19f;
            RenderSettings.fogEndDistance = 52f;
            RenderSettings.fogColor = new Color(0.028f, 0.034f, 0.062f);

            AddDirectional("Moon Light", new Vector3(47f, cameraYaw + 142f, 0f), new Color(0.74f, 0.83f, 1f), 1.55f, LightShadows.Soft);
            AddDirectional("Fill Light", new Vector3(38f, cameraYaw - 28f, 0f), new Color(0.7f, 0.62f, 0.8f), 0.3f, LightShadows.None);

            var volume = new GameObject("Global Volume").AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = BuildProfile();
        }

        private static void AddDirectional(string name, Vector3 euler, Color color, float intensity, LightShadows shadows)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = color;
            light.intensity = intensity;
            light.shadows = shadows;
            light.shadowStrength = 0.92f;
            light.transform.rotation = Quaternion.Euler(euler);
        }

        private static VolumeProfile BuildProfile()
        {
            var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(PROFILE_PATH);
            if (profile == null)
            {
                profile = ScriptableObject.CreateInstance<VolumeProfile>();
                AssetDatabase.CreateAsset(profile, PROFILE_PATH);
            }

            foreach (VolumeComponent component in profile.components)
            {
                Object.DestroyImmediate(component, true);
            }

            profile.components.Clear();
            var bloom = profile.Add<Bloom>();
            bloom.threshold.Override(1f);
            bloom.intensity.Override(0.75f);
            bloom.scatter.Override(0.62f);
            bloom.highQualityFiltering.Override(true);
            var color = profile.Add<ColorAdjustments>();
            color.postExposure.Override(0.25f);
            color.contrast.Override(14f);
            color.saturation.Override(6f);
            var toning = profile.Add<SplitToning>();
            toning.shadows.Override(new Color(0.42f, 0.46f, 0.56f));
            toning.highlights.Override(new Color(0.56f, 0.52f, 0.46f));
            toning.balance.Override(-15f);
            var vignette = profile.Add<Vignette>();
            vignette.intensity.Override(0.34f);
            vignette.smoothness.Override(0.45f);
            profile.Add<Tonemapping>().mode.Override(TonemappingMode.Neutral);
            foreach (VolumeComponent component in profile.components)
            {
                component.name = component.GetType().Name;
                AssetDatabase.AddObjectToAsset(component, profile);
            }

            EditorUtility.SetDirty(profile);
            return profile;
        }

        /// <summary>하늘이 없으므로 금속이 비출 풍경을 만들어 줍니다. 위는 푸른 달빛, 옆은 화로의 온기, 아래는 어둠입니다.</summary>
        private static Cubemap LoadOrCreateReflection()
        {
            var cubemap = AssetDatabase.LoadAssetAtPath<Cubemap>(REFLECTION_PATH);
            if (cubemap != null)
            {
                return cubemap;
            }

            cubemap = new Cubemap(REFLECTION_SIZE, TextureFormat.RGBAHalf, true);
            for (int face = 0; face < 6; face++)
            {
                var pixels = new Color[REFLECTION_SIZE * REFLECTION_SIZE];
                for (int i = 0; i < pixels.Length; i++)
                {
                    float u = (i % REFLECTION_SIZE + 0.5f) / REFLECTION_SIZE * 2f - 1f;
                    float v = 1f - (i / REFLECTION_SIZE + 0.5f) / REFLECTION_SIZE * 2f;
                    pixels[i] = Sky(FaceDirection((CubemapFace)face, u, v).normalized);
                }

                cubemap.SetPixels(pixels, (CubemapFace)face);
            }

            cubemap.Apply(true);
            cubemap.SmoothEdges(2);
            AssetDatabase.CreateAsset(cubemap, REFLECTION_PATH);
            return cubemap;
        }

        private static Color Sky(Vector3 direction)
        {
            Color moon = new Color(0.55f, 0.72f, 1.15f) * Mathf.Pow(Mathf.Clamp01(direction.y), 1.4f);
            float horizon = Mathf.Exp(-direction.y * direction.y * 22f);
            float flicker = 0.5f + 0.5f * Mathf.Sin(Mathf.Atan2(direction.x, direction.z) * 4f);
            Color fire = new Color(1.3f, 0.52f, 0.2f) * (horizon * flicker);
            return new Color(0.035f, 0.04f, 0.08f) + moon + fire;
        }

        private static Vector3 FaceDirection(CubemapFace face, float u, float v)
        {
            switch (face)
            {
                case CubemapFace.PositiveX: return new Vector3(1f, v, -u);
                case CubemapFace.NegativeX: return new Vector3(-1f, v, u);
                case CubemapFace.PositiveY: return new Vector3(u, 1f, -v);
                case CubemapFace.NegativeY: return new Vector3(u, -1f, v);
                case CubemapFace.PositiveZ: return new Vector3(u, v, 1f);
                default: return new Vector3(-u, v, -1f);
            }
        }
    }
}
