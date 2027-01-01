using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// Shop state belongs to the existing run and MapNodeInfo, not to the popup.
public sealed partial class ExploreManager
{
    private List<ExploreHealthState> runHealth = new();
    private readonly Dictionary<int, HealthPointComponent> liveHealth = new();
    private bool purchasing;

    private const int MagicScrollPrice = 25;

    public ExploreShopStock GetShopStock(MapNodeInfo node)
    {
        if (node == null || node.type != StageType.Shop || node != GetReplacedNodeInfo())
        {
            return null;
        }

        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        var records = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        if (records == null || policy == null)
        {
            return null;
        }

        var stock = node.shopStock;
        bool removedUpgrade = false;
        if (stock?.offers != null)
        {
            // 이전 저장에 남은 강화 가능 패시브만 진열에서 빼고 판매 완료 이력은 보존합니다.
            var upgradeable = records.GetUpgradeablePassiveRecords()
                .Select(record => record.id).ToHashSet();
            removedUpgrade = stock.offers.RemoveAll(offer => offer.kind == ExploreShopKind.Record && offer.sold == false &&
                upgradeable.Contains(offer.recordId)) > 0;
        }
        if (stock != null && stock.recordSlotCount > 0)
        {
            // 이전 저장의 중복 진열은 구매 완료 항목을 우선 보존합니다.
            var names = new HashSet<string>();
            var duplicates = new List<ExploreShopOffer>();
            foreach (var offer in stock.offers.Where(item => item.kind == ExploreShopKind.Record).OrderByDescending(item => item.sold))
            {
                var record = records.GetShopRecord(offer.recordId);
                if (record != null && names.Add(ShopRecordName(record)) == false)
                {
                    duplicates.Add(offer);
                }
            }
            if (duplicates.Count > 0 || removedUpgrade)
            {
                stock.offers.RemoveAll(duplicates.Contains);
                var retained = stock.offers.Where(item => item.kind == ExploreShopKind.Record).ToList();
                stock.offers.AddRange(RollShopRecords(records, policy, stock, retained, out _, out _, out _, out _));
                SaveExploreMap();
            }
            UpdateShopOffers(stock);
            return stock;
        }

        stock ??= new ExploreShopStock();
        stock.offers ??= new List<ExploreShopOffer>();
        stock.recordSlotCount = UnityEngine.Random.value < policy.specialShopChance ? 8 : 4;
        // 이전 저장의 이미 구매한 카드와 서비스 구매 횟수를 보존하고 빈 자리만 채웁니다.
        var existing = stock.offers.Where(offer => offer.kind == ExploreShopKind.Record).ToList();
        foreach (var offer in existing)
        {
            var record = records.GetShopRecord(offer.recordId);
            var range = record == null ? null : policy.GetRecordPrice(record.rarity);
            if (offer.sold == false && range != null && (offer.price < range.price || offer.price > range.maximumPrice))
            {
                offer.price = range.Roll(record.type);
            }
        }
        var additional = RollShopRecords(records, policy, stock, existing, out _, out _, out _, out _);
        stock.offers.AddRange(additional);
        foreach (var kind in new[] { ExploreShopKind.MagicScroll, ExploreShopKind.Heal15, ExploreShopKind.Heal60 })
        {
            if (stock.offers.Any(offer => offer.kind == kind) == false)
            {
                stock.offers.Add(new ExploreShopOffer
                {
                    kind = kind
                });
            }
        }
        node.shopStock = stock;
        UpdateShopOffers(stock);
        SaveExploreMap();
        return stock;
    }

    private static string ShopRecordName(RecordData record)
    {
        string name = LocalizationManager.Instance.SafeInvoke(manager => manager.GetText(record.recordName));
        return string.IsNullOrWhiteSpace(name) ? record.recordName : name;
    }

