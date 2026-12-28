using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.Juice
{
    /// <summary>
    /// 역행 연출용 URP 볼륨 두 개를 코드로 만들어 관리합니다. 프로젝트의 볼륨 프로파일은 건드리지 않습니다.
    /// 하나는 색수차와 렌즈 왜곡, 다른 하나는 밝기 곡선을 뒤집은 흑백 반전입니다.
    /// </summary>
    internal sealed class RewindScreenFx : IDisposable
    {
        // 어두운 장면을 그대로 뒤집으면 전체가 흐린 회색이 됩니다. 먼저 노출을 올려 명암을 벌린 뒤 가파르게 뒤집고,
        // 바탕은 눈이 부시지 않을 만큼만 밝힙니다.
        private const float INVERTED_BLACK = 0.66f;
        private const float INVERTED_SLOPE = -1.7f;
        private const float INVERTED_WHITE = 0.01f;
        private const float INVERTED_WHITE_SLOPE = -0.05f;
        private const float INVERTED_EXPOSURE = 1.9f;

        private const float DISTORTION_PRIORITY = 100f;
        private const float INVERT_PRIORITY = 101f;

        private readonly Volume _distortionVolume;
        private readonly Volume _invertVolume;
        private readonly ChromaticAberration _chromaticAberration;
        private readonly LensDistortion _lensDistortion;
        private readonly ColorAdjustments _invertColor;
        private readonly ColorCurves _invertCurves;
        private float _bakedInvertStrength = 1f;

        public RewindScreenFx(Transform parent, int layer)
        {
            _distortionVolume = CreateVolume("FX_RewindDistortion", parent, layer, DISTORTION_PRIORITY);
            _chromaticAberration = _distortionVolume.sharedProfile.Add<ChromaticAberration>();
            _chromaticAberration.intensity.Override(0f);
            _lensDistortion = _distortionVolume.sharedProfile.Add<LensDistortion>();
            _lensDistortion.intensity.Override(0f);
            _lensDistortion.scale.Override(1f);

            _invertVolume = CreateVolume("FX_RewindInvert", parent, layer, INVERT_PRIORITY);
            _invertColor = _invertVolume.sharedProfile.Add<ColorAdjustments>();
            _invertColor.saturation.Override(-100f);
            _invertColor.postExposure.Override(INVERTED_EXPOSURE);

            // HDR 그레이딩에서 1에 닿으면 역톤매핑이 발산하므로 0.9에서 멈춥니다.
            var inverted = new[] { new Keyframe(0f, INVERTED_BLACK, INVERTED_SLOPE, INVERTED_SLOPE), new Keyframe(1f, INVERTED_WHITE, INVERTED_WHITE_SLOPE, INVERTED_WHITE_SLOPE) };
            _invertCurves = _invertVolume.sharedProfile.Add<ColorCurves>();
            _invertCurves.master.Override(new TextureCurve(inverted, 0f, false, new Vector2(0f, 1f)));
        }

        /// <param name="progress">역행 진행도(0~1)</param>
        /// <param name="invertWeight">이 프레임의 흑백 반전 세기</param>
        public void Apply(float progress, float chromaticAberration, float lensDistortion, float invertWeight)
        {
            // 빠르게 치솟고 끝에서 완전히 풀리는 모양입니다.
            float envelope = Mathf.Sqrt(Mathf.Max(0f, Mathf.Sin(Mathf.Clamp01(progress) * Mathf.PI)));
            _distortionVolume.weight = envelope;
            _chromaticAberration.intensity.value = chromaticAberration;
            _lensDistortion.intensity.value = lensDistortion;
            _invertVolume.weight = invertWeight > 0f ? 1f : 0f;
            if (invertWeight > 0f && !Mathf.Approximately(invertWeight, _bakedInvertStrength))
            {
                BakeInvertStrength(invertWeight);
            }
        }

        /// <summary>곡선은 볼륨 가중치로 섞이지 않으므로, 원본 곡선과 반전 곡선 사이를 직접 섞습니다.</summary>
        private void BakeInvertStrength(float strength)
        {
            _bakedInvertStrength = strength;
            float tangent = Mathf.Lerp(1f, INVERTED_SLOPE, strength);
            TextureCurve curve = _invertCurves.master.value;
            curve.MoveKey(0, new Keyframe(0f, INVERTED_BLACK * strength, tangent, tangent));
            float whiteTangent = Mathf.Lerp(1f, INVERTED_WHITE_SLOPE, strength);
            curve.MoveKey(1, new Keyframe(1f, Mathf.Lerp(1f, INVERTED_WHITE, strength), whiteTangent, whiteTangent));
            _invertColor.postExposure.value = INVERTED_EXPOSURE * strength;
            _invertColor.saturation.value = -100f * strength;
        }

        public void Clear()
        {
            if (_distortionVolume != null)
            {
                _distortionVolume.weight = 0f;
            }

            if (_invertVolume != null)
            {
                _invertVolume.weight = 0f;
            }
        }

        public void Dispose()
        {
            DestroyVolume(_distortionVolume);
            DestroyVolume(_invertVolume);
        }

        private static Volume CreateVolume(string name, Transform parent, int layer, float priority)
        {
            var holder = new GameObject(name) { layer = layer };
            holder.transform.SetParent(parent, false);
            var volume = holder.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = priority;
            volume.weight = 0f;
            volume.sharedProfile = ScriptableObject.CreateInstance<VolumeProfile>();
            return volume;
        }

        private static void DestroyVolume(Volume volume)
        {
            if (volume == null)
            {
                return;
            }

            VolumeProfile profile = volume.sharedProfile;
            foreach (VolumeComponent component in profile.components)
            {
                Object.Destroy(component);
            }

            Object.Destroy(profile);
            Object.Destroy(volume.gameObject);
        }
    }
}
