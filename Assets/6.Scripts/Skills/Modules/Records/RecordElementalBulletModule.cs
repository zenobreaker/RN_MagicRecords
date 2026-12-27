using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>원소 스킬이 발동하면 장전된 탄환을 같은 속성으로 바꾸고, 그 탄환이 적중할 때 속성 효과를 적용합니다.</summary>
[Serializable]
[ModuleCategory("Record/탄환/반응형 마력탄")]
public sealed class RecordElementalBulletModule : RecordBulletModule
{
    [Tooltip("이 키워드가 있고 원소 속성이 지정된 스킬에만 반응합니다.")]
    public string tag = "원소";
    [Min(0), Tooltip("탄환이 하나도 없을 때 새로 장전할 원소 탄환 수")]
    public int reloadWhenEmpty = 1;

    [Header("Fire")]
    public SO_BaseEffect burn;
    [Min(0.1f)] public float burnDuration = 6f;
    [Tooltip("중첩당 화상 한 번의 피해 (공격력 비율)")]
    public float burnAttackRatio = 0.3f;

    [Header("Ice")]
    public SO_BaseEffect slow;
    [Range(0f, 0.95f)] public float slowRate = 0.4f;
    [Min(0.1f)] public float slowDuration = 3f;
    public SO_BaseEffect freeze;
    [Min(0.1f)] public float freezeDuration = 1.2f;
    [Tooltip("빙결된 적에게 붙일 연출의 풀 태그")]
    public string freezeVisualName = "FrozenEffect";

    [Header("Lightning")]
    public SO_BaseEffect shock;
    [Min(0.1f)] public float shockDuration = 5f;
    [Tooltip("감전 단계별로 추가되는 받는 피해 비율")]
    public float[] shockDamageByStage =
    {
        0.03f, 0.05f, 0.07f
    };

    [Header("Dark")]
    [Tooltip("입힌 피해 중 체력으로 회복하는 비율")]
    public float drainRatio = 0.02f;

    [Header("Light")]
    public SO_BaseEffect shield;
    [Tooltip("보호막 흡수량 (최대 체력 비율)")]
    public float shieldHealthRatio = 0.05f;
    [Min(0.1f)] public float shieldDuration = 5f;

    [NonSerialized] private ActiveSkill pendingSkill;
    [NonSerialized] private readonly HashSet<(int bulletId, int targetId)> appliedBullets = new();

    public override void OnAcquire(GameObject skillOwner, int level)
    {
        base.OnAcquire(skillOwner, level);
        pendingSkill = null;
        appliedBullets.Clear();
    }

    public override void OnBattleStarted(IReadOnlyList<Character> enemies)
    {
        appliedBullets.Clear();
    }

    /// <summary>캐스팅이 취소될 수 있으므로 여기서는 스킬만 기억하고 실제 발동은 OnUpdate에서 확인합니다.</summary>
    public override void OnSkillCast(SkillUseEvent evt, SkillRuntimeContext context)
    {
        if (evt?.Owner != owner || evt.Skill == null || evt.Skill.Element == MagicElement.None ||
            RecordRuntime.HasTag(evt.Skill.Keywords, tag) == false)
        {
            return;
        }

        pendingSkill = evt.Skill;
    }

    public override void OnUpdate(float deltaTime)
    {
        base.OnUpdate(deltaTime);
        if (pendingSkill == null || pendingSkill.IsCasting)
        {
            return;
        }

        bool activated = pendingSkill.IsActive;
        MagicElement element = pendingSkill.Element;
        pendingSkill = null;
        if (activated == false || provider == null)
        {
            return;
        }

        if (provider.CurrentBulletCount == 0)
        {
            provider.Reload(reloadWhenEmpty);
        }

        provider.ConvertBullets(element);
    }

    protected override void OnBulletConsumed()
    {
    }

    /// <summary>탄환 한 발의 효과는 대상마다 한 번만 적용하고, 드레인은 적중할 때마다 피해량으로 계산합니다.</summary>
    protected override void AfterOwnHit(GameObject target, DamageEvent hit, float damage)
    {
        if (hit.MagicBullets == null)
        {
            return;
        }

        bool drains = false;
        foreach (BulletData bullet in hit.MagicBullets)
        {
            switch (bullet.element)
            {
                case MagicElement.Dark:
                    drains = true;
                    break;
                case MagicElement.Light:
                    // 보호막은 시전자에게 걸리므로 맞힌 적의 수와 관계없이 탄환당 한 번입니다.
                    if (appliedBullets.Add((bullet.bulletId, 0)))
                    {
                        ApplyShield();
                    }
                    break;
                case MagicElement.Fire:
                case MagicElement.Ice:
                case MagicElement.Lightning:
                    if (appliedBullets.Add((bullet.bulletId, target.GetInstanceID())))
                    {
                        ApplyDebuff(target, bullet.element);
                    }
                    break;
            }
        }

        if (drains)
        {
            owner.GetComponent<HealthPointComponent>().SafeInvoke(health => health.Heal(damage * drainRatio));
        }
    }