    /// <summary>한 진열에서 ID나 표시 이름이 같은 카드는 두 번 뽑지 않습니다.</summary>
    private static List<ExploreShopOffer> RollShopRecords(RecordManager manager, ShopJsonAllData policy,
        ExploreShopStock stock, List<ExploreShopOffer> existing, out bool highestEligible, out bool highestShown, out bool legendaryEligible, out bool legendaryShown)
    {
        var excluded = new HashSet<int>(existing.Select(offer => offer.recordId));
        var names = existing.Select(offer => manager.GetShopRecord(offer.recordId))
            .Where(record => record != null).Select(ShopRecordName).ToHashSet();
        var candidates = manager.GetShopCandidates()
            .Where(record => excluded.Contains(record.id) == false && names.Contains(ShopRecordName(record)) == false &&
                policy.GetRecordPrice(record.rarity) != null).ToList();
        var result = new List<ExploreShopOffer>();
        var buildWeight = manager.CreateBuildWeight();
        highestEligible = false;
        highestShown = false;
        legendaryEligible = false;
        legendaryShown = false;
        while (result.Count + existing.Count < stock.recordSlotCount && candidates.Count > 0)
        {
            var record = RecordManager.PickWeightedRecord(candidates, stock.rarityMissCount, out bool eligible, out var highest,
                stock.legendaryRarityMissCount, false, buildWeight);
            legendaryEligible |= candidates.Any(candidate => candidate.rarity == RecordRarity.LEGENDARY) &&
                SO_GameSettings.Instance.RecordRarityTable.GetWeight(RecordRarity.LEGENDARY) > 0f;
            highestEligible |= eligible;
            if (record == null)
            {
                break;
            }
            highestShown |= eligible && record.rarity == highest;
            legendaryShown |= record.rarity == RecordRarity.LEGENDARY;
            result.Add(new ExploreShopOffer
            {
                kind = ExploreShopKind.Record,
                recordId = record.id,
                price = policy.GetRecordPrice(record.rarity).Roll(record.type)
            });
            string name = ShopRecordName(record);
            candidates.RemoveAll(candidate => candidate.id == record.id || ShopRecordName(candidate) == name);
        }
        return result;
    }

    private bool IsOpenShop(MapNodeInfo node)
    {
        return purchasing == false && RunStatus == RunStatus.MidRun && node != null && node.type == StageType.Shop &&
            node == GetReplacedNodeInfo() && node.shopStock != null;
    }

    /// <summary>결제에 성공한 리롤만 진열, 다음 가격 및 해당 상점의 보정에 반영합니다.</summary>
    public bool RerollShop(MapNodeInfo node, int displayedPrice)
    {
        if (IsOpenShop(node) == false || GetShopRerollPrice(node.shopStock) != displayedPrice)
        {
            return false;
        }
        var manager = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        if (policy == null || manager == null)
        {
            return false;
        }

        purchasing = true;
        try
        {
            var stock = node.shopStock;
            var next = RollShopRecords(manager, policy, stock, new List<ExploreShopOffer>(), out bool eligible, out bool shown, out bool legendaryEligible, out bool legendaryShown);
            if (next.Count == 0)
            {
                UIManager.Instance.SafeInvoke(ui => ui.ShowToast("진열할 레코드가 없습니다."));
                return false;
            }
            // 코인이 0이면 재화 항목이 없어 0원 결제도 실패하므로 무료 리롤은 결제를 건너뜁니다.
            if (displayedPrice > 0 && SpendShopCoins(displayedPrice) == false)
            {
                return false;
            }
            stock.offers.RemoveAll(offer => offer.kind == ExploreShopKind.Record);
            stock.offers.AddRange(next);
            stock.rerollCount++;
            stock.rarityMissCount = eligible && shown == false ? Mathf.Min(stock.rarityMissCount + 1, 500) : 0;
            stock.legendaryRarityMissCount = legendaryEligible && legendaryShown == false
                ? Mathf.Clamp(stock.legendaryRarityMissCount + 1, 0, 500) : 0;
            AppManager.Instance.SaveIfDirty();
            return true;
        }
        finally
        {
            purchasing = false;
        }
    }

