using JetBrains.Annotations;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using UnityEngine;


// 💡 2. 파싱된 선택지 데이터 (UI 및 로직용)
[System.Serializable]
public class EventChoice
{
    public int ChoiceIndex;
    public string TextKey;
    public bool ChoiceIsActive;

    [Header("Cost")]
    public EventCostType CostType;
    public EventCostParam CostParam; // NEW
    public int CostValue;

    [Header("Action")]
    public EventActionType ActionType; // NEW
    public EventActionParam ActionParam; // NEW
    public int ActionValue; // NEW

    [Header("Reward")]
    public EventRewardType RewardType;
    public string RewardParam; // NEW (Enum이 없으므로 string 처리)
    public int RewardValue;

    [Header("Result & Probability")]
    public int Probability;
    public string ResultTextKey;
    public string ResultButtonTextKey;

    [Header("Fail Penalty")]
    public EventActionType FailActionType; // NEW
    public EventActionParam FailActionParam; // NEW
    public string FailTextKey;
    public EventRewardType FailType;
    public string FailParam; // NEW (Enum이 없으므로 string 처리)
    public int FailValue;
}

// 💡 JsonLoader의 TJsonRoot 역할을 해줄 최상위 래퍼 클래스
[System.Serializable]
public class EventInfoJsonRoot
{
    public List<EventInfoJson> eventList;
}

[System.Serializable]
public class EventInfoJson : InfoJson
{
    public string name;
    public string description;
    public int chapter;
    public int choiceIndex;
    public string textkey;

    // Cost
    public string costtype;
    public string costparam; // NEW
    public int costvalue;

    // Action (NEW)
    public string actiontype;
    public string actionparam;
    public int actionvalue;

    // Reward
    public string rewardtype;
    public string rewardparam; // NEW
    public int rewardvalue;

    public int probability;
    public string resulttextkey;
    public string resultbuttontextkey;

    // Fail
    public string failactiontype; // NEW
    public string failactionparam; // NEW
    public string failtextkey;
    public string failtype;
    public string failparam; // NEW
    public int failvalue;

    public string imagekey;
    public int event_is_active;
    public int choice_is_active;
}

[System.Serializable]
public class EventInfo : InfoBase
{
    public int chapter;
    public string nameKey;
    public string descriptionKey;
    public string imageKey;
    public bool isActive;
    public List<EventChoice> eventChoices = new List<EventChoice>();
}

public sealed class EventDataBase : DataBase
{
    // 전체 이벤트 보관소 (ID로 찾기용)
    private Dictionary<int, EventInfo> eventInfos = new Dictionary<int, EventInfo>();

    // 💡 챕터별 이벤트 분류 테이블 (Key: Chapter, Value: List of Event IDs)
    // Chapter 0 = 공통 이벤트 / Chapter 1~ = 챕터 전용 이벤트
    private Dictionary<int, List<int>> chapterEventTable = new Dictionary<int, List<int>>();

    public override void Initialize()
    {
        eventInfos.Clear();
        chapterEventTable.Clear();

        if (jsonAsset == null)
        {
            Debug.LogError("[EventDataBase] jsonAsset이 할당되지 않았습니다!");
            return;
        }

        int currentEventId = -1;
        JsonLoader.LoadJsonList<EventInfoJsonRoot, EventInfoJson, EventInfoJson>(
            jsonAsset,
            root => root.eventList,
            json => json,
            row =>
            {
                // Keep definitions for reuse by shops, but only active events enter the random pool.
                // --- 2. 이벤트 기본 정보 조립 (새로운 ID 등장 시) ---
                if (row.id > 0)
                {
                    currentEventId = row.id;

                    EventInfo newEvent = new EventInfo();
                    newEvent.id = row.id;
                    newEvent.chapter = row.chapter;
                    newEvent.nameKey = row.name;
                    newEvent.descriptionKey = row.description;
                    newEvent.imageKey = row.imagekey;
                    newEvent.isActive = row.event_is_active != 0;

                    eventInfos[currentEventId] = newEvent;

                    if (newEvent.isActive)
                    {
                        if (chapterEventTable.ContainsKey(newEvent.chapter) == false)
                        {
                            chapterEventTable[newEvent.chapter] = new List<int>();
                        }

                        chapterEventTable[newEvent.chapter].Add(currentEventId);
                    }
                }

                // --- 3. 개별 선택지 데이터 조립 ---
                if (currentEventId > 0 && eventInfos.ContainsKey(currentEventId))
                {
                    EventChoice newChoice = new EventChoice();
                    newChoice.ChoiceIndex = row.choiceIndex;
                    newChoice.TextKey = row.textkey;

                    // 💡 개별 선택지 활성화 여부 저장 (UI 스크립트에서 사용)
                    newChoice.ChoiceIsActive = (row.choice_is_active == 1);

                    // 💡 Cost 파싱
                    if (Enum.TryParse(row.costtype, out EventCostType parsedCost))
                    {
                        newChoice.CostType = parsedCost;
                    }

                    if (Enum.TryParse(row.costparam, out EventCostParam parsedCostParam))
                    {
                        newChoice.CostParam = parsedCostParam;
                    }

                    newChoice.CostValue = row.costvalue;

                    // 💡 Action 파싱 (추가됨)
                    if (Enum.TryParse(row.actiontype, out EventActionType parsedAction))
                    {
                        newChoice.ActionType = parsedAction;
                    }

                    if (Enum.TryParse(row.actionparam, out EventActionParam parsedActionParam))
                    {
                        newChoice.ActionParam = parsedActionParam;
                    }

                    newChoice.ActionValue = row.actionvalue;

                    // 💡 Reward 파싱
                    if (Enum.TryParse(row.rewardtype, out EventRewardType parsedReward))
                    {
                        newChoice.RewardType = parsedReward;
                    }

                    newChoice.RewardParam = row.rewardparam; // Enum 없음 (string 보관)
                    newChoice.RewardValue = row.rewardvalue;

                    // Result & Probability
                    newChoice.Probability = row.probability == 0 ? 100 : row.probability;
                    newChoice.ResultTextKey = row.resulttextkey;
                    newChoice.ResultButtonTextKey = string.IsNullOrEmpty(row.resultbuttontextkey)
                        ? "ui_btn_leave" : row.resultbuttontextkey;
                    newChoice.FailTextKey = row.failtextkey;

                    // 💡 Fail Action 파싱 (추가됨)
                    if (Enum.TryParse(row.failactiontype, out EventActionType parsedFailAction))
                    {
                        newChoice.FailActionType = parsedFailAction;
                    }

                    if (Enum.TryParse(row.failactionparam, out EventActionParam parsedFailActionParam))
                    {
                        newChoice.FailActionParam = parsedFailActionParam;
                    }

                    // 💡 Fail Reward/Damage 파싱
                    if (Enum.TryParse(row.failtype, out EventRewardType parsedFailType))
                    {
                        newChoice.FailType = parsedFailType;
                    }

                    newChoice.FailParam = row.failparam; // Enum 없음 (string 보관)
                    newChoice.FailValue = row.failvalue;

                    eventInfos[currentEventId].eventChoices.Add(newChoice);
                }
            }
        );

        Debug.Log($"[EventDataBase] 로드 완료. 활성 이벤트 수: {eventInfos.Values.Count(info => info.isActive)}");
    }

