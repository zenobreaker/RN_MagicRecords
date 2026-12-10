using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Embedded preparation view. Equipment and persistence remain owned by the existing managers.
public sealed class UIExplorationSkills : UiBase
{
    [SerializeField] private Transform skillContent;
    [SerializeField] private Button skillButtonTemplate;
    [SerializeField] private UISkillOnlyReplaceSlots equippedSlots;
    [SerializeField] private Button unequipButton;
    [SerializeField] private TMP_Text skillNameText, detailText, statusText;
    [SerializeField] private ScrollRect skillScroll;
    [Header("Selection Colors")]
    [Tooltip("선택되지 않은 스킬 버튼 틴트색. 테두리 스프라이트에서는 테두리가 이 색, 안쪽 면은 절반 밝기로 보입니다.")]
    [SerializeField] private Color normalEntryColor = new Color(0.3765f, 0.4431f, 0.4784f, 1f);
    [Tooltip("선택된 스킬 버튼 틴트색. 테두리 스프라이트에서는 테두리가 이 색, 안쪽 면은 절반 밝기로 보입니다.")]
    [SerializeField] private Color selectedEntryColor = new Color(0.4392f, 0.8392f, 0.7647f, 1f);
    [Tooltip("선택되지 않은 스킬 버튼 글자색")]
    [SerializeField] private Color normalEntryTextColor = new Color(0.7725f, 0.8157f, 0.8392f, 1f);
    [Tooltip("선택된 스킬 버튼 글자색")]
    [SerializeField] private Color selectedEntryTextColor = new Color(0.9098f, 0.9333f, 0.9412f, 1f);
    [Tooltip("선택되지 않은 스킬 항목의 '장착 중' 표시 색")]
    [SerializeField] private Color equippedTagColor = new Color(0.4392f, 0.8392f, 0.7647f, 1f);

    private readonly List<Button> entries = new();
    private readonly List<SkillRuntimeData> availableSkills = new();
    private ExplorationSetupData context;
    private SkillRuntimeData selectedSkill;
    private int selectedSlot = -1;
    private bool skillChosen, slotChosen;

