using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>기억 복원 화면에서 개방하는 영구 특성의 종류입니다. 저장 파일에 번호가 기록되므로 순서를 바꾸지 않습니다.</summary>
public enum MemoryTraitType
{
    NONE,
    STARTING_SKILL_LEVEL,
    STARTING_SKILL_REROLL,
    RECORD_REROLL,
    FREE_SHOP_REROLL,
    RECORD_BAN,
    RECORD_INHERIT,
    HIGH_SKILL_WEIGHT,
}

/// <summary>영구 특성 하나의 표시 정보와 단계별 비용입니다.</summary>
[Serializable]
public sealed class MemoryTraitDefinition
{
    public MemoryTraitType type;
    public string nameKey;
    public string descriptionKey;
    public Sprite icon;
    [Tooltip("단계별 기록 파편 비용입니다. 항목 수가 최대 단계가 됩니다.")]
    public List<int> costs = new();

    public int MaxLevel => costs != null ? costs.Count : 0;

    /// <summary>다음 단계의 비용을 반환합니다. 최대 단계라면 -1을 반환합니다.</summary>
    public int GetNextCost(int currentLevel)
    {
        return currentLevel >= 0 && currentLevel < MaxLevel ? Mathf.Max(0, costs[currentLevel]) : -1;
    }
}

/// <summary>기록 파편 지급량과 기억 복원 특성 목록을 정의합니다.</summary>
[CreateAssetMenu(fileName = "SO_MemoryRestoreSettings", menuName = "Scriptable Objects/Memory Restore Settings")]
public sealed class SO_MemoryRestoreSettings : ScriptableObject
{
    [Header("기록 파편 지급")]
    [SerializeField, Min(0)] private int combatFragments = 1;
    [SerializeField, Min(0)] private int eliteFragments = 3;
    [Tooltip("챕터 순서대로 보스 처치 시 지급량을 입력합니다. 목록보다 뒤의 챕터는 마지막 값을 사용합니다.")]
    [SerializeField] private List<int> bossFragments = new();

    [Header("특성")]
    [SerializeField] private List<MemoryTraitDefinition> traits = new();

    public int CombatFragments => combatFragments;
    public int EliteFragments => eliteFragments;
    public IReadOnlyList<MemoryTraitDefinition> Traits => traits;

    /// <summary>클리어한 챕터의 보스 지급량을 반환합니다.</summary>
    public int GetBossFragments(int chapter)
    {
        if (bossFragments == null || bossFragments.Count == 0)
        {
            return 0;
        }

        return Mathf.Max(0, bossFragments[Mathf.Clamp(chapter - 1, 0, bossFragments.Count - 1)]);
    }

    /// <summary>특성 정의를 찾습니다. 등록되지 않았으면 null을 반환합니다.</summary>
    public MemoryTraitDefinition FindTrait(MemoryTraitType type)
    {
        return traits.Find(trait => trait != null && trait.type == type);
    }
}
