using System.Collections.Generic;
using UnityEngine;

public class StageReplacer
{
    private int currentChapter; // 스테이지 ID를 뽑기 위한 챕터 기억용
    private string currentTheme = string.Empty; // 같은 챕터 안에서 이번 탐사에 뽑힌 지역
    private NodeReplacer nodeReplacer;
    private Dictionary<int, MapNodeInfo> nodeInfoDict = new(); // key : node id value : stage
    private ExploreChapterNodeSettings nodeSettings = new();
    private MapNodeInfo cheatUnlockedBoss;

    public bool UnlockFinalBossForCheat()
    {
        foreach (var info in nodeInfoDict.Values)
        {
            if (info.type != StageType.Boss_Combat || info.isCleared || IsFinalNode(info.nodeId) == false)
            {
                continue;
            }

            cheatUnlockedBoss = info;
            return true;
        }
        return false;
    }

    public bool IsBossUnlockedForCheat(int nodeId)
    {
        return cheatUnlockedBoss != null && cheatUnlockedBoss.isCleared == false && cheatUnlockedBoss.nodeId == nodeId;
    }

    public StageReplacer()
    {
        nodeReplacer = new NodeReplacer();
    }

    /// <summary>뽑힌 지역의 전투와 보스만으로 지도를 만듭니다. 지역이 비어 있으면 챕터 전체에서 고릅니다.</summary>
    public void StartChapter(int chapter,
        string theme,
        float width = 0.0f,
        float height = 0.0f)
    {
        currentChapter = chapter;
        currentTheme = theme;
        nodeSettings = ResolveNodeSettings(chapter);
        cheatUnlockedBoss = null;
        nodeReplacer ??= new NodeReplacer();
        nodeReplacer.SetMaxNodeLevel(nodeSettings.LevelCount);
        nodeReplacer.SetBranchCountRange(nodeSettings.MinBranchCount, nodeSettings.MaxBranchCount);
        nodeReplacer?.ClearMap();
        nodeReplacer?.GenerateNodeMap(width, height);

        AssignStages();
    }

    public void ClearStage()
    {
        cheatUnlockedBoss = null;
        currentChapter = 0;
        nodeReplacer.ClearMap();
    }

    public bool IsCreatedNode()
    {
        return nodeReplacer != null && nodeReplacer.GetLevels().Count > 0;
    }


    public void RestoreStages(int chapter, MapData mapData, StageNodeData stageNodeData)
    {
        cheatUnlockedBoss = null;
        currentChapter = chapter;
        nodeSettings = ResolveNodeSettings(chapter);
        if (mapData != null)
        {
            nodeReplacer?.RestoreMap(mapData.nodes);
        }

        nodeInfoDict.Clear();
        nodeInfoDict[0] = new MapNodeInfo
        {
            nodeId = 0,
            type = StageType.None,
            contentId = 0,
            mapIndex = 0
        };

        foreach (MapNodeInfo savedInfo in stageNodeData?.nodeInfos ?? new List<MapNodeInfo>())
        {
            if (savedInfo.contentId == 0 && savedInfo.nodeId == 0)
            {
                continue;
            }

            // 저장된 껍데기를 깊은 복사(Copy)해서 딕셔너리에 연결!
            var restored = savedInfo.Copy();
            // 구버전 지도에는 수식어가 없습니다. 이미 정해진 값이나 침식은 다시 추첨하지 않습니다.
            if (restored.type == StageType.Combat && restored.IsElite == false)
            {
                AssignEliteAffix(restored);
            }
            nodeInfoDict[savedInfo.nodeId] = restored;
        }
        if (System.Linq.Enumerable.Any(nodeInfoDict.Values, n => n.type == StageType.Shop) == false)
        {
            var shop = nodeReplacer.InsertShopBeforeBoss();
            if (shop != null)
            {
                nodeInfoDict[shop.id] = new MapNodeInfo
                {
                    nodeId = shop.id,
                    type = StageType.Shop,
                    mapIndex = -1
                };
            }
        }
        if (nodeReplacer.ValidateShopConnections() == false)
        {
            Debug.LogError("Restored map contains invalid shop/boss connections.");
        }
    }

