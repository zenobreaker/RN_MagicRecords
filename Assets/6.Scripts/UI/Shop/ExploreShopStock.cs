using System;
using System.Collections.Generic;
using System.Linq;

public enum ExploreShopKind
{
    Record, MagicScroll, Heal15, Heal60, CharacterLevelUp, SkillLevelUp
}

[Serializable]
public sealed class ExploreShopOffer
{
    public ExploreShopKind kind;
    public int recordId;
    public int price = -1; // Unconfigured is never a free purchase.
    public bool sold;
    public int purchases;
    public List<int> swapCandidateIds;
    public ExploreSkillDraft scrollDraft;
    public bool scrollPending;
    public ExploreShopOffer Copy()
    {
        var copy = (ExploreShopOffer)MemberwiseClone();
        copy.scrollDraft = scrollDraft?.Copy();
        copy.swapCandidateIds = swapCandidateIds?.ToList();
        return copy;
    }
}

[Serializable]
public sealed class ExploreShopStock
{
    public List<ExploreShopOffer> offers = new();
    public int recordSlotCount;
    public int rerollCount;
    public int rarityMissCount;
    public int legendaryRarityMissCount;

    public int RerollPrice
    {
        get
        {
            return GetRerollPrice(0);
        }
    }

    /// <summary>무료 횟수를 제외한 리롤 횟수로 가격을 계산합니다.</summary>
    public int GetRerollPrice(int freeCount)
    {
        if (rerollCount < freeCount)
        {
            return 0;
        }

        long price = 15;
        for (int i = Math.Max(0, freeCount); i < rerollCount && price < int.MaxValue; i++)
        {
            price = System.Math.Min(int.MaxValue, price * 6 / 5);
        }
        return (int)price;
    }

    public ExploreShopStock Copy()
    {
        return new ExploreShopStock
        {
            recordSlotCount = recordSlotCount,
            rerollCount = rerollCount,
            rarityMissCount = rarityMissCount,
            legendaryRarityMissCount = legendaryRarityMissCount,
            offers = offers?.Where(offer => offer != null).Select(offer => offer.Copy()).ToList() ?? new()
        };
    }
}

[Serializable]
public sealed class ExploreRecordPrice
{
    public RecordRarity rarity;
    public int price = -1;
    public int maximumPrice = -1;

    public int Roll(RecordType type)
    {
        int upper = System.Math.Max(price, maximumPrice);
        int first = UnityEngine.Random.Range(price, upper + 1);
        int second = UnityEngine.Random.Range(price, upper + 1);
        return type == RecordType.MEMORY ? System.Math.Max(first, second) : System.Math.Min(first, second);
    }
}

[Serializable]
public sealed class ExploreHealthState
{
    public int characterId;
    public float current;
    public float maximum;
}
