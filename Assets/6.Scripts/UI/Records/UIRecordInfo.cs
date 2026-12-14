using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIRecordInfo : UiBase
{
    [SerializeField] private Image recordIcon;
    [SerializeField] private Image memoryRecordIcon;
    [SerializeField] private Image iconSlotBackground;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descText;
    [SerializeField] private TextMeshProUGUI categoryText;
    [SerializeField] private ScrollRect descriptionScroll;
    [SerializeField] private SkillModifierFrameUI modifierFrames;

    private RecordData recordData;
    private BuildEntryViewData buildEntry;
    public void SetData(RecordData recordData)
    {
        this.recordData = recordData;
        buildEntry = null;
    }

    public void SetBuildEntry(BuildEntryViewData entry)
    {
        buildEntry = entry;
        recordData = null;
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        RefreshUI();
    }

    public override void RefreshUI()
    {
        base.RefreshUI();

        DrawUI();
        if (descriptionScroll != null)
        {
            Canvas.ForceUpdateCanvases();
            descriptionScroll.StopMovement();
            descriptionScroll.verticalNormalizedPosition = 1f;
            if (descriptionScroll.TryGetComponent<RecordDescriptionAutoScroll>(out var autoScroll))
            {
                autoScroll.ResetScroll();
            }
        }
    }

    public override void CloseUI()
    {
        if (UIManager.Instance != null)
        {
            UIManager.Instance.CloseSpecificUI(this);
        }
        else
        {
            base.CloseUI();
        }
    }

    private void DrawUI()
    {
        var icon = buildEntry != null ? buildEntry.Icon : recordData?.icon;
        var title = buildEntry != null ? buildEntry.Name : recordData?.recordName;
        var description = buildEntry != null ? buildEntry.Description : recordData?.description;
        var category = buildEntry != null ? buildEntry.Label : "획득 레코드";

        bool isMemory = (buildEntry != null ? buildEntry.Type : recordData?.type) == RecordType.MEMORY;
        bool useMemory = isMemory && memoryRecordIcon != null;
        iconSlotBackground.SafeInvoke(background => background.enabled = isMemory == false);
        if (recordIcon != null)
        {
            recordIcon.gameObject.SetActive(isMemory == false);
            recordIcon.sprite = isMemory ? null : icon;
            recordIcon.enabled = isMemory == false && icon != null;
        }
        if (memoryRecordIcon != null)
        {
            memoryRecordIcon.gameObject.SetActive(useMemory);
            memoryRecordIcon.sprite = useMemory ? icon : null;
            memoryRecordIcon.enabled = useMemory && icon != null;
        }
        Sprite frame = buildEntry != null ? buildEntry.ModifierFrame : recordData?.modifierFrame;
        int frameOrder = buildEntry != null ? buildEntry.ModifierFrameOrder : recordData?.modifierFrameOrder ?? 0;
        modifierFrames.SafeInvoke(view => view.SetRecordFrame(frame, frameOrder));
        if (nameText != null)
        {
            nameText.text = title ?? "";
        }

        if (categoryText != null)
        {
            categoryText.text = title != null ? category : "";
        }

        if (descText != null)
        {
            descText.text = description ?? "";
        }
    }
}
