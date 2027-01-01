using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[System.Serializable]
public enum UIType
{
    NONE,
    INVENTORY,
    ENHANCEMENT,
    SHOP,
    INFOMATION,
    SKILL,
    STAGE_INTO,
    EXPLORE_MAIN,
    RECORD_SELECT,
    STAGE_RESULT,
    EXPLORE_RESULT,
}

public enum GameLocate
{
    TITLE,
    LOBBY,
    STAGE_SELCT,
    IN_GAME,
}

[DefaultExecutionOrder(-10)]
public class UIManager : Singleton<UIManager>
{
    private Dictionary<Type, UiBase> uiInstances = new Dictionary<Type, UiBase>();

    [SerializeField] private UIDatabase uiDB;
    [SerializeField] private GameObject pcUIGroup;
    [SerializeField] private GameObject mobileUIGroup;
    [SerializeField] private InputActionReference cancelAction;
    [SerializeField] private InputActionReference submitAction;

    public event Action OnJoinedLobby;                  // 로비
    //public event Action OnJoinedStage;                  // 스테이지 입장
    public event Action OnReturnedStageSelect;     // 스테이지 선택 씬

    // 💡 [수정] 팝업 큐를 삭제하고 오직 하나의 스택(openedUIs)으로 모든 UI와 팝업을 관리합니다.
    private Stack<UiBase> openedUIs = new Stack<UiBase>();
    private GameLocate currLocate;
    private int lastCancelFrame = -1;
    private GameObject currentUIGroup;
    private PlayerUIController gameplayHUD;

    [Header("Keyboard Navigation")]
    [SerializeField] private Image keyboardCursorPrefab;
    [SerializeField] private Sprite skillCursorSprite;
    [SerializeField] private Sprite stageCursorSprite;

    private Image keyboardCursor;
    private RectTransform cursorTarget;
    private Component keyboardCursorOwner;
    private UIKeyboardCursorStyle cursorStyle;
    internal StageUIController StageNavigation { get; set; }

    /// <summary>씬에 생성된 플레이어 HUD의 전투 요소만 전환합니다.</summary>
    public void SetGameplayHUDVisible(bool visible)
    {
        gameplayHUD.SafeInvoke(hud => hud.SetCombatHUDVisible(visible));
    }

    [Header("Toast Settings")]
    [SerializeField] private UIToast toastPrefab;
    [SerializeField] private int maxToastCount = 3; // 화면에 띄울 최대 토스트 개수

    private GameObject toastCanvasObj;
    private UIToast[] toastPool;
    private int currentToastIndex = 0;

    public bool IsLTitle()
    {
        return currLocate == GameLocate.TITLE;
    }
    public bool IsLobby()
    {
        return currLocate == GameLocate.LOBBY;
    }
    public bool IsInGame()
    {
        return currLocate == GameLocate.IN_GAME;
    }

    protected override void Awake()
    {
        base.Awake();

        if (Instance == this)
        {
            SceneManager.sceneLoaded += HandleSceneLoaded;

            InitToastPool();
        }
    }

    private void OnEnable()
    {
        Debug.Assert(cancelAction != null);
        cancelAction.action.performed += OnCancelPressed;
        cancelAction.action.Enable();

        Debug.Assert(submitAction != null);
        submitAction.action.performed += OnSubmitPressed;
        submitAction.action.Enable();
    }

    private void OnDisable()
    {
        Debug.Assert(cancelAction != null);
        cancelAction.action.performed -= OnCancelPressed;
        cancelAction.action.Disable();

        Debug.Assert(submitAction != null);
        submitAction.action.performed -= OnSubmitPressed;
        submitAction.action.Disable();

        keyboardCursor.SafeInvoke(cursor => cursor.gameObject.SetActive(false));
    }

    protected override void SyncDataFromSingleton()
    {
        base.SyncDataFromSingleton();
        SceneManager.sceneLoaded -= HandleSceneLoaded;

        uiInstances = Instance.uiInstances;
        uiDB = Instance.uiDB;
    }

