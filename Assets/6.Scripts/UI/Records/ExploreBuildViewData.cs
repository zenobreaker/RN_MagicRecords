using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

// UI 전용 복사본이며 게임 데이터나 저장 데이터로 등록하지 않습니다.
public sealed class BuildEntryViewData
{
    public string Name
    {
        get;
    }
    public string Description
    {
        get;
    }
    public Sprite Icon
    {
        get;
    }
    public RecordType Type
    {
        get;
    }
    public RecordRarity? Rarity
    {
        get;
    }
    public Sprite ModifierFrame
    {
        get;
    }
    public int ModifierFrameOrder
    {
        get;
    }
    public string Category
    {
        get;
    }
    public int Level
    {
        get;
    }
    public bool IsJobPassive
    {
        get;
    }
    public IReadOnlyList<string> Keywords
    {
        get;
    }

    public BuildEntryViewData(string name, string description, Sprite icon, string category,
        int level = 0, bool isJobPassive = false, IEnumerable<string> keywords = null, RecordType recordType = RecordType.NONE,
        RecordRarity? rarity = null, Sprite modifierFrame = null, int modifierFrameOrder = 0)
    {
        Name = ExploreBuildViewData.Localize(name);
        Description = ExploreBuildViewData.Localize(description);
        Icon = icon;
        Type = recordType;
        Rarity = rarity;
        ModifierFrame = modifierFrame;
        ModifierFrameOrder = modifierFrameOrder;
        Category = category;
        Level = level;
        IsJobPassive = isJobPassive;
        Keywords = keywords?.Where(value => (string.IsNullOrWhiteSpace(value) == false)).ToList()
            ?? new List<string>();
    }

    public string Label
    {
        get
        {
            return Level > 0 ? $"{Category} · Lv.{Level}" : Category;
        }
    }
}

public static class ExploreBuildViewData
{
    public static string Localize(string value)
    {
        return LocalizationManager.Instance != null ? LocalizationManager.Instance.GetText(value) : value ?? "";
    }

    public static List<BuildEntryViewData> ReadInventory(RecordManager manager = null)
    {
        var app = AppManager.Instance;
        manager ??= app.SafeInvoke(value => value.GetRecordManager());
        var setup = app.SafeInvoke(value => value.GetExploreManager()).SafeInvoke(value => value.CurrentSetupData);
        var system = app.SafeInvoke(value => value.GetPassiveSystem());
        var entries = new List<BuildEntryViewData>();
        var displayedSkills = new HashSet<int>();
        var owned = manager.SafeInvoke(value => value.GetPossesRecord()) ?? new List<RecordData>();
        if (setup != null && setup.HasClass && system != null)
        {
            foreach (var skill in system.GetPassives(setup.SelectedClassId))
            {
                if (displayedSkills.Add(skill.SkillID) == false)
                {
                    continue;
                }

                var card = owned.FirstOrDefault(record => manager.GetPassiveSkillId(record) == skill.SkillID)
                    ?? manager.SafeInvoke(value => value.FindPassiveRecord(skill.SkillID, setup.SelectedClassId));
                entries.Add(new BuildEntryViewData(card?.recordName ?? skill.Name, card?.description ?? skill.Description,
                    card?.icon ?? skill.Icon, "패시브", skill.SkillLevel, keywords: card?.keywords ?? skill.Keywords.ToList(),
                    recordType: RecordType.PASSIVE, rarity: card?.rarity,
                    modifierFrame: card?.modifierFrame, modifierFrameOrder: card?.modifierFrameOrder ?? 0));
            }
        }

        foreach (var record in owned)
        {
            if (record == null)
            {
                continue;
            }

            int skillId = manager.GetPassiveSkillId(record);
            if (skillId > 0 && displayedSkills.Add(skillId) == false)
            {
                continue;
            }

            entries.Add(new BuildEntryViewData(record.recordName, record.description, record.icon,
                "획득 레코드", keywords: record.keywords, recordType: record.type, rarity: record.rarity,
                modifierFrame: record.modifierFrame, modifierFrameOrder: record.modifierFrameOrder));
        }
        return entries;
    }

    // The current run has one participant; the popup only depends on this ordered list.
    public static List<int> ReadCharacterIds()
    {
        var setup = AppManager.Instance.SafeInvoke(app => app.GetExploreManager())
            .SafeInvoke(explore => explore.CurrentSetupData);
        return setup != null && setup.HasCharacter ? new List<int>
        {
            setup.SelectedCharacterId
        } : new List<int>();
    }

