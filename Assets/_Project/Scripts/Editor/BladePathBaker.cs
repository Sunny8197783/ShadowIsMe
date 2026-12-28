using System;
using EncoreOfShadows.Data;
using EncoreOfShadows.Juice;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>베기 클립을 재생해 보며 판정이 켜진 동안 칼날이 지나는 자리를 떠서 검기에 넘깁니다.</summary>
    internal static class BladePathBaker
    {
        private const int SAMPLES = 24;
        private const string GRIP_BONE = "WeaponSocket";
        private const string TIP_BONE = "WeaponTip";

        public static void Bake(WeaponSwingPresenter presenter, ComboData combo, AnimatorController controller, GameObject model, Transform space)
        {
            Transform grip = FindBone(model.transform, GRIP_BONE);
            Transform tip = FindBone(model.transform, TIP_BONE);
            var serialized = new SerializedObject(presenter);
            SerializedProperty paths = serialized.FindProperty("_paths");
            paths.arraySize = combo.StepCount;
            for (int i = 0; i < combo.StepCount; i++)
            {
                ComboStep step = combo[i];
                AnimationClip clip = FindClip(controller, step.AnimationState);
                SerializedProperty grips = paths.GetArrayElementAtIndex(i).FindPropertyRelative("Grips");
                SerializedProperty tips = paths.GetArrayElementAtIndex(i).FindPropertyRelative("Tips");
                grips.arraySize = SAMPLES;
                tips.arraySize = SAMPLES;
                for (int sample = 0; sample < SAMPLES; sample++)
                {
                    clip.SampleAnimation(model, step.Startup + step.Active * sample / (SAMPLES - 1f));
                    grips.GetArrayElementAtIndex(sample).vector3Value = space.InverseTransformPoint(grip.position);
                    tips.GetArrayElementAtIndex(sample).vector3Value = space.InverseTransformPoint(tip.position);
                }
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
            FindClip(controller, "Guard").SampleAnimation(model, 0f);
        }

        /// <summary>콤보의 동작 이름이 모두 있는지 먼저 봅니다. 프리팹을 만들다 멈추면 반쯤 만든 본체가 씬에 남습니다.</summary>
        public static void Validate(ComboData combo, AnimatorController controller)
        {
            for (int i = 0; i < combo.StepCount; i++)
            {
                FindClip(controller, combo[i].AnimationState);
            }
        }

        private static AnimationClip FindClip(AnimatorController controller, string stateName)
        {
            foreach (ChildAnimatorState child in controller.layers[0].stateMachine.states)
            {
                if (child.state.name == stateName && child.state.motion is AnimationClip clip)
                {
                    return clip;
                }
            }

            throw new InvalidOperationException($"{controller.name}에 {stateName} 동작이 없습니다.");
        }

        private static Transform FindBone(Transform root, string name)
        {
            foreach (Transform bone in root.GetComponentsInChildren<Transform>(true))
            {
                if (bone.name == name)
                {
                    return bone;
                }
            }

            throw new InvalidOperationException($"{root.name}에 {name} 뼈가 없습니다.");
        }
    }
}