    private void InitToastPool()
    {
        if (toastPrefab == null)
        {
            return;
        }

        toastPool = new UIToast[maxToastCount];

        // 💡 1. 토스트 전용 '최상단 캔버스'를 코드로 직접 생성합니다.
        toastCanvasObj = new GameObject("GlobalToastCanvas");

        // UIManager가 DontDestroyOnLoad라면, 토스트 캔버스도 씬 전환 시 파괴되지 않게 묶어줍니다.
        // (만약 UIManager의 자식으로 넣는다면 UIManager.transform을 부모로 설정해도 되지만,
        // 캔버스는 보통 Root에 두는 것이 렌더링에 안전합니다.)
        DontDestroyOnLoad(toastCanvasObj);

        // 💡 2. 캔버스 컴포넌트 세팅 (무조건 맨 위에 보이게 9999 설정!)
        Canvas canvas = toastCanvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 9999;

        // 해상도 대응을 위한 CanvasScaler 추가
        CanvasScaler scaler = toastCanvasObj.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080); // 프로젝트 해상도에 맞게 수정하세요

        // UI 터치/클릭을 막지 않도록 GraphicRaycaster는 굳이 추가하지 않거나,
        // 필요하다면 toastCanvasObj.AddComponent<GraphicRaycaster>(); 를 넣어줍니다.

        Transform toastParent = toastCanvasObj.transform;

