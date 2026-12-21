using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class RecordCard : MonoBehaviour
{
    public event Action<RecordData> OnRecordData;
    public event Action<RecordCard, RecordData> OnRecordData_Two;

    [SerializeField] private RectTransform artworkRoot;
    [SerializeField] private TextMeshProUGUI nameText;
    [SerializeField] private TextMeshProUGUI descText;
    [SerializeField] private Image iconImage;
    [SerializeField] private Image memoryIconImage;
    [SerializeField] private GameObject iconSlotBackground;
    [SerializeField] private RecordDescriptionAutoScroll descriptionAutoScroll;
    [SerializeField] private UICurrency shopPrice;
    [SerializeField] private SkillModifierFrameUI modifierFrames;
    [SerializeField] private Image selectFrame;
    [SerializeField] private Button selectButton;
    [SerializeField] private Button lockButton;

    public Button KeyboardSelectButton => selectButton;

    public void ToggleRerollLock()
    {
        UIKeyboardNavigation.Press(lockButton);
    }
    [SerializeField] private TextMeshProUGUI lockText;
    [Tooltip("카드 상단의 등급 표시. 비어 있으면 표시하지 않습니다.")]
    [SerializeField] private TextMeshProUGUI rarityText;

    [Header("Summary Card")]
    [SerializeField] private Image rarityBorder;
    [SerializeField] private Image rarityLine;
    [SerializeField] private List<RarityAppearance> rarityColors = new();

    [Serializable]
    private struct RarityAppearance
    {
        public RecordRarity rarity;
        public Color color;
    }

    [Header("Lock State Colors")]
    [Tooltip("리롤 유지(잠금) 상태의 버튼 틴트색. 테두리 스프라이트에서는 테두리가 이 색, 안쪽 면은 절반 밝기로 보입니다.")]
    [SerializeField] private Color lockedButtonColor = new Color(0.3765f, 0.4431f, 0.4784f, 1f);
    [Tooltip("리롤 유지(잠금) 상태의 버튼 글자색")]
    [SerializeField] private Color lockedTextColor = new Color(0.7725f, 0.8157f, 0.8392f, 1f);
    [Tooltip("일반 상태의 버튼 틴트색. 테두리 스프라이트에서는 테두리가 이 색, 안쪽 면은 절반 밝기로 보입니다.")]
    [SerializeField] private Color unlockedButtonColor = new Color(0.2275f, 0.2824f, 0.3137f, 1f);
    [Tooltip("일반 상태의 버튼 글자색")]
    [SerializeField] private Color unlockedTextColor = new Color(0.5412f, 0.6078f, 0.6431f, 1f);

    [Header("Description / Keywords")]
    [SerializeField] private List<string> keywords = new();
    [SerializeField] private Button keywordToggleButton;
    [SerializeField] private TextMeshProUGUI keywordToggleText;
    [SerializeField] private ScrollRect keywordScroll;
    [SerializeField] private GridLayoutGroup keywordLayout;
    [SerializeField] private Image keywordTemplate;
    [SerializeField] private TextMeshProUGUI emptyKeywordText;

    private readonly List<Image> keywordItems = new();
    private bool showCardText = true;
    private bool showResultSummary;
    public IReadOnlyList<string> Keywords
    {
        get
        {
            return keywords;
        }
    }
    public bool IsShowingKeywords
    {
        get;
        private set;
    }

    private void Awake()
    {
        if (keywordToggleButton != null)
        {
            keywordToggleButton.onClick.AddListener(ToggleKeywords);
        }

        SetKeywords(keywords);
    }

    private void OnEnable()
    {
        FitArtwork();
        SetKeywordView(false);
    }

    private void OnDestroy()
    {
        if (keywordToggleButton != null)
        {
            keywordToggleButton.onClick.RemoveListener(ToggleKeywords);
        }
    }

    private void FitArtwork()
    {
        if (artworkRoot == null)
        {
            return;
        }

        var bounds = ((RectTransform)transform).rect.size;
        var design = artworkRoot.rect.size;
        artworkRoot.localScale = Vector3.one * Mathf.Min(bounds.x / design.x, bounds.y / design.y);
    }

    private void OnRectTransformDimensionsChange()
    {
        FitArtwork();
        UpdateKeywordCellSize();
    }

    /// <summary>Creates one badge per non-empty text value or localization key.</summary>
    public void SetKeywords(IEnumerable<string> values)
    {
        // Copy first: callers may pass this card's own list.
        var next = new List<string>();
        if (values != null)
        {
            foreach (var value in values)
            {
                if (string.IsNullOrWhiteSpace(value) == false)
                {
                    next.Add(value);
                }
            }
        }

        keywords = next;

        if (keywordTemplate != null && keywordLayout != null)
        {
            keywordTemplate.gameObject.SetActive(false);
            for (int i = 0; i < keywords.Count; i++)
            {
                if (i >= keywordItems.Count)
                {
                    keywordItems.Add(Instantiate(keywordTemplate, keywordLayout.transform));
                }

                var item = keywordItems[i];
                item.gameObject.SetActive(true);
                var label = item.GetComponentInChildren<TextMeshProUGUI>(true);
                if (label != null)
                {
                    label.text = LocalizationManager.Instance != null
                    ? LocalizationManager.Instance.GetText(keywords[i]) : keywords[i];
                }
            }
            for (int i = keywords.Count; i < keywordItems.Count; i++)
            {
                keywordItems[i].gameObject.SetActive(false);
            }
        }
        if (emptyKeywordText != null)
        {
            emptyKeywordText.gameObject.SetActive(keywords.Count == 0);
        }

        UpdateKeywordCellSize();
        SetKeywordView(false);
    }

    public void ToggleKeywords()
    {
        SetKeywordView(IsShowingKeywords == false);
    }

    public void SetKeywordView(bool showKeywords)
    {
        // Older card variants without a keyword panel keep their description visible.
        nameText.SafeInvoke(label => label.gameObject.SetActive(showCardText || showResultSummary));
        bool hasKeywords = showCardText && keywords != null && keywords.Count > 0 && keywordScroll != null;
        if (keywordToggleButton != null)
        {
            keywordToggleButton.interactable = hasKeywords;
            keywordToggleButton.gameObject.SetActive(hasKeywords);
        }
        IsShowingKeywords = showKeywords && hasKeywords;
        if (descText != null)
        {
            descText.gameObject.SetActive(showCardText && IsShowingKeywords == false);
        }
        descriptionAutoScroll.SafeInvoke(view => view.gameObject.SetActive(showCardText && IsShowingKeywords == false));

        if (keywordScroll != null)
        {
            keywordScroll.gameObject.SetActive(IsShowingKeywords);
            if (IsShowingKeywords)
            {
                UpdateKeywordCellSize();
                LayoutRebuilder.ForceRebuildLayoutImmediate(keywordScroll.content);
                keywordScroll.StopMovement();
                keywordScroll.verticalNormalizedPosition = 1f;
            }
        }
        if (keywordToggleText != null)
        {
            keywordToggleText.text = IsShowingKeywords ? "설명" : "키워드";
        }
    }

    private void UpdateKeywordCellSize()
    {
        if (keywordLayout == null || keywordScroll == null || keywordScroll.viewport == null)
        {
            return;
        }

        keywordLayout.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        keywordLayout.constraintCount = 3;
        float width = keywordScroll.viewport.rect.width - keywordLayout.padding.horizontal
            - keywordLayout.spacing.x * 2f;
        keywordLayout.cellSize = new Vector2(Mathf.Max(1f, width / 3f), 44f);
    }

    public RecordData myData
    {
        get;
        private set;
    } // 부모가 읽을 수 있게 프로퍼티로 변경

    public void Setup(RecordData data,
        System.Action onClickAction = null,
        System.Action onlockAction = null,
        bool canReroll = true)
    {
        selectButton.interactable = true;
        lockButton.SafeInvoke(button => button.interactable = true);
        myData = data;
        showCardText = true;
        showResultSummary = false;
        shopPrice.SafeInvoke(price => price.gameObject.SetActive(false));
        lockText.SafeInvoke(label => label.gameObject.SetActive(true));
        SetKeywords(data.keywords);
        SetRarityText(GetRarityLabel(data.rarity));
        ApplyRarityColor(data.rarity);
        DrawLockText();

        Debug.Assert(LocalizationManager.Instance != null);

        // 1. UI 텍스트 업데이트
        nameText.text = LocalizationManager.Instance != null ? LocalizationManager.Instance.GetText(data.recordName) : data.recordName;
        descText.text = LocalizationManager.Instance != null ? LocalizationManager.Instance.GetText(data.description) : data.description;
        descriptionAutoScroll.SafeInvoke(view => view.ResetScroll());
        SetIcon(data.icon, data.type == RecordType.MEMORY);
        modifierFrames.SafeInvoke(view => view.SetRecordFrame(data.modifierFrame, data.modifierFrameOrder));

        // 2. 버튼 리스너 초기화 및 재할당
        selectButton.onClick.RemoveAllListeners();
        selectButton.onClick.AddListener(() =>
        {
            onClickAction?.Invoke();
            OnRecordData?.Invoke(myData);
            OnRecordData_Two?.Invoke(this, myData);
        });

        // 3. 잠금 기능
        if (lockButton != null)
        {
            lockButton.onClick.RemoveAllListeners();
            lockButton.onClick.AddListener(() =>
            {
                onlockAction?.Invoke();
                DrawLockText();
            });

            lockButton.gameObject.SetActive(canReroll);
        }
    }

    /// <summary>상점 카드 하단 버튼에 거래 가격을 표시합니다.</summary>
    public void SetupShopEntry(RecordData record, int price, string label, bool available, Action click)
    {
        string rarity = GetRarityLabel(record.rarity);
        var entry = new BuildEntryViewData(record.recordName, record.description, record.icon,
            rarity, keywords: record.keywords, recordType: record.type, rarity: record.rarity,
            modifierFrame: record.modifierFrame, modifierFrameOrder: record.modifierFrameOrder);
        SetupBuildEntry(entry, click);
        selectButton.interactable = available;
        ApplyLockColors(false);
        lockText.SafeInvoke(text => text.gameObject.SetActive(shopPrice == null));
        if (shopPrice != null)
        {
            shopPrice.gameObject.SetActive(true);
            shopPrice.SetValue(price, CurrencyType.EXPOLORE_COIN, label, lockText.SafeInvoke(text => text.font));
        }
        else
        {
            lockText.SafeInvoke(text => text.text = label ?? price.ToString());
        }
        lockButton.gameObject.SetActive(true);
        lockButton.interactable = available;
        lockButton.onClick.AddListener(() => click?.Invoke());
    }

    public void SetupBuildEntry(BuildEntryViewData entry, Action onClick, bool showText = true)
    {
        myData = null;
        showCardText = showText;
        showResultSummary = false;
        shopPrice.SafeInvoke(price => price.gameObject.SetActive(false));
        lockText.SafeInvoke(label => label.gameObject.SetActive(true));
        SetKeywords(showText ? entry.Keywords : null);
        ClearEvent();
        SetRarityText(showText ? entry.Label : string.Empty);
        ApplyRarityColor(entry.Rarity ?? RecordRarity.NORMAL);
        if (nameText != null)
        {
            nameText.text = entry.Name;
        }

        if (descText != null)
        {
            // 등급 표시 칸이 있으면 등급은 그쪽에 두고 설명에는 붙이지 않는다.
            if (rarityText != null)
            {
                descText.text = entry.Description;
            }
            else
            {
                descText.text = $"[{entry.Label}]\n{entry.Description}";
            }
        }

        descriptionAutoScroll.SafeInvoke(view => view.ResetScroll());

        SetIcon(entry.Icon, entry.Type == RecordType.MEMORY);
        modifierFrames.SafeInvoke(view => view.SetRecordFrame(entry.ModifierFrame, entry.ModifierFrameOrder));
        if (selectFrame != null)
        {
            selectFrame.gameObject.SetActive(false);
        }

        if (lockButton != null)
        {
            lockButton.gameObject.SetActive(false);
        }

        if (selectButton != null)
        {
            selectButton.interactable = true;
            selectButton.onClick.AddListener(() => onClick?.Invoke());
        }
    }

    /// <summary>결과창에는 요약만 표시하고 클릭 시 전체 설명 데이터를 전달합니다.</summary>
    public void SetupResultEntry(RecordData record, Action<BuildEntryViewData> onClick)
    {
        var entry = new BuildEntryViewData(record.recordName, record.description, record.icon,
            GetRarityLabel(record.rarity), keywords: record.keywords, recordType: record.type, rarity: record.rarity,
            modifierFrame: record.modifierFrame, modifierFrameOrder: record.modifierFrameOrder);
        SetupSummaryEntry(entry, onClick);
    }

    /// <summary>인벤토리와 결과창에서 같은 요약 카드와 상세 설명 데이터를 사용합니다.</summary>
    public void SetupSummaryEntry(BuildEntryViewData entry, Action<BuildEntryViewData> onClick)
    {
        SetupBuildEntry(entry, () => onClick?.Invoke(entry), showText: false);
        showResultSummary = true;
        SetKeywordView(false);
        SetRarityText(entry.Rarity.HasValue ? GetRarityLabel(entry.Rarity.Value) : entry.Label);

        // 요약 카드에서는 메모리 일러스트도 아이콘 영역 안에 표시합니다.
        SetIcon(entry.Icon, false);
        modifierFrames.SafeInvoke(view => view.SetRecordFrame(entry.ModifierFrame, entry.ModifierFrameOrder));
    }

    private void ApplyRarityColor(RecordRarity rarity)
    {
        foreach (var appearance in rarityColors)
        {
            if (appearance.rarity == rarity)
            {
                rarityBorder.SafeInvoke(border => border.color = appearance.color);
                rarityLine.SafeInvoke(line => line.color = appearance.color);
                rarityText.SafeInvoke(label => label.color = appearance.color);
                break;
            }
        }
    }

    /// <summary>레코드 등급을 카드에 표시할 문구로 바꿉니다.</summary>
    private static string GetRarityLabel(RecordRarity rarity)
    {
        return rarity switch
        {
            RecordRarity.NORMAL => "노말",
            RecordRarity.RARE => "레어",
            RecordRarity.UNIQUE => "유니크",
            RecordRarity.LEGENDARY => "레전더리",
            RecordRarity.MYTH => "신화",
            _ => ""
        };
    }

    /// <summary>등급 표시 칸이 있을 때만 등급 문구를 넣습니다.</summary>
    private void SetRarityText(string label)
    {
        if (rarityText == null)
        {
            return;
        }

        rarityText.text = label;
        rarityText.gameObject.SetActive(string.IsNullOrEmpty(label) == false);
    }

    /// <summary>Displays the icon in the prefab slot for its record type.</summary>
    private void SetIcon(Sprite sprite, bool isMemory)
    {
        bool useMemory = isMemory && memoryIconImage != null;
        iconSlotBackground.SafeInvoke(background => background.SetActive(isMemory == false));
        if (iconImage != null)
        {
            iconImage.gameObject.SetActive(isMemory == false);
            iconImage.sprite = isMemory ? null : sprite;
            iconImage.enabled = isMemory == false && sprite != null;
        }
        if (memoryIconImage != null)
        {
            memoryIconImage.gameObject.SetActive(useMemory);
            memoryIconImage.sprite = useMemory ? sprite : null;
            memoryIconImage.enabled = useMemory && sprite != null;
        }
    }

    public void ClearEvent()
    {
        selectButton.SafeInvoke(button => button.onClick.RemoveAllListeners());
        lockButton.SafeInvoke(button => button.onClick.RemoveAllListeners());
    }

    public void Refresh(bool isSelected)
    {
        selectFrame.gameObject.SetActive(isSelected);
    }

    public void ShowCard()
    {
        gameObject.SetActive(true);
    }

    private void DrawLockText()
    {
        if (lockText == null)
        {
            return;
        }

        string key = myData.isLocked ? "ui_record_unlock" : "ui_record_lock";
        string fallback = myData.isLocked ? "Release" : "Keep";
        string label = LocalizationManager.Instance.SafeInvoke(localization => localization.GetText(key), fallback);
        lockText.text = $"[T] {label}";
        ApplyLockColors(myData.isLocked);
    }

    /// <summary>리롤 유지 여부에 맞춰 잠금 버튼의 배경색과 글자색을 바꿉니다.</summary>
    private void ApplyLockColors(bool isLocked)
    {
        if (lockButton != null && lockButton.image != null)
        {
            lockButton.image.color = isLocked ? lockedButtonColor : unlockedButtonColor;
        }

        if (lockText != null)
        {
            lockText.color = isLocked ? lockedTextColor : unlockedTextColor;
        }
    }

    public void SetDisabled(bool disabled)
    {
        //selectButton.interactable = !disabled;

        // 시각 효과
        selectFrame.gameObject.SetActive(disabled == false);
    }
}