    private void ApplyShield()
    {
        ApplyOwned(new RecordShieldEffect($"Record:{recordId}:LightShield", shield,
            status.GetMaxHP() * shieldHealthRatio, shieldDuration));
    }

    private void ApplyDebuff(GameObject target, MagicElement element)
    {
        EffectComponent targetEffects = target.GetComponent<EffectComponent>();
        if (targetEffects == null || target.GetComponent<HealthPointComponent>()?.Dead != false)
        {
            return;
        }

        if (element == MagicElement.Fire)
        {
            if (burn != null)
            {
                ApplyRecordEffect(targetEffects, EffectFactory.CreateDotStatusEffect(burn.id, burn.description, burnDuration,
                    burn, Mathf.Max(0.01f, burn.tickInterval), status.GetStatusValue(StatusType.ATTACK) * burnAttackRatio), target);
            }
        }
        else if (element == MagicElement.Ice)
        {
            ApplyFrost(targetEffects, target);
        }
        else
        {
            ApplyRecordEffect(targetEffects, new ElementShockEffect(shock, shockDuration, shockDamageByStage), target);
        }
    }

    /// <summary>둔화되지 않은 적은 둔화시키고, 이미 둔화된 일반 적은 둔화를 소모해 얼립니다.</summary>
    private void ApplyFrost(EffectComponent targetEffects, GameObject target)
    {
        if (targetEffects.HasEffect(FrostHitEffect.FreezeEffectID) != null)
        {
            return;
        }

        if (targetEffects.HasEffect(FrostHitEffect.SlowEffectID) != null && FrostHitEffect.IsFreezableGrade(target))
        {
            var frozen = new RecordControlEffect(FrostHitEffect.FreezeEffectID, freeze, freezeDuration, StatusEffectType.Ice);
            if (ApplyRecordEffect(targetEffects, frozen, target))
            {
                targetEffects.RemoveEffect(FrostHitEffect.SlowEffectID);
                EffectBoundVisual.Spawn(freezeVisualName, target, frozen);
                return;
            }
        }

        ApplyRecordEffect(targetEffects, new StatDebuffEffect(FrostHitEffect.SlowEffectID, slowDuration,
            new StatModifier(StatusType.MOVESPEED, -slowRate, ModifierValueType.PERCENT), slow, "둔화"), target);
    }

    public override void OnLose()
    {
        pendingSkill = null;
        appliedBullets.Clear();
        base.OnLose();
    }
}

/// <summary>단계가 오를수록 대상이 받는 피해를 더 늘리는 감전 효과입니다.</summary>
public sealed class ElementShockEffect : RecordDefinedEffect
{
    public const string EffectID = "Element_Shock";
    private readonly float[] damageByStage;
    private StatusComponent status;
    private StatModifier modifier;

    public ElementShockEffect(SO_BaseEffect definition, float duration, float[] damageByStage)
        : base(EffectID, definition, duration, EffectType.DEBUFF)
    {
        this.damageByStage = damageByStage ?? Array.Empty<float>();
    }

    public override int MaxStack => Mathf.Max(1, damageByStage.Length);
    public override BuffStackPolicy StackPolicy => BuffStackPolicy.STACKABLE;
    public override bool ShowSingleStack => true;

    public override void OnApply(GameObject target, GameObject caster)
    {
        base.OnApply(target, caster);
        status = target.GetComponent<StatusComponent>();
        RefreshModifier();
    }

    public override void AddStack()
    {
        base.AddStack();
        RefreshModifier();
    }

    private void RefreshModifier()
    {
        if (status == null || damageByStage.Length == 0)
        {
            return;
        }

        RemoveModifier();
        modifier = new StatModifier(StatusType.INCOMING_DAMAGE_BONUS, damageByStage[StackCount - 1], ModifierValueType.FIXED);
        status.ApplyBuff(modifier);
    }

    private void RemoveModifier()
    {
        if (modifier != null)
        {
            status.RemoveBuff(modifier);
            modifier = null;
        }
    }

    public override void OnRemove()
    {
        if (status != null)
        {
            RemoveModifier();
        }

        status = null;
        base.OnRemove();
    }

    public override BaseEffect CreateTransferCopy(float duration) => new ElementShockEffect(definition, duration, damageByStage);
}
