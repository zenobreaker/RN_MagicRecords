using System.Collections.Generic;
using System.Linq;
using UnityEngine;

/// <summary>탐사 준비와 매직 스크롤에서 독립적으로 저장하는 스킬 선택 상태입니다.</summary>
[System.Serializable]
public sealed class ExploreSkillDraft
{
    public int characterId;
    public int jobId;
    public bool starting;
    public int remaining = 3;
    public int rerollsUsed;
    public List<int> choices = new();
    public int pendingSkillId;

    /// <summary>저장할 때 후보 목록도 별도로 복사합니다.</summary>
    public ExploreSkillDraft Copy()
    {
        var copy = (ExploreSkillDraft)MemberwiseClone();
        copy.choices = choices?.ToList() ?? new();
        return copy;
    }

    /// <summary>현재 직업과 공용 스킬 중 개발이 완료된 액티브만 사용합니다.</summary>
    private List<SO_ActiveSkillData> Candidates()
    {
        var equipped = SkillManager.Instance.GetActiveSkillIDList(characterId);
        return SkillTreeManager.Instance.GetAvailableSkills(jobId)
            .Select(data => data.template).OfType<SO_ActiveSkillData>()
            .Where(skill => skill != null && skill.id > 0 && skill.maxLevel > 0 &&
                (starting || equipped.Contains(skill.id) == false)).ToList();
    }

    /// <summary>최초 제시에는 리롤을 소비하지 않습니다.</summary>
    public static ExploreSkillDraft Create(ExplorationSetupData setup, bool starting)
    {
        if (setup == null || setup.HasCharacter == false || setup.HasClass == false ||
            SkillTreeManager.Instance == null || SkillManager.Instance == null)
        {
            return null;
        }

        var draft = new ExploreSkillDraft
        {
            characterId = setup.SelectedCharacterId,
            jobId = setup.SelectedClassId,
            starting = starting
        };
        draft.RefreshStartingRerolls();
        draft.Draw(draft.Candidates());
        return draft.choices.Count > 0 ? draft : null;
    }

    /// <summary>저장된 탐사 준비를 이어 할 때도 현재 설정과 특성으로 남은 횟수를 다시 계산합니다.</summary>
    public void RefreshStartingRerolls()
    {
        if (starting == false)
        {
            return;
        }

        int total = SO_GameSettings.Instance.SafeInvoke(game => game.StartingSkillSettings)
            .SafeInvoke(settings => settings.BaseRerollCount, 1);
        total += PlayerManager.Instance.SafeInvoke(
            players => players.GetMemoryTraitLevel(MemoryTraitType.STARTING_SKILL_REROLL));
        remaining = Mathf.Max(0, total - rerollsUsed);
    }

    /// <summary>시작 스킬은 전용 설정과 영구 특성을 적용하고, 매직 스크롤은 기존 가중치를 유지합니다.</summary>
    private System.Func<SO_ActiveSkillData, float> WeightSelector()
    {
        var settings = SO_GameSettings.Instance.SafeInvoke(game => game.StartingSkillSettings);
        if (starting == false || settings == null)
        {
            return Weight;
        }

        int traitLevel = PlayerManager.Instance.SafeInvoke(
            players => players.GetMemoryTraitLevel(MemoryTraitType.HIGH_SKILL_WEIGHT));
        return skill => settings.GetWeight(skill.learnableLevel, traitLevel);
    }

    /// <summary>첫 행의 0은 1레벨로 보고 이후 5레벨마다 상대 가중치를 줄입니다.</summary>
    private static float Weight(SO_ActiveSkillData skill)
    {
        return 1f / (1f + Mathf.Max(0, skill.learnableLevel) / 5 * 0.5f);
    }

    /// <summary>가중치에 따라 중복 없이 최대 세 개를 뽑습니다.</summary>
    private void Draw(List<SO_ActiveSkillData> pool)
    {
        var weight = WeightSelector();
        while (choices.Count < 3 && pool.Count > 0)
        {
            float roll = Random.value * pool.Sum(weight);
            int index = 0;
            while (index < pool.Count - 1 && roll >= weight(pool[index]))
            {
                roll -= weight(pool[index]);
                index++;
            }

            choices.Add(pool[index].id);
            pool.RemoveAt(index);
        }
    }

    /// <summary>새 후보가 한 개 이상 나오도록 첫 추첨에서 이전 세 장을 제외합니다.</summary>
    public bool Reroll()
    {
        if (remaining <= 0 || pendingSkillId != 0)
        {
            return false;
        }

        var pool = Candidates();
        var fresh = pool.Where(skill => choices.Contains(skill.id) == false).ToList();
        if (fresh.Count == 0)
        {
            return false;
        }

        choices.Clear();
        Draw(fresh);
        if (choices.Count < 3)
        {
            pool.RemoveAll(skill => choices.Contains(skill.id));
            Draw(pool);
        }
        remaining--;
        rerollsUsed++;
        return true;
    }

    /// <summary>슬롯을 고르는 동안에도 처음 제시한 후보 순서를 유지합니다.</summary>
    public List<SO_ActiveSkillData> Options()
    {
        var pool = Candidates();
        return choices.Select(id => pool.Find(skill => skill.id == id)).Where(skill => skill != null).ToList();
    }

    /// <summary>배치할 스킬만 기억하고 슬롯을 확정하기 전에는 장착 상태를 변경하지 않습니다.</summary>
    public bool Choose(int id)
    {
        if (pendingSkillId != 0 || choices.Contains(id) == false || Candidates().Exists(skill => skill.id == id) == false)
        {
            return false;
        }

        pendingSkillId = id;
        return true;
    }

    /// <summary>빈 슬롯과 사용 중인 슬롯을 같은 인덱스로 처리합니다.</summary>
    public bool Place(int slot)
    {
        var manager = SkillManager.Instance;
        var slots = manager.GetActiveSkillList(characterId);
        if (slot < 0 || slot >= slots.Count || pendingSkillId <= 0 || choices.Contains(pendingSkillId) == false)
        {
            return false;
        }

        var skill = Candidates().Find(item => item.id == pendingSkillId);
        if (skill == null)
        {
            return false;
        }

        if (starting)
        {
            manager.ResetStartingSkills(characterId, jobId);
        }
        else
        {
            manager.GetRunSkills(characterId, jobId);
        }

        // 영구 특성은 시작 스킬에만 적용하고 매직 스크롤은 1레벨로 배웁니다.
        int level = 1;
        if (starting)
        {
            level += PlayerManager.Instance.SafeInvoke(
                players => players.GetMemoryTraitLevel(MemoryTraitType.STARTING_SKILL_LEVEL));
        }

        pendingSkillId = 0;
        manager.EquipActiveSkill(characterId, slot, new SkillRuntimeData
        {
            template = skill,
            currentLevel = Mathf.Clamp(level, 1, Mathf.Max(1, skill.maxLevel)),
            isUnlocked = true
        });
        return true;
    }
}
