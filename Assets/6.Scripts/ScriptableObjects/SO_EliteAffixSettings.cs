using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>엘리트에게 붙는 수식어입니다. 저장된 값이 바뀌지 않도록 새 수식어는 뒤에 추가합니다.</summary>
public enum EliteAffixType
{
    None = 0,
    Shield,
    Split,
    Explosion,
    Reinforcement,
}

/// <summary>수식어 하나의 추첨 가중치와 전투 시작 안내 문구입니다.</summary>
[Serializable]
public sealed class EliteAffixEntry
{
    public EliteAffixType affix;
    [Min(0f)] public float weight = 1f;
    [Tooltip("전투 시작 시 표시할 문구 또는 문구 키입니다.")]
    public string announcement;
}

/// <summary>분열할 때 같은 종류 대신 등장시킬 몬스터입니다.</summary>
[Serializable]
public sealed class EliteSplitOverride
{
    public int monsterID;
    public int splitMonsterID;
}

/// <summary>엘리트 승격 능력치와 수식어별 수치를 정의합니다.</summary>
[CreateAssetMenu(fileName = "SO_EliteAffixSettings", menuName = "Scriptable Objects/Elite Affix Settings")]
public sealed class SO_EliteAffixSettings : ScriptableObject
{
    [SerializeField] private SO_NPCObjects npcObjects;
    [SerializeField] private List<EliteAffixEntry> entries = new();

    [Header("승격 (원래 엘리트가 없는 무리의 첫 번째 몬스터)")]
    [SerializeField, Min(1f)] private float promotedHealthMultiplier = 4f;
    [SerializeField, Min(1f)] private float promotedAttackMultiplier = 1.3f;
    [SerializeField, Min(1f)] private float promotedScale = 1.25f;

    [Header("보호막")]
    [SerializeField] private SO_BaseEffect shieldDefinition;
    [SerializeField, Tooltip("보호막이 유지되는 동안 따라다닐 연출의 풀 태그입니다.")]
    private string shieldVisualTag = "ManaBarrierEffect";
    [SerializeField, Range(0.05f, 2f), Tooltip("최대 체력 대비 보호막 흡수량입니다.")]
    private float shieldHealthRatio = 0.4f;

    [Header("분열")]
    [SerializeField, Min(1)] private int splitCount = 2;
    [SerializeField, Range(0.05f, 1f), Tooltip("분열체 하나가 갖는 체력의 원본 최대 체력 대비 비율입니다.")]
    private float splitHealthRatio = 0.2f;
    [SerializeField, Min(0f)] private float splitDistance = 1.2f;
    [SerializeField] private List<EliteSplitOverride> splitOverrides = new();

    [Header("사망 시 폭발")]
    [SerializeField, Range(0.3f, 1.8f), Tooltip("시체가 2초 뒤 사라지므로 그보다 짧아야 합니다.")]
    private float explosionDelay = 1.2f;
    [SerializeField, Min(0.5f)] private float explosionRadius = 3f;
    [SerializeField, Min(0f), Tooltip("엘리트 공격력 대비 폭발 피해 비율입니다.")]
    private float explosionAttackRatio = 1.5f;
    [SerializeField] private HitData explosionHit = new();
    [SerializeField] private string explosionEffectTag = "Explosion_01";
    [SerializeField] private string explosionSoundName = "sfx_mon_mortar_explosion";

    [Header("신호 증원")]
    [SerializeField] private int reinforcementMonsterID = 103;
    [SerializeField, Min(1)] private int reinforcementCount = 2;
    [SerializeField, Min(1)] private int reinforcementMaximumCalls = 2;
    [SerializeField, Min(1), Tooltip("증원을 포함한 동시 전투 인원의 상한입니다.")]
    private int reinforcementMaximumActive = 8;
    [SerializeField, Min(0f)] private float reinforcementInterval = 8f;
    [SerializeField, Min(0.1f), Tooltip("등장 위치를 예고하는 시간입니다. 이 사이에 무력화하거나 처치하면 취소됩니다.")]
    private float reinforcementSignalDuration = 2.5f;
    [SerializeField, Min(0f)] private float reinforcementRadius = 2.5f;

