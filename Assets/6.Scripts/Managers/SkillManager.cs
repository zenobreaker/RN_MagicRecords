using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class SkillManager : Singleton<SkillManager>
{
    [Header("Skill Event Handler")]
    [SerializeField]
    private SO_SkillEventHandler skillEventHandler;

    // UI와 HUD는 Resources.Load 대신 이 단일 진입점으로 이벤트 채널을 받습니다.
    public SO_SkillEventHandler SkillEventHandler
    {
        get
        {
            return skillEventHandler;
        }
    }

    private const int SKILL_SLOT_MAX_COUNT = 4;

    // 캐릭터별 장착 스킬
    // Key   : Character ID
    // Value : Runtime Data
    private readonly Dictionary<int, List<SkillRuntimeData>> equippedActiveSkills = new();
    private readonly Dictionary<int, ExploreSkillState> runSkills = new();

    public event Action OnDataChanged;

    protected override void Awake()
    {
        base.Awake();

        if (IsDuplicate)
        {
            return;
        }

        ResetRunTimeData();
    }


    ///////////////////////////////////////////////////////////////////////////
    #region SKILL DATA

    /// <summary>
    /// 특정 캐릭터의 Active Skill을 특정 슬롯에 장착합니다.
    /// </summary>
    public void EquipActiveSkill(
        int charId,
        int slot,
        SkillRuntimeData skill)
    {
        if (skill != null && skill.IsDevelopmentLocked)
        {
            return;
        }

        var equippedSkills = EnsureSlots(charId);

        if (slot < 0 || slot >= SKILL_SLOT_MAX_COUNT)
        {
            Debug.LogWarning(
                $"[SkillManager] 잘못된 Skill Slot입니다. Slot : {slot}");
            return;
        }

        // Once a run owns this character's skills, never put a permanent skill-tree object back in its slots.
        if (skill?.template is SO_ActiveSkillData template && runSkills.TryGetValue(charId, out var state))
        {
            var runSkill = state.GetOrAddSkill(template);
            if (runSkill.currentLevel <= 0)
            {
                runSkill.currentLevel = skill.currentLevel;
                runSkill.isUnlocked = skill.isUnlocked;
            }
            skill = runSkill;
        }

        // 이미 장착된 스킬이라면 기존 슬롯에서 제거
        int prevSlot = equippedSkills.FindIndex(x => skill != null && x?.GetSkillID() == skill.GetSkillID());

        if (prevSlot != -1)
        {
            equippedSkills[prevSlot] = null;
        }

        equippedSkills[slot] = skill;

        OnDataChanged?.Invoke();
    }

    /// <summary>
    /// 특정 캐릭터가 장착한 Active Skill 목록을 반환합니다.
    /// </summary>
    public List<SkillRuntimeData> GetActiveSkillList(int charId)
    {
        return charId > 0 ? EnsureSlots(charId) : null;
    }

    /// <summary>
    /// 특정 캐릭터의 장착 스킬 ID 목록을 반환합니다.
    /// </summary>
    public List<int> GetActiveSkillIDList(int charId)
    {
        return GetActiveSkillList(charId)?.Select(skill =>
                skill != null
                    ? skill.GetSkillID()
                    : 0)
            .ToList();
    }

    /// <summary>
    /// 특정 캐릭터의 특정 슬롯에 장착된 스킬 데이터를 반환합니다.
    /// </summary>
    public SkillRuntimeData GetActiveSkillData(
        int charId,
        int slot)
    {
        if (equippedActiveSkills.TryGetValue(
                charId,
                out var equippedSkills) == false)
        {
            return null;
        }

        if (slot < 0 || slot >= equippedSkills.Count)
        {
            return null;
        }

        return equippedSkills[slot];
    }

    /// <summary>
    /// 현재 장착된 스킬을 SkillComponent에 적용합니다.
    /// </summary>
    public void SetActiveSkills(
        int charId,
        SkillComponent skillComp)
    {
        if (skillComp == null)
        {
            return;
        }

        var equippedSkills = EnsureSlots(charId);

        for (int i = 0; i < SKILL_SLOT_MAX_COUNT; i++)
        {
            SkillRuntimeData skillData =
                i < equippedSkills.Count
                    ? equippedSkills[i]
                    : null;

            ActiveSkill activeSkill = null;

            if (skillData?.template is SO_ActiveSkillData skillDataAsset && skillData.IsDevelopmentLocked == false)
            {
                Skill skill = skillDataAsset.CreateSkill();
                activeSkill = skill as ActiveSkill;
                activeSkill?.SetLevel(Mathf.Max(1, skillData.currentLevel));
            }

            SkillSlot skillSlot =
                (SkillSlot)((int)SkillSlot.SLOT1 + i);

            skillComp.SetActiveSkill(
                skillSlot,
                activeSkill);
        }
    }

    /// <summary>
    /// 런타임 스킬 데이터를 초기화합니다.
    /// </summary>
    public void ResetRunTimeData()
    {
        runSkills.Clear();
        equippedActiveSkills.Clear();
        skillEventHandler?.ClearCache();
        skillEventHandler?.OnUnequipment();

        OnDataChanged?.Invoke();
    }

    /// <summary>로비 학습 상태와 분리된 빈 슬롯으로 시작 스킬을 다시 구성합니다.</summary>
    public void ResetStartingSkills(int characterId, int jobId)
    {
        var slots = EnsureSlots(characterId);
        for (int i = 0; i < slots.Count; i++)
        {
            slots[i] = null;
        }

        var source = SkillTreeManager.Instance.GetAvailableSkills(jobId)
            .Select(skill => new SkillRuntimeData
            {
                template = skill.template
            });
        runSkills[characterId] = new ExploreSkillState(jobId, source, slots);
    }

    public IEnumerable<SkillRuntimeData> GetRunSkills(int characterID, int jobID)
    {
        if (runSkills.TryGetValue(characterID, out var state) == false)
        {
            state = new ExploreSkillState(jobID, SkillTreeManager.Instance.GetAvailableSkills(jobID), EnsureSlots(characterID));
            runSkills.Add(characterID, state);
        }
        return state.Skills;
    }

    public List<ExploreActiveSkillSaveData> CaptureRunSkills()
    {
        return runSkills.Select(pair => pair.Value.Capture(pair.Key)).ToList();
    }

    public bool HasRunSkills(int characterID)
    {
        return runSkills.ContainsKey(characterID);
    }

    public List<ExploreActiveSkillSaveData> CaptureRunSkills(int characterID, int jobID)
    {
        if (characterID <= 0 || jobID <= 0)
        {
            return new();
        }
        // Preparation equips slots before the shop ever creates an ExploreSkillState.
        GetRunSkills(characterID, jobID);
        return new List<ExploreActiveSkillSaveData>
        {
            runSkills[characterID].Capture(characterID)
        };
    }

    public bool GainSkillForCheat(Player player, SO_ActiveSkillData template, int slot, int level)
    {
        if (player == null || template == null || template.isDevelopmentLocked || template.maxLevel < 1 || player.CharID <= 0 || player.JobID <= 0 ||
            slot < 0 || slot >= SKILL_SLOT_MAX_COUNT || level < 1 || SkillTreeManager.Instance == null ||
            player.TryGetComponent<SkillComponent>(out var component) == false)
        {
            return false;
        }

        var activeSkill = template.CreateSkill() as ActiveSkill;
        if (activeSkill == null)
        {
            return false;
        }

        GetRunSkills(player.CharID, player.JobID);
        var skill = runSkills[player.CharID].GetOrAddSkill(template);
        var slots = EnsureSlots(player.CharID);
        int oldSlot = slots.FindIndex(value => value == skill);
        skill.currentLevel = Mathf.Min(level, template.maxLevel);
        skill.isUnlocked = true;
        activeSkill.SetLevel(skill.currentLevel);
        EquipActiveSkill(player.CharID, slot, skill);
        if (oldSlot >= 0 && oldSlot != slot)
        {
            component.SetActiveSkill((SkillSlot)((int)SkillSlot.SLOT1 + oldSlot), null);
        }

        component.SetActiveSkill((SkillSlot)((int)SkillSlot.SLOT1 + slot), activeSkill);
        return true;
    }

    public void RestoreRunSkills(List<ExploreActiveSkillSaveData> saved)
    {
        runSkills.Clear();
        foreach (var data in saved ?? new())
        {
            if (data == null || data.characterID <= 0 || data.jobID <= 0)
            {
                continue;
            }

            GetRunSkills(data.characterID, data.jobID);
            runSkills[data.characterID].Restore(data);
        }
    }

    private List<SkillRuntimeData> EnsureSlots(int charId)
    {
        if (equippedActiveSkills.TryGetValue(charId, out var slots) == false)
        {
            slots = Enumerable.Repeat<SkillRuntimeData>(null, SKILL_SLOT_MAX_COUNT).ToList();
            equippedActiveSkills.Add(charId, slots);
        }
        for (int i = 0; i < slots.Count; i++)
        {
            if (slots[i] != null && slots[i].IsDevelopmentLocked)
            {
                slots[i] = null;
            }
        }

        return slots;
    }

    #endregion


    ///////////////////////////////////////////////////////////////////////////
    #region EVENT NOTIFY

    /*
     * SkillComponent가 직접 SO_SkillEventHandler를 호출하지 않도록 합니다.
     *
     * 외부에서는 SkillManager.NotifyXXX()만 호출합니다.
     * 실제 Handler 호출 여부와 구현은 SkillManager가 책임집니다.
     */

    public void NotifyActiveSkillChanged(
        SkillSlot slot,
        ActiveSkill skill)
    {
        skillEventHandler?.OnSetting_ActiveSkill(slot, skill);
    }

    public void NotifySkillCooldownState(
        SkillSlot slot,
        bool isCooldown)
    {
        skillEventHandler?.OnInCoolDown(slot, isCooldown);
    }

    public void NotifySkillCooldown(
        SkillSlot slot,
        float currentCooldown,
        float maxCooldown)
    {
        skillEventHandler?.OnCooldown(
            slot,
            currentCooldown,
            maxCooldown);
    }

    public void NotifySkillUseBegin()
    {
        skillEventHandler?.OnBegin_UseSkill();
    }

    public void NotifySkillUseEnd()
    {
        skillEventHandler?.OnEnd_UseSkill();
    }

    public void NotifyMagicBulletLoad(
        int bulletCount)
    {
        skillEventHandler?.OnUpdateMagciBulletLoad(bulletCount);
    }

    public void NotifyMagicBulletChanged(
        Queue<BulletData> bullets)
    {
        skillEventHandler?.OnChangedBullets(bullets);
    }

    #endregion
}