    public EventInfo GetEventInfo(int eventId, bool includeInactive = false)
    {
        if (eventInfos.TryGetValue(eventId, out EventInfo info))
        {
            return includeInactive || info.isActive ? info : null;
        }
        return null;
    }

#if UNITY_EDITOR
    public IEnumerable<EventInfo> GetTestEvents()
    {
        return eventInfos.Values.Where(info => info.isActive);
    }

    // Editor scenarios replace only the in-memory copy, never the JSON asset.
    public void SetTestEvent(EventInfo info)
    {
        if (info == null || info.id <= 0)
        {
            throw new ArgumentException("A positive event ID is required.");
        }

        eventInfos[info.id] = JsonUtility.FromJson<EventInfo>(JsonUtility.ToJson(info));
    }
#endif

    public int GetRandomEventID(int chapter)
    {
        return GetRandomEventID(chapter, null);
    }

    /// <summary>
    /// 챕터에 등장 가능한 이벤트 중 하나를 반환합니다. 가중치 함수가 없으면 균등 확률로 선택합니다.
    /// </summary>
    public int GetRandomEventID(int chapter, Func<int, float> weightSelector)
    {
        // 이번 맵 생성에서 뽑힐 수 있는 후보군 풀(Pool)
        List<int> validEventPool = new List<int>();

        // 1. 공통 이벤트 (Chapter 0) 긁어오기
        if (chapterEventTable.TryGetValue(0, out List<int> commonEvents))
        {
            validEventPool.AddRange(commonEvents);
        }

        // 2. 현재 챕터(예: 1챕터) 전용 이벤트 긁어오기
        if (chapter > 0 && chapterEventTable.TryGetValue(chapter, out List<int> chapterSpecificEvents))
        {
            validEventPool.AddRange(chapterSpecificEvents);
        }

        // 3. 예외 처리 (이벤트가 하나도 없을 경우)
        if (validEventPool.Count == 0)
        {
            Debug.LogWarning($"[EventDataBase] 챕터 {chapter}에 등장할 수 있는 이벤트가 아예 없습니다!");
            return -1; // 또는 기본 이벤트를 강제 할당 (예: 1001)
        }

        // 4. 합쳐진 후보군 중에서 무작위로 하나 픽!
        if (weightSelector == null)
        {
            int randomIndex = UnityEngine.Random.Range(0, validEventPool.Count);
            return validEventPool[randomIndex];
        }

        return PickWeightedEventID(chapter, validEventPool, weightSelector);
    }

    /// <summary>가중치가 0 이하인 이벤트를 제외하고 남은 가중치 비율로 이벤트를 선택합니다.</summary>
    private static int PickWeightedEventID(int chapter, List<int> eventPool, Func<int, float> weightSelector)
    {
        List<float> weights = new List<float>(eventPool.Count);
        float totalWeight = 0f;
        foreach (int eventId in eventPool)
        {
            float weight = weightSelector(eventId);
            if (float.IsNaN(weight) || float.IsInfinity(weight) || weight < 0f)
            {
                weight = 0f;
            }

            weights.Add(weight);
            totalWeight += weight;
        }

        if (totalWeight <= 0f)
        {
            Debug.LogWarning($"[EventDataBase] 챕터 {chapter}의 이벤트 가중치 합이 0입니다.");
            return -1;
        }

        float roll = UnityEngine.Random.value * totalWeight;
        for (int i = 0; i < eventPool.Count; i++)
        {
            roll -= weights[i];
            if (roll < 0f)
            {
                return eventPool[i];
            }
        }

        // Random.value가 1이거나 부동소수 오차로 남은 경우 마지막 유효 후보를 사용한다.
        for (int i = eventPool.Count - 1; i >= 0; i--)
        {
            if (weights[i] > 0f)
            {
                return eventPool[i];
            }
        }

        return -1;
    }
}
