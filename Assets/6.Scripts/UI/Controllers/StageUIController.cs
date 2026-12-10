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
        ui.OnReturnedStageSelect += UpdateCurrencies;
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
            ui.OnReturnedStageSelect -= UpdateCurrencies;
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

            // 전투 등에서 돌아오면 현재 노드와 다음 갈림길이 함께 보이도록 스크롤합니다.
            uiMapReplacer.FocusNode(exploreManager.MapNodeID);


            string biomeName = exploreManager.BiomeName;
            Sprite bg = DataBaseManager.Instance.GetThemeBgSptByBiome(biomeName);

            ChangeBgSpt(bg);
        }

        // Set Node Event
        foreach (var node in uiMapNodes)
        {
            if (node is UIStageMapNode sm)
            {
                sm.OnClicked += (stageInfo) =>
                {
                    UIManager.Instance.OpenStageInfo(node.Node, stageInfo);
                };
            }
        }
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
