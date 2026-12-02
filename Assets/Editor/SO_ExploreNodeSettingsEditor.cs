#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>탐사 노드 설정 에셋 Inspector에 전용 에디터 열기 버튼을 추가합니다.</summary>
[CustomEditor(typeof(SO_ExploreNodeSettings))]
public sealed class SO_ExploreNodeSettingsEditor : Editor
{
    /// <summary>전용 에디터 열기 버튼과 기본 Inspector를 그립니다.</summary>
    public override void OnInspectorGUI()
    {
        if (GUILayout.Button("탐사 노드 설정 에디터 열기", GUILayout.Height(26f)))
        {
            ExploreNodeSettingsWindow.Open((SO_ExploreNodeSettings)target);
        }

        EditorGUILayout.Space(4f);
        DrawDefaultInspector();
    }
}
#endif