    public bool IsReady
    {
        get
        {
            return context != null && context.HasCharacter && context.HasClass &&
        AppManager.Instance?.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId) != null;
        }
    }

    protected override void Awake()
    {
        base.Awake();
        equippedSlots.SetSelectionOnly(true);
        equippedSlots.ClickedSlot += SelectSlot;
        unequipButton.onClick.AddListener(Unequip);
    }

    public void SetContext(ExplorationSetupData setup)
    {
        context = setup;
        selectedSlot = -1;
        selectedSkill = null;
        skillChosen = slotChosen = false;
        availableSkills.Clear();
        if (context != null && SkillTreeManager.Instance != null)
        {
            availableSkills.AddRange(SkillTreeManager.Instance.GetAvailableSkills(context.SelectedClassId)
            .Where(IsLearnedActive).OrderBy(s => s.GetSkillID()));
        }

        BuildEntries();
        var group = GetComponent<CanvasGroup>();
        if (group != null)
        {
            group.alpha = 1;
            group.blocksRaycasts = true;
            group.interactable = true;
        }
        RefreshUI();
        Canvas.ForceUpdateCanvases();
        skillScroll.verticalNormalizedPosition = 1;
    }

    private static bool IsLearnedActive(SkillRuntimeData data)
    {
        return data?.template is SO_ActiveSkillData && data.currentLevel >= 1;
    }

    private void BuildEntries()
    {
        while (entries.Count < availableSkills.Count)
        {
            var entry = Instantiate(skillButtonTemplate, skillContent);
            entries.Add(entry);
        }
        for (int i = 0; i < entries.Count; i++)
        {
            var button = entries[i];
            button.onClick.RemoveAllListeners();
            button.gameObject.SetActive(i < availableSkills.Count);
            if (i >= availableSkills.Count)
            {
                continue;
            }

            var data = availableSkills[i];
            button.name = "LearnedSkill_" + data.GetSkillID();
            button.onClick.AddListener(() => SelectSkill(data));
            var icon = button.transform.Find("Icon")?.GetComponent<Image>();
            if (icon != null)
            {
                icon.sprite = data.template.skillImage;
                icon.enabled = icon.sprite != null;
            }
        }
    }

    private static string Local(string key)
    {
        return UIRecordSkillUpPopUp.Text(key, key);
    }

    private void SelectSlot(int slot)
    {
        selectedSlot = slot;
        slotChosen = true;
        if (skillChosen == false)
        {
            var slots = AppManager.Instance?.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId);
            selectedSkill = slots != null && slot >= 0 && slot < slots.Count ? slots[slot] : null;
        }
        TryEquipSelection();
    }

    private void SelectSkill(SkillRuntimeData data)
    {
        selectedSkill = data;
        if (slotChosen == false && IsReady)
        {
            var slots = AppManager.Instance.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId);
            selectedSlot = slots.FindIndex(skill => skill?.GetSkillID() == data.GetSkillID());
        }
        skillChosen = true;
        TryEquipSelection();
    }

    private void TryEquipSelection()
    {
        if (slotChosen && skillChosen && IsReady && IsLearnedActive(selectedSkill))
        {
            var app = AppManager.Instance;
            var slots = app.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId);
            // Recheck eligibility at the moment of equipping; no draft or currency transaction.
            if (selectedSlot >= 0 && selectedSlot < slots.Count &&
                SkillTreeManager.Instance.GetAvailableSkills(context.SelectedClassId).Contains(selectedSkill))
            {
                if (slots[selectedSlot] != selectedSkill)
                {
                    app.EquipActiveSkill(context.SelectedCharacterId, selectedSlot, selectedSkill);
                    app.SaveIfDirty();
                }
                slotChosen = skillChosen = false;
            }
        }
        RefreshUI();
    }

    private void Unequip()
    {
        if (IsReady == false)
        {
            return;
        }

        var app = AppManager.Instance;
        var slots = app.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId);
        if (selectedSlot < 0 || selectedSlot >= slots.Count || slots[selectedSlot] == null)
        {
            return;
        }

        app.UnequipActiveSkill(context.SelectedCharacterId, selectedSlot);
        app.SaveIfDirty();
        selectedSkill = null;
        slotChosen = skillChosen = false;
        RefreshUI();
    }

    public override void RefreshUI()
    {
        var slots = IsReady ? AppManager.Instance.GetEquippedActiveSkillListByCharID(context.SelectedCharacterId) : null;
        if (context != null)
        {
            equippedSlots.DrawSlots(context.SelectedCharacterId);
        }

        equippedSlots.SetSelectedSlot(selectedSlot);
        unequipButton.interactable = slots != null && selectedSlot >= 0 && selectedSlot < slots.Count && slots[selectedSlot] != null;
        skillNameText.text = selectedSkill == null ? "" : Local(selectedSkill.GetSkillName());
        detailText.text = selectedSkill == null ? Local("ui_skill_event_select") :
            $"Lv.{selectedSkill.currentLevel}\n\n{Local(selectedSkill.GetSkillDesc())}";
        for (int i = 0; i < availableSkills.Count; i++)
        {
            int equippedSlot = slots?.FindIndex(s => s != null && s.GetSkillID() == availableSkills[i].GetSkillID()) ?? -1;
            bool isSelectedEntry = availableSkills[i] == selectedSkill;
            // 선택 배경 위에서도 읽히도록 장착 표시 색을 배경에 맞춘다.
            Color equippedColor = isSelectedEntry ? selectedEntryTextColor : equippedTagColor;
            string equippedHex = "#" + ColorUtility.ToHtmlStringRGB(equippedColor);
            TMP_Text entryLabel = entries[i].GetComponentInChildren<TMP_Text>();
            entryLabel.text = UIRecordSkillUpPopUp.SkillEntryText(availableSkills[i], equippedSlot, equippedHex);
            entries[i].image.color = isSelectedEntry ? selectedEntryColor : normalEntryColor;
            entryLabel.color = isSelectedEntry ? selectedEntryTextColor : normalEntryTextColor;
        }
        statusText.text = (IsReady == false) ? Local("ui_exploration_select_character_job") : availableSkills.Count == 0 ?
            Local("ui_exploration_no_learned_active") :
            skillChosen ? Local("ui_exploration_select_equip_slot") :
            slotChosen ? string.Format(Local("ui_exploration_slot_selected"), selectedSlot + 1) :
            Local("ui_exploration_equip_help");
    }
}
