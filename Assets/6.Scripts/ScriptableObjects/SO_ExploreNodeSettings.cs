using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>이벤트 한 건의 등장 가중치 한 행입니다.</summary>
[Serializable]
public sealed class ExploreEventWeight
{
    public int eventId;
    [Min(0f)] public float weight = ExploreChapterNodeSettings.DefaultEventWeight;
}

/// <summary>한 챕터의 탐사 맵 노드 생성 규칙입니다.</summary>
[Serializable]
public sealed class ExploreChapterNodeSettings
{
    // 시작, 상점, 보스 단계가 고정이므로 일반 단계가 최소 1개 남도록 4단계부터 허용한다.
    public const int MinLevelCount = 4;
    public const int MaxLevelCount = 15;
    // NodeReplacer.ValidateShopConnections가 한 단계 최대 3개 노드를 기준으로 검증한다.
    public const int MinBranchLimit = 1;
    public const int MaxBranchLimit = 3;
    public const int FixedLevelCount = 3;
    public const float DefaultEventWeight = 1f;

    [Tooltip("설정을 적용할 챕터 번호입니다.")]
    [SerializeField] private int chapter = 1;

    [Header("노드 구성")]
    [Tooltip("시작, 상점, 보스 노드를 포함한 전체 단계 수입니다.")]
    [Range(MinLevelCount, MaxLevelCount)]
    [SerializeField] private int levelCount = 6;

    [Tooltip("일반 단계 한 열에 배치되는 최소 노드 수입니다.")]
    [Range(MinBranchLimit, MaxBranchLimit)]
    [SerializeField] private int minBranchCount = 2;

    [Tooltip("일반 단계 한 열에 배치되는 최대 노드 수입니다.")]
    [Range(MinBranchLimit, MaxBranchLimit)]
    [SerializeField] private int maxBranchCount = 3;

