using System.Collections.Generic;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

public class RecordUI : UIPopUp
{
    [Header("Reroll UI")]
    [SerializeField] private Button rerollButton;
    [SerializeField] private TextMeshProUGUI rerollText;
    [Tooltip("리롤 가능할 때만 표시하는 '리롤 유지' 안내 문구")]
    [SerializeField] private GameObject rerollHint;

    [Header("Confirm UI")]
    [SerializeField] private Button completeButton;

    [SerializeField] private Button skillBackButton;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI draftHint;
    [SerializeField] private Sprite emptySlotIcon;
    [Header("Record Ban UI")]
    [Tooltip("기억의 거부 특성이 있을 때만 표시합니다.")]
    [SerializeField] private Button banButton;
    [SerializeField] private TextMeshProUGUI banText;

    private string recordHint;
    private string recordTitle;
    private ExploreSkillDraft skillDraft;
    private List<SO_ActiveSkillData> skillOptions;
    private System.Action saveDraft;
    private System.Action draftCompleted;
    private System.Action draftCancelled;
    private List<SkillRuntimeData> upgradeSkills;
    private System.Func<SkillRuntimeData, bool> upgradeHandler;
    private System.Action<SkillRuntimeData> upgradeCompleted;
    private System.Action upgradeCancelled;
    private System.Action inheritanceFinished;

    private RecordUIMode currentMode;
    private RecordCard selectCard;
    private RecordManager rm;
    private List<RecordCard> cards = new();
    private int keyboardCardIndex;

    public override bool UsesKeyboardNavigation =>
        skillDraft != null || upgradeSkills != null || inheritanceFinished != null || currentMode == RecordUIMode.DRAFT || currentMode == RecordUIMode.VIEW;

    private bool cachedRerollFlag;
    private System.Func<RecordData, bool> selectionHandler;
    private System.Action<RecordData> selectionCompleted;
    private bool erosionSelection;

    /// <summary>튜토리얼의 첫 레코드는 선택을 완료한 후에만 닫을 수 있습니다.</summary>
    public override void CloseUI()
    {
        if (erosionSelection && selectionHandler != null)
        {
            return;
        }
        if (upgradeSkills != null)
        {
            // 이미 확정된 보상은 선택하기 전까지 닫지 않습니다.
            if (upgradeCancelled == null)
            {
                return;
            }

            var cancelUpgrade = upgradeCancelled;
            base.CloseUI();
            cancelUpgrade();
            return;
        }

        if (inheritanceFinished != null)
        {
            var finished = inheritanceFinished;
            base.CloseUI();
            finished();
            return;
        }

        if (skillDraft != null)
        {
            if (skillDraft.pendingSkillId != 0)
            {
                skillDraft.pendingSkillId = 0;
                saveDraft?.Invoke();
                DrawSkillDraft();
                return;
            }
            if (draftCancelled == null)
            {
                return;
            }

            var cancel = draftCancelled;
            base.CloseUI();
            cancel();
            return;
        }

        var explore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        if (currentMode == RecordUIMode.DRAFT && explore.SafeInvoke(manager => manager.TutorialStep == TutorialStep.Record))
        {
            return;
        }

        base.CloseUI();
    }

