using UnityEngine;

// 슈퍼아머를 가진 엘리트와 보스의 브레이크 게이지입니다. 경직 면역은 유지하고 게이지가 가득 찼을 때만 무력화합니다.
public partial class StateComponent
{
    [Header("Break (엘리트·보스)")]
    [SerializeField, Min(0f), Tooltip("브레이크에 필요한 보스 게이지입니다. 0이면 사용하지 않습니다.")]
    private float breakGaugeMax = 100f;
    [SerializeField, Range(0.1f, 1f), Tooltip("보스 대비 엘리트의 게이지 비율입니다.")]
    private float eliteBreakGaugeRatio = 0.6f;
    [SerializeField, Min(0.1f)] private float bossBreakDuration = 3.5f;
    [SerializeField, Min(0.1f)] private float eliteBreakDuration = 3f;
    [SerializeField, Min(0f), Tooltip("브레이크 동안 받는 피해 증가 비율입니다. 0.3이면 30% 증가합니다.")]
    private float breakDamageBonus = 0.3f;
    [SerializeField, Range(0f, 1f), Tooltip("엘리트가 최대 체력의 이 비율만큼 피해를 입으면 첫 브레이크가 걸립니다. 0이면 체력 비율을 반영하지 않습니다.")]
    private float eliteBreakHealthRatio = 0.5f;
    [SerializeField, Range(0f, 1f), Tooltip("보스가 최대 체력의 이 비율만큼 피해를 입으면 첫 브레이크가 걸립니다. 0이면 체력 비율을 반영하지 않습니다.")]
    private float bossBreakHealthRatio = 0.4f;
    [SerializeField, Min(0f), Tooltip("공격력과 같은 피해 한 번이 채우는 게이지입니다. 한 번에 강하게 때릴수록 효율이 높습니다.")]
    private float breakPower = 1.6f;
    [SerializeField, Min(1f), Tooltip("저스트 회피 강화를 소모한 스킬의 게이지 배율입니다.")]
    private float justEvadeBreakMultiplier = 2f;
    [SerializeField, Range(0.1f, 1f), Tooltip("공격력 대비 피해로 계산한 게이지를 한 번의 타격이 채울 수 있는 최대 비율입니다. 체력 비율로 계산한 게이지에는 적용하지 않습니다.")]
    private float maximumHitBreakRatio = 0.5f;
    [SerializeField, Min(0f), Tooltip("브레이크할 때마다 다음 필요 게이지가 늘어나는 비율입니다. 최대 2배까지 늘어납니다.")]
    private float breakGaugeGrowth = 0.25f;
    [SerializeField, Min(0f), Tooltip("이 시간(초) 동안 맞지 않으면 게이지가 줄기 시작합니다.")]
    private float breakDecayDelay = 5f;
    [SerializeField, Min(0f)] private float breakDecayPerSecond = 6f;
    [SerializeField] private string breakSoundName = "sfx_mon_bodyslam_hit";

    private const float SingleHitExponent = 1.2f;
    private const float KnockbackBreakBonus = 1.5f;
    private const float HeavyBreakBonus = 1.25f;
    private const float BrokenAnimationSpeed = 0.25f;

    private float breakGauge;
    private float breakDecayDelayRemaining;
    private int breakCount;
    private BreakEffect breakEffect;
    private SO_HUDHandler breakHud;

    public bool IsBroken => breakEffect != null;

    /// <summary>직접 타격으로 채우는 게이지의 배율입니다. 보스 패턴이 끝나면 1로 되돌립니다.</summary>
    public float BreakGainMultiplier
    {
        get;
        set;
    } = 1f;

    /// <summary>다음 브레이크의 무력화 시간에 더하는 값(초)입니다. 보스 패턴이 끝나면 0으로 되돌립니다.</summary>
    public float BreakDurationBonus
    {
        get;
        set;
    }

    /// <summary>브레이크가 시작될 때 무력화 시간(초)을 전달합니다.</summary>
    public event System.Action<float> OnBroken;