    [Header("이벤트")]
    [Tooltip("일반 단계 노드가 이벤트 노드가 될 확률입니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float eventChance = 0.25f;

    [Tooltip("이벤트 노드가 등장하기 시작하는 단계입니다. 시작 노드는 0단계입니다.")]
    [Min(1)]
    [SerializeField] private int eventMinLevel = 2;

    [Tooltip("목록에 없는 이벤트는 기본 가중치 1로 등장합니다.")]
    [SerializeField] private List<ExploreEventWeight> eventWeights = new();

    [Header("괴이 침식")]
    [SerializeField, Range(0f, 1f), Tooltip("우회 가능한 전투가 있는 단계마다 최대 한 곳에 적용합니다.")]
    private float erosionChance = 0.5f;
    [SerializeField, Min(1)] private int erosionMinLevel = 2;

    public float ErosionChance => SanitizeChance(erosionChance);
    public int ErosionMinLevel => Mathf.Max(1, erosionMinLevel);

    [Header("엘리트")]
    [Tooltip("전투 노드가 엘리트 스테이지가 될 확률입니다.")]
    [Range(0f, 1f)]
    [SerializeField] private float eliteChance = 0f;

    [Tooltip("엘리트 스테이지가 등장하기 시작하는 단계입니다. 시작 노드는 0단계입니다.")]
    [Min(1)]
    [SerializeField] private int eliteMinLevel = 2;

    [Tooltip("엘리트로 취급할 전투 스테이지 ID입니다. 지정된 스테이지는 일반 전투 후보에서 제외됩니다.")]
    [SerializeField] private List<int> eliteStageIds = new();

    public int Chapter
    {
        get
        {
            return chapter;
        }
    }

    public int LevelCount
    {
        get
        {
            return Mathf.Clamp(levelCount, MinLevelCount, MaxLevelCount);
        }
    }

    public int MinBranchCount
    {
        get
        {
            return Mathf.Clamp(minBranchCount, MinBranchLimit, MaxBranchLimit);
        }
    }

    public int MaxBranchCount
    {
        get
        {
            return Mathf.Clamp(maxBranchCount, MinBranchCount, MaxBranchLimit);
        }
    }

    public float EventChance
    {
        get
        {
            return SanitizeChance(eventChance);
        }
    }

    public int EventMinLevel
    {
        get
        {
            return Mathf.Max(1, eventMinLevel);
        }
    }

    public float EliteChance
    {
        get
        {
            return SanitizeChance(eliteChance);
        }
    }

    public int EliteMinLevel
    {
        get
        {
            return Mathf.Max(1, eliteMinLevel);
        }
    }

    public bool HasEliteStages
    {
        get
        {
            return eliteStageIds != null && eliteStageIds.Count > 0;
        }
    }

    /// <summary>해당 스테이지가 엘리트 스테이지로 지정되었는지 확인합니다.</summary>
    public bool IsEliteStage(int stageId)
    {
        return eliteStageIds != null && eliteStageIds.Contains(stageId);
    }

    /// <summary>이벤트의 등장 가중치를 반환합니다. 목록에 없으면 기본 가중치를 사용합니다.</summary>
    public float GetEventWeight(int eventId)
    {
        if (eventWeights == null)
        {
            return DefaultEventWeight;
        }

        foreach (ExploreEventWeight entry in eventWeights)
        {
            if (entry == null || entry.eventId != eventId)
            {
                continue;
            }

            if (float.IsNaN(entry.weight) || float.IsInfinity(entry.weight))
            {
                return 0f;
            }

            return Mathf.Max(0f, entry.weight);
        }

        return DefaultEventWeight;
    }

    /// <summary>Inspector에서 입력된 값을 허용 범위로 정리합니다.</summary>
    public void Validate()
    {
        levelCount = LevelCount;
        minBranchCount = MinBranchCount;
        maxBranchCount = MaxBranchCount;
        eventChance = EventChance;
        eventMinLevel = EventMinLevel;
        eliteChance = EliteChance;
        erosionChance = ErosionChance;
        erosionMinLevel = ErosionMinLevel;
        eliteMinLevel = EliteMinLevel;
        eventWeights ??= new List<ExploreEventWeight>();
        eliteStageIds ??= new List<int>();
    }

    /// <summary>NaN, 무한대를 0으로 처리하고 확률을 0~1로 제한합니다.</summary>
    private static float SanitizeChance(float value)
    {
        if (float.IsNaN(value) || float.IsInfinity(value))
        {
            return 0f;
        }

        return Mathf.Clamp01(value);
    }
}

/// <summary>탐사 맵 노드 생성 규칙을 챕터별로 정의합니다.</summary>
[CreateAssetMenu(fileName = "SO_ExploreNodeSettings", menuName = "Scriptable Objects/Explore Node Settings")]
public sealed class SO_ExploreNodeSettings : ScriptableObject
{
    [Header("괴이 침식 효과")]
    [Min(0f)] public float mistAttackBonus = 0.25f;
    [Min(0f)] public float mistCoinBonus = 0.5f;
    [Min(0f)] public float overgrowthBonus = 0.5f;
    [Min(0f)] public float timeSpeedBonus = 0.2f;
    [Range(0f, 1f)] public float silencePenalty = 0.4f;
    [Min(1)] public int bonusFragments = 3;

    [Tooltip("챕터별 설정이 없을 때 사용하는 기본 규칙입니다.")]
    [SerializeField] private ExploreChapterNodeSettings defaultSettings = new();

    [Tooltip("챕터별 노드 생성 규칙입니다. 같은 챕터가 여러 개면 위쪽 항목을 사용합니다.")]
    [SerializeField] private List<ExploreChapterNodeSettings> chapters = new();

    /// <summary>챕터의 노드 생성 규칙을 반환합니다. 없으면 기본 규칙을 반환합니다.</summary>
    public ExploreChapterNodeSettings GetChapterSettings(int chapter)
    {
        if (chapters != null)
        {
            foreach (ExploreChapterNodeSettings settings in chapters)
            {
                if (settings != null && settings.Chapter == chapter)
                {
                    return settings;
                }
            }
        }

        if (defaultSettings == null)
        {
            defaultSettings = new ExploreChapterNodeSettings();
        }

        return defaultSettings;
    }

    /// <summary>Inspector 수정 시 모든 챕터 설정 값을 허용 범위로 정리합니다.</summary>
    private void OnValidate()
    {
        defaultSettings?.Validate();
        if (chapters == null)
        {
            return;
        }

        foreach (ExploreChapterNodeSettings settings in chapters)
        {
            settings?.Validate();
        }
    }
}
