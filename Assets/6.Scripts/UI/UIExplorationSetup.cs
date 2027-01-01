using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum ExplorationStep
{
    Character = 0,
    Skill = 1,
    MemoryDrone = 2,
    Final = MemoryDrone,
}


[System.Serializable]
public class ExplorationSetupData
{
    public int SelectedCharacterId = -1;
    public int SelectedClassId = -1;
    public ExploreSkillDraft startingDraft;
    public string SelectedMemoryDroneId = string.Empty;

    // ÀÌ¾îÇÏ±â ¸ğµåÀÎÁö ¿©ºÎ
    public bool IsContinue = false;


    public void Reset()
    {
        startingDraft = null;
        IsContinue = false;
        SelectedCharacterId = -1;
        SelectedClassId = -1;
        SelectedMemoryDroneId = string.Empty;
    }

    public bool HasCharacter
    {
        get
        {
            return SelectedCharacterId != -1;
        }
    }
    public bool HasClass
    {
        get
        {
            return SelectedClassId != -1;
        }
    }
}

public class UIExplorationSetup : UIPopUp
{
    [Header("UI Pages (Inspector¿¡¼­ ÇÒ´ç)")]
    [SerializeField] private GameObject characterPageObj;
    [SerializeField] private GameObject skillPageObj;
    [SerializeField] private GameObject memoryDronePageObj;
    [SerializeField] private LocalizeText stepTitle;

    [Header("Navigation Buttons")]
    [SerializeField] private Button nextButton;
    [SerializeField] private Button prevButton;
    [SerializeField] private Button startButton;

    private Dictionary<ExplorationStep, IExplorationSetupPage> pages = new();
    private Dictionary<ExplorationStep, GameObject> pageObjects = new();

    private ExplorationStep currentStep = ExplorationStep.Character;
    private ExplorationSetupData setupData = new();
    private ExploreManager cachedManager;

    protected override void Awake()
    {
        base.Awake();

        // ÆäÀÌÁö °´Ã¼ ¸ÅÇÎ
        pageObjects[ExplorationStep.Character] = characterPageObj;
        pageObjects[ExplorationStep.Skill] = skillPageObj;
        pageObjects[ExplorationStep.MemoryDrone] = memoryDronePageObj;

        // ÀÎÅÍÆäÀÌ½º Ä³½Ì
        foreach (var kvp in pageObjects)
        {
            if (kvp.Value != null)
            {
                pages[kvp.Key] = kvp.Value.GetComponent<IExplorationSetupPage>();
                if (kvp.Value.TryGetComponent<SelectBaseUI>(out var selectBase))
                {
                    selectBase.OnSelectionChanged -= RefreshNavigationButtons;
                    selectBase.OnSelectionChanged += RefreshNavigationButtons;
                }
            }
        }

        if (nextButton != null)
        {
            nextButton.onClick.AddListener(OnClickNext);
        }

        if (prevButton != null)
        {
            prevButton.onClick.AddListener(OnClickPrev);
        }

        if (startButton != null)
        {
            startButton.onClick.AddListener(OnClickStart);
        }

        cachedManager = AppManager.Instance.SafeInvoke(v => v.GetExploreManager());
    }

    protected override void OnEnable()
    {
        base.OnEnable();
        OpenSetupFlow();
    }

    public void OpenSetupFlow()
    {
        setupData = new ExplorationSetupData();
        ChangeStep(ExplorationStep.Character);
        ShowPopUp();
    }

    public void OpenForContinue(ExplorationSetupData savedData)
    {
        // Keep UI edits separate from the manager/save snapshot.
        setupData = new ExplorationSetupData
        {
            SelectedCharacterId = savedData?.SelectedCharacterId ?? -1,
            SelectedClassId = savedData?.SelectedClassId ?? -1,
            SelectedMemoryDroneId = savedData?.SelectedMemoryDroneId ?? string.Empty,
            startingDraft = savedData?.startingDraft?.Copy(),
            IsContinue = true
        };
        cachedManager = AppManager.Instance.SafeInvoke(v => v.GetExploreManager());
        cachedManager.SafeInvoke(v => v.Init(false));

        ExplorationStep resumeStep = DetermineResumeStep();

        ChangeStep(resumeStep);
        ShowPopUp();
    }

