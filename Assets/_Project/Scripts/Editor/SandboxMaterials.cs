using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>게임이 쓰는 재질을 만들고, 모델 파일의 재질 이름을 실제 재질에 연결합니다.</summary>
    internal sealed class SandboxMaterials
    {
        public const string MODELS = "Assets/_Project/Art/Models";
        private const string MATERIALS = "Assets/_Project/Art/Materials";
        private const string TEXTURES = "Assets/_Project/Art/Textures";
        private const string LIT = "Universal Render Pipeline/Lit";
        private const string RUIN_STONE = "EncoreOfShadows/RuinStone";
        private const string ENERGY_LINE = "EncoreOfShadows/EnergyLine";
        private const string BODY_ACCENT = "EncoreOfShadows/BodyAccent";
        private const string GHOST = "EncoreOfShadows/ShadowEchoGhost";

        public Material Ghost { get; private set; }
        public Material PlayerAfterimage { get; private set; }
        public Material EnergyLine { get; private set; }
        public Material RuneRing { get; private set; }
        public Material EchoHand { get; private set; }
        public Material Telegraph { get; private set; }
        public Material BodyAccent { get; private set; }
        public Material EnemyAccent { get; private set; }
        public Material SlashLine { get; private set; }
        public Material SoftGlow { get; private set; }
        public Material Projectile { get; private set; }
        public Material Numeral { get; private set; }
        public Material Hand { get; private set; }
        public Material Abyss { get; private set; }

        public static SandboxMaterials Build()
        {
            ProjectBootstrap.EnsureFolder(MATERIALS);
            var materials = new SandboxMaterials();
            materials.BuildEffects();
            Dictionary<string, Material> slots = BuildModelMaterials();
            AssetDatabase.SaveAssets();
            RemapModels(slots);
            return materials;
        }

        private void BuildEffects()
        {
            Ghost = LoadOrCreate("M_ShadowEchoGhost", GHOST);
            PlayerAfterimage = LoadOrCreate("M_PlayerAfterimage", GHOST);
            // 본체의 잔상은 홀로그램이 아니라 단색 그림자입니다. 분신으로 잘못 세지 않게 선과 줄무늬를 뺍니다.
            SetColor(PlayerAfterimage, "_BodyColor", new Color(0.9f, 0.2f, 0.04f, 0.2f));
            SetColor(PlayerAfterimage, "_BodyColorOld", new Color(0.9f, 0.2f, 0.04f, 0.2f));
            SetColor(PlayerAfterimage, "_RimColor", new Color(1f, 0.34f, 0.06f, 1f));
            SetColor(PlayerAfterimage, "_RimColorOld", new Color(1f, 0.34f, 0.06f, 1f));
            SetFloats(PlayerAfterimage, ("_FresnelBoost", 0.25f), ("_ScanlineStrength", 0f), ("_NoiseStrength", 0f),
                ("_GlitchAmplitude", 0f), ("_DissolveStart", 0f));

            EnergyLine = LoadOrCreate("M_EnergyLine", ENERGY_LINE);
            SetColor(EnergyLine, "_Intensity", new Color(2.6f, 2.6f, 2.6f, 1f));
            RuneRing = LoadOrCreate("M_RuneRing", ENERGY_LINE);
            SetColor(RuneRing, "_Intensity", new Color(1.5f, 1.5f, 1.5f, 1f));
            SetFloats(RuneRing, ("_CoreWidth", 0.8f), ("_CoreWhiteness", 0.15f), ("_Glow", 0.2f), ("_DashCount", 60f));
            SlashLine = LoadOrCreate("M_SlashLine", ENERGY_LINE);
            SetColor(SlashLine, "_Intensity", new Color(1.7f, 1.7f, 1.7f, 1f));
            SetFloats(SlashLine, ("_EdgeBias", 0.8f), ("_CoreWidth", 0.07f), ("_CoreWhiteness", 0.35f),
                ("_Glow", 0.75f), ("_StreakStrength", 0.9f), ("_StreakDensity", 15f), ("_FlowSpeed", 3f));

            SoftGlow = BuildSoftGlow();
            Projectile = LoadOrCreate("M_Projectile", "EncoreOfShadows/EnergyOrb");
            Numeral = Lit("M_ClockNumeral", new Color(0.1f, 0.085f, 0.06f), 0.5f, emission: new Color(0.05f, 0.04f, 0.03f));
            Hand = Lit("M_ClockHand", new Color(0.4f, 0.28f, 0.14f), 0.34f, 0.9f, new Color(0.035f, 0.018f, 0.005f));
            EchoHand = Lit("M_ClockHandEcho", new Color(0.13f, 0.18f, 0.32f), 0.34f, 0.8f, new Color(0.012f, 0.04f, 0.16f));
            Telegraph = LoadOrCreate("M_GroundTelegraph", "EncoreOfShadows/GroundTelegraph");
            BodyAccent = LoadOrCreate("M_BodyAccent", BODY_ACCENT);
            SetColor(BodyAccent, "_RimColor", new Color(1.25f, 0.5f, 0.17f, 1f));
            SetFloats(BodyAccent, ("_RimPower", 3.6f), ("_Lift", 0.012f), ("_StencilValue", 8f));
            EnemyAccent = LoadOrCreate("M_EnemyAccent", BODY_ACCENT);
            SetColor(EnemyAccent, "_RimColor", new Color(0.26f, 0.4f, 0.38f, 1f));
            SetFloats(EnemyAccent, ("_RimPower", 3f), ("_Lift", 0.02f), ("_StencilValue", 0f));
            Abyss = LoadOrCreate("M_AbyssVortex", "EncoreOfShadows/AbyssVortex");
        }

        private static Dictionary<string, Material> BuildModelMaterials()
        {
            Texture2D stone = LoadTexture("T_Stone_D");
            Texture2D stoneNormal = LoadTexture("T_Stone_N");
            return new Dictionary<string, Material>
            {
                ["M_stone"] = Stone("M_RuinStone", stone, stoneNormal, new Color(0.74f, 0.7f, 0.69f), 0.55f),
                ["M_wall"] = Stone("M_RuinWall", stone, stoneNormal, new Color(0.46f, 0.43f, 0.45f), 0.35f),
                ["M_rock"] = Stone("M_AbyssRock", stone, stoneNormal, new Color(0.32f, 0.3f, 0.35f), 0.25f),
                ["M_bronze"] = Stone(
                    "M_OldBronze", LoadTexture("T_Bronze_D"), LoadTexture("T_Bronze_N"), new Color(1.1f, 1.05f, 0.95f), 0.7f),
                ["M_drape"] = Lit("M_StageDrape", new Color(0.2f, 0.018f, 0.03f), 0.18f),
                ["M_neon_blue"] = Lit("M_NeonBlue", new Color(0.02f, 0.06f, 0.1f), 0.3f, emission: new Color(0.01f, 0.13f, 0.42f)),
                ["M_neon_violet"] = Lit("M_NeonViolet", new Color(0.06f, 0.02f, 0.1f), 0.3f, emission: new Color(0.13f, 0.02f, 0.36f)),
                ["M_Encore"] = Character("M_Encore", "T_Encore", new Color(1.35f, 1.35f, 1.4f), false),
                ["M_BellSentinel"] = Character("M_BellSentinel", "T_BellSentinel", Color.white, true),
                ["M_EncoreSteel"] = Lit("M_EncoreSteel", new Color(0.9f, 0.86f, 0.84f), 0.6f, 0.85f, new Color(0.42f, 0.17f, 0.07f)),
                ["M_EncoreEdge"] = Lit("M_EncoreEdge", new Color(0.5f, 0.15f, 0.04f), 0.5f, emission: new Color(4.2f, 1.05f, 0.16f)),
                ["M_EncoreGold"] = Lit("M_EncoreGold", new Color(0.86f, 0.58f, 0.2f), 0.68f, 1f, new Color(0.1f, 0.05f, 0.01f)),
                ["M_EncoreLeather"] = Lit("M_EncoreLeather", new Color(0.09f, 0.045f, 0.035f), 0.3f),
            };
        }

        /// <summary>처음 가져온 모델은 자기만의 재질을 품고 있습니다. 이름이 같은 공용 재질로 바꿔 둡니다.</summary>
        private static void RemapModels(Dictionary<string, Material> slots)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { MODELS }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var importer = (ModelImporter)AssetImporter.GetAtPath(path);
                bool changed = false;
                foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
                {
                    if (asset is Material embedded && slots.TryGetValue(embedded.name, out Material shared))
                    {
                        importer.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), embedded.name), shared);
                        changed = true;
                    }
                }

                if (changed)
                {
                    importer.SaveAndReimport();
                }
            }
        }

        private static Material Stone(string name, Texture2D albedo, Texture2D normal, Color tint, float smoothness)
        {
            Material material = LoadOrCreate(name, RUIN_STONE);
            material.SetTexture("_BaseMap", albedo);
            material.SetTexture("_BumpMap", normal);
            SetColor(material, "_BaseColor", tint);
            SetFloats(material, ("_Smoothness", smoothness), ("_BumpScale", 1.15f));
            material.enableInstancing = true;
            return material;
        }

        private static Material Character(string name, string textures, Color tint, bool hasGlow)
        {
            Material material = Lit(name, tint, 1f, 1f, hasGlow ? new Color(0.45f, 1.6f, 0.3f) : Color.black);
            material.SetTexture("_BaseMap", LoadTexture(textures + "_D"));
            material.SetTexture("_BumpMap", LoadTexture(textures + "_N"));
            material.SetTexture("_MetallicGlossMap", LoadTexture(textures + "_M"));
            material.EnableKeyword("_NORMALMAP");
            material.EnableKeyword("_METALLICSPECGLOSSMAP");
            if (hasGlow)
            {
                material.SetTexture("_EmissionMap", LoadTexture(textures + "_E"));
            }

            return material;
        }

        private static Material Lit(
            string name, Color baseColor, float smoothness, float metallic = 0f, Color emission = default)
        {
            Material material = LoadOrCreate(name, LIT);
            SetColor(material, "_BaseColor", baseColor);
            SetColor(material, "_EmissionColor", emission);
            SetFloats(material, ("_Smoothness", smoothness), ("_Metallic", metallic));
            if (emission.maxColorComponent > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }

            return material;
        }

        private static Material BuildSoftGlow()
        {
            Material material = LoadOrCreate("M_SoftGlow", "Universal Render Pipeline/Particles/Unlit");
            material.SetTexture("_BaseMap", LoadTexture("T_SoftDot_M"));
            SetColor(material, "_BaseColor", new Color(2f, 2f, 2f, 1f));
            SetFloats(material, ("_Surface", 1f), ("_Blend", 2f), ("_ZWrite", 0f),
                ("_SrcBlend", (float)BlendMode.SrcAlpha), ("_DstBlend", (float)BlendMode.One), ("_Cull", (float)CullMode.Off));
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        private static void SetColor(Material material, string property, Color value) => material.SetColor(property, value);

        private static void SetFloats(Material material, params (string Name, float Value)[] values)
        {
            foreach ((string name, float value) in values)
            {
                material.SetFloat(name, value);
            }
        }

        private static Texture2D LoadTexture(string name)
        {
            var texture = AssetDatabase.LoadAssetAtPath<Texture2D>($"{TEXTURES}/{name}.png");
            return texture != null ? texture : throw new InvalidOperationException($"텍스처를 찾을 수 없습니다: {name}");
        }

        private static Material LoadOrCreate(string name, string shaderName)
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                throw new InvalidOperationException($"셰이더를 찾을 수 없습니다: {shaderName}");
            }

            string path = $"{MATERIALS}/{name}.mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }

            material.shader = shader;
            EditorUtility.SetDirty(material);
            return material;
        }
    }
}
