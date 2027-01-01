using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class UIPopupEventScreen : UIPopUp
{
    [Header("UI References")]
    [SerializeField] private Image illustrationImage;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI descriptionText;

    [Header("Event Data Assets")]
    [SerializeField] private SO_EventImagePalette eventImagePalette;

    [Header("Choice Area")]
    [SerializeField] private Transform choiceContainer;
    [SerializeField] private UIEventChoiceButton choicePrefab;
    [SerializeField] private CanvasGroup choiceContainerGroup;

    [Header("Typewriter Settings")]
    [SerializeField] private float typingSpeed = 0.05f;

    private EventInfo currentEvent;
    private CancellationTokenSource typingCts;
    private bool isTyping = false;

    private RecordManager recordManager;
    private EventChoice pendingChoice;

    // 연타(더블 클릭)를 막기 위한 방어 변수들
    private bool isProcessingChoice = false;
    private bool isClosing = false;
    private bool isStageCleared = false;

    private EventExecutionResult currentResult;
    private readonly List<Button> keyboardChoices = new();
    private int keyboardChoiceIndex;

    public override bool UsesKeyboardNavigation => true;

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        if (isClosing)
        {
            return;
        }
        if (isTyping)
        {
            if (input.Confirm)
            {
                SkipTyping();
            }
            return;
        }
        if (choiceContainer.gameObject.activeInHierarchy == false)
        {
            return;
        }

        keyboardChoiceIndex = UIKeyboardNavigation.MoveLinear(keyboardChoices, keyboardChoiceIndex, -input.Direction.y);
        if (keyboardChoiceIndex >= 0)
        {
            UIManager.Instance.ShowKeyboardCursor(keyboardChoices[keyboardChoiceIndex], UIKeyboardCursorStyle.Skill);
        }

        if (input.Number > 0)
        {
            if (input.Number <= keyboardChoices.Count)
            {
                UIKeyboardNavigation.Press(keyboardChoices[input.Number - 1]);
            }
        }
        else if (input.Confirm && keyboardChoiceIndex >= 0)
        {
            UIKeyboardNavigation.Press(keyboardChoices[keyboardChoiceIndex]);
        }
    }

    public void SetData(EventInfo eventInfo)
    {
        currentEvent = eventInfo;
        currentResult = null;
        isProcessingChoice = false; // 팝업이 열릴 때 초기화
        isClosing = false;

        isStageCleared = false;

        if (AppManager.Instance != null)
        {
            recordManager = AppManager.Instance.GetRecordManager();
        }

        ShowPopUp();
    }

    private void Update()
    {
        if (isTyping && Input.GetMouseButtonDown(0))
        {
            SkipTyping();
        }
    }

    private async UniTaskVoid DrawPopUpAsync()
    {
        if (eventImagePalette != null && string.IsNullOrEmpty(currentEvent.imageKey) == false)
        {
            Sprite evSprite = eventImagePalette.GetImage(currentEvent.imageKey);
            if (evSprite != null)
            {
                illustrationImage.sprite = evSprite;
                illustrationImage.gameObject.SetActive(true);
            }
            else
            {
                illustrationImage.gameObject.SetActive(false);
            }
        }
        else
        {
            illustrationImage.gameObject.SetActive(false);
        }

        titleText.text = LocalizationManager.Instance.GetText(currentEvent.nameKey);
        string descText = LocalizationManager.Instance.GetText(currentEvent.descriptionKey);

        ResetChoices();
        PrepareChoices();

        await PresentChoicesAsync(descText);
    }

    private void ResetChoices()
    {
        choiceContainerGroup.alpha = 0f;
        choiceContainer.gameObject.SetActive(false);
        keyboardChoices.Clear();
        keyboardChoiceIndex = 0;

        foreach (Transform child in choiceContainer)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
    }

    private void PrepareChoices()
    {
        foreach (EventChoice choice in currentEvent.eventChoices)
        {
            if (choice.ChoiceIsActive == false)
            {
                continue;
            }

            AddChoice(choice, OnChoiceSelected);
        }
    }

    private void AddChoice(EventChoice choice, Action<EventChoice> onSelected)
    {
        var view = Instantiate(choicePrefab, choiceContainer);
        int index = keyboardChoices.Count;
        keyboardChoices.Add(view.ChoiceButton);
        view.Setup(choice, selected =>
        {
            keyboardChoiceIndex = index;
            onSelected(selected);
        }, index + 1);
    }

    private async UniTask PresentChoicesAsync(string text)
    {
        CancelTypingTask();
        var source = new CancellationTokenSource();
        typingCts = source;
        var token = source.Token;
        await TypewriterAsync(text, token);

        if (typingCts == source && isActiveAndEnabled)
        {
            ShowChoicesWithAnimation(token).Forget();
        }
    }

    private async UniTaskVoid ShowChoicesWithAnimation(CancellationToken token)
    {
        choiceContainer.gameObject.SetActive(true);

        float duration = 0.3f;
        float elapsed = 0f;
        choiceContainer.localScale = Vector3.one * 0.9f;

        try
        {
            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float t = elapsed / duration;

                choiceContainerGroup.alpha = Mathf.Lerp(0, 1, t);
                choiceContainer.localScale = Vector3.Lerp(Vector3.one * 0.9f, Vector3.one, t);

                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: token);
            }

            choiceContainerGroup.alpha = 1f;
            choiceContainer.localScale = Vector3.one;
        }
        catch (OperationCanceledException)
        {
            choiceContainerGroup.alpha = 1f;
            choiceContainer.localScale = Vector3.one;
        }
    }

    private async UniTask TypewriterAsync(string fullText, CancellationToken token)
    {
        isTyping = true;
        descriptionText.text = fullText;
        descriptionText.maxVisibleCharacters = 0;
        descriptionText.ForceMeshUpdate();

        int totalCharacters = descriptionText.textInfo.characterCount;

        try
        {
            for (int i = 0; i <= totalCharacters; i++)
            {
                descriptionText.maxVisibleCharacters = i;
                await UniTask.Delay(TimeSpan.FromSeconds(typingSpeed), cancellationToken: token);
            }
        }
        catch (OperationCanceledException)
        {
            descriptionText.maxVisibleCharacters = totalCharacters;
        }
        finally
        {
            isTyping = false;
        }
    }

    public void SkipTyping()
    {
        if (isTyping && typingCts != null)
        {
            typingCts.Cancel();
        }
    }

    private void CancelTypingTask()
    {
        var source = typingCts;
        typingCts = null;
        if (source != null)
        {
            source.Cancel();
            source.Dispose();
        }
    }

    private void OnChoiceSelected(EventChoice choice)
    {
        if (isProcessingChoice || isClosing)
        {
            return;
        }

        if (choice.ActionType == EventActionType.ARCHIVE_SAVE ||
            choice.ActionType == EventActionType.ARCHIVE_LOAD ||
            choice.ActionParam == EventActionParam.OWNED_PASSIVE)
        {
            OpenEventRecordSelection(choice);
            return;
        }

        if (choice.ActionType == EventActionType.RECORD_SKILL_UP && choice.ActionParam == EventActionParam.EQUIPPED_SKILL)
        {
            OpenEventSkillUpgrade(choice);
            return;
        }

        currentResult =
                    EventChoiceExecutor.Execute(choice);

        if (currentResult == null)
        {
            return;
        }

        isProcessingChoice = true;
        ProcessRewardAndResult(currentResult);
    }

    /// <summary>성공 판정을 먼저 한 뒤 강화할 장착 스킬을 고르게 합니다.</summary>
    private void OpenEventSkillUpgrade(EventChoice choice)
    {
        currentResult = EventChoiceExecutor.Execute(choice);
        if (currentResult == null)
        {
            return;
        }

        isProcessingChoice = true;
        if (currentResult.IsSuccess == false)
        {
            ProcessRewardAndResult(currentResult);
            return;
        }

        var explore = AppManager.Instance.GetExploreManager();
        var popup = UIManager.Instance.SafeInvoke(ui => ui.OpenUI<RecordUI>(true));
        if (popup == null)
        {
            ProcessRewardAndResult(currentResult, true);
            return;
        }

        string title = UIRecordSkillUpPopUp.Text("ui_skill_growth_event", "마법 시험 합격 · 스킬 강화");
        popup.SetSkillUpgrade(explore.GetUpgradeableRunSkills(), title, skill =>
        {
            if (explore.TryLevelUpRunSkill(skill) == false)
            {
                return false;
            }

            AppManager.Instance.SaveIfDirty();
            return true;
        }, skill =>
        {
            string format = UIRecordSkillUpPopUp.Text("ui_event_record_upgraded", "{0} 강화 완료 · Lv.{1}");
            string detail = string.Format(format, ExploreBuildViewData.Localize(skill.GetSkillName()), skill.currentLevel);
            ProcessRewardAndResult(currentResult, true, detail);
        });
    }

    /// <summary>보관·인계·패시브 강화는 대상 선택을 확정한 뒤 비용과 결과를 처리합니다.</summary>
    private void OpenEventRecordSelection(EventChoice choice)
    {
        if (recordManager == null || EventCostChecker.CanAfford(choice) == false)
        {
            return;
        }

        List<RecordData> options = choice.ActionType == EventActionType.ARCHIVE_SAVE
            ? recordManager.GetArchivableRecords()
            : choice.ActionType == EventActionType.ARCHIVE_LOAD
                ? recordManager.GetInheritableRecords()
                : recordManager.GetUpgradeablePassiveRecords();
        if (options.Count == 0)
        {
            return;
        }

        var popup = UIManager.Instance.SafeInvoke(ui => ui.OpenUI<RecordUI>(true));
        if (popup == null)
        {
            return;
        }

        isProcessingChoice = true;
        popup.SetData(options, false, RecordUIMode.SELECT_OWNED);
        Action onClosed = null;
        onClosed = () =>
        {
            popup.SafeInvoke(ui => ui.UIClosed -= onClosed);
            if (currentResult == null)
            {
                isProcessingChoice = false;
            }
        };
        popup.UIClosed += onClosed;
        popup.SetSelectionHandler(selected =>
        {
            if (EventCostChecker.CanAfford(choice) == false)
            {
                return false;
            }

            bool applied;
            if (choice.ActionType == EventActionType.ARCHIVE_SAVE)
            {
                applied = recordManager.TryArchiveRecord(selected);
            }
            else if (choice.ActionType == EventActionType.ARCHIVE_LOAD)
            {
                applied = recordManager.TryInheritRecord(selected);
            }
            else
            {
                applied = selected.type == RecordType.PASSIVE && recordManager.TryUpgradeEventRecord(selected);
            }
            if (applied == false)
            {
                return false;
            }

            EventCostProcessor.PayCost(choice, null);
            AppManager.Instance.SafeInvoke(app => app.SaveIfDirty());
            currentResult = new EventExecutionResult
            {
                IsSuccess = true,
                Choice = choice,
                NeedCombat = false
            };
            return true;
        }, selected =>
        {
            string detail = choice.ActionParam == EventActionParam.OWNED_PASSIVE
                ? UpgradeResultText(selected) : null;
            ProcessRewardAndResult(currentResult, true, detail);
        });
    }

    /// <summary>강화 결과에 실제 대상 이름과 강화 후 레벨을 표시합니다.</summary>
    private static string UpgradeResultText(RecordData record)
    {
        int level = Mathf.Max(1, record.ownedLevels);
        var records = AppManager.Instance.SafeInvoke(app => app.GetRecordManager());
        if (records != null)
        {
            // 최대 레벨에서는 강화 가능 여부가 false여도 현재 레벨은 반환됩니다.
            records.TryGetUpgradeLevel(record, out int currentLevel, out _);
            level = Mathf.Max(level, currentLevel);
        }
        string name = LocalizationManager.Instance.SafeInvoke(localization => localization.GetText(record.recordName), record.recordName);
        string format = UIRecordSkillUpPopUp.Text("ui_event_record_upgraded", "{0} 강화 완료 · Lv.{1}");
        return string.Format(format, name, level);
    }

    private void ResumePendingChoice()
    {
        if (recordManager != null)
        {
            recordManager.OnCostPaidSuccess -= ResumePendingChoice;
        }

        if (pendingChoice != null)
        {
            isProcessingChoice = true; // 💡 여기서도 락을 걸어줍니다.
            ProcessRewardAndResult(currentResult);
            pendingChoice = null;
        }
    }

    private void ProcessRewardAndResult(
        EventExecutionResult result, bool actionAlreadyHandled = false, string detail = null)
    {
        string resultKey =
            result.IsSuccess
            ? result.Choice.ResultTextKey
            : result.Choice.FailTextKey;

        string resultText =
            LocalizationManager.Instance.GetText(resultKey);

        if (result.NeedCombat == false)
        {
            if (result.IsSuccess)
            {
                if (actionAlreadyHandled == false)
                {
                    EventActionProcessor.Execute(result.Choice, record => detail = UpgradeResultText(record));
                }
                EventRewardProcessor.GiveReward(result.Choice);
            }
            else
            {
                EventRewardProcessor.GiveFailPenalty(result.Choice);
            }
        }
        else if (result.Choice.ActionParam == EventActionParam.STAGE_REWARD_FIRST)
        {
            // 보상을 먼저 지급하고, 팝업을 닫을 때 전투로 진입합니다.
            EventRewardProcessor.GiveReward(result.Choice);
        }

        if (string.IsNullOrEmpty(detail) == false)
        {
            resultText += "\n\n" + detail;
        }
        ShowResultPhaseAsync(resultText, result.Choice.ResultButtonTextKey).Forget();
    }


    private void OpenTargetRarityRecord(string rarityParam)
    {
        if (recordManager == null)
        {
            return;
        }

        List<RecordData> records = new List<RecordData>();

        // 문자열 파라미터를 RecordRarity Enum으로 변환하여 해당 등급의 리스트를 요청합니다.
        if (Enum.TryParse(rarityParam, out RecordRarity targetRarity))
        {
            // 💡 RecordManager에 GetUnpossessedRecordDatas(RecordRarity) 같은 함수가
            // public으로 열려있다고 가정하고 사용합니다.
            // 만약 없다면, switch문으로 GetRareRecordDatas() 등을 직접 연결하셔도 됩니다.

            switch (targetRarity)
            {
                case RecordRarity.NORMAL:
                    records = recordManager.GetNormalRecordDatas();
                    break;
                case RecordRarity.RARE:
                    records = recordManager.GetRareRecordDatas();
                    break;
                case RecordRarity.UNIQUE:
                    records = recordManager.GetUniqueRecordDatas();
                    break;
                case RecordRarity.LEGENDARY:
                    records = recordManager.GetLengdaryRecordDatas();
                    break;
                case RecordRarity.MYTH:
                    records = recordManager.GetMythRecordDatas();
                    break;
            }
        }
        else
        {
            Debug.LogWarning($"[OpenTargetRarityRecord] 알 수 없는 레코드 등급 파라미터입니다: {rarityParam}");
            return;
        }

        if (records == null || records.Count == 0)
        {
            Debug.LogWarning($"[{rarityParam}] 등급의 레코드가 없거나 모두 소진되었습니다.");
            records = new List<RecordData>
            {
                recordManager.GetEmptyRecord()
            };
        }

        // 특정 등급의 레코드 창을 띄울 때 몇 개를 띄울지는 기획에 따라 조절하세요 (현재는 리스트 전체를 넘김)
        UIManager.Instance.OpenRecordSelectPopUp(records, false, RecordUIMode.DRAFT);
    }

    private async UniTaskVoid ShowResultPhaseAsync(string resultText,
          string buttonTextKey = "ui_btn_leave")
    {
        ResetChoices();
        EventChoice closeChoice = new EventChoice()
        {
            TextKey = buttonTextKey,
            CostType = EventCostType.NONE
        };
        AddChoice(closeChoice, _ => ClosePopup());
        await PresentChoicesAsync(resultText);
    }

    private void ClosePopup()
    {
        // "닫기(떠난다)" 버튼 연타 방어
        if (isClosing)
        {
            return;
        }

        if (isTyping)
        {
            SkipTyping();
            return;
        }

        isClosing = true; // 이후 로직 진입 잠금
        CancelTypingTask();
        // OnDisable에서 동일 노드를 다시 완료하지 않도록 먼저 완료 책임을 가져옵니다.
        isStageCleared = true;
        UIManager.Instance.CloseSpecificUI(this);
        // 💡 팝업이 완전히 닫힐 때, 보류해둔 전투가 있다면 ExploreManager에게 지시합니다!
        var exploreManager = AppManager.Instance.GetExploreManager();
        if (exploreManager != null)
        {
            if (currentResult != null &&
                currentResult.NeedCombat)
            {
                EventActionProcessor.Execute(currentResult.Choice);
            }
            else
            {
                exploreManager.ClearStage(true);
            }
        }

    }

    protected override void OnDisable()
    {
        CancelTypingTask();

        if (isStageCleared == false && currentResult?.NeedCombat != true && AppManager.Instance != null)
        {
            isStageCleared = true; // 중복 실행 방지

            var exploreManager = AppManager.Instance.GetExploreManager();
            if (exploreManager != null)
            {
                // 여기서 안전하게 스테이지를 클리어하고 맵 노드를 갱신합니다.
                exploreManager.ClearStage(true);
            }
        }

        base.OnDisable();
    }

    protected override void DrawPopUp()
    {
        DrawPopUpAsync().Forget();
    }

    private void OpenArchiveRecordUI()
    {
        if (recordManager == null)
        {
            return;
        }

        List<RecordData> myRecords = recordManager.GetPossesRecord();

        if (myRecords != null && myRecords.Count > 0)
        {
            UIManager.Instance.OpenRecordSelectPopUp(myRecords, false, RecordUIMode.SELECT_OWNED);
        }
        else
        {
            Debug.LogWarning("보관할(가진) 레코드가 하나도 없습니다!");
            // ❌ [치명적 버그 수정] 여기서 ClearStage(true)를 지웠습니다!
            // 유저는 어차피 결과 화면의 "떠난다" 버튼을 눌러야 하므로, 클리어 처리는 ClosePopup()이 담당하게 둡니다.
        }
    }

    private void OpenLastSavedRecordUI()
    {
        if (recordManager == null)
        {
            return;
        }

        List<RecordData> transferedDatas = recordManager.GetTransferedRecordIDs();

        if (transferedDatas != null && transferedDatas.Count > 0)
        {
            UIManager.Instance.OpenRecordSelectPopUp(transferedDatas, false, RecordUIMode.SELECT_SAVED);
        }
        else
        {
            Debug.LogWarning("보관할(가진) 레코드가 하나도 없습니다!");
            // ❌ [치명적 버그 수정] 여기서 ClearStage(true)를 지웠습니다!
        }
    }
}