    protected override void Awake()
    {
        base.Awake();
        skillBackButton.SafeInvoke(button => button.onClick.AddListener(CloseUI));
        banButton.SafeInvoke(button => button.onClick.AddListener(BanSelectedRecord));
        recordTitle = titleText.SafeInvoke(label => label.text);
        recordHint = draftHint.SafeInvoke(label => label.text);
        if (completeButton != null)
        {
            completeButton.onClick.AddListener(OnCompleteSelectRecord);
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        keyboardCardIndex = 0;

        // 선택한 정보는 데이터가 세팅되면 초기화??
        selectCard = null;
        // 선택한 카드가 없으면 결정 버튼 비활성화
        if (selectCard == null)
        {
            completeButton.interactable = false;
        }
        else
        {
            completeButton.interactable = true;
        }
    }

    /// <summary>공유 팝업이 다음 레코드 선택에 이전 스킬 콜백을 전달하지 않도록 합니다.</summary>
    protected override void OnDisable()
    {
        erosionSelection = false;
        skillBackButton.SafeInvoke(button => button.gameObject.SetActive(false));
        banButton.SafeInvoke(button => button.gameObject.SetActive(false));
        upgradeSkills = null;
        upgradeHandler = null;
        upgradeCompleted = null;
        upgradeCancelled = null;
        inheritanceFinished = null;
        skillDraft = null;
        skillOptions = null;
        saveDraft = null;
        draftCompleted = null;
        draftCancelled = null;
        titleText.SafeInvoke(label => label.text = recordTitle);
        draftHint.SafeInvoke(label => label.text = recordHint);
        rerollButton.SafeInvoke(button => button.interactable = true);
        base.OnDisable();
    }

    /// <summary>일반 레코드 추첨과 별도로 스킬 카드와 리롤을 연결합니다.</summary>
    public void SetSkillDraft(ExploreSkillDraft draft, System.Action save, System.Action completed, System.Action cancel = null)
    {
        skillDraft = draft;
        saveDraft = save;
        draftCompleted = completed;
        draftCancelled = cancel;
        selectionHandler = null;
        selectionCompleted = null;
        currentMode = RecordUIMode.DRAFT;
        DrawSkillDraft();
    }

    /// <summary>장착 스킬을 카드로 표시하고 하나를 골라 레벨을 올립니다. 취소 콜백이 없으면 반드시 선택해야 합니다.</summary>
    public void SetSkillUpgrade(List<SkillRuntimeData> skills, string title, System.Func<SkillRuntimeData, bool> handler,
        System.Action<SkillRuntimeData> completed, System.Action cancel = null)
    {
        skillDraft = null;
        selectionHandler = null;
        selectionCompleted = null;
        inheritanceFinished = null;
        upgradeSkills = skills;
        upgradeHandler = handler;
        upgradeCompleted = completed;
        upgradeCancelled = cancel;
        currentMode = RecordUIMode.DRAFT;
        cachedRerollFlag = false;
        selectCard = null;
        keyboardCardIndex = 0;

        titleText.SafeInvoke(label => label.text = title);
        rerollHint.SafeInvoke(hint => hint.SetActive(true));
        draftHint.SafeInvoke(label => label.text = cancel != null
            ? "[방향키] 스킬 이동   [X / Space] 강화   [Esc] 취소"
            : "[방향키] 스킬 이동   [X / Space] 강화");
        rerollButton.SafeInvoke(button => button.gameObject.SetActive(false));
        rerollText.SafeInvoke(label => label.gameObject.SetActive(false));
        banButton.SafeInvoke(button => button.gameObject.SetActive(false));
        skillBackButton.SafeInvoke(button => button.gameObject.SetActive(cancel != null));

        cards.Clear();
        InitReplaceContentObject(skills.Count);
        SetContentChildObjectsCallback<RecordCard>(card =>
        {
            int index = cards.Count;
            if (index >= skills.Count)
            {
                card.gameObject.SetActive(false);
                return;
            }

            var skill = skills[index];
            cards.Add(card);
            card.SetupBuildEntry(new BuildEntryViewData(skill.GetSkillName(), UpgradeDescription(skill),
                skill.template.skillImage, $"Lv.{skill.currentLevel} → Lv.{skill.currentLevel + 1}",
                keywords: skill.template.keywords), () => Card_Clicked(card));
            card.ShowCard();
        });
        ShowPopUp();
    }

    /// <summary>다음 레벨에서 바뀌는 수치만 보여줍니다.</summary>
    private static string UpgradeDescription(SkillRuntimeData skill)
    {
        var levels = skill.template.levelDatas;
        if (levels == null || levels.Count == 0)
        {
            return skill.GetSkillDesc();
        }

        var current = levels[Mathf.Clamp(skill.currentLevel - 1, 0, levels.Count - 1)];
        var next = levels[Mathf.Clamp(skill.currentLevel, 0, levels.Count - 1)];
        var lines = new List<string>();
        AddChangedValue(lines, "기본 피해", current.damageData.baseDamage, next.damageData.baseDamage, string.Empty);
        AddChangedValue(lines, "피해 계수", current.damageData.statCoefficient * 100f,
            next.damageData.statCoefficient * 100f, "%");
        AddChangedValue(lines, "쿨타임", current.cooldown, next.cooldown, "초");
        AddChangedValue(lines, "유지 시간", current.duration, next.duration, "초");
        return lines.Count > 0 ? string.Join("\n", lines) : ExploreBuildViewData.Localize(skill.GetSkillDesc());
    }

    private static void AddChangedValue(List<string> lines, string label, float current, float next, string unit)
    {
        if (Mathf.Approximately(current, next) == false)
        {
            lines.Add($"{label} {current:0.#}{unit} → {next:0.#}{unit}");
        }
    }

    /// <summary>보관한 레코드를 표시합니다. 선택하지 않고 닫아도 다음 단계로 진행합니다.</summary>
    public void SetInheritance(List<RecordData> options, System.Func<RecordData, bool> handler, System.Action finished)
    {
        SetData(options, false, RecordUIMode.SELECT_OWNED);
        SetSelectionHandler(handler, null);
        inheritanceFinished = finished;
        titleText.SafeInvoke(label => label.text = "잊혀진 유산 · 인계받을 레코드 선택");
        rerollHint.SafeInvoke(hint => hint.SetActive(true));
        draftHint.SafeInvoke(label => label.text = "이번 탐사에 가져갈 보관 레코드를 하나 고르세요.   [Esc] 건너뛰기");
        skillBackButton.SafeInvoke(button => button.gameObject.SetActive(true));
    }

    /// <summary>선택한 후보를 이번 탐사에서 제외합니다.</summary>
    private void BanSelectedRecord()
    {
        var selected = selectCard.SafeInvoke(card => card.myData);
        if (selected == null)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast("제외할 레코드를 먼저 선택하세요."));
            return;
        }
        if (rm == null || rm.TryBanOption(selected) == false)
        {
            return;
        }

