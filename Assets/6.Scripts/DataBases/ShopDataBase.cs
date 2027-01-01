using System.Collections.Generic;
using UnityEngine;

[System.Serializable]
public class ShopJsonData
{
    public int id;
    public int itemID;
    public int price;
    public int currencyType;
}

[System.Serializable]
public class ShopJsonAllData
{
    public List<ShopJsonData> shopItemJsonData;
    public List<ExploreRecordPrice> exploreRecordPrices = new();
    public float specialShopChance = 0.2f;
    public int recordUpgradeBasePrice = 20;
    public int recordUpgradeLevelStep = 10;

    public int GetUpgradePrice(int currentLevel)
    {
        return (int)System.Math.Min(int.MaxValue, recordUpgradeBasePrice + (long)(currentLevel - 1) * recordUpgradeLevelStep);
    }

    public ExploreRecordPrice GetRecordPrice(RecordRarity rarity)
    {
        return exploreRecordPrices?.Find(entry => entry != null && entry.rarity == rarity && entry.price >= 0);
    }

    public int exploreHeal15Price = 15;
    public int exploreHeal60Price = 50;
    public int exploreCharacterLevelUpPrice = 10;
    public int exploreCharacterLevelUpLimit = 1;
    public int exploreSkillLevelUpPrice = 40;
    public int exploreSkillLevelUpLimit = 1;
}

public class ShopDataBase : DataBase
{
    public ShopJsonAllData ExplorePolicy
    {
        get;
        private set;
    }
    // key : id
    [SerializeField] private Dictionary<int, ShopItem> shopItems = new();

    private Dictionary<ItemCategory, List<ItemData>> lookupItems = new();

    public override void Initialize()
    {
        if (jsonAsset == null)
        {
            return;
        }

        ExplorePolicy = JsonUtility.FromJson<ShopJsonAllData>(jsonAsset.text);

        Debug.Log("Shop DataBase Init");

        JsonLoader.LoadJsonList<ShopJsonAllData, ShopJsonData, ShopItem>
           (
               jsonAsset,
               root => root.shopItemJsonData,

               json =>
               {
                   var data = new ShopItem(json.id, json.itemID, null,
                       json.price, (CurrencyType)json.currencyType);
                   return data;
               },

               shopItem =>
               {
                   shopItems.Add(shopItem.id, shopItem);
               }
           );

        Debug.Log("===================================================");
        Debug.Log($"Complete Message => shopitems : {shopItems.Count}");
    }

    public void Initialize_Lookup(ItemDataBase database)
    {
        if (database == null)
        {
            return;
        }

        lookupItems.Add(ItemCategory.CURRENCY, new List<ItemData>());
        lookupItems.Add(ItemCategory.EQUIPMENT, new List<ItemData>());
        lookupItems.Add(ItemCategory.INGREDIANT, new List<ItemData>());

        foreach (KeyValuePair<int, ShopItem> keyValuePair in shopItems)
        {
            ShopItem shopItem = keyValuePair.Value;

            // 아이템 DB에서 참조 가져오기
            var itemData = database.GetItem(shopItem.TargetItemID);
            if (itemData == null)
            {
                Debug.LogWarning($"Item not found in ItemDB: {shopItem.TargetItemID}");
                continue;
            }

            ShopItem refreshData = new ShopItem(itemData);
            refreshData.SetShopData(shopItem);
            refreshData.ResolveTargetItem(database);
            lookupItems[refreshData.category].Unique(refreshData);
        }
    }

    public ShopItem GetShopItemData(int itemID)
    {
        return (ShopItem)(shopItems.TryGetValue(itemID, out var shopItem) ? shopItem.Copy() : null);
    }

    public List<ItemData> GetShopItems(ItemCategory category)
    {
        return lookupItems.TryGetValue(category, out List<ItemData> items) ? items : null;
    }
}
