using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>습득 레벨 구간 하나의 등장 가중치입니다.</summary>
[Serializable]
public sealed class StartingSkillWeight
{
    [Min(0), Tooltip("이 습득 레벨부터 다음 구간 전까지 적용합니다.")]
    public int minimumLevel;
    [Min(0f)] public float weight = 1f;
}

/// <summary>탐사를 시작할 때 고르는 액티브 스킬의 등장 가중치와 리롤 횟수를 정의합니다. 매직 스크롤에는 적용하지 않습니다.</summary>
[CreateAssetMenu(fileName = "SO_StartingSkillSettings", menuName = "Scriptable Objects/Starting Skill Settings")]
public sealed class SO_StartingSkillSettings : ScriptableObject
{
    [Tooltip("기억의 재탐색을 개방하지 않았을 때의 리롤 횟수입니다.")]
    [SerializeField, Min(0)] private int baseRerollCount = 1;

    [Header("등장 가중치")]
    [Tooltip("습득 레벨이 낮은 구간부터 입력합니다.")]
    [SerializeField] private List<StartingSkillWeight> weights = new();

    [Header("고등 마술의 이해")]
    [Tooltip("이 습득 레벨 이상인 스킬에 특성 효과를 적용합니다.")]
    [SerializeField, Min(0)] private int highLevelThreshold = 20;
    [Tooltip("특성 한 단계마다 더하는 가중치 비율입니다. 0.5면 단계마다 50%씩 늘어납니다.")]
    [SerializeField, Min(0f)] private float bonusPerTraitLevel = 0.5f;

    public int BaseRerollCount => baseRerollCount;

    /// <summary>습득 레벨 구간의 가중치에 고레벨 특성 보너스를 적용합니다.</summary>
    public float GetWeight(int learnableLevel, int traitLevel)
    {
        float weight = 0f;
        int matchedLevel = -1;
        foreach (var entry in weights)
        {
            if (entry != null && entry.minimumLevel <= learnableLevel && entry.minimumLevel > matchedLevel)
            {
                matchedLevel = entry.minimumLevel;
                weight = entry.weight;
            }
        }

        if (learnableLevel >= highLevelThreshold)
        {
            weight *= 1f + Mathf.Max(0, traitLevel) * bonusPerTraitLevel;
        }

        return Mathf.Max(0f, weight);
    }
}