    private ExplorationStep DetermineResumeStep()
    {
        if (setupData.HasCharacter == false)
        {
            return ExplorationStep.Character;
        }

        if (setupData.HasClass == false)
        {
            return ExplorationStep.Character;
        }

        return HasStartingSkill() && string.IsNullOrEmpty(setupData.SelectedMemoryDroneId) == false
            ? ExplorationStep.MemoryDrone : ExplorationStep.Skill;
    }

    /// <summary>ì´ì „ ë²„ì „ì˜ ì¤€ë¹„ ì €ì¥ì´ë‚˜ ëˆ„ë½ëœ ìŠ¬ë¡¯ì€ ì‹œì‘ ìŠ¤í‚¬ ì„ íƒë¶€í„° ì§„í–‰í•©ë‹ˆë‹¤.</summary>
    private bool HasStartingSkill()
    {
        var draft = setupData.startingDraft;
        if (draft == null || draft.starting == false || draft.choices == null ||
            draft.characterId != setupData.SelectedCharacterId || draft.jobId != setupData.SelectedClassId)
        {
            return false;
        }

        var slots = SkillManager.Instance.SafeInvoke(manager => manager.GetActiveSkillList(draft.characterId));
        if (slots == null || draft.pendingSkillId != 0)
        {
            return false;
        }

        int slot = slots.FindIndex(skill => skill != null);
        return slot >= 0 && slots[slot].currentLevel > 0 && draft.choices.Contains(slots[slot].GetSkillID()) &&
            slots.FindIndex(slot + 1, skill => skill != null) < 0;
    }

    protected override void DrawPopUp()
    {

    }

    private void ChangeStep(ExplorationStep targetStep)
    {
        // 1. ¸ğµç ÆäÀÌÁö ²ô±â
        foreach (var obj in pageObjects.Values)
        {
            if (obj != null)
            {
                obj.SetActive(false);
            }
        }

        // 2. Å¸°Ù ÆäÀÌÁö ÄÑ°í µ¥ÀÌÅÍ ÁÖÀÔ
        currentStep = targetStep;
        stepTitle.SafeInvoke(title =>
        {
            title.gameObject.SetActive(currentStep != ExplorationStep.Skill);
            title.textKey = currentStep switch
            {
                ExplorationStep.Character => "ui_exploration_character_title",
                ExplorationStep.Skill => "ui_exploration_skill_title",
                _ => "ui_exploration_memory_drone_title"
            };
            title.ApplyLocalization();
        });
        if (targetStep == ExplorationStep.Skill)
        {
            OpenStartingDraft();
            return;
        }

        pageObjects[currentStep].SetActive(true);
        pages[currentStep].OnShowPage(setupData);

        RefreshNavigationButtons();
    }

    // ÇÏÀ§ ÆäÀÌÁö¿¡¼­ ¼±ÅÃÀÌ ¹Ù²ğ ¶§¸¶´Ù È£ÃâÇÏ¿© ¹öÆ° »óÅÂ °»½Å
    public void RefreshNavigationButtons()
    {
        if (currentStep == ExplorationStep.Skill)
        {
            nextButton.SafeInvoke(button => button.gameObject.SetActive(false));
            prevButton.SafeInvoke(button => button.gameObject.SetActive(false));
            startButton.SafeInvoke(button => button.gameObject.SetActive(false));
            return;
        }

        bool isReady = pages[currentStep].IsReadyToProceed();

        prevButton.SafeInvoke(v => v.gameObject.SetActive(currentStep != ExplorationStep.Character));

        if (currentStep == ExplorationStep.Final) // ¸¶Áö¸· ´Ü°è
        {

            if (nextButton != null)
            {
                nextButton.gameObject.SetActive(false);
            }

            if (startButton != null)
            {
                startButton.gameObject.SetActive(true);
                startButton.interactable = isReady;
            }
        }
        else // Áß°£ ´Ü°è
        {
            if (nextButton != null)
            {
                nextButton.gameObject.SetActive(true);
                nextButton.interactable = true;
            }

            if (startButton != null)
            {
                startButton.gameObject.SetActive(false);
            }
        }
    }

