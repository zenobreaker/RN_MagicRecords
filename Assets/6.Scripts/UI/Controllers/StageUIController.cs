using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class StageUIController
    : UIController
{
    [Header("노드 배치자")]
    [SerializeField] private UIMapReplacer uiMapReplacer;

    [Header("UI 배경")]
    [SerializeField] private Image themeBg;


    private ExploreManager exploreManager;
    private readonly List<UIStageMapNode> keyboardNodes = new();
    private UIStageMapNode keyboardNode;
    private static readonly System.Predicate<UIStageMapNode> CanNavigateNode = IsKeyboardSelectable;



    protected override void OnEnable()
    {
        base.OnEnable();

        if (ManagerWaiter.TryGetManager(out UIManager ui))
        {
            Init(ui);
        }
        else
        {
            AppManager.Instance.OnAwaked += (() =>
            {
                if (bIsAwaked)
                {
                    return;
                }

                ManagerWaiter.WaitForManager<UIManager>(uiManager =>
                                {
                                    Init(uiManager);
                                });
                bIsAwaked = true;
            });
        }
    }

    private void Init(UIManager ui)
    {
        ui.StageNavigation = this;
        ui.OnReturnedStageSelect += UpdateCurrencies;
        ui.OnReturnedStageSelect += FocusAvailableNodes;
    }

    protected void Start()
    {
        exploreManager = AppManager.Instance.GetExploreManager();
        exploreManager.OnStageClear += RefreshMainUI;
        exploreManager.OnTutorialStepChanged += RefreshMainUI;


        //exploreManager.OnStageClear += RefreshMainUI;

        InitUIMapReplace();

        if (exploreManager.RunStatus == RunStatus.MidRun && exploreManager.CurrentState != ExploreState.ON_EXPLORE)
        {
            exploreManager.ChangeState(ExploreState.ON_EXPLORE);
        }
    }


    protected void OnDisable()
    {
        if (exploreManager != null)
        {
            exploreManager.OnStageClear -= RefreshMainUI;
            exploreManager.OnTutorialStepChanged -= RefreshMainUI;
        }

        if (ManagerWaiter.TryGetManager<UIManager>(out UIManager ui))
        {
            if (ui.StageNavigation == this)
            {
                ui.StageNavigation = null;
            }
            ui.OnReturnedStageSelect -= UpdateCurrencies;
            ui.OnReturnedStageSelect -= FocusAvailableNodes;
        }

        if (ManagerWaiter.TryGetManager(out CurrencyManager manager))
        {
            manager.OnUpdatedCurrency -= UpdateCurrencies;
        }
        //if (AppManager.Instance != null && AppManager.Instance.GetExploreManager() != null)
        //    AppManager.Instance.GetExploreManager().OnStageClear -= RefreshMainUI;
    }

    private void InitUIMapReplace()
    {
        if (uiMapReplacer == null || exploreManager == null)
        {
            return;
        }

        List<UIMapNode> uiMapNodes = new List<UIMapNode>();
        // Set Map Node
        {
            exploreManager.SafeInvoke(v => v.EnsureInitialized());

            uiMapReplacer.ReplaceUINode(exploreManager.StageReplacer);
            uiMapReplacer.GetUIMapNodes(ref uiMapNodes);
            uiMapReplacer.UpdateMapUIState(exploreManager, ref uiMapNodes);
            uiMapReplacer.FocusSelectableNodes();


            string biomeName = exploreManager.BiomeName;
            Sprite bg = DataBaseManager.Instance.GetThemeBgSptByBiome(biomeName);

            ChangeBgSpt(bg);
        }

        // Set Node Event
        keyboardNodes.Clear();
        keyboardNode = null;
        foreach (var node in uiMapNodes)
        {
            if (node is UIStageMapNode sm)
            {
                keyboardNodes.Add(sm);
                sm.OnClicked += (stageInfo) =>
                {
                    keyboardNode = sm;
                    UIManager.Instance.OpenStageInfo(node.Node, stageInfo);
                };
            }
        }
    }

    public void HandleKeyboard(UIKeyboardInput input, UIStageInfo stageInfo)
    {
        if (input.Keyboard != null && input.Keyboard.jKey.wasPressedThisFrame)
        {
            OnRecordInvenButton();
            return;
        }
        if (input.Keyboard != null && input.Keyboard.iKey.wasPressedThisFrame)
        {
            OnCharacterStatusButton();
            return;
        }

        var ui = UIManager.Instance;
        var current = keyboardNode;
        if (stageInfo != null && input.Direction == Vector2Int.zero)
        {
            ui.ShowKeyboardCursor(current, UIKeyboardCursorStyle.Stage);
            if (input.Confirm)
            {
                stageInfo.EnterStage();
            }
            return;
        }

        if (current == null || CanNavigateNode(current) == false)
        {
            current = keyboardNodes.Find(node => node != null && node.CurrentState == MapNodeState.Selectable);
        }
        var next = UIKeyboardNavigation.MoveSpatial(keyboardNodes, current, input.Direction, CanNavigateNode);
        if (next != keyboardNode)
        {
            keyboardNode = next;
            if (stageInfo != null)
            {
                ui.CloseSpecificUI(stageInfo);
                input = default;
            }
        }

        ui.ShowKeyboardCursor(keyboardNode, UIKeyboardCursorStyle.Stage);
        if (input.Confirm && keyboardNode != null && stageInfo == null)
        {
            keyboardNode.OnClick();
        }
    }

    private static bool IsKeyboardSelectable(UIStageMapNode node)
    {
        if (node.CurrentState == MapNodeState.Selectable || node.CurrentState == MapNodeState.Current)
        {
            return true;
        }
#if UNITY_EDITOR
        return AppManager.Instance.SafeInvoke(app => app.Cheat && app.CanEnableNode(node.Node));
#else
        return false;
#endif
    }

    private void RefreshMainUI()
    {
        // A shop can disable while the scene/run managers are already being destroyed.
        if (isActiveAndEnabled == false || exploreManager == null || uiMapReplacer == null)
        {
            return;
        }

        var nodes = new List<UIMapNode>();
        uiMapReplacer.UpdateMapUIState(exploreManager, ref nodes);

        //exploreManager.SafeInvoke(v => v.UpdateMapUIState(uiMapReplacer));


    }

    private void FocusAvailableNodes()
    {
        RefreshMainUI();
        uiMapReplacer.SafeInvoke(map => map.FocusSelectableNodes());
    }

    private void ChangeBgSpt(Sprite bgSpt)
    {
        if (bgSpt == null || themeBg == null)
        {
            return;
        }

        themeBg.sprite = bgSpt;
    }

    #region Button Events
    public void OnBackButton()
    {
        UIManager.Instance.SafeInvoke(ui => ui.OpenReturnToLobbyConfirmation());
    }

    public void OnRecordInvenButton()
    {
        UIManager.Instance.SafeInvoke(v => v.OpenRecordInvenPopUp());
    }

    public void OnCharacterStatusButton()
    {
        UIManager.Instance.SafeInvoke(v => v.OpenCharacterStatusPopUp());
    }
    #endregion
}