    public Dictionary<int, MapNodeInfo> GetNodeToInfo()
    {
        return nodeInfoDict;
    }

    public List<List<MapNode>> GetLevels()
    {
        return nodeReplacer.GetLevels();
    }

    public MapNodeInfo GetNodeInfo(int nodeId)
    {
        if (nodeInfoDict.TryGetValue(nodeId, out var info))
        {
            return info;
        }

        return null;
    }

    public MapNodeInfo GetReplacedNodeInfo(int nodeId)
    {
        if (nodeInfoDict.TryGetValue(nodeId, out var info))
        {
            return info;
        }
        else
        {
            return new MapNodeInfo
            {
                nodeId = nodeId,
                type = StageType.None
            };
        }
    }

    public bool CanEnableNode(int curr, int target)
    {
        return nodeReplacer != null && nodeReplacer.CanEnableNode(curr, target);
    }

    public int GetNodeLevel(int nodeId)
    {
        return nodeReplacer.GetNodeLevel(nodeId);
    }

    public float GetTotalHorizontalSpacing()
    {
        return nodeReplacer?.GetTotalHorizontalSpacing() ?? 0f;
    }

    public float GetTotalVerticalSpacing()
    {
        return nodeReplacer?.GetTotalVerticalSpacing() ?? 0f;
    }

    public bool IsFinalNode(int nodeId)
    {
        return nodeReplacer != null && nodeReplacer.IsFinalNode(nodeId);
    }

    public StageNodeData GetSaveData()
    {
        StageNodeData data = new();

        foreach (var pair in nodeInfoDict)
        {
            data.nodeInfos.Add(pair.Value);
        }

        return data;
    }

    public MapData GetMapData(
    int chapter,
    int currentNodeId,
    string biomeName,
    RunStatus runStatus)
    {
        MapData data = new()
        {
            chapter = chapter,
            currentNodeId = currentNodeId,
            biomeName = biomeName,
            runStatus = runStatus
        };

        foreach (var level in nodeReplacer.GetLevels())
        {
            foreach (var node in level)
            {
                data.nodes.Add(node);
            }
        }

        return data;
    }

    private void AssignStages()
    {
        Debug.Assert(DataBaseManager.Instance != null, $"DataBaseManager is Null");

        var levels = nodeReplacer.GetLevels();
        nodeInfoDict.Clear();

        for (int level = 0; level < levels.Count; level++)
        {
            if (level == 0)
            {
                nodeInfoDict[0] = new MapNodeInfo
                {
                    nodeId = 0,
                    type = StageType.None,
                    contentId = 0,
                    mapIndex = 0
                }; // 시작 노드
                continue;
            }

            bool isLastLevel = (level == levels.Count - 1);

            foreach (var node in levels[level])
            {
                MapNodeInfo info = new MapNodeInfo();
                info.nodeId = node.id;

                if (isLastLevel)
                {
                    // 보스용 스테이지 풀에서 랜덤추출
                    info.type = StageType.Boss_Combat;
                    StageInfo bossStage
                        = DataBaseManager.Instance.
                        SafeInvoke(v => v.GetRandomBossStageInfo(currentChapter, currentTheme));
                    if (bossStage == null)
                    {
                        continue;
                    }

                    info.contentId = bossStage.id;
                    info.mapIndex = -1; // 보스 전용 맵
                    info.clearRewardId = bossStage.clearRewardId;
                }
                else if (level == levels.Count - 2)
                {
                    info.type = StageType.Shop;
                    info.mapIndex = -1;
                }
                else
                {
                    // 이벤트 vs 전투 분기
                    if (TryAssignNormalLevelNode(info, level) == false)
                    {
                        continue;
                    }
                }

                nodeInfoDict[node.id] = info;
            }

            if (level >= nodeSettings.ErosionMinLevel && level < levels.Count - 2 &&
                nodeSettings.ErosionChance > 0f && Random.value < nodeSettings.ErosionChance)
            {
                AssignErosion(levels[level - 1], levels[level]);
            }
        }
    }