    public float PromotedHealthMultiplier => Mathf.Max(1f, promotedHealthMultiplier);
    public float PromotedAttackMultiplier => Mathf.Max(1f, promotedAttackMultiplier);
    public float PromotedScale => Mathf.Max(1f, promotedScale);
    public SO_BaseEffect ShieldDefinition => shieldDefinition;
    public string ShieldVisualTag => shieldVisualTag;
    public float ShieldHealthRatio => shieldHealthRatio;
    public int SplitCount => splitCount;
    public float SplitHealthRatio => splitHealthRatio;
    public float SplitDistance => splitDistance;
    public float ExplosionDelay => explosionDelay;
    public float ExplosionRadius => explosionRadius;
    public float ExplosionAttackRatio => explosionAttackRatio;
    public HitData ExplosionHit => explosionHit;
    public string ExplosionEffectTag => explosionEffectTag;
    public string ExplosionSoundName => explosionSoundName;
    public int ReinforcementMonsterID => reinforcementMonsterID;
    public int ReinforcementCount => reinforcementCount;
    public int ReinforcementMaximumCalls => reinforcementMaximumCalls;
    public int ReinforcementMaximumActive => reinforcementMaximumActive;
    public float ReinforcementInterval => reinforcementInterval;
    public float ReinforcementSignalDuration => reinforcementSignalDuration;
    public float ReinforcementRadius => reinforcementRadius;

    /// <summary>풀 생성 전에도 실제 리더 프리팹의 고유 기믹을 제외합니다.</summary>
    public EliteAffixType PickForLeader(int monsterID, EliteAffixType excluded = EliteAffixType.None)
    {
        var prefab = npcObjects.SafeInvoke(data => data.list.Find(entry => entry.id == monsterID)?.obj);
        return PickAffix(prefab != null && prefab.TryGetComponent<BreakSplitComponent>(out _),
            prefab != null && prefab.TryGetComponent<ReinforcementSignalComponent>(out _), excluded);
    }

    /// <summary>가중치로 수식어를 고릅니다. 이미 같은 기믹을 가진 몬스터에게는 겹치는 수식어를 붙이지 않습니다.</summary>
    public EliteAffixType PickAffix(bool hasSplit, bool hasReinforcement, EliteAffixType excluded = EliteAffixType.None)
    {
        float total = 0f;
        foreach (EliteAffixEntry entry in entries)
        {
            total += GetUsableWeight(entry, hasSplit, hasReinforcement, excluded);
        }

        if (total <= 0f)
        {
            return EliteAffixType.None;
        }

        float roll = UnityEngine.Random.value * total;
        EliteAffixType picked = EliteAffixType.None;
        foreach (EliteAffixEntry entry in entries)
        {
            float weight = GetUsableWeight(entry, hasSplit, hasReinforcement, excluded);
            if (weight <= 0f)
            {
                continue;
            }

            picked = entry.affix;
            roll -= weight;
            if (roll < 0f)
            {
                break;
            }
        }

        return picked;
    }

    private static float GetUsableWeight(EliteAffixEntry entry, bool hasSplit, bool hasReinforcement,
        EliteAffixType excluded)
    {
        if (entry == null || entry.affix == excluded || entry.affix == EliteAffixType.None ||
            (hasSplit && entry.affix == EliteAffixType.Split) ||
            (hasReinforcement && entry.affix == EliteAffixType.Reinforcement))
        {
            return 0f;
        }

        return Mathf.Max(0f, entry.weight);
    }

    /// <summary>수식어의 안내 문구를 반환합니다. 없으면 빈 문자열입니다.</summary>
    public string GetAnnouncement(EliteAffixType affix)
    {
        foreach (EliteAffixEntry entry in entries)
        {
            if (entry != null && entry.affix == affix)
            {
                return entry.announcement;
            }
        }

        return string.Empty;
    }

    /// <summary>분열체로 등장할 몬스터 ID를 반환합니다. 지정하지 않은 몬스터는 자기 자신으로 분열합니다.</summary>
    public int GetSplitMonsterID(int monsterID)
    {
        foreach (EliteSplitOverride entry in splitOverrides)
        {
            if (entry != null && entry.monsterID == monsterID)
            {
                return entry.splitMonsterID;
            }
        }

        return monsterID;
    }
}
