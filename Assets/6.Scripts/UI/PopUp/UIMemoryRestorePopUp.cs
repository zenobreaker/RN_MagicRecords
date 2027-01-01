using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>기록 파편으로 영구 특성을 개방하는 기억 복원 화면입니다.</summary>
public sealed class UIMemoryRestorePopUp : UIPopUp
{
    [Header("기억 복원")]
    [SerializeField] private RectTransform slotParent;
    [SerializeField] private UIMemoryTraitSlot slotPrefab;
    [SerializeField] private TMP_Text fragmentText;
    [SerializeField] private Button closeButton;

    private readonly List<UIMemoryTraitSlot> slots = new();
    private int keyboardIndex;

    public override bool UsesKeyboardNavigation => true;

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        keyboardIndex = UIKeyboardNavigation.MoveLinear(slots, keyboardIndex, -input.Direction.y);
        if (keyboardIndex < 0)
        {
            return;
        }

        var slot = slots[keyboardIndex];
        UIManager.Instance.ShowKeyboardCursor(slot, UIKeyboardCursorStyle.Skill);
        if (input.Confirm)
        {
            UIKeyboardNavigation.Press(slot.Button);
        }
    }

    protected override void Awake()
    {
        base.Awake();
        closeButton.onClick.AddListener(CloseUI);
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        keyboardIndex = 0;
    }

    public override void RefreshUI()
    {
        ShowPopUp();
    }

    protected override void DrawPopUp()
    {
        int fragments = CurrencyManager.Instance.SafeInvoke(
            wallet => wallet.GetCurrency(CurrencyType.MEMORY_FRAGMENT));
        fragmentText.text = fragments.ToString();

        var settings = SO_GameSettings.Instance.SafeInvoke(game => game.MemoryRestoreSettings);
        int count = settings != null ? settings.Traits.Count : 0;
        while (slots.Count < count)
        {
            slots.Add(Instantiate(slotPrefab, slotParent));
        }

        for (int i = 0; i < slots.Count; i++)
        {
            slots[i].gameObject.SetActive(i < count);
            if (i >= count)
            {
                continue;
            }

            int index = i;
            var trait = settings.Traits[i];
            int level = PlayerManager.Instance.SafeInvoke(players => players.GetMemoryTraitLevel(trait.type));
            slots[i].SetData(trait, level, fragments, () => Upgrade(index, trait));
        }
    }

    private void Upgrade(int index, MemoryTraitDefinition trait)
    {
        keyboardIndex = index;
        if (PlayerManager.Instance.SafeInvoke(players => players.TryUpgradeMemoryTrait(trait.type)) == false)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast("ui_toast_not_enough_memory_fragment"));
        }

        RefreshUI();
    }
}