    private static bool SpendShopCoins(int price)
    {
        if (price < 0 || CurrencyManager.Instance.SafeInvoke(wallet => wallet.SpendCurrency(CurrencyType.EXPOLORE_COIN, price)) == false)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast("ui_toast_not_enough_cost_coin"));
            return false;
        }
        return true;
    }

    /// <summary>표시된 레벨과 가격을 재검사해 같은 확인 요청으로 두 번 강화하지 않습니다.</summary>
    public bool UpgradeShopRecord(MapNodeInfo node, RecordData record, int quotedLevel, int quotedPrice)
    {
        var manager = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        if (IsOpenShop(node) == false || policy == null || manager == null ||
            manager.TryGetUpgradeLevel(record, out int current, out _) == false || current != quotedLevel ||
            policy.GetUpgradePrice(current) != quotedPrice)
        {
            return false;
        }
        purchasing = true;
        try
        {
            if (SpendShopCoins(quotedPrice) == false)
            {
                return false;
            }
            if (manager.TryUpgradeOwned(record, quotedLevel) == false)
            {
                CurrencyManager.Instance.AddCurrency(CurrencyType.EXPOLORE_COIN, quotedPrice);
                return false;
            }
            AppManager.Instance.SaveIfDirty();
            return true;
        }
        finally
        {
            purchasing = false;
        }
    }

    /// <summary>인벤토리에서 같은 실물을 제거한 뒤에만 판매 대금을 지급합니다.</summary>
    public bool SellShopRecord(MapNodeInfo node, RecordData record, int quotedPrice)
    {
        var manager = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        if (IsOpenShop(node) == false || manager == null || CurrencyManager.Instance == null || record == null ||
            policy?.GetRecordPrice(record.rarity)?.price != quotedPrice)
        {
            return false;
        }
        purchasing = true;
        try
        {
            if (manager.TrySellOwned(record) == false)
            {
                return false;
            }
            CurrencyManager.Instance.AddCurrency(CurrencyType.EXPOLORE_COIN, quotedPrice);
            AppManager.Instance.SaveIfDirty();
            return true;
        }
        finally
        {
            purchasing = false;
        }
    }

    private static void UpdateShopOffers(ExploreShopStock stock)
    {
        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        if (stock.offers.Any(offer => offer.kind == ExploreShopKind.CharacterLevelUp) == false)
        {
            stock.offers.Add(new ExploreShopOffer
            {
                kind = ExploreShopKind.CharacterLevelUp
            });
        }
        if (stock.offers.Any(offer => offer.kind == ExploreShopKind.SkillLevelUp) == false)
        {
            stock.offers.Add(new ExploreShopOffer
            {
                kind = ExploreShopKind.SkillLevelUp
            });
        }

        foreach (var offer in stock.offers)
        {
            if (offer.kind == ExploreShopKind.Heal15)
            {
                offer.price = 15;
            }
            else if (offer.kind == ExploreShopKind.Heal60)
            {
                offer.price = 50;
            }
            else if (offer.kind == ExploreShopKind.MagicScroll)
            {
                offer.price = MagicScrollPrice;
                offer.sold = offer.sold || offer.purchases > 0;
            }
            else if (offer.kind == ExploreShopKind.CharacterLevelUp)
            {
                offer.price = policy?.exploreCharacterLevelUpPrice ?? -1;
                offer.sold = offer.purchases >= (policy?.exploreCharacterLevelUpLimit ?? 0);
            }
            else if (offer.kind == ExploreShopKind.SkillLevelUp)
            {
                offer.price = policy?.exploreSkillLevelUpPrice ?? -1;
                offer.sold = offer.purchases >= (policy?.exploreSkillLevelUpLimit ?? 0);
            }
        }
    }

    public bool CanBuyShopOffer(MapNodeInfo node, ExploreShopOffer offer, bool notify = true)
    {
        if (purchasing || node == null || node != GetReplacedNodeInfo() || node.type != StageType.Shop ||
            offer == null || node.shopStock == null || node.shopStock.offers.Contains(offer) == false ||
            offer.sold || (offer.kind == ExploreShopKind.MagicScroll &&
                (offer.purchases > 0 || offer.price != MagicScrollPrice)))
        {
            return false;
        }

        string error = null;
        if (offer.price < 0)
        {
            error = "가격이 아직 정해지지 않은 상품입니다.";
        }
        else if (CurrencyManager.Instance == null || CurrencyManager.Instance.GetCurrency(CurrencyType.EXPOLORE_COIN) < offer.price)
        {
            error = "ui_toast_not_enough_cost_coin";
        }
        else if (offer.kind == ExploreShopKind.Record &&
                    AppManager.Instance.GetRecordManager().GetShopCandidates().Any(r => r.id == offer.recordId) == false)
        {
            error = "현재 구매할 수 없는 레코드입니다.";
        }
        else if (offer.kind == ExploreShopKind.CharacterLevelUp &&
                    (RunStatus != RunStatus.MidRun || CurrentSetupData == null || CurrentSetupData.HasCharacter == false ||
                     PlayerManager.Instance.SafeInvoke(players => players.CanLevelUpRunCharacter(CurrentSetupData.SelectedCharacterId)) == false))
        {
            error = PlayerManager.Instance?.GetRunCharacterStatus(CurrentSetupData?.SelectedCharacterId ?? -1)?.level >= CharStatusData.MaxLevel
            ? "캐릭터가 최대 레벨(20)에 도달했습니다." : "레벨을 올릴 탐사 캐릭터가 없습니다.";
        }
        else if (offer.kind == ExploreShopKind.SkillLevelUp && GetUpgradeableRunSkills().Count == 0)
        {
            error = "강화할 수 있는 장착 스킬이 없습니다.";
        }
        else if ((offer.kind == ExploreShopKind.Heal15 || offer.kind == ExploreShopKind.Heal60) &&
                    runHealth.Any(h => h.current > 0 && h.current < h.maximum) == false)
        {
            error = "회복할 탐사 캐릭터가 없습니다.";
        }

        if (error != null && notify)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast(error));
        }

        return error == null;
    }

    public bool BuyShopOffer(MapNodeInfo node, ExploreShopOffer offer)
    {
        // 스킬 강화는 대상을 고른 뒤 BuySkillLevelUp에서 결제합니다.
        if (offer?.kind == ExploreShopKind.SkillLevelUp || CanBuyShopOffer(node, offer) == false)
        {
            return false;
        }

        ExploreSkillDraft scroll = null;
        if (offer.kind == ExploreShopKind.MagicScroll)
        {
            scroll = ExploreSkillDraft.Create(CurrentSetupData, false);
            if (scroll == null)
            {
                UIManager.Instance.SafeInvoke(ui => ui.ShowToast("새로 배울 수 있는 스킬이 없습니다."));
                return false;
            }
        }

        var recordManager = AppManager.Instance.GetRecordManager();
        var record = offer.kind == ExploreShopKind.Record ? recordManager.GetShopRecord(offer.recordId) : null;
        if (offer.kind == ExploreShopKind.Record && record == null)
        {
            return false;
        }

        purchasing = true;
        try
        {
            if (offer.price > 0 && CurrencyManager.Instance.SpendCurrency(CurrencyType.EXPOLORE_COIN, offer.price) == false)
            {
                return false;
            }

            if (offer.kind == ExploreShopKind.CharacterLevelUp && LevelUpRunCharacter() == false)
            {
                CurrencyManager.Instance.AddCurrency(CurrencyType.EXPOLORE_COIN, offer.price);
                return false;
            }
            offer.sold = true;
            offer.purchases++;
            if (record != null && recordManager.GrantRecord(record) == null)
            {
                offer.sold = false;
                offer.purchases--;
                CurrencyManager.Instance.AddCurrency(CurrencyType.EXPOLORE_COIN, offer.price);
                return false;
            }
            if (scroll != null)
            {
                offer.scrollDraft = scroll;
                offer.scrollPending = true;
            }
            else if (offer.kind == ExploreShopKind.Heal15 || offer.kind == ExploreShopKind.Heal60)
            {
                HealParty(offer.kind == ExploreShopKind.Heal15 ? .15f : .60f);
            }

            UpdateShopOffers(node.shopStock);
            AppManager.Instance.SaveIfDirty();
            return true;
        }
        finally
        {
            purchasing = false;

        }
    }

    private bool LevelUpRunCharacter()
    {
        int characterId = CurrentSetupData.SelectedCharacterId;
        var players = PlayerManager.Instance;
        if (players.SafeInvoke(value => value.TryLevelUpRunCharacter(characterId)) == false)
        {
            return false;
        }

        var data = players.GetRunCharacterStatus(characterId);
        var health = runHealth.FirstOrDefault(value => value.characterId == characterId);
        if (health != null)
        {
            // SetStatusData uses SetHealthPoint, which refills HP on growth.
            // Apply the same result when the battle object is absent in the node scene.
            if (liveHealth.TryGetValue(characterId, out var hp) && hp != null)
            {
                health.maximum = hp.GetMaxHP;
                health.current = hp.GetCurrentHP;
            }
            else
            {
                health.current = health.maximum = data.GetStatusValue(StatusType.HEALTH);
            }
        }
        return true;
    }

    public void LeaveShop(MapNodeInfo node)
    {
        if (node != GetReplacedNodeInfo() || node?.type != StageType.Shop)
        {
            return;
        }

        ClearStage(true);
    }

    public void RegisterRunHealth(int characterId, HealthPointComponent hp)
    {
        if (RunStatus != RunStatus.MidRun || hp == null)
        {
            return;
        }

        var saved = runHealth.FirstOrDefault(h => h.characterId == characterId);
        if (saved == null)
        {
            saved = new ExploreHealthState
            {
                characterId = characterId,
                current = hp.GetCurrentHP,
                maximum = hp.GetMaxHP
            };
            runHealth.Add(saved);
        }
        else
        {
            hp.RestoreCurrentHealth(saved.current);
        }

        liveHealth[characterId] = hp;
        saved.maximum = hp.GetMaxHP;
        saved.current = hp.GetCurrentHP;
        hp.OnChangedHP_TwoParam += (current, maximum) =>
        {
            saved.current = current;
            saved.maximum = maximum;

        };
    }

    // 노드 씬에서는 전투 오브젝트 없이 기존 탐사 HP를 읽습니다.
    public bool TryGetRunHealth(int characterId, out float current, out float maximum)
    {
        var health = runHealth.FirstOrDefault(value => value.characterId == characterId);
        current = health?.current ?? 0f;
        maximum = health?.maximum ?? 0f;
        return health != null;
    }

    private void HealParty(float fraction)
    {
        foreach (var health in runHealth)
        {
            if (health.current <= 0)
            {
                continue;
            }

            if (liveHealth.TryGetValue(health.characterId, out var hp) && hp != null)
            {
                hp.Heal(hp.GetMaxHP * fraction);
            }
            else
            {
                health.current = HealthPointComponent.HealedValue(health.current, health.maximum, health.maximum * fraction);
            }
        }
    }

    public bool HealPartyForCheat()
    {
        if (RunStatus != RunStatus.MidRun || runHealth.Any(health => health.current > 0) == false)
        {
            return false;
        }

        HealParty(1f);
        return true;
    }
}
