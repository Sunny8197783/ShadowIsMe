using System;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EncoreOfShadows.EditorTools
{
    /// <summary>비공개 직렬화 필드에 값을 넣습니다. 이름이 틀리면 조용히 넘어가지 않고 바로 알려 줍니다.</summary>
    internal static class FieldWiring
    {
        public static void Assign(Object target, string field, Object value) =>
            Edit(target, field, property => property.objectReferenceValue = value);

        public static void AssignFloat(Object target, string field, float value) =>
            Edit(target, field, property => property.floatValue = value);

        public static void AssignColor(Object target, string field, Color value) =>
            Edit(target, field, property => property.colorValue = value);

        public static void AssignArray(Object target, string field, params Object[] values) =>
            Edit(target, field, property =>
            {
                property.arraySize = values.Length;
                for (int i = 0; i < values.Length; i++)
                {
                    property.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
                }
            });

        private static void Edit(Object target, string field, Action<SerializedProperty> change)
        {
            var serialized = new SerializedObject(target);
            SerializedProperty property = serialized.FindProperty(field);
            if (property == null)
            {
                throw new InvalidOperationException($"{target.GetType().Name}.{field} 필드를 찾을 수 없습니다.");
            }

            change(property);
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }
    }
}
