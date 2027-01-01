using System.Collections.Generic;
using UnityEngine;

public interface IReward
{
    string Title
    {
        get;
    }
    string Description
    {
        get;
    }
    Sprite Icon
    {
        get;
    }
    int Amount
    {
        get;
    }

    void Receive();
}

public class ItemReward : IReward
{
    private readonly ItemData itemData;
    private int amount;
    public bool IsExploreCoin
    {
        get
        {
            return itemData is CurrencyItem currency &&
        currency.Type == CurrencyType.EXPOLORE_COIN;
        }
    }

    public string Title
    {
        get
        {
            return itemData is CurrencyItem
        ? $"{itemData.LocalizedName} +{amount}"
        : IsStackable()
            ? $"{itemData.LocalizedName} x{amount}"
            : itemData.LocalizedName;
        }
    }

    public string Description
    {
        get
        {
            return itemData.LocalizedDescription;
        }
    }
    public Sprite Icon
    {
        get
        {
            return itemData.Icon;
        }
    }

    public int Amount
    {
        get
        {
            return amount;
        }
    }

    public ItemReward(ItemData itemData, int amount)
    {
        this.itemData = itemData;
        this.amount = amount;
    }

    private bool IsStackable()
    {
        return itemData.category != ItemCategory.EQUIPMENT;
    }

    public void Receive()
    {
        ItemData copy = itemData.Copy();
        copy.SetCount(amount);

        InventoryManager.Instance.SafeInvoke(
            v => v.AddItem(copy));
    }
    public void AddAmount(int value)
    {
        amount += value;
    }
}

public class RecordReward : IReward
{
    public RecordData GrantedRecord
    {
        get;
        private set;
    }
    private readonly RecordRewardMode mode;
    public bool IsEliteStageReward
    {
        get;
        set;
    }

    private readonly int recordId;
    private readonly RecordRarity rarity;

    public string Title
    {
        get
        {
            return "레코드";
        }
    }
    public string Description
    {
        get
        {
            return "레코드를 획득합니다.";
        }
    }

    public Sprite Icon
    {
        get
        {
            switch (mode)
            {
                case RecordRewardMode.RandomAll:
                    return ResourceManager.Instance.SafeInvoke(v =>
                        v.GetSprite("RewardIcons/random_record"));
                case RecordRewardMode.RandomByRarity:
                    return ResourceManager.Instance.SafeInvoke(v =>
                        v.GetSprite(GetPathByRandom()));
                case RecordRewardMode.FixedRecord:
                    return ResourceManager.Instance.SafeInvoke(v =>
                        v.GetSprite(GetPathByRandom()));
            }

            return null;
        }
    }

    public int Amount
    {
        get
        {
            return 1;
        }
    }

    public RecordReward(
        RecordRewardMode mode,
        int recordId = 0,
        RecordRarity rarity = RecordRarity.NORMAL)
    {
        this.mode = mode;
        this.recordId = recordId;
        this.rarity = rarity;
    }

    public void Receive()
    {
        Receive(true);
    }

    public void Receive(bool showResult)
    {
        GrantedRecord = null;
        RecordData record = null;

        switch (mode)
        {
            case RecordRewardMode.FixedRecord:
                record = AppManager.Instance.GetRecordManager()?.GetShopRecord(recordId)
                    ?? AppManager.Instance.GetRecordData(recordId);
                break;

            case RecordRewardMode.RandomByRarity:
                {
                    var list = AppManager.Instance
                        .GetRecordByRarity(rarity)
                        .FindAll(candidate => AppManager.Instance.GetRecordManager()
                            .SafeInvoke(manager => manager.IsBannedRecord(candidate)) == false);

                    record = list.Count > 0 ? list.Random() : AppManager.Instance.GetRecordManager()?.GetEmptyRecord();
                }
                break;

            case RecordRewardMode.RandomAll:
                {
                    var records = AppManager.Instance.GetRecordManager();
                    record = records.PickRandomRewardRecord(records.GetRewardCandidates(), IsEliteStageReward) ?? records.GetEmptyRecord();
                }
                break;
        }

        if (record != null)
        {
            var manager = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
            var granted = manager.SafeInvoke(records => records.GrantRecord(record));
            GrantedRecord = granted;
            if (showResult && granted != null && mode != RecordRewardMode.FixedRecord)
            {
                OpenRecordRewardUI(granted);
            }
        }
    }

