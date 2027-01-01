using System;
using UnityEngine;

/// <summary>게임 전역에서 사용하는 설정 테이블 참조를 제공합니다.</summary>
[CreateAssetMenu(fileName = "SO_GameSettings", menuName = "Scriptable Objects/Game Settings")]
public sealed class SO_GameSettings : SO_Singleton<SO_GameSettings>
{
    [SerializeField] private SO_RecordRarityTable recordRarityTable;

    public SO_RecordRarityTable RecordRarityTable
    {
        get
        {
            if (recordRarityTable == null)
            {
                throw new InvalidOperationException("SO_GameSettings에 레코드 등급 확률 테이블을 연결해주세요.");
            }

            return recordRarityTable;
        }
    }

    [Tooltip("탐사 맵 노드 생성 규칙입니다. 비어 있으면 기본 규칙을 사용합니다.")]
    [SerializeField] private SO_ExploreNodeSettings exploreNodeSettings;

    [Tooltip("보유 태그에 따른 추첨 가중치와 세트 효과입니다. 비어 있으면 사용하지 않습니다.")]
    [SerializeField] private SO_RecordTagTable recordTagTable;
    [Tooltip("엘리트 스테이지의 수식어 설정입니다. 비어 있으면 수식어를 붙이지 않습니다.")]
    [SerializeField] private SO_EliteAffixSettings eliteAffixSettings;

    [Tooltip("기록 파편 지급량과 기억 복원 특성입니다. 비어 있으면 파편을 지급하지 않습니다.")]
    [SerializeField] private SO_MemoryRestoreSettings memoryRestoreSettings;

    [Tooltip("시작 액티브 스킬의 등장 가중치와 리롤 횟수입니다. 비어 있으면 매직 스크롤과 같은 가중치를 사용합니다.")]
    [SerializeField] private SO_StartingSkillSettings startingSkillSettings;

    public SO_StartingSkillSettings StartingSkillSettings => startingSkillSettings;
    public SO_MemoryRestoreSettings MemoryRestoreSettings => memoryRestoreSettings;
    public SO_RecordTagTable RecordTagTable => recordTagTable;
    public SO_EliteAffixSettings EliteAffixSettings => eliteAffixSettings;

    /// <summary>탐사 맵 노드 생성 설정을 반환합니다. 연결되지 않았으면 null을 반환합니다.</summary>
    public SO_ExploreNodeSettings ExploreNodeSettings
    {
        get
        {
            return exploreNodeSettings;
        }
    }
}