        UIManager.Instance.SafeInvoke(ui => ui.ShowToast(
            $"{ExploreBuildViewData.Localize(selected.recordName)}은(는) 이번 탐사에 등장하지 않습니다."));
        SetData(rm.CurrentOptions, cachedRerollFlag, currentMode);
        keyboardCardIndex = Mathf.Clamp(keyboardCardIndex, 0, Mathf.Max(0, cards.Count - 1));
    }

    /// <summary>남은 횟수가 있는 레코드 추첨에서만 제외 버튼을 표시합니다.</summary>
    private void DrawBanButton(List<RecordData> options)
    {
        bool visible = currentMode == RecordUIMode.DRAFT && rm != null && rm.CanBanFrom(options);
        banButton.SafeInvoke(button => button.gameObject.SetActive(visible));
        if (visible)
        {
            banText.SafeInvoke(label => label.text = $"[B] 거부 · {rm.RemainingBanCount}");
        }
    }

    /// <summary>스킬명과 설명, 아이콘을 기존 레코드 카드에 표시합니다.</summary>
    private void DrawSkillDraft()
    {
        skillOptions = skillDraft.Options();
        var pending = skillOptions.Find(skill => skill.id == skillDraft.pendingSkillId);
        bool placing = pending != null;
        if (placing == false)
        {
            skillDraft.pendingSkillId = 0;
        }

        var slots = SkillManager.Instance.GetActiveSkillList(skillDraft.characterId);
        int count = placing ? slots.Count : skillOptions.Count;
        selectCard = null;
        keyboardCardIndex = 0;
        if (placing && skillDraft.starting == false)
        {
            keyboardCardIndex = Mathf.Max(0, slots.FindIndex(slot => slot == null));
        }

        cachedRerollFlag = placing == false;
        skillBackButton.SafeInvoke(button => button.gameObject.SetActive(placing || draftCancelled != null));
        titleText.SafeInvoke(label => label.text = placing ? "배치할 스킬 슬롯 선택" :
            skillDraft.starting ? "시작 스킬 선택" : "매직 스크롤 · 스킬 선택");
        rerollHint.SafeInvoke(hint => hint.SetActive(true));
        draftHint.SafeInvoke(label => label.text = placing
            ? $"{ExploreBuildViewData.Localize(pending.skillName)}   [1~4 / 방향키] 슬롯 이동   [X / Space] 배치   [Esc] 이전"
            : "[방향키] 스킬 이동   [X / Space] 선택   [R] 리롤");
        rerollButton.gameObject.SetActive(cachedRerollFlag);
        rerollButton.interactable = skillDraft.remaining > 0;
        rerollText.gameObject.SetActive(cachedRerollFlag);
        rerollText.text = skillDraft.remaining.ToString();
        cards.Clear();
        InitReplaceContentObject(count);
        SetContentChildObjectsCallback<RecordCard>(card =>
        {
            int index = cards.Count;
            if (index >= count)
            {
                card.gameObject.SetActive(false);
                return;
            }

            BuildEntryViewData entry;
            if (placing)
            {
                entry = SlotEntry(index, skillDraft.starting ? null : slots[index]);
            }
            else
            {
                var skill = skillOptions[index];
                entry = new BuildEntryViewData(skill.skillName, skill.skillDescription,
                    skill.skillImage, "액티브 스킬", keywords: skill.keywords);
            }

            cards.Add(card);
            card.SetupBuildEntry(entry, () => Card_Clicked(card));
            card.ShowCard();
        });
        ShowPopUp();
    }

    /// <summary>비어 있는 칸도 실제 슬롯 번호에 맞춰 표시합니다.</summary>
    private BuildEntryViewData SlotEntry(int index, SkillRuntimeData data)
    {
        string slot = $"{index + 1}번 슬롯";
        if (data == null || data.template == null)
        {
            return new BuildEntryViewData("빈 슬롯", "선택한 스킬을 이 슬롯에 배치합니다.", emptySlotIcon, slot);
        }

        return new BuildEntryViewData(data.GetSkillName(), "이 슬롯의 기존 스킬을 교체합니다.",
            data.template.skillImage, slot, data.currentLevel, keywords: data.template.keywords);
    }

    /// <summary>스킬과 슬롯 모두 카드 커서를 사용하며 한 번의 입력으로 한 단계만 진행합니다.</summary>
    private void HandleSkillKeyboard(UIKeyboardInput input)
    {
        if (cards.Count == 0)
        {
            return;
        }
        if (cachedRerollFlag && input.Keyboard.rKey.wasPressedThisFrame)
        {
            Reroll();
            return;
        }

        if (input.Number > 0 && input.Number <= cards.Count)
        {
            keyboardCardIndex = input.Number - 1;
        }
        else if (input.Direction.y != 0)
        {
            keyboardCardIndex = UIKeyboardNavigation.MoveGrid(cards, keyboardCardIndex, input.Direction);
            if (keyboardCardIndex < 0)
            {
                return;
            }
        }
        else if (input.Direction.x != 0)
        {
            var next = UIKeyboardNavigation.MoveSpatial(cards, cards[keyboardCardIndex], input.Direction);
            if (next != null)
            {
                keyboardCardIndex = cards.IndexOf(next);
            }
        }

        var card = cards[keyboardCardIndex];
        UIManager.Instance.ShowKeyboardCursor(card, UIKeyboardCursorStyle.Record);
        if (input.Confirm)
        {
            if (selectCard != card)
            {
                Card_Clicked(card);
            }
            OnCompleteSelectRecord();
        }
    }

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        if (skillDraft != null || upgradeSkills != null)
        {
            HandleSkillKeyboard(input);
            return;
        }

        keyboardCardIndex = UIKeyboardNavigation.MoveGrid(cards, keyboardCardIndex, input.Direction);
        if (keyboardCardIndex < 0)
        {
            if (input.Confirm && currentMode == RecordUIMode.VIEW)
            {
                UIKeyboardNavigation.Press(completeButton);
            }
            return;
        }

        if (cachedRerollFlag && input.Keyboard.rKey.wasPressedThisFrame)
        {
            Reroll();
            return;
        }

        var card = cards[keyboardCardIndex];
        UIManager.Instance.ShowKeyboardCursor(card, UIKeyboardCursorStyle.Record);
        if (banButton != null && banButton.gameObject.activeSelf && input.Keyboard.bKey.wasPressedThisFrame)
        {
            if (selectCard != card)
            {
                UIKeyboardNavigation.Press(card.KeyboardSelectButton);
            }
            UIKeyboardNavigation.Press(banButton);
            return;
        }
        if (cachedRerollFlag && input.Keyboard.tKey.wasPressedThisFrame)
        {
            card.ToggleRerollLock();
            return;
        }
        if (input.Confirm)
        {
            if (currentMode != RecordUIMode.VIEW && selectCard != card)
            {
                UIKeyboardNavigation.Press(card.KeyboardSelectButton);
            }
            UIKeyboardNavigation.Press(completeButton);
        }
    }

    /// <summary>침식 보상은 보유 레코드 처분이나 일반 드래프트와 분리해 한 장을 지급합니다.</summary>
    public void SetErosionRecords(List<RecordData> options, System.Func<RecordData, bool> receive)
    {
        SetData(options, false, RecordUIMode.DRAFT);
        erosionSelection = true;
        SetSelectionHandler(receive, null);
        banButton.SafeInvoke(button => button.gameObject.SetActive(false));
        titleText.SafeInvoke(label => label.text = UIRecordSkillUpPopUp.Text("ui_erosion_record", "괴이 침식 · 레코드 획득"));
    }

    public void SetData(List<RecordData> options, bool canReroll, RecordUIMode mode = RecordUIMode.DRAFT)
    {
        selectionHandler = null;
        selectionCompleted = null;
        upgradeSkills = null;
        inheritanceFinished = null;
        selectCard = null;
        cachedRerollFlag = canReroll;
        currentMode = mode;
        cards.Clear();

        if (AppManager.Instance != null)
        {
            rm = AppManager.Instance.GetRecordManager();
        }
        rm.SafeInvoke(manager => manager.SelectedRecords.Clear());

        // 전달받은 데이터 수만큼 카드 배치
        InitReplaceContentObject(options.Count);

        int index = 0;
        SetContentChildObjectsCallback<RecordCard>(card =>
        {
            if (index >= options.Count)
            {
                card.gameObject.SetActive(false);
                return;
            }
            cards.Add(card);

            int currentIndex = index;
            var currentData = options[currentIndex];

            card.Setup(currentData,
                onClickAction: () =>
                {
                    OnCardClicked(currentData);
                    Card_Clicked(card);
                },
                onlockAction: () => OnLockRecord(currentData),
                canReroll);

            card.Refresh(false);
            card.ShowCard();
            index++;

        });

        // 리롤 UI 활성화/비활성화 처리
        if (rerollButton != null)
        {
            rerollButton.gameObject.SetActive(canReroll);
        }

        if (rerollText != null)
        {
            rerollText.gameObject.SetActive(canReroll);
        }

        // 리롤 유지 안내는 리롤이 가능한 화면에서만 보여준다.
        if (rerollHint != null)
        {
            rerollHint.SetActive(canReroll);
        }

        if (canReroll)
        {
            DrawRerollText();
        }

        DrawBanButton(options);

        ShowPopUp();
    }

    /// <summary>이벤트 전용 선택은 기존 카드 UI를 사용하고 확인 시에만 처리합니다.</summary>
    public void SetSelectionHandler(System.Func<RecordData, bool> handler, System.Action<RecordData> completed)
    {
        selectionHandler = handler;
        selectionCompleted = completed;
    }

    private void Card_Clicked(RecordCard card)
    {
        if (card == null)
        {
            return;
        }
        keyboardCardIndex = cards.IndexOf(card);

        // 이전에 선택한 카드랑 같으면 선택 해제
        if (selectCard != null && selectCard.Equals(card))
        {
            selectCard.Refresh(false);
            selectCard = null;

            foreach (var c in cards)
            {
                c.Refresh(false);
            }
        }
        // 이전에 선택한 카드랑 다르거나 선택한게 없고 들어온 정보가 있다면 해당 카드 선택
        else if (selectCard == null || selectCard.Equals(card) == false)
        {
            selectCard = card;
            card.Refresh(true);

            foreach (var c in cards)
            {
                if (c != selectCard)
                {
                    c.Refresh(false);
                }
            }
        }

        // 팝업 다시 그림
        DrawPopUp();
    }

    private void OnCardClicked(RecordData selectedData)
    {
        if (rm == null || currentMode == RecordUIMode.VIEW)
        {
            return;
        }

        rm.SelectedRecord(selectedData);
    }

    private void OnCompleteSelectRecord()
    {
        if (upgradeSkills != null)
        {
            int index = cards.IndexOf(selectCard);
            if (index < 0 || index >= upgradeSkills.Count)
            {
                return;
            }

            var skill = upgradeSkills[index];
            if (upgradeHandler == null || upgradeHandler(skill) == false)
            {
                return;
            }

            var completed = upgradeCompleted;
            base.CloseUI();
            completed?.Invoke(skill);
            return;
        }

        if (skillDraft != null)
        {
            int index = cards.IndexOf(selectCard);
            if (index < 0)
            {
                return;
            }

            if (skillDraft.pendingSkillId == 0)
            {
                if (index < skillOptions.Count && skillOptions[index] != null && skillDraft.Choose(skillOptions[index].id))
                {
                    saveDraft?.Invoke();
                    DrawSkillDraft();
                }
                return;
            }

            if (skillDraft.Place(index) == false)
            {
                DrawSkillDraft();
                return;
            }

            var completed = draftCompleted;
            base.CloseUI();
            completed?.Invoke();
            return;
        }

        if (selectionHandler != null)
        {
            RecordData selected = selectCard.SafeInvoke(card => card.myData);
            if (selected == null || selectionHandler(selected) == false)
            {
                return;
            }

            var completed = selectionCompleted;
            selectionHandler = null;
            selectionCompleted = null;
            rm.SafeInvoke(manager => manager.SelectedRecords.Clear());
            CloseUI();
            completed?.Invoke(selected);
            return;
        }

        if (rm == null)
        {
            return;
        }

        bool? result = false;

        if (currentMode == RecordUIMode.DRAFT)
        {
            result = rm.OnCompleteSelctRecords();
        }
        else if (currentMode == RecordUIMode.SELECT_OWNED)
        {
            result = rm.OnCompleteArchiveRecord();
        }
        else if (currentMode == RecordUIMode.SELECT_SAVED)
        {
            result = rm.OnCompleteInheritReward();
        }
        else if (currentMode == RecordUIMode.DELETE)
        {
            result = rm.OnCompleteCostDiscard();
        }
        else if (currentMode == RecordUIMode.VIEW)
        {
            result = true;
        }

        if (result.HasValue && result.Value == true)
        {
            CloseUI();

            // 💡 2. 창이 닫힌 '이후'에 이벤트를 발생시켜, 새로운 보상창(DRAFT 모드)이 열리도록 합니다!
            if (currentMode == RecordUIMode.DELETE)
            {
                rm.TriggerCostPaidEvent();
            }
        }
        else
        {
            //TODO : 레코드를 선택하라는 알림 띄우기
        }
    }

    private void OnLockRecord(RecordData recordData)
    {
        recordData.isLocked = (recordData.isLocked == false);
    }

    private void DrawRerollText()
    {
        if (rerollText == null)
        {
            return;
        }

        rerollText.text = rm.RerollCount.ToString();
    }

    public void Reroll()
    {
        if (skillDraft != null)
        {
            if (skillDraft.Reroll())
            {
                saveDraft?.Invoke();
                DrawSkillDraft();
            }
            else
            {
                UIManager.Instance.SafeInvoke(ui => ui.ShowToast("리롤할 수 없습니다."));
            }
            return;
        }

        if (rm == null || cachedRerollFlag == false)
        {
            return;
        }

        if (rm.RerollCount <= 0)
        {
            // 알림 메세지 UI 호출
            UIManager.Instance.SafeInvoke(v => v.ShowToast(
                $"리롤 횟수가 부족합니다!!"));
            return;
        }

        List<RecordData> replacedRecords = rm.RerollAllCurrentRecords();
        if (replacedRecords == null)
        {
            return;
        }

        selectCard = null;
        SetData(replacedRecords, cachedRerollFlag, currentMode);
        RefreshUI();
    }

    protected override void DrawPopUp()
    {
        // 선택한 카드가 없으면 결정 버튼 비활성화
        if (currentMode != RecordUIMode.VIEW && selectCard == null)
        {
            completeButton.interactable = false;
        }
        else
        {
            completeButton.interactable = true;
        }
    }
}
