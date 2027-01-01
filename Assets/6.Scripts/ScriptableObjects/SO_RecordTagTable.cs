using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>같은 태그를 일정 수 이상 모았을 때 적용할 효과 한 단계입니다.</summary>
[Serializable]
public sealed class RecordTagSetTier
{
    [Min(1)] public int requiredCount = 3;
    [Tooltip("발동 안내에 표시할 효과 설명입니다.")]
    public string description;
    public List<RecordStatData> stats = new();
}

/// <summary>태그 하나의 세트 효과 단계입니다. 상위 단계는 하위 단계에 더해집니다.</summary>
[Serializable]
public sealed class RecordTagSet
{
    [Tooltip("레코드의 keywords와 같은 문구입니다.")]
    public string tag;
    public List<RecordTagSetTier> tiers = new();
}

/// <summary>보유 태그에 따른 레코드 추첨 가중치와 세트 효과를 정의합니다.</summary>
[CreateAssetMenu(fileName = "SO_RecordTagTable", menuName = "Scriptable Objects/Record Tag Table")]
public sealed class SO_RecordTagTable : ScriptableObject
{
    [Header("추첨")]
    [SerializeField, Min(0f), Tooltip("같은 태그를 가진 보유 레코드 1장마다 더하는 가중치입니다. 기본 가중치는 1입니다.")]
    private float weightPerOwned = 0.4f;
    [SerializeField, Min(1f), Tooltip("태그로 늘어날 수 있는 최대 가중치입니다.")]
    private float maximumWeight = 3f;

    [Header("세트 효과")]
    [SerializeField] private List<RecordTagSet> sets = new();

    public IReadOnlyList<RecordTagSet> Sets => sets;

    /// <summary>레코드의 태그 중 가장 많이 보유한 태그를 기준으로 가중치를 계산합니다.</summary>
    public float GetDrawWeight(IReadOnlyList<string> tags, IReadOnlyDictionary<string, int> ownedCounts)
    {
        int highest = 0;
        if (tags != null && ownedCounts != null)
        {
            foreach (string tag in tags)
            {
                if (string.IsNullOrWhiteSpace(tag) == false && ownedCounts.TryGetValue(tag, out int count))
                {
                    highest = Mathf.Max(highest, count);
                }
            }
        }

        return Mathf.Min(Mathf.Max(1f, maximumWeight), 1f + highest * Mathf.Max(0f, weightPerOwned));
    }
}
