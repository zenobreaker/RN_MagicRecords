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

    private RecordUIMode currentMode;
    private RecordCard selectCard;
    private RecordManager rm;
    private List<RecordCard> cards = new();
    private int keyboardCardIndex;

    public override bool UsesKeyboardNavigation =>
        currentMode == RecordUIMode.DRAFT || currentMode == RecordUIMode.VIEW;

    private bool cachedRerollFlag;
    private System.Func<RecordData, bool> selectionHandler;
    private System.Action<RecordData> selectionCompleted;

    /// <summary>튜토리얼의 첫 레코드는 선택을 완료한 후에만 닫을 수 있습니다.</summary>
    public override void CloseUI()
    {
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

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        keyboardCardIndex = UIKeyboardNavigation.MoveLinear(cards, keyboardCardIndex, input.Direction.x);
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

    public void SetData(List<RecordData> options, bool canReroll, RecordUIMode mode = RecordUIMode.DRAFT)
    {
        selectionHandler = null;
        selectionCompleted = null;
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
