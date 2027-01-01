using System.Collections.Generic;
using System.Linq;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class ShopUI : UiBase
{
    private ItemCategory category;
    private List<ItemData> items;

    private AppManager app;
    private MapNodeInfo shopNode;
    private bool openingOffer;
    private UiBase offerPopup;

    [Header("Exploration stock")]
    [SerializeField] private GameObject lobbyCategory;
    [SerializeField] private GameObject exploreCategory;
    [SerializeField] private RectTransform exploreContent;
    [SerializeField] private ScrollRect shopScroll;
    [SerializeField] private RecordCard inventoryCardPrefab;
    [SerializeField] private TMP_Text shelfLabel;
    [SerializeField] private TMP_Text rerollLabel;

    private enum StockPage
    {
        Buy,
        Upgrade,
        Sell
    }

    private StockPage page;
    private readonly List<RecordCard> cards = new();
    private readonly List<UIShopSlot> services = new();
    private int cardIndex;
    private int lastRerollFrame = -1;
    private readonly List<Button> keyboardOffers = new();
    private Button keyboardOffer;

    public override bool UsesKeyboardNavigation => shopNode != null;

    public override void HandleKeyboard(UIKeyboardInput input)
    {
        if (input.Number >= 1 && input.Number <= 4)
        {
            OnExploreCategory(input.Number - 1);
            return;
        }

        if (input.Direction.y != 0 && keyboardOffer != null)
        {
            int index = UIKeyboardNavigation.MoveGrid(keyboardOffers, keyboardOffers.IndexOf(keyboardOffer), input.Direction);
            keyboardOffer = index >= 0 ? keyboardOffers[index] : null;
        }
        else
        {
            keyboardOffer = UIKeyboardNavigation.MoveSpatial(keyboardOffers, keyboardOffer, input.Direction);
        }
        if (keyboardOffer == null)
        {
            return;
        }

        var recordCard = keyboardOffer.GetComponentInParent<RecordCard>();
        if (recordCard != null)
        {
            UIManager.Instance.ShowKeyboardCursor(recordCard, UIKeyboardCursorStyle.Record);
        }
        else
        {
            UIManager.Instance.ShowKeyboardCursor(keyboardOffer, UIKeyboardCursorStyle.Skill);
        }
        if (input.Confirm)
        {
            UIKeyboardNavigation.Press(keyboardOffer);
        }
    }

    protected override void OnEnable()
    {
        base.OnEnable();

        app = AppManager.Instance;
        category = ItemCategory.EQUIPMENT;
        SetCategoryVisible(true);

        DrawShop();
    }

    public void SetExploreShop(MapNodeInfo node)
    {
        shopNode = node;
        page = StockPage.Buy;
        keyboardOffer = null;
        SetCategoryVisible(false);
        DrawExploreShop();
        var pending = node.shopStock?.offers?.Find(offer => offer.kind == ExploreShopKind.MagicScroll && offer.scrollPending);
        if (pending != null)
        {
            ShowScrollDraft(pending, UIManager.Instance.OpenUI<RecordUI>(true));
        }
    }

    private void SetCategoryVisible(bool visible)
    {
        lobbyCategory.SetActive(visible);
        exploreCategory.SetActive(visible == false);
        content.SetActive(visible);
        exploreContent.gameObject.SetActive(visible == false);
        shopScroll.content = visible ? (RectTransform)content.transform : exploreContent;
        shopScroll.StopMovement();
        shopScroll.verticalNormalizedPosition = 1f;
    }

    /// <summary>레코드에는 인벤토리 카드를, 일반 서비스에는 기존 상점 슬롯을 사용합니다.</summary>
    private void DrawExploreShop()
    {
        keyboardOffers.Clear();
        var explore = app.SafeInvoke(value => value.GetExploreManager());
        var stock = explore.SafeInvoke(value => value.GetShopStock(shopNode));
        var manager = app.SafeInvoke(value => value.GetRecordManager());
        var policy = DataBaseManager.Instance.SafeInvoke(database => database.ExploreShopPolicy);
        if (stock == null || manager == null || policy == null)
        {
            return;
        }

        shelfLabel.text = (stock.recordSlotCount == 8 ? "특별 상점" : "일반 상점") +
            $"\n보유 {CurrencyManager.Instance.SafeInvoke(wallet => wallet.GetCurrency(CurrencyType.EXPOLORE_COIN))} 코인";
        int rerollPrice = explore.GetShopRerollPrice(stock);
        rerollLabel.text = rerollPrice > 0 ? $"[2] 리롤 · {rerollPrice} 코인" : "[2] 리롤 · 무료";
        cardIndex = 0;
        int serviceIndex = 0;
        if (page == StockPage.Buy)
        {
            foreach (var offer in stock.offers.Where(item => item.kind != ExploreShopKind.Record))
            {
                if (serviceIndex == services.Count)
                {
                    services.Add(Instantiate(childObject, exploreContent).GetComponent<UIShopSlot>());
                }
                var slot = services[serviceIndex++];
                slot.transform.SetAsLastSibling();
                slot.gameObject.SetActive(true);
                string title = offer.kind switch
                {
                    ExploreShopKind.MagicScroll => "매직 스크롤",
                    ExploreShopKind.CharacterLevelUp => "캐릭터 레벨업",
                    ExploreShopKind.SkillLevelUp => "스킬 강화",
                    ExploreShopKind.Heal15 => "체력 15% 회복",
                    _ => "체력 60% 회복"
                };
                bool maxLevel = offer.kind == ExploreShopKind.CharacterLevelUp &&
                    PlayerManager.Instance.SafeInvoke(players => players.GetRunCharacterStatus(explore.CurrentSetupData.SelectedCharacterId))?.level >= CharStatusData.MaxLevel;
                var button = slot.GetComponent<Button>();
                slot.SetOffer(app.GetStageIcon(StageType.Shop), title, offer.price, offer.sold,
                    () =>
                    {
                        keyboardOffer = button;
                        OpenOffer(offer, null, title);
                    },
                    unavailableLabel: maxLevel ? "최대 레벨" : null);
                keyboardOffers.Add(button);
            }

            var available = new HashSet<int>(manager.GetShopCandidates().Select(record => record.id));
            foreach (var offer in stock.offers.Where(item => item.kind == ExploreShopKind.Record))
            {
                var record = manager.GetShopRecord(offer.recordId);
                if (record == null || (offer.sold == false && available.Contains(record.id) == false))
                {
                    continue;
                }
                AddCard(record, offer.price, offer.sold ? "판매 완료" : null, offer.sold == false,
                    () => OpenOffer(offer, record, record.recordName));
            }
        }
        else
        {
            foreach (var record in page == StockPage.Upgrade ? manager.GetUpgradeableRecords() : manager.GetPossesRecord())
            {
                if (page == StockPage.Upgrade)
                {
                    if (manager.TryGetUpgradeLevel(record, out int level, out int maximum))
                    {
                        int price = policy.GetUpgradePrice(level);
                        AddCard(record, price, $"Lv.{level}/{maximum} · {price}", true,
                            () => ConfirmRecordAction(record, price, level));
                    }
                }
                else
                {
                    var range = policy.GetRecordPrice(record.rarity);
                    if (range != null)
                    {
                        AddCard(record, range.price, $"+{range.price}", true,
                            () => ConfirmRecordAction(record, range.price, 0));
                    }
                }
            }
        }
        for (int i = cardIndex; i < cards.Count; i++)
        {
            cards[i].gameObject.SetActive(false);
        }
        for (int i = serviceIndex; i < services.Count; i++)
        {
            services[i].gameObject.SetActive(false);
        }
        if (cardIndex == 0 && page != StockPage.Buy)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast(page == StockPage.Sell ? "판매할 레코드가 없습니다." : "강화할 레코드가 없습니다."));
        }
    }

    private void AddCard(RecordData record, int price, string label, bool available, System.Action click)
    {
        if (cardIndex == cards.Count)
        {
            cards.Add(Instantiate(inventoryCardPrefab, exploreContent));
        }
        var card = cards[cardIndex++];
        card.transform.SetAsLastSibling();
        card.gameObject.SetActive(true);
        card.SetupShopEntry(record, price, label, available, () =>
        {
            keyboardOffer = card.KeyboardSelectButton;
            click();
        });
        keyboardOffers.Add(card.KeyboardSelectButton);
    }

    /// <summary>프리팹의 왼쪽 메뉴에서 진열, 리롤, 강화 및 판매를 선택합니다.</summary>
    public void OnExploreCategory(int action)
    {
        if (shopNode == null || openingOffer || (offerPopup != null && offerPopup.gameObject.activeSelf))
        {
            return;
        }
        if (action == 1)
        {
            if (lastRerollFrame == Time.frameCount || shopNode.shopStock == null)
            {
                return;
            }
            lastRerollFrame = Time.frameCount;
            var explore = app.GetExploreManager();
            if (explore.RerollShop(shopNode, explore.GetShopRerollPrice(shopNode.shopStock)) == false)
            {
                return;
            }
        }
        page = action == 2 ? StockPage.Upgrade : action == 3 ? StockPage.Sell : StockPage.Buy;
        keyboardOffer = null;
        DrawExploreShop();
        shopScroll.StopMovement();
        shopScroll.verticalNormalizedPosition = 1f;
    }

    private void ConfirmRecordAction(RecordData record, int price, int level)
    {
        if (shopNode == null || (offerPopup != null && offerPopup.gameObject.activeSelf))
        {
            return;
        }
        bool upgrade = level > 0;
        if (upgrade && CurrencyManager.Instance.SafeInvoke(wallet => wallet.GetCurrency(CurrencyType.EXPOLORE_COIN)) < price)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast("ui_toast_not_enough_cost_coin"));
            return;
        }
        var popup = UIManager.Instance.OpenUI<UIPopUpTwoButton>(true);
        if (popup == null)
        {
            return;
        }
        offerPopup = popup;
        var node = shopNode;
        var explore = app.GetExploreManager();
        string title = upgrade ? "레코드 강화" : "레코드 판매";
        string message = upgrade ? $"{record.recordName} · Lv.{level} → {level + 1}\n{price} 코인을 사용하시겠습니까?" :
            $"{record.recordName}을(를) 판매하고 {price} 코인을 받으시겠습니까?";
        popup.SetData(title, message, upgrade ? "강화" : "판매", "취소", () =>
        {
            if (shopNode != node || popup.isActiveAndEnabled == false)
            {
                return;
            }
            bool changed = upgrade ? explore.UpgradeShopRecord(node, record, level, price) :
                explore.SellShopRecord(node, record, price);
            if (changed == false)
            {
                UIManager.Instance.SafeInvoke(ui => ui.ShowToast("상품 상태가 변경되어 거래하지 못했습니다."));
            }
            DrawExploreShop();
        }, null, keyboardConfirmation: true);
    }

    private void OpenOffer(ExploreShopOffer offer, RecordData record, string title)
    {
        var explore = app.GetExploreManager();
        if (openingOffer || (offerPopup != null && offerPopup.gameObject.activeSelf) ||
            (offer.kind != ExploreShopKind.MagicScroll && explore.CanBuyShopOffer(shopNode, offer) == false))
        {
            return;
        }

        openingOffer = true;
        try
        {
            if (offer.kind == ExploreShopKind.SkillLevelUp)
            {
                OpenSkillLevelUp(offer, title);
            }
            else if (offer.kind == ExploreShopKind.MagicScroll)
            {
                var popup = UIManager.Instance.OpenUI<UIPopUpShop>(true);
                offerPopup = popup;
                if (popup != null)
                {
                    popup.SetOffer(app.GetStageIcon(StageType.Shop), title,
                        "마법을 배울 수 있는 스크롤. 다양한 마법 중 하나를 골라 배울 수 있습니다.", offer.price,
                        () => BuyMagicScroll(offer));
                }
            }
            else
            {
                var popup = UIManager.Instance.OpenUI<UIPopUpShop>(true);
                offerPopup = popup;
                if (popup != null)
                {
                    popup.SetOffer(record?.icon ?? app.GetStageIcon(StageType.Shop), title, record?.description ??
                    (offer.kind == ExploreShopKind.CharacterLevelUp
                        ? "탐사 캐릭터의 레벨이 1 증가하고 성장 스탯이 적용됩니다. 이번 탐사에서만 유지됩니다."
                        : "현재 탐사에서 살아 있는 캐릭터들의 최대 체력을 기준으로 회복합니다."), offer.price, () =>
                    {
                        if (explore.BuyShopOffer(shopNode, offer) == false)
                        {
                            return false;
                        }

                        DrawExploreShop();
                        return true;
                    }, hideIcon: record != null && record.type == RecordType.MEMORY,
                        modifierFrame: record?.modifierFrame, modifierFrameOrder: record?.modifierFrameOrder ?? 0);
                }
            }
        }
        finally
        {
            openingOffer = false;

        }
    }

    /// <summary>강화할 장착 스킬을 고른 뒤에만 결제하며, 뒤로 가면 아무것도 사용하지 않습니다.</summary>
    private void OpenSkillLevelUp(ExploreShopOffer offer, string title)
    {
        var popup = UIManager.Instance.OpenUI<RecordUI>(true);
        if (popup == null)
        {
            return;
        }

        offerPopup = popup;
        var node = shopNode;
        var explore = app.GetExploreManager();
        popup.SetSkillUpgrade(explore.GetUpgradeableRunSkills(), $"{title} · {offer.price} 코인",
            skill => shopNode == node && explore.BuySkillLevelUp(node, offer, skill),
            _ =>
            {
                offerPopup = null;
                DrawExploreShop();
            },
            () =>
            {
                offerPopup = null;
            });
    }

    /// <summary>선택 화면을 확보한 뒤 결제하고 실패하면 상세 화면으로 돌아갑니다.</summary>
    private bool BuyMagicScroll(ExploreShopOffer offer)
    {
        var popup = UIManager.Instance.OpenUI<RecordUI>(true);
        if (popup == null)
        {
            return false;
        }

        if (app.GetExploreManager().BuyShopOffer(shopNode, offer) == false)
        {
            UIManager.Instance.CloseSpecificUI(popup);
            return false;
        }

        ShowScrollDraft(offer, popup);
        DrawExploreShop();
        return true;
    }

    /// <summary>결제 후에는 선택을 마칠 때까지 후보와 리롤 횟수를 상점에 보존합니다.</summary>
    private void ShowScrollDraft(ExploreShopOffer offer, RecordUI popup)
    {
        if (popup == null)
        {
            return;
        }

        offerPopup = popup;
        popup.SetSkillDraft(offer.scrollDraft, app.SaveExploreMap, () =>
        {
            offerPopup = null;
            offer.scrollPending = false;
            offer.scrollDraft = null;
            app.SaveIfDirty();
            DrawExploreShop();
        });
    }

    protected override void OnDisable()
    {
        var node = shopNode;
        shopNode = null;
        if (offerPopup != null)
        {
            UIManager.Instance.SafeInvoke(ui => ui.CloseSpecificUI(offerPopup));
        }

        offerPopup = null;
        // Restore the same prefab for a subsequent lobby use.
        SetCategoryVisible(true);
        if (node != null)
        {
            app.SafeInvoke(value => value.GetExploreManager()).SafeInvoke(explore => explore.LeaveShop(node));
        }

        base.OnDisable();
    }

    private void DrawShop()
    {
        if (app == null)
        {
            return;
        }

        items = app.GetShopItems(category);
        if (items == null)
        {
            return;
        }

        UIListDrawer.DrawList<UIShopSlot, ItemData>(
            items, (slot, item, index) =>
            {
                slot.SetItemData(item);
                if (slot.gameObject.activeSelf == false)
                {
                    slot.gameObject.SetActive(true);
                }

                slot.OnClickedSlot -= OnClickedSlot;
                slot.OnClickedSlot += OnClickedSlot;
            },
            slot =>
            {
                slot.OnClickedSlot -= OnClickedSlot;
                if (slot.gameObject.activeSelf == true)
                {
                    slot.gameObject.SetActive(false);
                }
            },
            InitReplaceContentObject,
             SetContentChildObjectsCallback<UIShopSlot>
            );
    }

    // ShopUI.cs - OnClickedSlot
    public void OnClickedSlot(ItemData item)
    {
        if (shopNode != null || (offerPopup != null && offerPopup.gameObject.activeSelf))
        {
            return;
        }

        if (item is ShopItem shopItem == false)
        {
            return;
        }

        offerPopup = UIManager.Instance.OpenShopPopUp(item, shopItem.Price, shopItem.CurrencyType);
    }

    public void OnCategoryButton(int categoryNumber)
    {
        if (shopNode != null)
        {
            return;
        }

        this.category = (ItemCategory)categoryNumber;
        DrawShop();
    }
}
