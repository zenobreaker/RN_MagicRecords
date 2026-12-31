using System.Collections.Generic;
using UnityEngine;

// Reaction timing stays with the existing state owner; no second state machine is needed.
public partial class StateComponent
{
    [Header("Hit Reaction")]
    [SerializeField, Min(0f)] private float lightReactionTime = 0.08f;
    [SerializeField, Min(0f)] private float heavyReactionTime = 0.2f;
    [SerializeField, Min(0f)] private float knockbackReactionTime = 0.15f;
    [SerializeField, Min(0f), Tooltip("Heavy/Knockback 종료 후 추가 반응을 무시하는 시간. 피해는 받습니다.")]
    private float reactionRecoveryTime = 0.15f;
    [SerializeField] private HitReactionResistance baseReactionResistance;
    [SerializeField, Tooltip("엘리트와 보스는 피격 시 경직과 넉백에 면역입니다. 별도 파훼 패턴이 있는 경우에만 해제합니다.")]
    private bool preserveBossReactionResistance = true;

    private readonly Dictionary<object, HitReactionResistance> reactionResistanceSources = new();
    private LaunchComponent launch;
    private SkillComponent skills;
    private float reactionTimeRemaining;
    private float reactionImmunityRemaining;
    private bool reactionOwnsState;
    private bool legacyDamageAnimation;

    public HitReactionType CurrentHitReaction
    {
        get;
        private set;
    }
    public bool IsReactionImmune
    {
        get
        {
            return reactionImmunityRemaining > 0f;
        }
    }
    public HitReactionResistance BaseReactionResistance
    {
        get
        {
            return baseReactionResistance;
        }
        set
        {
            baseReactionResistance = value;
        }
    }
    /// <summary>등급별 슈퍼아머는 일시적인 스킬 저항이 사라져도 유지합니다.</summary>
    public bool HasMonsterSuperArmor => preserveBossReactionResistance && character is Enemy enemy &&
        (enemy.Boss || enemy.GetGrade() == MonsterGrade.BOSS || enemy.GetGrade() == MonsterGrade.ELITE);

    /// <summary>공격에 부가된 제어 효과로 슈퍼아머 패턴이 취소되지 않도록 합니다.</summary>
    public bool ProtectsCurrentPattern => HasMonsterSuperArmor && skills != null && skills.InAction;

    public HitReactionResistance EffectiveReactionResistance
    {
        get
        {
            var result = baseReactionResistance;
            if (HasMonsterSuperArmor)
            {
                result |= HitReactionResistance.All;
            }

            foreach (var resistance in reactionResistanceSources.Values)
            {
                result |= resistance;
            }

            return result;
        }
    }

    // Buffs and cloned skill modules own separate keys; one removal cannot clear another grant.
    public void SetReactionResistance(object source, HitReactionResistance resistance)
    {
        if (source == null)
        {
            return;
        }

        if (resistance == HitReactionResistance.None)
        {
            reactionResistanceSources.Remove(source);
        }
        else
        {
            reactionResistanceSources[source] = resistance;
        }
    }

    public void RemoveReactionResistance(object source)
    {
        if (source != null)
        {
            reactionResistanceSources.Remove(source);
        }
    }

    public HitReactionType ResolveHitReaction(DamageEvent damageEvent)
    {
        if (damageEvent == null || isActiveAndEnabled == false || DeadMode || StopMode ||
            DamagedMode || IsReactionImmune ||
            (statusEffect != null && statusEffect.GetMovableCondition() == false))
        {
            return HitReactionType.None;
        }

        HitReactionType requested = damageEvent.Reaction;
        HitReactionResistance flag = requested switch
        {
            HitReactionType.Light => HitReactionResistance.Light,
            HitReactionType.Heavy => HitReactionResistance.Heavy,
            HitReactionType.Knockback => HitReactionResistance.Knockback,
            _ => HitReactionResistance.None,
        };
        if (flag == HitReactionResistance.None || (EffectiveReactionResistance & flag) != 0)
        {
            return HitReactionType.None;
        }

        if (requested == HitReactionType.Light && CurrentHitReaction == HitReactionType.Light)
        {
            return HitReactionType.None;
        }

        return requested;
    }