        for (int i = 0; i < maxToastCount; i++)
        {
            toastPool[i] = Instantiate(toastPrefab, toastParent);
            toastPool[i].gameObject.SetActive(false);
        }
    }

    // 💡 어디서든 UIManager.Instance.ShowToast("돈이 부족합니다!"); 로 호출!
    public void ShowToast(string message)
    {
        if (toastPool == null || toastPool.Length == 0)
        {
            return;
        }

        if (toastCanvasObj == null)
        {
            InitToastPool();
        }

        // 현재 인덱스의 토스트를 꺼내서 메시지를 띄움
        UIToast toast = toastPool[currentToastIndex];
        toast.ShowMessage(message);

        // 💡 [핵심] 인덱스를 다음으로 넘깁니다. 끝에 도달하면 다시 0으로 돌아옵니다! (원형 큐)
        currentToastIndex = (currentToastIndex + 1) % maxToastCount;
    }

    // 💡ESC 처리 로직 통합: 스택 맨 위에 있는 것(팝업이든 UI든)을 하나씩 무조건 닫습니다.
    private void OnCancelPressed(InputAction.CallbackContext context)
    {
        HandleCancelInput();
    }

    private UiBase GetTopUI()
    {
        while (openedUIs.Count > 0 &&
            (openedUIs.Peek() == null || openedUIs.Peek().gameObject.activeSelf == false))
        {
            openedUIs.Pop();
        }
        return openedUIs.Count > 0 ? openedUIs.Peek() : null;
    }

    private bool CanNavigateStage(UiBase top)
    {
        return StageNavigation != null && StageNavigation.isActiveAndEnabled &&
            (top == null || top is UIStageInfo);
    }

    private void Update()
    {
        cursorTarget = null;
        var mouse = Mouse.current;
        if (mouse != null && (mouse.delta.ReadValue() != Vector2.zero || mouse.scroll.ReadValue() != Vector2.zero ||
            mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame))
        {
            keyboardCursorOwner = null;
        }
        var keyboard = Keyboard.current;
        bool cancelPressed = keyboard != null && keyboard.escapeKey.wasPressedThisFrame;
        if (cancelPressed && IsLobby())
        {
            HandleCancelInput();
        }

        if (keyboard != null && cancelPressed == false && lastCancelFrame != Time.frameCount &&
            TutorialSequence.CapturesInput == false &&
            CheatConsoleUI.CapturesInput == false && SceneLoadingController.IsLoading == false)
        {
            var top = GetTopUI();
            bool navigateStage = CanNavigateStage(top);
            bool navigatePopup = top.SafeInvoke(popup => popup.UsesKeyboardNavigation);
            if (navigateStage || navigatePopup)
            {
                var input = new UIKeyboardInput(keyboard);
                Component owner = navigateStage ? StageNavigation : top;
                if (input.Direction != Vector2Int.zero)
                {
                    keyboardCursorOwner = owner;
                }
                else if (keyboardCursorOwner != owner)
                {
                    keyboardCursorOwner = null;
                }
                if (input.Confirm || input.Direction != Vector2Int.zero)
                {
                    // Let the active screen handle arrows and confirmation before the EventSystem.
                    EventSystem.current.SafeInvoke(system => system.SetSelectedGameObject(null));
                }
                if (navigateStage)
                {
                    StageNavigation.HandleKeyboard(input, top as UIStageInfo);
                }
                else
                {
                    top.HandleKeyboard(input);
                }
                var activeTop = GetTopUI();
                if (activeTop != top && (navigateStage == false || CanNavigateStage(activeTop) == false))
                {
                    cursorTarget = null;
                }
            }
        }
        if (cursorTarget == null)
        {
            keyboardCursorOwner = null;
        }
        DrawKeyboardCursor();
    }

    public void ShowKeyboardCursor(Component target, UIKeyboardCursorStyle style)
    {
        cursorTarget = target.SafeInvoke(view => view.transform as RectTransform);
        cursorStyle = style;
    }

    private void DrawKeyboardCursor()
    {
        if (keyboardCursorOwner == null || cursorTarget == null ||
            cursorTarget.gameObject.activeInHierarchy == false || keyboardCursorPrefab == null)
        {
            keyboardCursor.SafeInvoke(cursor => cursor.gameObject.SetActive(false));
            return;
        }

        bool reveal = keyboardCursor == null || keyboardCursor.transform.parent != cursorTarget ||
            keyboardCursor.gameObject.activeSelf == false;
        if (keyboardCursor == null)
        {
            keyboardCursor = Instantiate(keyboardCursorPrefab, cursorTarget, false);
        }
        else if (keyboardCursor.transform.parent != cursorTarget)
        {
            keyboardCursor.transform.SetParent(cursorTarget, false);
            keyboardCursor.transform.SetAsLastSibling();
        }

        keyboardCursor.sprite = cursorStyle switch
        {
            UIKeyboardCursorStyle.Skill => skillCursorSprite,
            UIKeyboardCursorStyle.Stage => stageCursorSprite,
            _ => keyboardCursorPrefab.sprite
        };
        if (keyboardCursor.gameObject.activeSelf == false)
        {
            keyboardCursor.gameObject.SetActive(true);
        }
        if (reveal)
        {
            UIKeyboardNavigation.Reveal(cursorTarget);
        }
    }

    /// <summary>Esc 입력을 한 프레임에 한 번 처리합니다.</summary>
    public void HandleCancelInput()
    {
        if (TutorialSequence.CapturesInput)
        {
            return;
        }

        if (CheatConsoleUI.CapturesInput)
        {
            return;
        }

        if (SceneLoadingController.IsLoading)
        {
            return;
        }

        if (StageEndingSequence.IsPlaying)
        {
            return;
        }

        if (lastCancelFrame == Time.frameCount)
        {
            return;
        }

        lastCancelFrame = Time.frameCount;
        if (GetTopUI() != null)
        {
            CloseTopUI();
        }
        else
        {
            if (currLocate == GameLocate.STAGE_SELCT)
            {
                OpenReturnToLobbyConfirmation();
            }
            else if (IsLTitle() || IsLobby() || IsInGame())
            {
                OpenOptionPopUp();
            }
        }
    }

    // 💡 엔터/스페이스를 눌렀을 때
    private void OnSubmitPressed(InputAction.CallbackContext context)
    {
        if (TutorialSequence.CapturesInput)
        {
            return;
        }

        if (CheatConsoleUI.CapturesInput)
        {
            return;
        }

        if (SceneLoadingController.IsLoading)
        {
            return;
        }
        var top = GetTopUI();
        if (context.control is KeyControl key && key.keyCode == Key.Space &&
            (CanNavigateStage(top) || top.SafeInvoke(popup => popup.UsesKeyboardNavigation)))
        {
            return;
        }
        top.SafeInvoke(popup => popup.OnSubmit());
    }


    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        openedUIs.Clear();
        if (scene.name == "Title" || scene.name == "TitleScene")
        {
            currLocate = GameLocate.TITLE;
        }

        if (scene.name == "Stage" || scene.name == "UnitTest")
        {
            currLocate = GameLocate.IN_GAME;
            SetStageUserInterface();
        }
        else if (scene.name == "Lobby")
        {
            currLocate = GameLocate.LOBBY;
            SetLobbyProgress();
        }
        else if (scene.name == "StageSelectScene")
        {
            currLocate = GameLocate.STAGE_SELCT;
            SetStageSelectScene();
        }
    }

    // 💡 매개변수에 isPopup 플래그 추가 (기본값 false)
    public void OpenUI(UiBase ui, bool isPopup = false)
    {
        if (ui == null)
        {
            return;
        }

        // 💡 팝업이 아닌 일반 UI가 새로 열릴 경우, 기존에 열려있던 모든 UI/팝업을 닫습니다.
        if (isPopup == false)
        {
            CloseAllOpenedUI();
        }

        ui.gameObject.SetActive(true);
        openedUIs.Push(ui);
    }

    // 💡 매개변수에 isPopup 플래그 추가 (기본값 false)
    public T OpenUI<T>(bool isPopup = false) where T : UiBase
    {
        // 💡 팝업이 아닌 일반 UI가 새로 열릴 경우, 스택을 모두 비워줍니다.
        if (isPopup == false)
        {
            CloseAllOpenedUI();
        }

        Type uiType = typeof(T);

        // 켜져 있는지 확인
        if (uiInstances.TryGetValue(uiType, out UiBase existingUI) && existingUI != null)
        {
            if (openedUIs.Contains(existingUI) && existingUI.gameObject.activeSelf)
            {
                return existingUI as T;
            }

            existingUI.gameObject.SetActive(true);

            existingUI.transform.SetAsLastSibling();

            openedUIs.Push(existingUI);

            return existingUI as T;
        }

        // DB에서 프리팹 찾기
        UiBase prefab = uiDB.GetPrefab<T>();
        if (prefab != null)
        {
            IUIContainer container = UIRegistry.Get<IUIContainer>();
            Transform parent = container?.PopUpParent ?? null;
            if (parent == null)
            {
                return null;
            }

            T newUI = Instantiate(prefab.gameObject, parent).GetComponent<T>();
            uiInstances[uiType] = newUI;
            newUI.gameObject.SetActive(true);
            openedUIs.Push(newUI);

            return newUI;
        }

        return null;
    }

    public void CloseTopUI()
    {
        while (openedUIs.Count > 0 && openedUIs.Peek() == null)
        {
            openedUIs.Pop();
        }

        if (openedUIs.Count == 0)
        {
            return;
        }

        var top = openedUIs.Peek();
        top.CloseUI(); // Allow transactional popups to ask before closing on Esc.
        if (top == null || top.gameObject.activeSelf == false)
        {
            CloseSpecificUI(top);
        }
    }

    public void CloseAllOpenedUI()
    {
        while (openedUIs.Count > 0)
        {
            var top = openedUIs.Pop();
            top.gameObject.SetActive(false); // 또는 top.CloseUI();
        }
    }

    /// <summary>
    /// 스택의 최상단이 아니더라도 특정 UI를 찾아 안전하게 닫고 스택에서 제거합니다.
    /// </summary>
    public void CloseSpecificUI(UiBase targetUI)
    {
        var remaining = new List<UiBase>(openedUIs);
        remaining.RemoveAll(ui => ui == null || ui == targetUI);
        remaining.Reverse();
        openedUIs = new Stack<UiBase>(remaining);
        if (targetUI != null)
        {
            targetUI.gameObject.SetActive(false);
        }
    }

    public void OpenRecordSkillUpPopUp(EventChoice choice)
    {
        var ui = OpenUI<UIRecordSkillUpPopUp>(true);
        if (ui != null)
        {
            ui.SetData(choice);
        }
    }

    public void OpenSkillEventConfirmation(string title, string message, bool showCheckbox, Action<bool> onConfirm,
        Action onCancel = null, bool keyboardConfirmation = false)
    {
        var ui = OpenUI<UISkillEventConfirmation>(true);
        if (ui != null)
        {
            ui.SetData(title, message, showCheckbox, onConfirm, onCancel, keyboardConfirmation);
        }
        else
        {
            onCancel?.Invoke();
        }
    }

    private void SetStageUserInterface()
    {
        GameObject currentObject = null;
        if (UnityEngine.Application.isMobilePlatform == false)
        {
            currentObject = pcUIGroup;
        }
        else
        {
            currentObject = mobileUIGroup;
        }

        currentUIGroup = currentObject;
        if (currentObject == null)
        {
            return;
        }

        var go = Instantiate<GameObject>(currentObject);
        gameplayHUD = go.GetComponent<PlayerUIController>();
        go.SafeInvoke(v => v.SetActive(true));
    }

    private T GetCurrentOpenedUI<T>() where T : UiBase
    {
        return openedUIs.Peek() as T;
    }

    private void SetStageSelectScene()
    {
        OnReturnedStageSelect?.Invoke();
        var explore = AppManager.Instance.SafeInvoke(app => app.GetExploreManager());
        var node = explore.SafeInvoke(manager => manager.GetReplacedNodeInfo());
        if (node != null && node.erosionRewardPending)
        {
            StartCoroutine(ShowErosionReward(explore, node));
        }
    }

    /// <summary>수령 카드와 획득 내역이 같은 RecordUI를 사용할 수 있어 두 창이 모두 닫힐 때까지 기다립니다.</summary>
    private System.Collections.IEnumerator ShowErosionReward(ExploreManager explore, MapNodeInfo node)
    {
        while (currLocate == GameLocate.STAGE_SELCT && GetTopUI() != null)
        {
            yield return null;
        }
        if (currLocate == GameLocate.STAGE_SELCT)
        {
            explore.SafeInvoke(manager => manager.OpenErosionReward(node));
        }
    }

    private void SetLobbyProgress()
    {
        OnJoinedLobby?.Invoke();
    }

    #region RESULT
    public void ShowStageResultUI(bool isSuccess)
    {
        // 💡 결과창은 팝업 형태이므로 true (또는 메인 UI라면 false로)
        var ui = OpenUI<UIResultPage>(true);
        if (ui != null && ui.TryGetComponent<UIResultPage>(out var result))
        {
            result.Show(isSuccess);
        }
    }
    #endregion

    #region Sound 
    public void ToggleSoundUI()
    {
    }
    public void ShowSoundControlUI()
    {
    }
    public void HidSoundControlUI()
    {
    }
    #endregion

    // 💡 여기서부터 팝업들은 명시적으로 isPopup = true 를 전달합니다.
    public void OpenStageInfo(MapNode node, MapNodeInfo mapNodeInfo)
    {
        // 일반 보상창이 닫힌 프레임에 지도 클릭이 추가 보상창을 덮지 않게 합니다.
        var current = AppManager.Instance.SafeInvoke(app => app.GetExploreManager())
            .SafeInvoke(explore => explore.GetReplacedNodeInfo());
        if (current != null && current.erosionRewardPending)
        {
            return;
        }

        var ui = OpenUI<UIStageInfo>(false); // 스테이지 인포는 메인 UI라면 false
        if (ui != null && ui.TryGetComponent<UIStageInfo>(out var target))
        {
            target.SetStageData(node, mapNodeInfo);
        }
    }

    public void OpenRewardPopUp(ItemData[] itemDatas)
    {
        var ui = OpenUI<UIPopUpRewards>(true); // 팝업이므로 true
        if (ui != null && ui.TryGetComponent<UIPopUpRewards>(out var target))
        {
            target.SetData(itemDatas);
        }
    }

    public void OpenRewardPopUp(List<ItemData> itemDatas)
    {
        OpenRewardPopUp(itemDatas.ToArray());
    }

    public void OpenRewardCardPopUp(List<IReward> rewards)
    {
        var ui = OpenUI<UIRewardCardPopUp>(true);
        if (ui != null && ui.TryGetComponent<UIRewardCardPopUp>(out var target))
        {
            target.SetData(rewards);
        }
    }

    public UIPopUpShop OpenShopPopUp(ItemData itemData, int price, CurrencyType currencyType)
    {
        var ui = OpenUI<UIPopUpShop>(true); // 팝업이므로 true
        if (ui != null && ui.TryGetComponent<UIPopUpShop>(out var target))
        {
            target.SetData(itemData, price, currencyType);
        }
        return ui;
    }

    public void OpenExploreShop(MapNodeInfo node)
    {
        var ui = OpenUI<ShopUI>(true);
        if (ui != null)
        {
            ui.SetExploreShop(node);
        }
    }

    public void OpenItemPopUp(ItemData itemData)
    {
        if (itemData is EquipmentItem)
        {
            var ui = OpenUI<UIPopUpEquipment>(true); // 팝업이므로 true
            if (ui != null && ui.TryGetComponent<UIPopUpEquipment>(out var target))
            {
                target.SetData(itemData);
            }
        }
        else
        {
            var ui = OpenUI<UIPopUpItem>(true); // 팝업이므로 true
            if (ui != null && ui.TryGetComponent<UIPopUpItem>(out var target))
            {
                target.SetData(itemData);
            }
        }
    }

    public void OpenPausePopUp()
    {
        if (IsInGame() && StageEndingSequence.IsPlaying == false)
        {
            var ui = OpenUI<UIPopUpPause>(true); // 일시정지도 팝업
        }
    }

    public void OpenRecordInvenPopUp()
    {
        var ui = OpenUI<UIRecordInventory>(true); // 팝업
        if (ui != null && ui.TryGetComponent<UIRecordInventory>(out var target))
        {
            target.SetRecordManager(AppManager.Instance.SafeInvoke(app => app.GetRecordManager()));
            target.RefreshUI();
        }
    }

    public void OpenRecordInfoPopUp(RecordData data)
    {
        var ui = OpenUI<UIRecordInfo>(true); // 팝업
        if (ui != null && ui.TryGetComponent<UIRecordInfo>(out var target))
        {
            target.SetData(data);
            target.RefreshUI();
        }
    }

    public void OpenBuildEntryInfoPopUp(BuildEntryViewData entry)
    {
        var ui = OpenUI<UIRecordInfo>(true);
        if (ui == null)
        {
            return;
        }

        ui.SetBuildEntry(entry);
        ui.RefreshUI();
    }

    public void OpenCharacterStatusPopUp()
    {
        var ui = OpenUI<UICharacterStatusPopup>(true);
        ui.SafeInvoke(value => value.RefreshUI());
    }

    /// <summary>로비 가이드 드론 정보 팝업을 기존 UI 스택에 표시합니다.</summary>
    public void OpenGuideDronePopUp()
    {
        var ui = OpenUI<UIGuideDronePopup>(true);
        ui.SafeInvoke(value => value.RefreshUI());
    }

    /// <summary>기록 파편으로 영구 특성을 개방하는 기억 복원 화면을 엽니다.</summary>
    public void OpenMemoryRestorePopUp()
    {
        var ui = OpenUI<UIMemoryRestorePopUp>(true);
        ui.SafeInvoke(value => value.RefreshUI());
    }

    public void OpenRecordSelectPopUp(List<RecordData> records, bool canReroll, RecordUIMode mode)
    {
        var ui = OpenUI<RecordUI>(true);
        if (ui != null && ui.TryGetComponent<RecordUI>(out var target))
        {
            target.SetData(records, canReroll, mode);
        }
    }

    public void RefreshRecordSelectPopUp(List<RecordData> records)
    {
        RecordUI currentPopup = GetCurrentOpenedUI<RecordUI>();
        if (currentPopup == null)
        {
            return;
        }

        currentPopup.SetData(records, true);
        currentPopup.RefreshUI();
    }

    public void OpenExploreResultPopUp()
    {
        var ui = OpenUI<UITotalResultPopUp>(true); // 팝업
    }

    public void OpenExploreEventPopup(EventInfo eventInfo)
    {
        var ui = OpenUI<UIPopupEventScreen>(true);
        if (ui != null && ui.TryGetComponent<UIPopupEventScreen>(out var target))
        {
            target.SetData(eventInfo);
        }
    }

    public void OpenOptionPopUp()
    {
        UIPopUpOption ui = OpenUI<UIPopUpOption>(true);
        if (ui != null && ui.TryGetComponent<UIPopUpOption>(out UIPopUpOption target))
        {

        }
    }

    public void OpenExplorationSetupPopUp(Action<UIExplorationSetup> onAction = null)
    {
        UIExplorationSetup ui = OpenUI<UIExplorationSetup>(true);
        if (ui != null && ui.TryGetComponent<UIExplorationSetup>(out UIExplorationSetup target))
        {
            onAction?.Invoke(target);
        }
    }


    /// <summary>스테이지 선택 화면에서 로비로 돌아가기 전에 확인합니다.</summary>
    public void OpenReturnToLobbyConfirmation()
    {
        if (SceneLoadingController.IsLoading)
        {
            return;
        }

        OpenTwoButtonPopUp("로비로 돌아가기", "정말 로비로 돌아가겠습니까?", "예", "아니오",
                    () => AppManager.Instance.SafeInvoke(app =>
                    {
                        app.SaveIfDirty();
                        app.ReturnToLobbyScene();
                    }), null);
    }

    public void OpenTwoButtonPopUp(string title, string message, string confirmText, string cancelText,
        UnityAction onConfirm, UnityAction onCancel, bool keyboardConfirmation = false)
    {
        UIPopUpTwoButton ui = OpenUI<UIPopUpTwoButton>(true);
        if (ui != null && ui.TryGetComponent<UIPopUpTwoButton>(out UIPopUpTwoButton target))
        {
            target.SetData(title, message, confirmText, cancelText, onConfirm, onCancel, keyboardConfirmation);
        }
    }

    //--------------------------------------------------------------------------
    // Damage Text
    //--------------------------------------------------------------------------
    public void DrawDamageText(Vector3 pos, float value, DamageEvent damageEvent, string colorOverride = null)
    {
        DamageTextPooler.Instance.SafeInvoke(v => v.ShowDamage(pos, value, damageEvent, colorOverride));
    }
}