    /// <summary>첫 웨이브에서 실제 승격될 개체를 기준으로 지도와 전투가 공유하는 수식어를 뽑습니다.</summary>
    private void AssignEliteAffix(MapNodeInfo info)
    {
        if (nodeSettings.IsEliteStage(info.contentId) == false)
        {
            return;
        }

        int leader = GetLeaderID(info);
        if (leader > 0)
        {
            info.affix = SO_GameSettings.Instance.SafeInvoke(game => game.EliteAffixSettings)
                .SafeInvoke(settings => settings.PickForLeader(leader));
        }
    }

    /// <summary>스폰과 동일한 순서로 첫 웨이브의 리더를 찾습니다.</summary>
    private static int GetLeaderID(MapNodeInfo info)
    {
        var stage = DataBaseManager.Instance.SafeInvoke(db => db.GetStageInfo(info.contentId));
        if (stage?.groupIds == null || stage.groupIds.Count == 0)
        {
            return 0;
        }

        var monsters = DataBaseManager.Instance.SafeInvoke(db => db.GetMonsterGroupData(stage.groupIds[0]))?.CreateSpawnList();
        if (monsters == null || monsters.Count == 0)
        {
            return 0;
        }
        return monsters[SpawnManager.FindEliteLeaderIndex(monsters)];
    }

    /// <summary>어느 이전 노드에서도 침식 전투가 유일한 길이 되지 않도록 한 열에 하나만 배치합니다.</summary>
    private void AssignErosion(List<MapNode> previous, List<MapNode> current)
    {
        var choices = new List<MapNodeInfo>();
        foreach (var node in current)
        {
            if (nodeInfoDict.TryGetValue(node.id, out var info) == false || info.type != StageType.Combat)
            {
                continue;
            }

            if (previous.Exists(parent => parent.nextNodeIds.Contains(node.id) &&
                parent.nextNodeIds.Exists(id => id != node.id && nodeInfoDict.ContainsKey(id)) == false))
            {
                continue;
            }
            choices.Add(info);
        }
        if (choices.Count == 0)
        {
            return;
        }

        var target = choices[Random.Range(0, choices.Count)];
        var options = new List<NodeErosion>
        {
            NodeErosion.RedMist,
            NodeErosion.WarpedTime,
            NodeErosion.Silence
        };
        if (target.IsElite)
        {
            options.Add(NodeErosion.UnstableMemory);
        }
        else if (HasNormalMonster(target))
        {
            options.Add(NodeErosion.Overgrowth);
        }

        target.erosion = options[Random.Range(0, options.Count)];
        if (target.erosion == NodeErosion.UnstableMemory)
        {
            int leader = GetLeaderID(target);
            target.extraAffix = SO_GameSettings.Instance.SafeInvoke(game => game.EliteAffixSettings)
                .SafeInvoke(settings => settings.PickForLeader(leader, target.affix));
            if (target.extraAffix == EliteAffixType.None)
            {
                target.erosion = NodeErosion.RedMist;
            }
        }
    }

    /// <summary>일반 몬스터가 하나도 없는 전투에는 증식 보상을 배치하지 않습니다.</summary>
    private static bool HasNormalMonster(MapNodeInfo info)
    {
        var db = DataBaseManager.Instance;
        var stage = db.GetStageInfo(info.contentId);
        foreach (int groupID in stage.groupIds)
        {
            var group = db.GetMonsterGroupData(groupID);
            if (group != null && group.CreateSpawnList().Exists(SpawnManager.IsNormalMonster))
            {
                return true;
            }
        }
        return false;
    }

    /// <summary>
    /// 챕터의 노드 생성 설정을 가져옵니다. 설정 에셋이 없으면 기존 고정 규칙과 같은 기본값을 사용합니다.
    /// </summary>
    private static ExploreChapterNodeSettings ResolveNodeSettings(int chapter)
    {
        SO_ExploreNodeSettings settings = SO_GameSettings.Instance.ExploreNodeSettings;
        if (settings == null)
        {
            return new ExploreChapterNodeSettings();
        }

        return settings.GetChapterSettings(chapter);
    }

