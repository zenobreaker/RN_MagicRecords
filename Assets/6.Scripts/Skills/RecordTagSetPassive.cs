using System.Collections.Generic;

/// <summary>레코드 태그 세트 효과 한 단계의 능력치를 적용하고, 세트가 풀리면 회수합니다.</summary>
public sealed class RecordTagSetPassive : PassiveSkill
{
    private readonly RecordTagSetTier tier;
    private readonly List<StatModifier> applied = new();
    private StatusComponent target;

    public RecordTagSetPassive(RecordTagSetTier tier)
    {
        this.tier = tier;
    }

    /// <summary>스폰과 획득 시점에 반복 호출되므로 이전 적용분을 회수한 뒤 다시 적용합니다.</summary>
    public override void OnApplyStaticEffect(StatusComponent status)
    {
        RemoveModifiers();
        if (status == null)
        {
            return;
        }

        target = status;
        foreach (RecordStatData stat in tier.stats)
        {
            if (stat == null)
            {
                continue;
            }

            StatModifier modifier = ModifierFactory.CreateStatModifier(stat.Status, stat.Value, stat.ValueType);
            status.ApplyBuff(modifier);
            applied.Add(modifier);
        }
    }

    public override void OnLose()
    {
        RemoveModifiers();
    }

    private void RemoveModifiers()
    {
        foreach (StatModifier modifier in applied)
        {
            target.SafeInvoke(status => status.RemoveBuff(modifier));
        }

        applied.Clear();
        target = null;
    }
}
