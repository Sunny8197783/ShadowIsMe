using System;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>
    /// 모델 파일의 클립으로 AnimatorController를 만듭니다. 상태 사이의 전환선은 없습니다.
    /// 어떤 동작을 할지는 스냅샷이 정하므로, 녹화와 재생이 같은 결과를 냅니다.
    /// </summary>
    internal static class CharacterAnimators
    {
        private const string FOLDER = "Assets/_Project/Art/Animations";
        private const string MOVE_SPEED = "MoveSpeed";
        private const string ATTACK_SPEED = "AttackSpeed";

        public static AnimatorController BuildHero(float runSpeed)
        {
            const string model = "SK_Encore";
            AnimatorController controller = LoadEmpty("AC_Encore");
            AddLocomotion(controller, Clip(model, "A_Idle"), Clip(model, "A_Run"), runSpeed, 1f);
            foreach (string state in new[] { "Dash", "Guard", "Stun", "Death", "Attack1", "Attack2", "Attack3" })
            {
                AddState(controller, state, Clip(model, "A_" + state));
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        public static AnimatorController BuildSentinel(float walkSpeed)
        {
            const string model = "SK_BellSentinel";
            AnimatorController controller = LoadEmpty("AC_BellSentinel");
            controller.AddParameter(new AnimatorControllerParameter
            {
                name = ATTACK_SPEED, type = AnimatorControllerParameterType.Float, defaultFloat = 1f,
            });
            AddLocomotion(controller, Clip(model, "A_Idle"), Clip(model, "A_Walk"), walkSpeed, 1.35f);
            foreach (string state in new[] { "AttackMelee", "AttackRanged", "Stagger", "Death" })
            {
                AnimatorState added = AddState(controller, state, Clip(model, "A_" + state));
                if (state.StartsWith("Attack", StringComparison.Ordinal))
                {
                    added.speedParameter = ATTACK_SPEED;
                    added.speedParameterActive = true;
                }
            }

            EditorUtility.SetDirty(controller);
            return controller;
        }

        private static void AddLocomotion(
            AnimatorController controller, AnimationClip idle, AnimationClip move, float moveSpeed, float moveTimeScale)
        {
            controller.AddParameter(MOVE_SPEED, AnimatorControllerParameterType.Float);
            AnimatorState state = controller.CreateBlendTreeInController("Locomotion", out BlendTree tree, 0);
            tree.blendParameter = MOVE_SPEED;
            tree.useAutomaticThresholds = false;
            tree.AddChild(idle, 0f);
            tree.AddChild(move, moveSpeed);
            ChildMotion[] children = tree.children;
            children[1].timeScale = moveTimeScale;
            tree.children = children;
            controller.layers[0].stateMachine.defaultState = state;
        }

        private static AnimatorState AddState(AnimatorController controller, string name, AnimationClip clip)
        {
            AnimatorState state = controller.layers[0].stateMachine.AddState(name);
            state.motion = clip;
            return state;
        }

        /// <summary>파일을 지웠다 다시 만들면 프리팹의 연결이 끊어지므로, 있던 파일의 내용만 비웁니다.</summary>
        private static AnimatorController LoadEmpty(string name)
        {
            ProjectBootstrap.EnsureFolder(FOLDER);
            string path = $"{FOLDER}/{name}.controller";
            var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(path);
            if (controller == null)
            {
                return AnimatorController.CreateAnimatorControllerAtPath(path);
            }

            AnimatorStateMachine machine = controller.layers[0].stateMachine;
            foreach (ChildAnimatorState child in machine.states)
            {
                machine.RemoveState(child.state);
            }

            while (controller.parameters.Length > 0)
            {
                controller.RemoveParameter(0);
            }

            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (asset is BlendTree)
                {
                    Object.DestroyImmediate(asset, true);
                }
            }

            return controller;
        }

        private static AnimationClip Clip(string model, string clipName)
        {
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath($"{SandboxMaterials.MODELS}/{model}.fbx"))
            {
                if (asset is AnimationClip clip && clip.name == clipName)
                {
                    return clip;
                }
            }

            throw new InvalidOperationException($"{model}에서 {clipName} 클립을 찾을 수 없습니다.");
        }
    }
}
