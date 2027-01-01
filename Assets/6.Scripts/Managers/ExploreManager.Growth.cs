using System.Collections.Generic;
using System.Linq;
using UnityEngine;

// 기록 파편 지급과 탐사 중 액티브 스킬 성장을 처리합니다.
public sealed partial class ExploreManager
{
    private int pendingSkillLevelUps;

    /// <summary>클리어한 노드에 맞는 기록 파편을 즉시 지급합니다. 이후 사망하거나 포기해도 회수하지 않습니다.</summary>
    private void GrantNodeFragments(MapNodeInfo node)
    {
        var settings = SO_GameSettings.Instance.SafeInvoke(game => game.MemoryRestoreSettings);
        if (node == null)
        {
            return;
        }

        if (node.type == StageType.Boss_Combat && settings != null)
        {
            GrantMemoryFragments(settings.GetBossFragments(Chapter));
        }
        else if (node.type == StageType.Combat)
        {
            var nodeSettings = SO_GameSettings.Instance.ExploreNodeSettings;
            int amount = settings.SafeInvoke(data => node.IsElite ? data.EliteFragments : data.CombatFragments);
            if (node.erosion == NodeErosion.Silence && nodeSettings != null)
            {
                amount += nodeSettings.bonusFragments;
            }
            GrantMemoryFragments(amount);
            node.erosionRewardPending = node.erosion == NodeErosion.WarpedTime ||
                node.erosion == NodeErosion.Overgrowth || node.erosion == NodeErosion.UnstableMemory;
        }
    }

    /// <summary>일반 보상으로 달라진 스킬과 레코드 후보를 반영한 뒤 침식 보상을 한 번만 선택합니다.</summary>
    public void OpenErosionReward(MapNodeInfo node)
    {
        if (node == null || node.erosionRewardPending == false || node.isCleared == false ||
            RunStatus != RunStatus.MidRun || GetReplacedNodeInfo() != node)
        {
            return;
        }

        var records = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        if (records == null || UIManager.Instance == null)
        {
            return;
        }

        if (node.erosion == NodeErosion.WarpedTime)
        {
            var skills = GetUpgradeableRunSkills();
            if (skills.Count == 0)
            {
                ReplaceErosionReward(node);
                return;
            }

            var popup = UIManager.Instance.OpenUI<RecordUI>(true);
            string title = UIRecordSkillUpPopUp.Text("ui_erosion_skill", "괴이 침식 · 스킬 강화");
            popup.SafeInvoke(ui => ui.SetSkillUpgrade(skills, title, skill =>
            {
                if (node.erosionRewardPending == false || TryLevelUpRunSkill(skill) == false)
                {
                    return false;
                }
                node.erosionRewardPending = false;
                SaveExploreMap();
                return true;
            }, null));
            return;
        }

        bool unique = node.erosion == NodeErosion.UnstableMemory;
        var candidates = records.GetRewardCandidates();
        if (unique)
        {
            candidates.RemoveAll(record => record.rarity < RecordRarity.UNIQUE);
        }

        var options = new List<RecordData>();
        if (node.erosionRecordIds != null && node.erosionRecordIds.Length > 0)
        {
            foreach (int id in node.erosionRecordIds)
            {
                var saved = candidates.Find(record => record.id == id);
                if (saved != null)
                {
                    options.Add(saved);
                }
            }
        }
        if (options.Count == 0)
        {
            int count = unique ? 1 : 3;
            while (options.Count < count && candidates.Count > 0)
            {
                var selected = records.PickRandomRewardRecord(candidates, node.IsElite);
                if (selected == null)
                {
                    break;
                }
                options.Add(selected);
                candidates.RemoveAll(record => record.id == selected.id);
            }
            if (options.Count == 0)
            {
                ReplaceErosionReward(node);
                return;
            }
            node.erosionRecordIds = options.Select(record => record.id).ToArray();
            SaveExploreMap();
        }

        var selection = UIManager.Instance.OpenUI<RecordUI>(true);
        selection.SafeInvoke(ui => ui.SetErosionRecords(options, selected =>
        {
            if (node.erosionRewardPending == false || records == null || records.IsRewardCandidate(selected) == false)
            {
                return false;
            }

            // 일부 패시브는 지급 중 탐사 상태도 저장하므로 먼저 처리 표시를 합니다.
            node.erosionRewardPending = false;
            if (records.GrantRecord(selected) == null)
            {
                node.erosionRewardPending = true;
                return false;
            }
            node.erosionRecordIds = null;
            SaveExploreMap();
            return true;
        }));
    }

    /// <summary>강화할 스킬이나 해당 등급 후보가 소진되면 기록 파편으로 보상합니다.</summary>
    private void ReplaceErosionReward(MapNodeInfo node)
    {
        node.erosionRewardPending = false;
        GrantMemoryFragments(SO_GameSettings.Instance.SafeInvoke(game => game.ExploreNodeSettings)
            .SafeInvoke(settings => settings.bonusFragments));
        SaveExploreMap();
    }