    public static string ReadCharacterStatus(int characterId = -1)
    {
        var explore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        var setup = explore.SafeInvoke(value => value.CurrentSetupData);
        if (setup == null || setup.HasCharacter == false || setup.HasClass == false)
        {
            return "탐사 캐릭터를 선택한 뒤 확인할 수 있습니다.";
        }

        if (characterId < 0)
        {
            characterId = setup.SelectedCharacterId;
        }

        var players = PlayerManager.Instance;
        var player = players.SafeInvoke(value => value.GetCurrentPlayer(characterId));
        bool inBattle = player != null && player.gameObject.activeInHierarchy && player.gameObject.scene.name == "Stage";
        var status = inBattle ? player.Status : null;
        var growth = players.SafeInvoke(value => value.GetRunCharacterStatus(characterId));
        var text = new StringBuilder();
        text.AppendLine("<size=36>캐릭터 상태</size>");
        text.AppendLine($"캐릭터  {Localize(players.SafeInvoke(value => value.GetCharacterInfo(characterId))?.name)}");
        text.AppendLine($"직업  {Localize(players.SafeInvoke(value => value.GetJobInfo(setup.SelectedClassId))?.jobName)}");
        text.AppendLine($"Level  {growth.SafeInvoke(value => value.level, 1)}");
        text.AppendLine();
        text.AppendLine("<color=#9CD9FF>기본 스탯</color>");
        if (status == null)
        {
            if (explore.TryGetRunHealth(characterId, out float hp, out float maxHP))
            {
                text.AppendLine($"HP  {hp:0} / {maxHP:0}");
            }
            else if (growth != null)
            {
                text.AppendLine($"HP  {growth.GetStatusValue(StatusType.HEALTH):0} / {growth.GetStatusValue(StatusType.HEALTH):0}");
            }

            text.AppendLine("기본·장비 스탯 (전투 효과는 전투 중 반영)");
        }
        else
        {
            text.AppendLine($"HP  {status.GetCurrentHP():0} / {status.GetMaxHP():0}");
        }

        var equipment = players.SafeInvoke(value => value.GetCharEquipmentData(characterId));
        float Stat(StatusType type)
        {
            return status != null ? status.GetStatusValue(type) :
            growth != null ? StatusCalculator.GetFinalStatus(growth, equipment, type) : 0f;
        }
        text.AppendLine($"공격력  {Stat(StatusType.ATTACK):0}    방어력  {Stat(StatusType.DEFENSE):0}");
        text.AppendLine($"이동속도  {Stat(StatusType.MOVESPEED):0}    공격속도  {Stat(StatusType.ATTACKSPEED):0}");
        text.AppendLine($"치명타 확률  {Stat(StatusType.CRIT_RATIO) * 100f:0}%    치명타 피해  {Stat(StatusType.CRIT_DMG) * 100f:0}%");
        text.AppendLine($"체력 재생  {Stat(StatusType.HEALTH_REGEN):0}");

        text.AppendLine("\n<color=#9CD9FF>장착 액티브 스킬</color>");
        var component = inBattle ? player.GetComponent<SkillComponent>() : null;
        var equipped = component == null
            ? SkillManager.Instance.SafeInvoke(value => value.GetActiveSkillList(characterId)) : null;
        for (int index = 0; index < 4; index++)
        {
            if (component != null)
            {
                bool found = component.TryGetRegisteredActiveSkill((SkillSlot)((int)SkillSlot.SLOT1 + index), out var skill);
                text.AppendLine(found ? $"{index + 1}. {Localize(skill.Name)}  Lv.{skill.SkillLevel}" : $"{index + 1}. 빈 슬롯");
            }
            else
            {
                var skill = equipped != null && index < equipped.Count ? equipped[index] : null;
                text.AppendLine(skill?.template != null ? $"{index + 1}. {Localize(skill.GetSkillName())}  Lv.{skill.currentLevel}" : $"{index + 1}. 빈 슬롯");
            }
        }
        AppendEntries(text, "보유 레코드", ReadInventory());
        return text.ToString();
    }

    private static void AppendEntries(StringBuilder text, string title, List<BuildEntryViewData> entries)
    {
        text.AppendLine($"\n<color=#9CD9FF>{title}</color>");
        if (entries.Count == 0)
        {
            text.AppendLine("없음");
        }

        foreach (var entry in entries)
        {
            text.AppendLine($"• {entry.Name}  [{entry.Label}]");
        }
    }
}
