using System.Collections.Generic;
using UnityEngine;

public class PlayerManager :
    Singleton<PlayerManager>
{
    public SO_PlayerObjects playerObjects;
    public SO_JobData jobdata;
    [Tooltip("Character base-stat ScriptableObjects. Add every playable character here.")]
    public List<CharStatusData> charInfoDataList = new();

    public PlayerData Data
    {
        get;
        private set;
    } = new();

    /// <summary>이전 메모리 드론 선택을 탐사 초기화와 관계없이 보관합니다.</summary>
    public void RememberMemoryDrone(string droneId)
    {
        if (string.IsNullOrEmpty(droneId) || Data.lastSelectedMemoryDroneId == droneId)
        {
            return;
        }

        Data.lastSelectedMemoryDroneId = droneId;
        SaveManager.SavePlayerData(Data);
    }

    /// <summary>개방한 영구 특성의 단계를 반환합니다. 설정된 최대 단계를 넘지 않습니다.</summary>
    public int GetMemoryTraitLevel(MemoryTraitType type)
    {
        var definition = SO_GameSettings.Instance.SafeInvoke(settings => settings.MemoryRestoreSettings)
            .SafeInvoke(settings => settings.FindTrait(type));
        var saved = Data.memoryTraits?.Find(trait => trait != null && trait.type == type);
        if (definition == null || saved == null)
        {
            return 0;
        }

        return Mathf.Clamp(saved.level, 0, definition.MaxLevel);
    }

    /// <summary>기록 파편을 사용해 영구 특성을 한 단계 개방하고 즉시 저장합니다.</summary>
    public bool TryUpgradeMemoryTrait(MemoryTraitType type)
    {
        var definition = SO_GameSettings.Instance.SafeInvoke(settings => settings.MemoryRestoreSettings)
            .SafeInvoke(settings => settings.FindTrait(type));
        if (definition == null)
        {
            return false;
        }

        int level = GetMemoryTraitLevel(type);
        int cost = definition.GetNextCost(level);
        if (cost < 0 || (cost > 0 && CurrencyManager.Instance.SafeInvoke(
            wallet => wallet.SpendCurrency(CurrencyType.MEMORY_FRAGMENT, cost)) == false))
        {
            return false;
        }

        Data.memoryTraits ??= new List<MemoryTraitSaveData>();
        var saved = Data.memoryTraits.Find(trait => trait != null && trait.type == type);
        if (saved == null)
        {
            saved = new MemoryTraitSaveData
            {
                type = type
            };
            Data.memoryTraits.Add(saved);
        }

        saved.level = level + 1;
        SaveManager.SavePlayerData(Data);
        InventoryManager.Instance.SafeInvoke(inventory => inventory.SaveIfDirty());
        return true;
    }

    /// <summary>진행 단계를 캐릭터나 탐사 저장과 별도로 즉시 저장합니다.</summary>
    public void SetTutorialProgress(TutorialStep step)
    {
        Data.tutorialStep = step;
        if (step != TutorialStep.None)
        {
            Data.hasCompletedTutorial = false;
        }
        SaveManager.SavePlayerData(Data);
    }

    /// <summary>튜토리얼 완료 이력은 탐사가 초기화되어도 유지합니다.</summary>
    public void CompleteTutorial()
    {
        Data.hasCompletedTutorial = true;
        Data.tutorialStep = TutorialStep.None;
        SaveManager.SavePlayerData(Data);
    }

    private List<int> characterIds = new List<int>();
    public List<int> CharIds
    {
        get
        {
            return characterIds;
        }
    }
    // key : char id
    private Dictionary<int, CharStatusData> charStatusDatas = new();
    private readonly Dictionary<int, CharStatusData> runCharacterStatus = new();
    private Dictionary<int, int> charClass = new();
    private Dictionary<int, CharEquipmentData> charEquipments = new();
    private Dictionary<int, int> charEquippedSkills = new();

    private bool isDirty = false;
    public bool IsDirty
    {
        get
        {
            return isDirty;
        }
    }

    private Dictionary<int, Player> currentPlayerDicts = new Dictionary<int, Player>();

    protected override void Awake()
    {
        base.Awake();

        if (IsDuplicate)
        {
            return;
        }
    }

    public void SetCurrentPlayer(Player player)
    {
        currentPlayerDicts[player.CharID] = player;
    }

    //TODO : 가장 ID가 적은 녀석부터 처리
    public Player GetCurrentPlayer(int charID = 0)
    {
        if (charID > 0)
        {
            return currentPlayerDicts.TryGetValue(charID, out var selected) ? selected : null;
        }

        foreach (KeyValuePair<int, Player> p in currentPlayerDicts)
        {
            if (p.Value != null)
            {
                return p.Value;
            }
        }

        return null;
    }

    public void SetDirty()
    {
        isDirty = true;
        Debug.Log($"PlayerManager Dirty On");
    }

    public void OnInit()
    {
        Data = SaveManager.LoadPlayerData();
        charStatusDatas.Clear();
        foreach (CharStatusData charInfoData in charInfoDataList)
        {
            if (charInfoData == null)
            {
                continue;
            }

            if (charStatusDatas.ContainsKey(charInfoData.id))
            {
                Debug.LogWarning($"Duplicate character info ID: {charInfoData.id}. The last asset in PlayerManager will be used.");
            }

            charStatusDatas[charInfoData.id] = charInfoData;
        }

        charClass.Clear();
        characterIds.Clear();
        charEquipments.Clear();
        charEquippedSkills.Clear();

        var loadInfo = SaveManager.LoadCharInfoData();
        if (loadInfo != null)
        {
            foreach (var info in loadInfo.charInfoList)
            {
                characterIds.Add(info.charId);
                charClass.Add(info.charId, info.classID);
                var charEquipment = CreateCharEquipmentData(info.charId, info.equippedItemIds);
                charEquipments.Add(info.charId, charEquipment);

                // Inventory manager에게 해당 장비를 장착했다고 알려줌
                ManagerWaiter.WaitForManager<InventoryManager>((inventory) =>
                {
                    inventory.EquipItem(info.charId, charEquipment);
                });

                ManagerWaiter.WaitForManager<AppManager>((app) =>
                {
                    app.EquipSavedClassActiveSkill(info.classID, info.equippedSkillIds, info.charId);
                });

            }
        }
        else
        {
            // 임시적으로 리스트에 추가
            characterIds.Add(1);
            charClass.Add(1, 1);
            charEquipments.Add(1, new CharEquipmentData
            {
                characterId = 1,
            });
            foreach (var ce in charEquipments)
            {
                ce.Value.Init();
            }
        }

        playerObjects?.Init();
        jobdata?.Init();

        ManagerWaiter.WaitForManager<InventoryManager>((inventory) =>
        {
            inventory.OnDataChanged += SetDirty;
        });

        ManagerWaiter.WaitForManager<SkillTreeManager>((tree) =>
        {
            tree.OnDataChanged += SetDirty;
        });
    }

    protected override void SyncDataFromSingleton()
    {
        base.SyncDataFromSingleton();

        Data = Instance.Data;
        characterIds = Instance.characterIds;
        charEquipments = Instance.charEquipments;
        charEquipments = Instance.charEquipments;
    }

    public CharEquipmentData GetCharEquipmentData(int charId)
    {
        charEquipments.TryGetValue(charId, out CharEquipmentData ce);
        return ce;
    }

    public CharStatusData GetCharacterStatus(int charId)
    {
        charStatusDatas.TryGetValue(charId, out CharStatusData ce);
        return ce;
    }

    public CharStatusData GetRunCharacterStatus(int charId)
    {
        return runCharacterStatus.TryGetValue(charId, out var data) && data != null
            ? data : GetCharacterStatus(charId);
    }

    public bool CanLevelUpRunCharacter(int charId)
    {
        var data = GetRunCharacterStatus(charId);
        return data != null && data.level < CharStatusData.MaxLevel;
    }

    public bool TryLevelUpRunCharacter(int charId)
    {
        if (CanLevelUpRunCharacter(charId) == false)
        {
            return false;
        }

        if (runCharacterStatus.TryGetValue(charId, out var data) == false || data == null)
        {
            data = Instantiate(GetCharacterStatus(charId));
            runCharacterStatus[charId] = data;
        }
        data.level++;
        // SetStatusData reuses StatGrowth and preserves the existing stat modifiers.
        var player = GetCurrentPlayer(charId);
        if (player != null && player.gameObject.scene.name == "Stage")
        {
            player.SetStatus();
        }

        return true;
    }

    public List<CharacterSaveData> CaptureRunCharacterLevels()
    {
        var result = new List<CharacterSaveData>();
        foreach (var pair in runCharacterStatus)
        {
            if (pair.Value != null)
            {
                result.Add(new CharacterSaveData
                {
                    charId = pair.Key,
                    charLevel = Mathf.Clamp(pair.Value.level, 1, CharStatusData.MaxLevel)
                });
            }
        }

        return result;
    }

    public void RestoreRunCharacterLevels(List<CharacterSaveData> levels)
    {
        ResetRunCharacterLevels();
        if (levels == null)
        {
            return;
        }

        foreach (var saved in levels)
        {
            if (saved == null || runCharacterStatus.ContainsKey(saved.charId))
            {
                continue;
            }

            var template = GetCharacterStatus(saved.charId);
            if (template == null)
            {
                continue;
            }

            var data = Instantiate(template);
            data.level = Mathf.Clamp(Mathf.Max(template.level, saved.charLevel), 1, CharStatusData.MaxLevel);
            runCharacterStatus[saved.charId] = data;
        }
    }

    public void ResetRunCharacterLevels()
    {
        foreach (var data in runCharacterStatus.Values)
        {
            if (data != null)
            {
                Destroy(data);
            }
        }

        runCharacterStatus.Clear();
    }

    public bool CanCharacterUseJob(int charId, int jobId)
    {
        return charStatusDatas.TryGetValue(charId, out CharStatusData charInfoData)
            && charInfoData.CanUseJob(jobId);
    }

    public List<JobInfo> GetAvailableJobs(int charId)
    {
        List<JobInfo> availableJobs = new();
        if (jobdata == null || charStatusDatas.TryGetValue(charId, out CharStatusData charInfoData) == false)
        {
            return availableJobs;
        }

        foreach (JobInfo job in jobdata.list)
        {
            if (charInfoData.CanUseJob(job.id) && jobdata.GetJobInfo(job.id) != null)
            {
                availableJobs.Add(job);
            }
        }

        return availableJobs;
    }

    private CharEquipmentData CreateCharEquipmentData(int charId, List<string> equipementIds)
    {
        if (equipementIds.Count == 0)
        {
            return new CharEquipmentData
            {
                characterId = charId
            };
        }

        CharEquipmentData newData = new CharEquipmentData();
        newData.Init();
        newData.characterId = charId;

        int idx = 0;
        foreach (var equipId in equipementIds)
        {
            newData.equipments[idx++].itemUniqueId = equipId;
        }

        return newData;
    }

    public CharacterInfo GetCharacterInfo(int charID)
    {
        if (playerObjects == null)
        {
            return null;
        }

        return playerObjects.GetPlayerInfo(charID);
    }

    public JobInfo GetJobInfo(int jobID)
    {
        if (jobdata == null)
        {
            return null;
        }

        return jobdata.GetJobInfo(jobID);
    }

    public void SaveIfDirty()
    {
        if (isDirty == false)
        {
            return;
        }

        CharInfoListData listData = new();
        foreach (var info in characterIds)
        {
            if (charClass == null ||
                charEquipments[info] == null)
            {
                continue;
            }

            int level = 1;
            if (charStatusDatas.TryGetValue(info, out var data))
            {
                level = data.level;
            }

            CharacterSaveData newData = new()
            {
                charId = info,
                charLevel = level,
                classID = charClass.TryGetValue(info, out var value) ? value : 1,
                equippedItemIds = charEquipments[info].GetEquippedItemIDs(),
                equippedSkillIds = AppManager.Instance.GetEquippedActiveSkillIDListByCharID(info)
            };

            listData.charInfoList.Add(newData);
        }

        SaveManager.SaveCharacter(listData);
        isDirty = false;
    }
}
