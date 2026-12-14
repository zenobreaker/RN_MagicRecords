#if UNITY_INCLUDE_TESTS
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

public sealed class ModifierFrameUITests
{
    private readonly List<Object> created = new();
    private Sprite gold;
    private Sprite blue;
    private Sprite combined;
    private Sprite icon;

    [SetUp]
    public void SetUp()
    {
        CreateObject("FrameTestGame").AddComponent<GameManager>();
        CreateObject("FrameTestLocalization").AddComponent<LocalizationManager>();
        gold = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/7.Sprites/UI/SkillModifiers/modifier_frame_1.png");
        blue = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/7.Sprites/UI/SkillModifiers/modifier_frame_2.png");
        combined = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/7.Sprites/UI/SkillModifiers/modifier_frame_combined.png");
        icon = AssetDatabase.LoadAssetAtPath<SO_RecordData>("Assets/10.ScriptableObjects/Records/record_name_10011.asset").icon;
        Assert.That(gold, Is.Not.Null);
        Assert.That(blue, Is.Not.Null);
        Assert.That(combined, Is.Not.Null);
    }

    [TearDown]
    public void TearDown()
    {
        for (int index = created.Count - 1; index >= 0; index--)
        {
            Object.DestroyImmediate(created[index]);
        }
        created.Clear();
    }