    /// <summary>이벤트에서 시작한 전투는 일반 전투와 같은 양을 지급합니다.</summary>
    private void GrantEventCombatFragments()
    {
        GrantMemoryFragments(SO_GameSettings.Instance.SafeInvoke(game => game.MemoryRestoreSettings)
            .SafeInvoke(settings => settings.CombatFragments));
    }

    private void GrantMemoryFragments(int amount)
    {
        if (amount <= 0 || CurrencyManager.Instance == null)
        {
            return;
        }

        CurrencyManager.Instance.AddCurrency(CurrencyType.MEMORY_FRAGMENT, amount);
        BattleReport.memoryFragments += amount;
        string format = UIRecordSkillUpPopUp.Text("ui_toast_memory_fragment", "기록 파편 +{0}");
        UIManager.Instance.SafeInvoke(ui => ui.ShowToast(string.Format(format, amount)));
    }

    /// <summary>장착 중이며 다음 레벨이 남은 액티브 스킬입니다. 로비의 스킬 트리 데이터는 포함하지 않습니다.</summary>
    public List<SkillRuntimeData> GetUpgradeableRunSkills()
    {
        var manager = SkillManager.Instance;
        if (manager == null || CurrentSetupData == null || CurrentSetupData.HasCharacter == false ||
            CurrentSetupData.HasClass == false)
        {
            return new List<SkillRuntimeData>();
        }

        // 탐사 전용 복사본이 아직 없으면 먼저 만들어 영구 데이터를 수정하지 않습니다.
        manager.GetRunSkills(CurrentSetupData.SelectedCharacterId, CurrentSetupData.SelectedClassId);
        return manager.GetActiveSkillList(CurrentSetupData.SelectedCharacterId)
            .Where(skill => skill != null && skill.template is SO_ActiveSkillData && skill.currentLevel > 0 &&
                skill.currentLevel < skill.GetMaxSkillLevel()).ToList();
    }

    /// <summary>이번 탐사에서만 유지되는 스킬 레벨을 1 올립니다.</summary>
    public bool TryLevelUpRunSkill(SkillRuntimeData skill)
    {
        if (skill == null || GetUpgradeableRunSkills().Contains(skill) == false)
        {
            return false;
        }

        skill.IncreaseSkillLevel();
        return true;
    }

    /// <summary>선택한 스킬을 다시 검사한 뒤 결제와 강화를 함께 처리합니다.</summary>
    public bool BuySkillLevelUp(MapNodeInfo node, ExploreShopOffer offer, SkillRuntimeData skill)
    {
        if (offer == null || offer.kind != ExploreShopKind.SkillLevelUp || CanBuyShopOffer(node, offer) == false ||
            GetUpgradeableRunSkills().Contains(skill) == false)
        {
            return false;
        }

        purchasing = true;
        try
        {
            if (SpendShopCoins(offer.price) == false)
            {
                return false;
            }

            TryLevelUpRunSkill(skill);
            offer.purchases++;
            UpdateShopOffers(node.shopStock);
            AppManager.Instance.SaveIfDirty();
            return true;
        }
        finally
        {
            purchasing = false;
        }
    }

    /// <summary>보스 보상은 선택을 마칠 때까지 저장해 중간에 종료해도 다시 고를 수 있게 합니다.</summary>
    private void ReserveBossSkillLevelUp()
    {
        if (GetUpgradeableRunSkills().Count > 0)
        {
            pendingSkillLevelUps++;
        }
    }

    /// <summary>스테이지 선택 화면에서 남은 보스 보상을 표시합니다.</summary>
    private void OpenPendingSkillLevelUp()
    {
        if (pendingSkillLevelUps <= 0 || RunStatus != RunStatus.MidRun)
        {
            return;
        }

        var skills = GetUpgradeableRunSkills();
        if (skills.Count == 0)
        {
            pendingSkillLevelUps = 0;
            SaveExploreMap();
            return;
        }

        var popup = UIManager.Instance.SafeInvoke(ui => ui.OpenUI<RecordUI>(true));
        if (popup == null)
        {
            return;
        }

        string title = UIRecordSkillUpPopUp.Text("ui_skill_growth_boss", "보스 처치 보상 · 스킬 강화");
        popup.SetSkillUpgrade(skills, title, skill =>
        {
            if (TryLevelUpRunSkill(skill) == false)
            {
                return false;
            }

            pendingSkillLevelUps--;
            SaveExploreMap();
            return true;
        }, _ => OpenPendingSkillLevelUp());
    }

    /// <summary>특성을 개방하면 상점마다 첫 리롤이 무료이며 이후 가격은 처음부터 계산합니다.</summary>
    public int GetShopRerollPrice(ExploreShopStock stock)
    {
        if (stock == null)
        {
            return 0;
        }

        int freeCount = PlayerManager.Instance.SafeInvoke(
            players => players.GetMemoryTraitLevel(MemoryTraitType.FREE_SHOP_REROLL));
        return stock.GetRerollPrice(freeCount);
    }
}