    /// <summary>현재 등급과 브레이크 횟수를 반영한 필요 게이지입니다.</summary>
    public float RequiredBreakGauge
    {
        get
        {
            return BaseBreakGauge * Mathf.Min(2f, 1f + breakCount * breakGaugeGrowth);
        }
    }

    /// <summary>브레이크 횟수에 따른 증가를 뺀 등급별 기본 게이지입니다.</summary>
    private float BaseBreakGauge => breakGaugeMax * (IsBossGrade() ? 1f : eliteBreakGaugeRatio);

    private bool IsBossGrade()
    {
        return character is Enemy enemy && (enemy.Boss || enemy.GetGrade() == MonsterGrade.BOSS);
    }

    /// <summary>플레이어의 직접 타격으로 게이지를 채우고, 가득 차면 무력화한 뒤 true를 반환합니다.</summary>
    public bool ApplyBreakDamage(DamageEvent damageEvent, GameObject attacker, StatusComponent attackerStatus, float healthDamage)
    {
        if (damageEvent == null || damageEvent.IsDOTEffect() || damageEvent.IsStatusEffectDamage ||
            HasMonsterSuperArmor == false || breakGaugeMax <= 0f || DeadMode || IsBroken || isActiveAndEnabled == false)
        {
            return false;
        }

        float required = RequiredBreakGauge;
        float hitPower = Mathf.Min(CalculateBreakPower(damageEvent, attackerStatus), required * maximumHitBreakRatio);
        // 공격력이 오를수록 처치만 빨라져 브레이크 전에 쓰러지지 않도록, 깎은 체력 비율과 비교해 큰 쪽을 채웁니다.
        return AddBreakGauge(
            Mathf.Max(hitPower, CalculateHealthBreakPower(damageEvent, healthDamage)) * BreakGainMultiplier, attacker);
    }

    /// <summary>필요 게이지의 일정 비율을 채웁니다. 보스의 부속 장치를 부쉈을 때 사용합니다.</summary>
    public bool AddBreakRatio(float ratio, GameObject attacker)
    {
        if (ratio <= 0f || breakGaugeMax <= 0f || DeadMode || IsBroken || isActiveAndEnabled == false)
        {
            return false;
        }

        return AddBreakGauge(RequiredBreakGauge * ratio, attacker);
    }

    private bool AddBreakGauge(float amount, GameObject attacker)
    {
        float required = RequiredBreakGauge;
        breakGauge += amount;
        breakDecayDelayRemaining = breakDecayDelay;
        if (breakGauge < required || TryGetComponent<EffectComponent>(out var effects) == false)
        {
            NotifyBreakGauge();
            return false;
        }

        breakGauge = 0f;
        breakCount++;
        float duration = (IsBossGrade() ? bossBreakDuration : eliteBreakDuration) + Mathf.Max(0f, BreakDurationBonus);
        breakEffect = new BreakEffect(duration, breakDamageBonus);
        breakEffect.OnRemovedUI += OnBreakEnded;
        effects.ApplyEffect(breakEffect, gameObject, attacker);
        if (breakEffect.HasStunAnimation == false)
        {
            character.SafeInvoke(owner => owner.ApplySlow(duration, BrokenAnimationSpeed));
        }

        SoundManager.Instance.SafeInvoke(manager => manager.PlaySFX(breakSoundName));
        NotifyBreakGauge();
        OnBroken?.Invoke(duration);
        return true;
    }

    /// <summary>공격력 대비 한 번의 피해로 계산해, 성장 정도와 무관하게 강한 단발 스킬일수록 많이 채웁니다.</summary>
    private float CalculateBreakPower(DamageEvent damageEvent, StatusComponent attackerStatus)
    {
        float attack = attackerStatus.SafeInvoke(status => status.GetStatusValue(StatusType.ATTACK));
        float power = breakPower * Mathf.Pow(Mathf.Max(0f, damageEvent.BaseDamage) / Mathf.Max(1f, attack), SingleHitExponent);
        return power * GetBreakMultiplier(damageEvent);
    }