    /// <summary>ì‹œì‘ ìŠ¤í‚¬ ì¥ì°©ì„ í™•ì •í•œ ë’¤ ë“œë¡  ì„ íƒìœ¼ë¡œ ì´ë™í•©ë‹ˆë‹¤.</summary>
    private void ShowDroneSelection()
    {
        ChangeStep(ExplorationStep.MemoryDrone);
        cachedManager.SafeInvoke(manager => manager.SaveSetupProgress(setupData));
    }

    private void OnClickNext()
    {
        if (currentStep == ExplorationStep.Character)
        {
            string missingSelectionKey = (setupData.HasCharacter == false)
                ? "ui_exploration_select_character"
                : (setupData.HasClass == false) ? "ui_exploration_select_job" : null;
            if (missingSelectionKey != null)
            {
                UIManager.Instance.SafeInvoke(ui => ui.ShowToast(
                    LocalizationManager.Instance.SafeInvoke(localization => localization.GetText(missingSelectionKey))));
                return;
            }
        }

        if (currentStep == ExplorationStep.Character)
        {
            ChangeStep(ExplorationStep.Skill);
        }
    }

    /// <summary>ë’¤ë¡œ ì´ë™í•  ë•Œ ê°™ì€ ì§ì—…ê³¼ ìºë¦­í„°ì˜ ì¶”ì²¨ ê²°ê³¼ì™€ ë‚¨ì€ íšŸìˆ˜ë¥¼ ìœ ì§€í•©ë‹ˆë‹¤.</summary>
    private void OpenStartingDraft()
    {
        RefreshNavigationButtons();
        var draft = setupData.startingDraft;
        if (draft == null || draft.starting == false || draft.characterId != setupData.SelectedCharacterId ||
            draft.jobId != setupData.SelectedClassId || draft.choices == null || draft.Options().Count == 0)
        {
            draft = ExploreSkillDraft.Create(setupData, true);
            setupData.startingDraft = draft;
        }
        else
        {
            draft.RefreshStartingRerolls();
        }

        var popup = draft == null ? null : UIManager.Instance.SafeInvoke(ui => ui.OpenUI<RecordUI>(true));
        if (popup == null)
        {
            ChangeStep(ExplorationStep.Character);
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast("ì„ íƒ ê°€ëŠ¥í•œ ì‹œì‘ ìŠ¤í‚¬ì„ ë¶ˆëŸ¬ì˜¬ ìˆ˜ ì—†ìŠµë‹ˆë‹¤."));
            return;
        }

        setupData.SelectedMemoryDroneId = string.Empty;
        cachedManager = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        cachedManager.SafeInvoke(manager => manager.SaveSetupProgress(setupData));
        popup.SetSkillDraft(draft, () => cachedManager.SafeInvoke(manager => manager.SaveSetupProgress(setupData)),
            ShowDroneSelection, () => ChangeStep(ExplorationStep.Character));
    }

    private void OnClickPrev()
    {
        if (currentStep > ExplorationStep.Character)
        {
            ChangeStep(currentStep - 1);
        }
    }

    private void OnClickStart()
    {
        if (currentStep != ExplorationStep.Final || SceneLoadingController.IsLoading)
        {
            return;
        }

        if (HasStartingSkill() == false)
        {
            ChangeStep(ExplorationStep.Skill);
            return;
        }

        if (pages[currentStep].IsReadyToProceed() == false)
        {
            return;
        }

        cachedManager = cachedManager == null ? AppManager.Instance.SafeInvoke(v => v.GetExploreManager()) : cachedManager;
        if (cachedManager == null)
        {
            return;
        }

        if (cachedManager.FinallizeSetupAndGenerateMap(setupData) == false)
        {
            return;
        }

        CloseUI();

        SceneLoadingController.LoadScene("StageSelectScene");
    }

}