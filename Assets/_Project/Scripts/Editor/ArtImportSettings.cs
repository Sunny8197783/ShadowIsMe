using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>
    /// Art 폴더의 파일을 이름 규칙대로 가져옵니다. 덕분에 텍스처나 모델을 바꿔 넣어도 설정을 손으로 맞출 필요가 없습니다.
    /// _N은 노멀맵, _M은 선형 마스크, SK_는 뼈대가 있는 캐릭터입니다.
    /// </summary>
    internal sealed class ArtImportSettings : AssetPostprocessor
    {
        private const string ART_FOLDER = "Assets/_Project/Art/";
        private static readonly string[] LoopingClips = { "A_Idle", "A_Run", "A_Walk", "A_Guard", "A_Stun", "A_Stagger" };

        public override uint GetVersion() => 1;

        private void OnPreprocessTexture()
        {
            if (!assetPath.StartsWith(ART_FOLDER, StringComparison.Ordinal))
            {
                return;
            }

            var importer = (TextureImporter)assetImporter;
            string fileName = Path.GetFileNameWithoutExtension(assetPath);
            bool isNormal = fileName.EndsWith("_N", StringComparison.Ordinal);
            importer.textureType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.sRGBTexture = !isNormal && !fileName.EndsWith("_M", StringComparison.Ordinal);
            importer.maxTextureSize = 2048;
            importer.anisoLevel = 8;
        }

        private void OnPreprocessModel()
        {
            if (!assetPath.StartsWith(ART_FOLDER, StringComparison.Ordinal))
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            bool isCharacter = IsCharacter();
            importer.importCameras = false;
            importer.importLights = false;
            importer.importBlendShapes = false;
            importer.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
            importer.animationType = isCharacter ? ModelImporterAnimationType.Generic : ModelImporterAnimationType.None;
            importer.importAnimation = isCharacter;

            // 대시 잔상이 실행 중에 자세를 떠야 하므로 캐릭터 메시는 읽을 수 있게 둡니다.
            importer.isReadable = isCharacter;
            importer.bakeAxisConversion = isCharacter;
        }

        private void OnPreprocessAnimation()
        {
            if (!assetPath.StartsWith(ART_FOLDER, StringComparison.Ordinal) || !IsCharacter())
            {
                return;
            }

            var importer = (ModelImporter)assetImporter;
            ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
            foreach (ModelImporterClipAnimation clip in clips)
            {
                // Blender는 "뼈대|동작" 형태로 이름을 붙입니다.
                clip.name = clip.takeName.Substring(clip.takeName.LastIndexOf('|') + 1);
                clip.loopTime = Array.IndexOf(LoopingClips, clip.name) >= 0;
            }

            importer.clipAnimations = clips;
        }

        private bool IsCharacter() => Path.GetFileName(assetPath).StartsWith("SK_", StringComparison.Ordinal);
    }
}