    /// <summary>실제로 깎은 체력을 최대 체력 대비 비율로 환산합니다. 보호막이 막은 피해는 포함하지 않습니다.</summary>
    private float CalculateHealthBreakPower(DamageEvent damageEvent, float healthDamage)
    {
        float healthRatio = IsBossGrade() ? bossBreakHealthRatio : eliteBreakHealthRatio;
        float maximumHealth = GetComponent<HealthPointComponent>().SafeInvoke(health => health.GetMaxHP);
        if (healthRatio <= 0f || maximumHealth <= 0f)
        {
            return 0f;
        }

        // 기본 게이지를 기준으로 삼아, 다시 브레이크할 때는 늘어난 게이지만큼 더 깎아야 합니다.
        float power = BaseBreakGauge * Mathf.Max(0f, healthDamage) / (maximumHealth * healthRatio);
        return power * GetBreakMultiplier(damageEvent);
    }

    /// <summary>넉백, 강한 경직, 저스트 회피 강화와 스킬별 배율을 두 계산 방식에 똑같이 적용합니다.</summary>
    private float GetBreakMultiplier(DamageEvent damageEvent)
    {
        float multiplier = damageEvent.hitData?.BreakMultiplier ?? 1f;
        if (damageEvent.Reaction == HitReactionType.Knockback)
        {
            multiplier *= KnockbackBreakBonus;
        }
        else if (damageEvent.Reaction == HitReactionType.Heavy)
        {
            multiplier *= HeavyBreakBonus;
        }
        if (damageEvent.IsJustEvadeCounter)
        {
            multiplier *= justEvadeBreakMultiplier;
        }

        return multiplier;
    }

    /// <summary>브레이크 중에는 남은 시간을, 평소에는 한동안 맞지 않은 게이지 감소를 표시합니다.</summary>
    private void UpdateBreak(float deltaTime)
    {
        if (DeadMode)
        {
            return;
        }
        if (IsBroken)
        {
            NotifyBreakGauge();
            return;
        }
        if (breakGauge <= 0f)
        {
            return;
        }

        breakDecayDelayRemaining -= deltaTime;
        if (breakDecayDelayRemaining > 0f)
        {
            return;
        }

        breakGauge = Mathf.Max(0f, breakGauge - breakDecayPerSecond * deltaTime);
        NotifyBreakGauge();
    }

    private void OnBreakEnded(BaseEffect effect)
    {
        effect.OnRemovedUI -= OnBreakEnded;
        if (ReferenceEquals(breakEffect, effect) == false)
        {
            return;
        }

        breakEffect = null;
        NotifyBreakGauge();
    }

    /// <summary>풀에서 다시 꺼낸 개체가 이전 전투의 게이지와 횟수를 이어받지 않게 합니다.</summary>
    private void ResetBreak()
    {
        if (breakEffect != null)
        {
            breakEffect.OnRemovedUI -= OnBreakEnded;
            breakEffect = null;
        }

        breakGauge = 0f;
        breakDecayDelayRemaining = 0f;
        breakCount = 0;
        BreakGainMultiplier = 1f;
        BreakDurationBonus = 0f;
        // 보스 체력바는 캐릭터별로 재사용되므로 비워 둡니다. 엘리트의 머리 위 게이지는 다음 등장 때 숨깁니다.
        if (IsBossGrade())
        {
            NotifyBreakGauge();
        }
    }

    private void NotifyBreakGauge()
    {
        bool isBroken = IsBroken;
        float ratio = isBroken
            ? Mathf.Clamp01(breakEffect.RemainingTime / Mathf.Max(0.01f, breakEffect.Duration))
            : Mathf.Clamp01(breakGauge / Mathf.Max(0.01f, RequiredBreakGauge));
        if (IsBossGrade() == false)
        {
            GetComponent<HealthPointComponent>().SafeInvoke(health => health.SetBreakGauge(ratio, isBroken));
            return;
        }

        if (breakHud == null)
        {
            breakHud = Resources.Load<SO_HUDHandler>("SO_HUDHandler");
        }
        breakHud.SafeInvoke(handler => handler.OnChangedValue_BossBreak(character, ratio, isBroken));
    }
}