    [Test]
    public void CatalogFramesMatchTargetSkillsAndExclusiveRecordsUseCombinedFrame()
    {
        var definitions = AssetDatabase.FindAssets("t:SO_RecordData", new[]
        {
            "Assets/10.ScriptableObjects/Records"
        }).Select(guid => AssetDatabase.LoadAssetAtPath<SO_RecordData>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(record => record.type == RecordType.MODIFY).ToList();
        Assert.That(definitions.Count, Is.EqualTo(20));
        foreach (var definition in definitions)
        {
            Assert.That(definition.modifierTargetSkillID, Is.GreaterThan(0), definition.name);
            Assert.That(definition.modifierFrameOrder, Is.InRange(1, 2), definition.name);
            if (string.IsNullOrEmpty(definition.mutualExclusionGroup) == false)
            {
                Assert.That(definition.modifierFrameOrder, Is.EqualTo(2), definition.name);
                Assert.That(definition.modifierFrame, Is.EqualTo(combined), definition.name);
            }
            else
            {
                Assert.That(definition.modifierFrame, Is.EqualTo(definition.modifierFrameOrder == 1 ? gold : blue), definition.name);
            }
        }
        foreach (var group in definitions.GroupBy(definition => definition.modifierTargetSkillID))
        {
            Assert.That(group.Count(), Is.EqualTo(2));
            if (group.All(definition => string.IsNullOrEmpty(definition.mutualExclusionGroup)))
            {
                Assert.That(group.Select(definition => definition.modifierFrameOrder), Is.EquivalentTo(new[]
                {
                    1, 2
                }));
            }
        }
    }

    [TestCase(false)]
    [TestCase(true)]
    public void RegisteredModifiersComposeRegardlessOfAcquisitionOrderAndClearOnRemoval(bool reverse)
    {
        var manager = CreateObject("FrameRecords").AddComponent<RecordManager>();
        var first = CreateDefinition(90001, 1, gold);
        var second = CreateDefinition(90002, 2, blue);
        var changes = 0;
        manager.OnModifierFramesChanged += () => changes++;
        Register(manager, reverse ? second : first);
        Register(manager, reverse ? first : second);
        manager.GetSkillModifierFrames(1001, out var firstSprite, out var secondSprite);
        Assert.That(firstSprite, Is.EqualTo(gold));
        Assert.That(secondSprite, Is.EqualTo(blue));
        Assert.That(changes, Is.EqualTo(2));
        manager.GetSkillModifierFrames(1002, out firstSprite, out secondSprite);
        Assert.That(firstSprite, Is.Null);
        Assert.That(secondSprite, Is.Null);
        var owned = manager.GetPossesRecord().Single(record => record.id == first.id);
        Assert.That(manager.RemoveOwnedRecord(owned), Is.True);
        manager.GetSkillModifierFrames(1001, out firstSprite, out secondSprite);
        Assert.That(firstSprite, Is.Null);
        Assert.That(secondSprite, Is.EqualTo(blue));
        manager.ResetRecordFlowData();
        manager.GetSkillModifierFrames(1001, out firstSprite, out secondSprite);
        Assert.That(firstSprite, Is.Null);
        Assert.That(secondSprite, Is.Null);
        Assert.That(changes, Is.EqualTo(4));
    }

    [Test]
    public void OwnershipWithoutRegisteredEffectDoesNotDecorateSkill()
    {
        var manager = CreateObject("UnappliedRecords").AddComponent<RecordManager>();
        var definition = CreateDefinition(90003, 1, gold);
        Get<Dictionary<int, SO_RecordData>>(manager, "recordsDict").Add(definition.id, definition);
        Get<RecordInventory>(manager, "recordInventory").AddRecord(definition.GetRecordData());
        manager.GetSkillModifierFrames(1001, out var first, out var second);
        Assert.That(first, Is.Null);
        Assert.That(second, Is.Null);
    }

    [Test]
    public void ExclusiveModifierUsesCombinedSecondFrameAndRejectsConflictingRecord()
    {
        var manager = CreateObject("ExclusiveRecords").AddComponent<RecordManager>();
        var first = CreateDefinition(90004, 2, combined);
        var second = CreateDefinition(90005, 2, combined);
        first.mutualExclusionGroup = second.mutualExclusionGroup = "test-mode";
        Register(manager, first);
        Get<Dictionary<int, SO_RecordData>>(manager, "recordsDict").Add(second.id, second);
        Assert.That(manager.GrantRecord(second.GetRecordData()), Is.Null);
        manager.GetSkillModifierFrames(1001, out var firstSprite, out var secondSprite);
        Assert.That(firstSprite, Is.Null);
        Assert.That(secondSprite, Is.EqualTo(combined));
        Assert.That(manager.GetPossesRecord().Count, Is.EqualTo(1));
        var instance = Instantiate("Assets/5.Prefabs/UI/Record/RecordCardResult.prefab");
        var card = instance.GetComponent<RecordCard>();
        card.SetupResultEntry(first.GetRecordData(), null);
        var view = Get<SkillModifierFrameUI>(card, "modifierFrames");
        Assert.That(Get<Image>(view, "firstFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "secondFrame").enabled, Is.True);
        Assert.That(Get<Image>(view, "secondFrame").sprite, Is.EqualTo(combined));
    }

    [TestCase("Assets/5.Prefabs/UI/Record/RecordCard.prefab")]
    [TestCase("Assets/5.Prefabs/UI/Record/RecordCardResult.prefab")]
    public void RecordCardsCarryFramesThroughCopyInventoryAndRebinding(string path)
    {
        var definition = CreateDefinition(90006, 1, gold);
        var data = definition.GetRecordData().GetData();
        Assert.That(data.modifierFrame, Is.EqualTo(gold));
        Assert.That(data.modifierFrameOrder, Is.EqualTo(1));
        var manager = CreateObject("InventoryFrameData").AddComponent<RecordManager>();
        Get<RecordInventory>(manager, "recordInventory").AddRecord(data);
        var entry = ExploreBuildViewData.ReadInventory(manager).Single();
        Assert.That(entry.ModifierFrame, Is.EqualTo(gold));
        var instance = Instantiate(path);
        var card = instance.GetComponent<RecordCard>();
        card.SetupSummaryEntry(entry, null);
        var view = Get<SkillModifierFrameUI>(card, "modifierFrames");
        Assert.That(Get<Image>(view, "firstFrame").enabled, Is.True);
        Assert.That(Get<Image>(view, "secondFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "framedIconImage").sprite, Is.EqualTo(icon));
        Assert.That(Get<Image>(view, "iconImage").enabled, Is.False);
        view.SetFrames(gold, blue);
        Assert.That(Get<Image>(view, "firstFrame").transform.GetSiblingIndex(),
            Is.LessThan(Get<Image>(view, "secondFrame").transform.GetSiblingIndex()));
        card.SetupSummaryEntry(new BuildEntryViewData("Normal", "Description", icon, "Normal"), null);
        Assert.That(Get<Image>(view, "firstFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "secondFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "framedIconImage").enabled, Is.False);
        Assert.That(Get<Image>(view, "iconImage").enabled, Is.True);
    }

    [TestCase("Assets/5.Prefabs/UI/SkillSlot.prefab")]
    [TestCase("Assets/5.Prefabs/UI/PlayerUI_PC.prefab")]
    [TestCase("Assets/5.Prefabs/UI/PlayerUI_Mobile.prefab")]
    public void EveryHudSkillSlotHasOrderedNonBlockingFrameLayers(string path)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        var slots = prefab.GetComponentsInChildren<SkillSlotUI>(true);
        Assert.That(slots, Is.Not.Empty);
        foreach (var slot in slots)
        {
            var view = Get<SkillModifierFrameUI>(slot, "modifierFrames");
            Assert.That(view, Is.Not.Null, slot.name);
            var first = Get<Image>(view, "firstFrame");
            var second = Get<Image>(view, "secondFrame");
            Assert.That(first.raycastTarget, Is.False);
            Assert.That(second.raycastTarget, Is.False);
            Assert.That(first.transform.GetSiblingIndex(), Is.LessThan(second.transform.GetSiblingIndex()));
        }
    }

    [Test]
    public void ClearingHudSlotRemovesBothFramesAndFramedIcon()
    {
        var parent = CreateObject("InactiveHudParent");
        parent.SetActive(false);
        var source = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/5.Prefabs/UI/SkillSlot.prefab");
        var instance = Object.Instantiate(source, parent.transform);
        var slot = instance.GetComponent<SkillSlotUI>();
        var view = Get<SkillModifierFrameUI>(slot, "modifierFrames");
        Get<Image>(slot, "img_Skill").sprite = icon;
        view.SetFrames(gold, blue);
        Invoke(slot, "ClearSkill");
        Assert.That(Get<Image>(view, "firstFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "secondFrame").enabled, Is.False);
        Assert.That(Get<Image>(view, "framedIconImage").enabled, Is.False);
    }

    private SO_RecordData CreateDefinition(int id, int order, Sprite frame)
    {
        var definition = ScriptableObject.CreateInstance<SO_RecordData>();
        created.Add(definition);
        definition.id = id;
        definition.type = RecordType.MODIFY;
        definition.recordName = "Modifier";
        definition.description = "Full modifier description";
        definition.icon = icon;
        definition.modifierTargetSkillID = 1001;
        definition.modifierFrameOrder = order;
        definition.modifierFrame = frame;
        // 빈 모듈 목록은 스킬 트리 로딩으로 우회하므로, 부작용 없는 레코드 패시브를 사용합니다.
        definition.Modules.Add(null);
        return definition;
    }

    private static void Register(RecordManager manager, SO_RecordData definition)
    {
        Get<Dictionary<int, SO_RecordData>>(manager, "recordsDict").Add(definition.id, definition);
        var data = definition.GetRecordData();
        Get<RecordInventory>(manager, "recordInventory").AddRecord(data);
        Invoke(manager, "RegisterRecordPassive", data);
    }

    private GameObject Instantiate(string path)
    {
        var instance = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
        created.Add(instance);
        return instance;
    }

    private GameObject CreateObject(string name)
    {
        var instance = new GameObject(name, typeof(RectTransform));
        created.Add(instance);
        return instance;
    }

    private static T Get<T>(object target, string name)
    {
        return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
    }

    private static void Invoke(object target, string name, params object[] args)
    {
        target.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic).Invoke(target, args);
    }
}
#endif
