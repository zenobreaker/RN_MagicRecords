#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class RecordDescriptionUITests
{
    private readonly List<GameObject> created = new();
    private const string CardPath = "Assets/5.Prefabs/UI/Record/RecordCard.prefab";

    [TearDown]
    public void TearDown()
    {
        for (int i = created.Count - 1; i >= 0; i--)
        {
            Object.DestroyImmediate(created[i]);
        }
        created.Clear();
    }

    [Test]
    public void OverflowScrollsOnlyDuringHoverAndPausesAtBothEnds()
    {
        var auto = CreateScroll(out var scroll);
        Advance(auto, 1f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f));
        auto.OnPointerEnter(null);
        Advance(auto, 0.25f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f));
        Advance(auto, 1f);
        Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(1f));
        auto.OnPointerExit(null);
        float stopped = scroll.verticalNormalizedPosition;
        Advance(auto, 1f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(stopped).Within(0.001f));
        auto.OnPointerEnter(null);
        Advance(auto, 20f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0f).Within(0.001f));
        Advance(auto, 0.25f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(0f).Within(0.001f));
        Advance(auto, 0.5f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(1f).Within(0.001f));
    }

    [TestCase("touch")]
    [TestCase("wheel")]
    [TestCase("drag")]
    public void ManualReadingStaysStoppedUntilPopupReopens(string input)
    {
        var auto = CreateScroll(out var scroll);
        auto.OnPointerEnter(null);
        Advance(auto, 1f);
        if (input == "touch")
        {
            auto.OnPointerDown(null);
        }
        else if (input == "wheel")
        {
            auto.OnScroll(null);
        }
        else
        {
            auto.OnBeginDrag(null);
            auto.OnEndDrag(null);
        }
        float stopped = scroll.verticalNormalizedPosition;
        auto.OnPointerExit(null);
        auto.OnPointerEnter(null);
        Advance(auto, 10f);
        Assert.That(scroll.verticalNormalizedPosition, Is.EqualTo(stopped).Within(0.001f));
        auto.gameObject.SetActive(false);
        auto.gameObject.SetActive(true);
        auto.OnPointerEnter(null);
        Advance(auto, 1f);
        Assert.That(scroll.verticalNormalizedPosition, Is.LessThan(1f));
    }

    [Test]
    public void ShortDescriptionsStayAtTop()
    {
        var auto = CreateScroll(out var scroll);
        scroll.content.sizeDelta = new Vector2(100f, 40f);
        auto.ResetScroll();
        auto.OnPointerEnter(null);
        Advance(auto, 10f);
        Assert.That(scroll.content.anchoredPosition.y, Is.EqualTo(0f).Within(0.001f));
    }

    [Test]
    public void CardKeepsFullDescriptionHidesMemorySlotAndRestoresPooledNormalCard()
    {
        var card = CreateCard();
        string description = new string('a', 160) + "\nLong description end";
        card.SetupBuildEntry(new BuildEntryViewData("Memory", description, null, "Rare",
            recordType: RecordType.MEMORY), null);
        var text = Get<TextMeshProUGUI>(card, "descText");
        Assert.That(text.text, Is.EqualTo(description));
        Assert.That(Get<GameObject>(card, "iconSlotBackground").activeSelf, Is.False);
        Assert.That(Get<Image>(card, "iconImage").gameObject.activeSelf, Is.False);
        Assert.That(Get<Image>(card, "memoryIconImage").gameObject.activeSelf, Is.True);
        card.SetupBuildEntry(new BuildEntryViewData("Normal", "Short", null, "Normal"), null);
        Assert.That(Get<GameObject>(card, "iconSlotBackground").activeSelf, Is.True);
        Assert.That(Get<Image>(card, "iconImage").gameObject.activeSelf, Is.True);
        Assert.That(Get<Image>(card, "memoryIconImage").gameObject.activeSelf, Is.False);
    }

    [Test]
    public void ShopPriceUsesCurrencyIconAndNumericValueAndDescriptionStillOpensCard()
    {
        var card = CreateCard();
        int clicks = 0;
        var record = new RecordData
        {
            recordName = "Test",
            description = "Description",
            rarity = RecordRarity.NORMAL
        };
        card.SetupShopEntry(record, 73, null, true, () => clicks++);
        var price = Get<UICurrency>(card, "shopPrice");
        Assert.That(price.gameObject.activeSelf, Is.True);
        Assert.That(Get<TextMeshProUGUI>(price, "currencyText").text, Is.EqualTo("73"));
        Assert.That(Get<Image>(price, "currencyIcon").sprite, Is.Not.Null);
        Assert.That(Get<TextMeshProUGUI>(card, "lockText").gameObject.activeSelf, Is.False);
        var events = CreateObject("Events").AddComponent<EventSystem>();
        var data = new PointerEventData(events)
        {
            button = PointerEventData.InputButton.Left
        };
        Get<RecordDescriptionAutoScroll>(card, "descriptionAutoScroll").OnPointerClick(data);
        Assert.That(clicks, Is.EqualTo(1));
        card.SetupShopEntry(record, 73, "판매 완료", false, () => clicks++);
        Get<Button>(card, "selectButton").OnPointerClick(data);
        Assert.That(clicks, Is.EqualTo(1));
        card.SetupBuildEntry(new BuildEntryViewData("Normal", "Short", null, "Normal"), null);
        Assert.That(price.gameObject.activeSelf, Is.False);
    }

    [TestCase("Assets/5.Prefabs/UI/Record/RecordInfoUI.prefab")]
    [TestCase("Assets/5.Prefabs/UI/PopUp/ShopItemPopUp.prefab")]
    public void DetailPrefabsHaveConnectedHoverScrollAndPersistentManualStop(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var auto = prefab.GetComponentInChildren<RecordDescriptionAutoScroll>(true);
        Assert.That(auto, Is.Not.Null);
        var scroll = Get<ScrollRect>(auto, "scroll");
        Assert.That(scroll.content, Is.Not.Null);
        Assert.That(scroll.viewport, Is.Not.Null);
        Assert.That(scroll.content.GetComponent<ContentSizeFitter>(), Is.Not.Null);
        Assert.That(Get<bool>(auto, "hoverOnly"), Is.True);
        Assert.That(Get<bool>(auto, "stopUntilReopened"), Is.True);
    }

    [Test]
    public void ResultCardShowsEveryRarityAndKeepsFullDetailsWhenReused()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/5.Prefabs/UI/Record/RecordCardResult.prefab");
        var instance = Object.Instantiate(source);
        created.Add(instance);
        var card = instance.GetComponent<RecordCard>();
        var colors = new HashSet<Color>();
        var events = CreateObject("ResultEvents").AddComponent<EventSystem>();
        var pointer = new PointerEventData(events)
        {
            button = PointerEventData.InputButton.Left
        };
        var icon = AssetDatabase.LoadAssetAtPath<SO_RecordData>(
            "Assets/10.ScriptableObjects/Records/record_name_10011.asset").icon;
        int clicks = 0;
        BuildEntryViewData opened = null;
        foreach (RecordRarity rarity in System.Enum.GetValues(typeof(RecordRarity)))
        {
            var record = new RecordData
            {
                recordName = "Result record " + rarity,
                description = new string('a', 160) + " Full details",
                type = RecordType.MEMORY,
                rarity = rarity,
                icon = icon
            };
            card.SetupResultEntry(record, entry =>
            {
                clicks++;
                opened = entry;
            });
            instance.SetActive(false);
            instance.SetActive(true);
            Assert.That(Get<TextMeshProUGUI>(card, "nameText").gameObject.activeSelf, Is.True);
            Assert.That(Get<TextMeshProUGUI>(card, "nameText").text, Is.EqualTo(record.recordName));
            var label = Get<TextMeshProUGUI>(card, "rarityText");
            Assert.That(label.gameObject.activeSelf, Is.True);
            Assert.That(label.text, Is.Not.Empty);
            Assert.That(Get<Image>(card, "rarityLine").color, Is.EqualTo(label.color));
            colors.Add(label.color);
            Assert.That(Get<Image>(card, "iconImage").gameObject.activeSelf, Is.True);
            Assert.That(Get<Image>(card, "iconImage").sprite, Is.EqualTo(icon));
            Get<Button>(card, "selectButton").OnPointerClick(pointer);
            Assert.That(opened.Name, Is.EqualTo(record.recordName));
            Assert.That(opened.Description, Is.EqualTo(record.description));
            Assert.That(opened.Type, Is.EqualTo(RecordType.MEMORY));
            Assert.That(opened.Label, Is.EqualTo(label.text));
        }
        Assert.That(colors.Count, Is.EqualTo(5));
        Assert.That(clicks, Is.EqualTo(5), "Rebinding must not accumulate click listeners.");
    }

    [Test]
    public void ResultPopupUsesLowCardsWithoutDescriptionOrScrollAreas()
    {
        var popup = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/5.Prefabs/UI/PopUp/UIResultPopUp.prefab").GetComponent<UITotalResultPopUp>();
        var prefab = Get<GameObject>(popup, "recordCard");
        Assert.That(AssetDatabase.GetAssetPath(prefab), Does.EndWith("RecordCardResult.prefab"));
        Assert.That(prefab.GetComponentsInChildren<TextMeshProUGUI>(true).Length, Is.EqualTo(2));
        Assert.That(prefab.GetComponentsInChildren<ScrollRect>(true), Is.Empty);
        Assert.That(Get<TextMeshProUGUI>(prefab.GetComponent<RecordCard>(), "descText"), Is.Null);
        var grid = Get<GameObject>(popup, "recordParent").GetComponent<GridLayoutGroup>();
        Assert.That(grid.cellSize.y, Is.LessThan(grid.cellSize.x));
        Assert.That(grid.cellSize, Is.EqualTo(((RectTransform)prefab.transform).rect.size));
    }

    [Test]
    public void InventoryUsesSharedCompactCardsWithActualRarityAndReusesSlots()
    {
        var manager = CreateObject("InventoryRecords").AddComponent<RecordManager>();
        var records = Get<RecordInventory>(manager, "recordInventory");
        var labels = new[]
        {
            "노말", "레어", "유니크", "레전더리", "신화"
        };
        for (int index = 0; index < labels.Length; index++)
        {
            records.AddRecord(new RecordData
            {
                id = 90000 + index,
                recordName = "Inventory record " + index,
                description = "Complete inventory description " + index,
                type = RecordType.MEMORY,
                rarity = (RecordRarity)index
            });
        }
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/5.Prefabs/UI/Record/RecordInvenUI.prefab");
        var instance = Object.Instantiate(source);
        created.Add(instance);
        var inventory = instance.GetComponent<UIRecordInventory>();
        var result = AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/5.Prefabs/UI/PopUp/UIResultPopUp.prefab").GetComponent<UITotalResultPopUp>();
        Assert.That(Get<GameObject>(inventory, "childObject"), Is.EqualTo(Get<GameObject>(result, "recordCard")));
        inventory.SetRecordManager(manager);
        inventory.RefreshUI();
        var content = Get<GameObject>(inventory, "content");
        var cards = content.GetComponentsInChildren<RecordCard>();
        Assert.That(cards.Length, Is.EqualTo(5));
        for (int index = 0; index < cards.Length; index++)
        {
            Assert.That(Get<TextMeshProUGUI>(cards[index], "rarityText").text, Is.EqualTo(labels[index]));
            Assert.That(Get<TextMeshProUGUI>(cards[index], "nameText").text, Is.EqualTo("Inventory record " + index));
            Assert.That(Get<TextMeshProUGUI>(cards[index], "descText"), Is.Null);
        }
        var grid = content.GetComponent<GridLayoutGroup>();
        Assert.That(grid.cellSize, Is.EqualTo(new Vector2(200f, 124f)));
        inventory.RefreshUI();
        Assert.That(content.transform.childCount, Is.EqualTo(5));
        records.ClearAll();
        inventory.RefreshUI();
        Assert.That(content.GetComponentsInChildren<RecordCard>(), Is.Empty);
    }

    [Test]
    public void SummaryCardKeepsPassiveLevelAndKeywordsInDetailsAndResetsNeutralColor()
    {
        var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/5.Prefabs/UI/Record/RecordCardResult.prefab"));
        created.Add(instance);
        var card = instance.GetComponent<RecordCard>();
        var entry = new BuildEntryViewData("Passive", "Full passive description", null, "패시브",
            level: 3, keywords: new[]
            {
                "Keyword"
            }, recordType: RecordType.PASSIVE, rarity: RecordRarity.LEGENDARY);
        BuildEntryViewData opened = null;
        card.SetupSummaryEntry(entry, value => opened = value);
        Assert.That(Get<TextMeshProUGUI>(card, "rarityText").text, Is.EqualTo("레전더리"));
        Color legendary = Get<Image>(card, "rarityLine").color;
        var events = CreateObject("SummaryEvents").AddComponent<EventSystem>();
        Get<Button>(card, "selectButton").OnPointerClick(new PointerEventData(events)
        {
            button = PointerEventData.InputButton.Left
        });
        Assert.That(opened, Is.SameAs(entry));
        Assert.That(opened.Level, Is.EqualTo(3));
        Assert.That(opened.Keywords, Has.Count.EqualTo(1));
        Assert.That(opened.Description, Is.EqualTo("Full passive description"));
        card.SetupSummaryEntry(new BuildEntryViewData("Starting passive", "Details", null, "패시브", level: 2), null);
        Assert.That(Get<Image>(card, "rarityLine").color, Is.Not.EqualTo(legendary));
        Assert.That(Get<TextMeshProUGUI>(card, "rarityText").text, Is.EqualTo("패시브 · Lv.2"));
    }

    /// <summary>실제 카드 프리팹의 연결과 재사용 동작을 검사합니다.</summary>
    private RecordCard CreateCard()
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(CardPath);
        var instance = Object.Instantiate(source);
        created.Add(instance);
        return instance.GetComponent<RecordCard>();
    }

    private GameObject CreateObject(string name)
    {
        var obj = new GameObject(name, typeof(RectTransform));
        created.Add(obj);
        return obj;
    }

    private RecordDescriptionAutoScroll CreateScroll(out ScrollRect scroll)
    {
        var root = CreateObject("Description");
        root.SetActive(false);
        var viewport = (RectTransform)root.transform;
        viewport.sizeDelta = new Vector2(100f, 80f);
        var content = (RectTransform)CreateObject("Content").transform;
        content.SetParent(viewport, false);
        content.anchorMin = new Vector2(0f, 1f);
        content.anchorMax = new Vector2(0f, 1f);
        content.pivot = new Vector2(0f, 1f);
        content.sizeDelta = new Vector2(100f, 240f);
        created.Remove(content.gameObject);
        scroll = root.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = content;
        scroll.horizontal = false;
        var auto = root.AddComponent<RecordDescriptionAutoScroll>();
        Set(auto, "scroll", scroll);
        Set(auto, "pauseSeconds", 0.5f);
        Set(auto, "pixelsPerSecond", 20f);
        root.SetActive(true);
        scroll.Rebuild(CanvasUpdate.PostLayout);
        return auto;
    }

    private static void Advance(RecordDescriptionAutoScroll auto, float seconds)
    {
        typeof(RecordDescriptionAutoScroll).GetMethod("AdvanceScroll", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(auto, new object[]
            {
                seconds
            });
    }

    private static T Get<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void Set(object target, string name, object value)
    {
        target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);
    }
}
#endif