    /// <summary>
    /// 일반 단계 노드에 이벤트 또는 전투 스테이지를 배정합니다. 배정할 콘텐츠가 없으면 false를 반환합니다.
    /// </summary>
    private bool TryAssignNormalLevelNode(MapNodeInfo info, int level)
    {
        if (level >= nodeSettings.EventMinLevel && UnityEngine.Random.value < nodeSettings.EventChance)
        {
            int eventId = DataBaseManager.Instance.GetRandomEventID(currentChapter, nodeSettings.GetEventWeight);
            if (eventId > 0)
            {
                info.type = StageType.Event;
                info.contentId = eventId;
                info.mapIndex = -1;
                return true;
            }

            // 등장 가능한 이벤트가 없으면 빈 이벤트 노드 대신 전투 노드로 배정한다.
        }

        bool isElite = level >= nodeSettings.EliteMinLevel &&
            nodeSettings.HasEliteStages &&
            UnityEngine.Random.value < nodeSettings.EliteChance;
        int stageId = PickCombatStageId(isElite);
        StageInfo stage = DataBaseManager.Instance.GetStageInfo(stageId);
        if (stage == null)
        {
            return false;
        }

        info.type = StageType.Combat;
        info.contentId = stage.id;
        info.mapIndex = stage.mapIndex;
        info.clearRewardId = stage.clearRewardId;
        AssignEliteAffix(info);
        return true;
    }

    /// <summary>
    /// 엘리트 여부에 맞는 전투 스테이지 ID를 선택합니다. 후보가 없으면 챕터 전체 전투 스테이지에서 선택합니다.
    /// </summary>
    private int PickCombatStageId(bool isElite)
    {
        DataBaseManager dataBase = DataBaseManager.Instance;

        // 엘리트 스테이지가 지정되지 않았으면 지역 전투 스테이지 전체에서 선택한다.
        if (nodeSettings.HasEliteStages == false)
        {
            return PickThemeStageId();
        }

        if (isElite)
        {
            int eliteStageId = dataBase.GetRandomStageID(currentChapter, IsThemeEliteStage);
            if (eliteStageId >= 0)
            {
                return eliteStageId;
            }
        }

        // 엘리트로 지정된 스테이지는 일반 전투 후보에서 제외한다.
        int normalStageId = dataBase.GetRandomStageID(currentChapter, IsNormalCombatStage);
        if (normalStageId >= 0)
        {
            return normalStageId;
        }

        return PickThemeStageId();
    }

    /// <summary>이번 지역의 전투 스테이지를 고르고, 하나도 없으면 챕터 전체에서 고릅니다.</summary>
    private int PickThemeStageId()
    {
        DataBaseManager dataBase = DataBaseManager.Instance;
        int stageId = dataBase.GetRandomStageID(currentChapter, IsThemeStage);
        return stageId >= 0 ? stageId : dataBase.GetRandomStageID(currentChapter);
    }

    /// <summary>엘리트로 지정되지 않은 이번 지역의 일반 전투 스테이지인지 확인합니다.</summary>
    private bool IsNormalCombatStage(int stageId)
    {
        return IsThemeStage(stageId) && nodeSettings.IsEliteStage(stageId) == false;
    }

    /// <summary>이번 지역의 엘리트 스테이지인지 확인합니다.</summary>
    private bool IsThemeEliteStage(int stageId)
    {
        return IsThemeStage(stageId) && nodeSettings.IsEliteStage(stageId);
    }

    /// <summary>스테이지가 이번에 뽑힌 지역에 속하는지 확인합니다.</summary>
    private bool IsThemeStage(int stageId)
    {
        return string.IsNullOrEmpty(currentTheme) ||
            DataBaseManager.Instance.GetStageInfo(stageId)?.theme == currentTheme;
    }
}