    private void OpenRecordRewardUI(RecordData record)
    {
        List<RecordData> result = new();
        result.Add(record);

        // 얻은 결과 보상 UI
        UIManager.Instance.SafeInvoke(v => v.OpenRecordSelectPopUp(result, false,
            RecordUIMode.VIEW));
    }

    private string GetPathByRandom()
    {
        string path = "RewardIcons/record_normal";

        switch (rarity)
        {
            case RecordRarity.NORMAL:
                break;
            case RecordRarity.RARE:
                path = "RewardIcons/record_rare";
                break;
            case RecordRarity.UNIQUE:
                path = "RewardIcons/record_unique";
                break;
            case RecordRarity.LEGENDARY:
                path = "RewardIcons/record_legandary";
                break;
            case RecordRarity.MYTH:
                path = "RewardIcons/record_myth";
                break;
        }

        return path;
    }
}

public class RewardManager
: Singleton<RewardManager>
{
    private readonly Dictionary<int, ItemReward> rewardMap = new();
    private readonly List<IReward> rewards = new();

    private bool bIsRewardPending = false;
    private int pendingChapter;
    private bool receivingChapter;

    public List<IReward> PrepareChapterRewards(int clearedChapter)
    {
        if (pendingChapter != clearedChapter)
        {
            ClearPendingRewards();
            pendingChapter = clearedChapter;
            GiveChapterReward(clearedChapter);
        }
        return new List<IReward>(rewards);
    }

    public bool ReceiveChapterRewards(int clearedChapter)
    {
        return ReceiveChapterRewards(clearedChapter, out _);
    }

    public bool ReceiveChapterRewards(int clearedChapter, out List<RecordData> grantedRecords)
    {
        grantedRecords = new List<RecordData>();
        if (receivingChapter || pendingChapter != clearedChapter || clearedChapter <= 0)
        {
            return false;
        }

        var explore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        bool isFinalChapter = explore != null && explore.Chapter == clearedChapter && explore.IsFinalChapter;
        receivingChapter = true;
        try
        {
            foreach (var reward in rewards.ToArray())
            {
                if (isFinalChapter && (reward is RecordReward ||
                    reward is ItemReward item && item.IsExploreCoin))
                {
                    continue;
                }

                if (reward is RecordReward record)
                {
                    record.Receive(false);
                    if (record.GrantedRecord != null)
                    {
                        grantedRecords.Add(record.GrantedRecord);
                    }
                }
                else
                {
                    reward.Receive();
                }
            }
            ClearPendingRewards();
            return true;
        }
        finally
        {
            receivingChapter = false;

        }
    }

    protected override void Awake()
    {
        base.Awake();
        if (IsDuplicate)
        {
            return;
        }

        AppManager.Instance.OnAwaked += () =>
                {
                    if (IsInitialized)
                    {
                        return;
                    }

                    ManagerWaiter.WaitForManager<UIManager>((uiManager) =>
                    {
                        uiManager.OnJoinedLobby += OnJoinedLobby;
                        uiManager.OnReturnedStageSelect += OnReturnedStageSelectScene;
                    });
                };
    }

    private void AddItemReward(RewardData reward, float coinBonus = 0f)
    {
        if (reward == null)
        {
            return;
        }

        if (UnityEngine.Random.Range(0, 101) > reward.weight)
        {
            return;
        }

        int amount = reward.amount;

        if (reward.range > 0)
        {
            amount += UnityEngine.Random.Range(0, reward.range + 1);
        }

        ItemData item =
            AppManager.Instance.GetItemData(
                reward.itemId,
                reward.itemCategory);

        if (item == null)
        {
            return;
        }

        if (coinBonus > 0f && item is CurrencyItem currency && currency.Type == CurrencyType.EXPOLORE_COIN)
        {
            amount += Mathf.FloorToInt(amount * coinBonus + 0.5f);
        }

        if (item.category == ItemCategory.EQUIPMENT)
        {
            ItemData copy = item.Copy();
            copy.SetCount(1);

            ItemReward ir = new ItemReward(copy, 1);
            rewards.Add(ir);

            bIsRewardPending = true;

            return;
        }

        if (rewardMap.TryGetValue(item.id, out ItemReward exist))
        {
            exist.AddAmount(amount);
        }
        else
        {
            ItemData copy = item.Copy();

            copy.SetCount(amount);
            ItemReward ir = new ItemReward(copy, amount);
            rewardMap.Add(copy.id, ir);
            rewards.Add(ir);
        }
        bIsRewardPending = true;
    }

    private void AddRecordReward(RewardData reward)
    {
        bIsRewardPending = true;
        rewards.Add(RewardFactory.Create(reward));
    }

    public void GiveStageReward(int rewardID)
    {
        var explore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        var node = explore.SafeInvoke(manager => manager.GetReplacedNodeInfo());
        var settings = SO_GameSettings.Instance.SafeInvoke(game => game.ExploreNodeSettings);
        bool eliteReward = node != null && node.IsElite;
        float coinBonus = node?.erosion == NodeErosion.RedMist && settings != null ? settings.mistCoinBonus : 0f;
        var clearRewardData = AppManager.Instance.SafeInvoke(v => v.GetStageClearRewardData(rewardID));
        if (clearRewardData != null)
        {
            foreach (var rewardid in clearRewardData.rewardIds)
            {
                var reward = AppManager.Instance.GetRewardData(rewardid);
                if (reward == null)
                {
                    continue;
                }
                if (reward.rewardType == RewardType.ITEM)
                {
                    AddItemReward(reward, coinBonus);
                }
                else if (eliteReward && reward.rewardType == RewardType.RECORD &&
                    RewardFactory.Create(reward) is RecordReward recordReward)
                {
                    recordReward.IsEliteStageReward = true;
                    rewards.Add(recordReward);
                    bIsRewardPending = true;
                }
                else
                {
                    AddReward(reward);
                }
            }
        }
    }

    public void AddReward(RewardData reward)
    {
        //TODO : EXP로 오는 보상 처리 로직 추가
        switch (reward.rewardType)
        {
            case RewardType.ITEM:
                AddItemReward(reward);
                break;
            case RewardType.RECORD:
                AddRecordReward(reward);
                break;
        }
    }

    public void AddReward(ClearRewardData clearData)
    {
        if (clearData == null)
        {
            return;
        }

        foreach (var id in clearData.rewardIds)
        {
            RewardData reward = AppManager.Instance.GetRewardData(id);
            if (reward == null)
            {
                continue;
            }

            AddReward(reward);
        }
    }

    // 챕터가 클리어 될 때마다 이 매니저는 각 챕터 보상을 저장한다.
    public void GiveChapterReward(int clearedChapter)
    {
        if (AppManager.Instance == null)
        {
            return;
        }

        ClearRewardData clear = AppManager.Instance.GetChapterClearRewardData(clearedChapter);
        if (clear == null)
        {
            return;
        }

        // 보상 정보로부터 받아낼 보상들을 전부 얻어냄
        AddReward(clear);
    }

    // 팝업을 로비에만 띄우는게 맞나 탐사포인트 스테이지 선택창에서도 띄우게 해야할거같은데
    private void OpenRewardPopUp()
    {
        if (UIManager.Instance == null)
        {
            return;
        }

        //TODO : IReward로 처리해야함 로비로 가는 팝업
        //UIManager.Instance.OpenRewardPopUp(rewards);

        bIsRewardPending = false;
    }


    // 이벤트에 의한 처리
    public void OnJoinedLobby()
    {
        if (bIsRewardPending == false)
        {
            return;
        }

        if (UIManager.Instance == null || UIManager.Instance.IsLobby() == false)
        {
            return;
        }

        OpenRewardPopUp();
    }

    public void OnReturnedStageSelectScene()
    {
        if (pendingChapter > 0)
        {
            return;
        }

        if (bIsRewardPending == false)
        {
            return;
        }

        if (rewards.Count == 0)
        {
            return;
        }

        UIManager.Instance.SafeInvoke(v => v.OpenRewardCardPopUp(rewards));

        bIsRewardPending = false;
    }

    public void ClearPendingRewards()
    {
        pendingChapter = 0;
        rewards.Clear();
        rewardMap.Clear();

        bIsRewardPending = false;
    }
}