    public HitReactionType ApplyHitReaction(DamageEvent damageEvent, GameObject attacker, Vector3 hitPoint)
    {
        var reaction = ResolveHitReaction(damageEvent);
        if (reaction == HitReactionType.None)
        {
            return reaction;
        }

        CurrentHitReaction = reaction;
        legacyDamageAnimation = false;
        reactionTimeRemaining = Mathf.Max(0f, reaction switch
        {
            HitReactionType.Light => lightReactionTime,
            HitReactionType.Heavy => heavyReactionTime,
            _ => knockbackReactionTime,
        });
        // 일반 몬스터가 공격 중 실제로 경직되면 예고와 후속 판정을 같은 시전 취소 경로로 정리합니다.
        bool interruptPattern = character is Enemy enemy && enemy.Boss == false &&
            (enemy.GetGrade() == MonsterGrade.NORMAL || enemy.GetGrade() == MonsterGrade.NONE) &&
            skills != null && skills.InAction;
        reactionOwnsState = reaction != HitReactionType.Light || interruptPattern;
        if (reactionOwnsState)
        {
            reactionImmunityRemaining = reactionTimeRemaining + Mathf.Max(0f, reactionRecoveryTime);
            // State entry cancels skill movement before knockback takes control of the body.
            ChangeType(StateType.Damaged);
        }

        var hit = damageEvent.hitData;
        if (hit.PushDistance > 0f)
        {
            if ((EffectiveReactionResistance & HitReactionResistance.Knockback) == 0)
            {
                launch.SafeInvoke(component => component.ApplyHitPush(attacker, hitPoint, hit.PushDistance, reactionTimeRemaining));
            }
        }
        else if (reaction == HitReactionType.Knockback)
        {
            launch.SafeInvoke(component => component.ApplyKnockback(attacker, hitPoint, hit.Distance, reactionTimeRemaining));
        }

        // 전신 피격 모션은 행동을 중단한 경우 또는 대기 중에만 재생합니다.
        if (reactionOwnsState || (IdleMode && (skills != null && skills.InAction) == false))
        {
            character?.Visual?.PlayDamageAnimation(damageEvent.hitData, reaction);
        }

        return reaction;
    }

    private void Update()
    {
        UpdateBreak(Time.deltaTime);
        reactionImmunityRemaining = Mathf.Max(0f, reactionImmunityRemaining - Time.deltaTime);
        if (CurrentHitReaction == HitReactionType.None)
        {
            return;
        }

        reactionTimeRemaining -= Time.deltaTime;
        if (reactionTimeRemaining > 0f)
        {
            return;
        }

        bool restoreState = reactionOwnsState && DamagedMode;
        CancelHitReaction(cancelDistancePush: false);
        if (restoreState)
        {
            if (statusEffect != null && statusEffect.GetMovableCondition() == false)
            {
                SetStopMode();
            }
            else
            {
                SetIdleMode();
            }
        }
    }

    public bool EndDamageAnimation()
    {
        if (legacyDamageAnimation == false || reactionOwnsState || DamagedMode == false)
        {
            return false;
        }

        legacyDamageAnimation = false;
        if (statusEffect != null && statusEffect.GetMovableCondition() == false)
        {
            SetStopMode();
        }
        else
        {
            SetIdleMode();
        }

        return true;
    }

    private void CancelHitReaction(bool cancelDistancePush = true)
    {
        CurrentHitReaction = HitReactionType.None;
        reactionTimeRemaining = 0f;
        reactionOwnsState = false;
        legacyDamageAnimation = false;
        if (launch != null && (cancelDistancePush || launch.IsDistancePush == false))
        {
            launch.CancelLaunch();
        }
    }

    private void OnDisable()
    {
        CancelHitReaction();
        reactionImmunityRemaining = 0f;
        reactionResistanceSources.Clear();
        ResetBreak();
    }

    private void OnEnable()
    {
        // Notify AI/movement subscribers on reuse instead of silently changing the state field.
        if (IdleMode == false)
        {
            SetIdleMode();
        }
    }
}
