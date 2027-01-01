using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;

public sealed class SkillComponent : ActionComponent
{
    private string currentSlotName = string.Empty;
    // 전투방의 행동 속도는 이동과 다음 행동 준비에만 반영하고 공격 예고 시간은 보존합니다.
    internal float StageActionRate = 1f;
    private bool isPlayerOwner;
    private bool isMonsterOwner;

    [SerializeField, Min(0f)] private float subActionCancelCooldown = 7f;

    [Header("Sub Action Charge (플레이어 전용)")]
    [SerializeField, Min(0), Tooltip("연속으로 사용할 수 있는 회피 횟수입니다. 0이면 제한하지 않습니다.")]
    private int subActionMaxCharges = 2;
    [SerializeField, Min(0f), Tooltip("회피 1회를 다시 충전하는 시간(초)입니다. 공격속도와 쿨다운 감소가 회피 쿨다운과 같은 비율로 적용됩니다.")]
    private float subActionRechargeTime = 1.2f;

    private int usedSubActionCharges;
    private float subActionRechargeRemaining;
    private float subActionRechargeDuration;

    /// <summary>남은 회피 충전이 없어 재충전을 기다리는 상태입니다.</summary>
    public bool IsSubActionOutOfCharges => isPlayerOwner && subActionMaxCharges > 0 && usedSubActionCharges >= subActionMaxCharges;

    private float subActionCancelCooldownRemaining;
    public float SubActionCancelCooldownRemaining
    {
        get
        {
            return subActionCancelCooldownRemaining;
        }
    }
    public float SubActionCancelCooldownDuration
    {
        get
        {
            return subActionCancelCooldown;
        }
    }
    public bool IsSubActionCancelOnCooldown
    {
        get
        {
            return subActionCancelCooldownRemaining > 0f;
        }
    }

    // Guard and other defensive modules can share the same per-cast restriction.
    public bool AllowsDefensiveBenefits
    {
        get
        {
            return string.IsNullOrEmpty(currentSlotName) || skillSlotTable == null ||
                    skillSlotTable.TryGetValue(currentSlotName, out var active) == false ||
                    active == null || active.IsActive == false || active.Runtime.Cast.AllowsDefensiveBenefits;
        }
    }

    // 장착 스킬 정보
    private Dictionary<string, ActiveSkill> skillSlotTable;

    /// <summary>현재 조작 중인 스킬의 시전·충전 표시 정보를 반환합니다.</summary>
    public bool TryGetCastProgress(out string skillName, out float progress)
    {
        return TryGetCastProgress(out skillName, out progress, out _);
    }

    public bool TryGetCastProgress(out string skillName, out float progress, out bool fullyCharged)
    {
        fullyCharged = false;
        skillName = string.Empty;
        progress = 0f;
        if (string.IsNullOrEmpty(currentSlotName) || skillSlotTable == null ||
            skillSlotTable.TryGetValue(currentSlotName, out var skill) == false || skill == null ||
            skill.TryGetCastProgress(out progress) == false)
        {
            return false;
        }
        skillName = skill.Name;
        fullyCharged = skill.isWaitingForRelease && skill.IsCasting == false &&
            Module_RequireFullCharge.IsFullyCharged(skill);
        return true;
    }

    /// <summary>동시 사용 스킬을 제외한 현재 행동의 시전 대기 여부입니다.</summary>
    public bool IsCurrentSkillCasting
    {
        get
        {
            return string.IsNullOrEmpty(currentSlotName) == false && skillSlotTable != null &&
                skillSlotTable.TryGetValue(currentSlotName, out var skill) &&
                skill != null && skill.IsActive && skill.IsCasting;
        }
    }

    /// <summary>충전 대기 중에만 적용하는 이동 배율입니다. 0이면 기존 이동 제한을 유지합니다.</summary>
    public float ChargingMovementSpeedMultiplier
    {
        get
        {
            if (string.IsNullOrEmpty(currentSlotName) || skillSlotTable == null ||
                skillSlotTable.TryGetValue(currentSlotName, out var skill) == false ||
                skill == null || skill.IsActive == false || skill.isWaitingForRelease == false || skill.IsEnding)
            {
                return 0f;
            }

            return Mathf.Clamp01(skill.Runtime.Cast.ChargeMovementSpeedMultiplier);
        }
    }

    // 어떤 인터페이스든 구현체를 저장
    private readonly Dictionary<Type, object> capabilityTable = new();


    public event Action<bool> OnSkillUse;
    /// <summary>회피로 진행 중인 기술을 캔슬해 캔슬 쿨다운이 시작된 순간 알립니다.</summary>
    public event Action OnSubActionCancel;
    public event Action OnBasicAttackBulletReloaded;

    /// <summary>기본 공격 모듈이 실제로 탄환을 보충한 경우에만 알립니다.</summary>
    public void NotifyBasicAttackBulletReloaded()
    {
        OnBasicAttackBulletReloaded?.Invoke();
    }
    public event Action<SkillSlot, ActiveSkill> OnActiveSkillChanged;
    public event Action<SkillSlot, bool> OnActiveSkillCooldownChanged;
    public event Action<SkillSlot, float, float> OnActiveSkillCooldownUpdated;


    private void Awake()
    {
        ResolveOwner();

        Awake_SkillSlotTable();
    }


    private void Awake_SkillSlotTable()
    {
        skillSlotTable ??= new Dictionary<string, ActiveSkill>
        {
            {
                "DEFAULT", null
            },

            {
                "SLOT1", null
            },
            {
                "SLOT2", null
            },
            {
                "SLOT3", null
            },
            {
                "SLOT4", null
            },
            {
                nameof(SkillSlot.SubAction), null
            },
        };
    }


    protected override void OnDisable()
    {
        StageActionRate = 1f;
        if (skillSlotTable != null)
        {
            foreach (var skill in skillSlotTable.Values)
            {
                skill?.EndSkill(false);
            }
        }

        currentSlotName = string.Empty;
        subActionCancelCooldownRemaining = 0f;
        usedSubActionCharges = 0;
        subActionRechargeRemaining = 0f;
        base.EndDoAction();
        base.OnDisable();
    }

    public void CancelCurrentSkill()
    {
        if (skillSlotTable != null && skillSlotTable.TryGetValue(currentSlotName, out var skill))
        {
            skill?.EndSkill();
        }
    }

    public void CompleteSkillAction(ActiveSkill completedSkill)
    {
        if (string.IsNullOrEmpty(currentSlotName) ||
            skillSlotTable.TryGetValue(currentSlotName, out var current) == false ||
            ReferenceEquals(current, completedSkill) == false)
        {
            return;
        }

        var character = rootObject != null ? rootObject.GetComponent<Character>() : null;
        if (character != null && InAction)
        {
            character.End_DoAction();
        }
        else
        {
            EndDoAction();
        }
    }

    private void FixedUpdate()
    {
        if (skillSlotTable == null)
        {
            return;
        }

        foreach (KeyValuePair<string, ActiveSkill> pair in skillSlotTable)
        {
            if (pair.Value == null)
            {
                continue;
            }

            pair.Value.FixedUpdate(Time.fixedDeltaTime);
        }
    }


    private void Update()
    {
        subActionCancelCooldownRemaining = Mathf.Max(0f, subActionCancelCooldownRemaining - Time.deltaTime);
        UpdateSubActionCharge(Time.deltaTime);
        if (skillSlotTable == null)
        {
            return;
        }

        foreach (KeyValuePair<string, ActiveSkill> pair in skillSlotTable)
        {
            ActiveSkill skill = pair.Value;

            // 스킬이 비어있으면 처리하지 않음
            if (skill == null)
            {
                continue;
            }

            // Dictionary Key를 SkillSlot으로 변환
            bool hasHudSlot = Enum.TryParse(pair.Key, out SkillSlot currentSlot);
            if (hasHudSlot == false && isMonsterOwner == false)
            {
                continue;
            }

            // 스킬 로직 업데이트
            skill.Update(Time.deltaTime);

            skill.Update_Cooldown(Time.deltaTime * StageActionRate);
            if (hasHudSlot == false)
            {
                continue;
            }
            GetDisplayedCooldown(currentSlot, skill, out float remaining, out _);
            NotifyCooldownState(currentSlot, skill, remaining > 0f);
            if (remaining > 0f)
            {
                NotifyCooldownProgress(currentSlot, skill);
            }
        }
    }

    /// <summary>사용한 회피를 한 번씩 순서대로 다시 충전합니다.</summary>
    private void UpdateSubActionCharge(float deltaTime)
    {
        if (usedSubActionCharges <= 0)
        {
            return;
        }

        subActionRechargeRemaining -= deltaTime;
        if (subActionRechargeRemaining > 0f)
        {
            return;
        }

        usedSubActionCharges--;
        subActionRechargeRemaining = usedSubActionCharges > 0 ? subActionRechargeDuration : 0f;
    }

    private void SpendSubActionCharge(ActiveSkill skill)
    {
        if (isPlayerOwner == false || subActionMaxCharges <= 0)
        {
            return;
        }

        subActionRechargeDuration = subActionRechargeTime * skill.CooldownRatio;
        if (usedSubActionCharges == 0)
        {
            subActionRechargeRemaining = subActionRechargeDuration;
        }
        usedSubActionCharges++;
    }

    /// <summary>쿨다운 감소 레코드가 회피 재충전에도 같은 비율로 적용되게 합니다.</summary>
    public void ReduceSubActionRecharge(float ratio)
    {
        subActionRechargeRemaining *= Mathf.Clamp01(1f - ratio);
    }

    private void NotifyCooldownState(
        SkillSlot slot,
        ActiveSkill skill,
        bool? isCooldown = null,
        bool notifyProgressImmediately = false)
    {
        if (skill == null)
        {
            return;
        }

        GetDisplayedCooldown(slot, skill, out float remaining, out _);
        bool value = isCooldown ?? remaining > 0f;

        // The shared HUD channel has no owner key. AI slots must stay local.
        if (isPlayerOwner)
        {
            SkillManager.Instance.SafeInvoke(v =>
            v.NotifySkillCooldownState(slot, value));
        }

        OnActiveSkillCooldownChanged?.Invoke(slot, value);

        if (value && notifyProgressImmediately)
        {
            NotifyCooldownProgress(slot, skill);
        }
    }

    private void NotifyCooldownState(string slotName, ActiveSkill skill)
    {
        if (Enum.TryParse(slotName, out SkillSlot slot))
        {
            NotifyCooldownState(slot, skill, notifyProgressImmediately: true);
        }
    }

    private void NotifyCooldownProgress(SkillSlot slot, ActiveSkill skill)
    {
        if (skill == null)
        {
            return;
        }

        GetDisplayedCooldown(slot, skill, out float remaining, out float duration);
        if (isPlayerOwner)
        {
            SkillManager.Instance.SafeInvoke(v =>
            v.NotifySkillCooldown(slot, remaining, duration));
        }

        OnActiveSkillCooldownUpdated?.Invoke(slot, remaining, duration);
    }


    /// <summary>Show cancel recovery separately from the sub-action's own reuse timer.</summary>
    public void GetDisplayedCooldown(SkillSlot slot, ActiveSkill skill, out float remaining, out float duration)
    {
        if (slot == SkillSlot.SubAction && IsSubActionCancelOnCooldown)
        {
            remaining = subActionCancelCooldownRemaining;
            duration = subActionCancelCooldown;
            return;
        }
        if (slot == SkillSlot.SubAction && IsSubActionOutOfCharges)
        {
            remaining = subActionRechargeRemaining;
            duration = subActionRechargeDuration;
            return;
        }
        remaining = skill?.CurrentCooldown ?? 0f;
        duration = skill?.MaxCooldown ?? 0f;
    }

    ///////////////////////////////////////////////////////////////////////////
    #region CAPABILITY

    // 기능 등록
    public void RegisterCapability<T>(T capability)
        where T : class
    {
        var type = typeof(T);

        if (capabilityTable.ContainsKey(type))
        {
            capabilityTable[type] = capability;
        }
        else
        {
            capabilityTable.Add(type, capability);
        }
    }


    // 기능 조회
    public T GetCapability<T>()
        where T : class
    {
        var type = typeof(T);

        if (capabilityTable.TryGetValue(
                type,
                out object value))
        {
            return (T)value;
        }

        return null;
    }


    // 기능 해제
    public void UnregisterCapability<T>()
    {
        var type = typeof(T);

        if (capabilityTable.ContainsKey(type))
        {
            capabilityTable.Remove(type);
        }
    }

    #endregion


    ///////////////////////////////////////////////////////////////////////////
    #region SKILL

    public void ReleaseSkill(string slot)
    {
        if (currentSlotName != slot)
        {
            return;
        }

        if (skillSlotTable.TryGetValue(
                slot,
                out ActiveSkill skill))
        {
            skill?.OnReleaseKey();
        }
    }


    protected override async UniTaskVoid ManualActionRoutine(
        CancellationToken token)
    {
        try
        {
            // DoAction starts this routine before Cast initializes the skill.
            await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: token);
            BeginDoAction();

            if (string.IsNullOrEmpty(currentSlotName) ||
                skillSlotTable.TryGetValue(
                    currentSlotName,
                    out ActiveSkill currentSkill) == false ||
                currentSkill == null)
            {
                EndDoAction();
                return;
            }

            // 캐스팅 종료 대기
            while (currentSkill.IsCasting)
            {
                await UniTask.Yield(
                    PlayerLoopTiming.Update,
                    cancellationToken: token);
            }


            while (true)
            {
                if (currentSkill.IsActive == false)
                {
                    break;
                }

                int phaseVersion = currentSkill.PhaseVersion;
                int phaseIndex =
                    currentSkill.PhaseIndex;

                // 범위를 벗어나면 종료
                if (phaseIndex < 0 ||
                    phaseIndex >= currentSkill.MaxPhaseCount)
                {
                    break;
                }

                bool hasAnimation =
                    currentSkill.HasActionData(
                        phaseIndex);


                // Animation이 있는 경우 선딜레이
                if (hasAnimation)
                {
                    await UniTask.Delay(
                        TimeSpan.FromSeconds(0.2f),
                        cancellationToken: token);
                }


                // A timer/loop may have restarted the same index during the await.
                if (currentSkill.IsCurrentPhase(phaseVersion) == false)
                {
                    continue;
                }

                BeginJudgeAttack(null);
                if (currentSkill.IsCurrentPhase(phaseVersion) == false)
                {
                    continue;
                }

                EndJudgeAttack(null);
                if (currentSkill.IsCurrentPhase(phaseVersion) == false)
                {
                    continue;
                }


                // 현재 Phase가 스스로 종료되는지 확인
                bool isSelfControlled =
                    currentSkill.DoesPhaseControlItself(
                        phaseIndex);

                if (isSelfControlled)
                {
                    while (currentSkill != null && currentSkill.IsActive &&
                           currentSkill.PhaseVersion == phaseVersion)
                    {
                        await UniTask.Yield(
                            PlayerLoopTiming.Update,
                            cancellationToken: token);
                    }

                    continue;
                }


                // 일반 Phase
                if (hasAnimation)
                {
                    await UniTask.Delay(
                        TimeSpan.FromSeconds(0.3f),
                        cancellationToken: token);
                }
                else
                {
                    await UniTask.Yield(
                        PlayerLoopTiming.Update,
                        cancellationToken: token);
                }


                if (currentSkill.IsCurrentPhase(phaseVersion) == false)
                {
                    continue;
                }

                // 현재 Phase가 마지막인지 확인
                if (currentSkill.PhaseIndex >=
                    currentSkill.MaxPhaseCount - 1)
                {
                    break;
                }


                // 다음 Phase로 이동
                currentSkill.EndPhaseAndNext();

                await UniTask.Yield(
                    PlayerLoopTiming.Update,
                    cancellationToken: token);
            }

            EndDoAction();
        }
        catch (OperationCanceledException)
        {
            // 정상적인 스킬 취소
        }
        catch (Exception e)
        {
            Debug.LogError(
                $"<color=red>스킬 실행 중 치명적 에러</color>\n{e}");

            EndDoAction();
        }
    }


    private bool CanUseSlot(string slotName)
    {
        if (ObjectPooler.IsPrewarming || SceneLoadingController.IsLoading)
        {
            return false;
        }

        // 죽기 직전에 눌러 둔 공격이 사망 동작을 끊고 실행되지 않게 합니다.
        if (rootObject != null && rootObject.TryGetComponent<StateComponent>(out var ownerState) && ownerState.DeadMode)
        {
            return false;
        }

        if (slotName != nameof(SkillSlot.SubAction))
        {
            return true;
        }

        if (isActiveAndEnabled == false)
        {
            return false;
        }

        var character = rootObject != null ? rootObject.GetComponent<Character>() : null;
        var state = rootObject != null ? rootObject.GetComponent<StateComponent>() : null;
        return character != null && character.isActiveAndEnabled &&
               state != null && (state.IdleMode || state.ActionMode) &&
               currentSlotName != nameof(SkillSlot.SubAction) &&
               (rootObject.GetComponent<LaunchComponent>()?.IsLaunching ?? false) == false;
    }

    public bool CanUseSkill(string skillName)
    {
        if (CanUseSlot(skillName) && skillSlotTable != null && skillSlotTable.TryGetValue(
                skillName,
                out var skill))
        {
            return skill != null &&
                   (skillName != nameof(SkillSlot.SubAction) || IsSubActionOutOfCharges == false) &&
                   skill.HasEnoughMana() &&
                   skill.IsOnCooldown == false && skill.IsActive == false && skill.IsCasting == false && skill.IsEnding == false &&
                   (InAction == false || skill.CanUseConcurrently ||
                    (skillName == nameof(SkillSlot.SubAction) && IsSubActionCancelOnCooldown == false));
        }

        return false;
    }


    // SkillSlot을 이용한 스킬 장착
    public void SetActiveSkill(
        SkillSlot slot,
        ActiveSkill skill)
    {
        SetActiveSkill(
            slot.ToString(),
            skill);

        // SkillComponent 자체 이벤트
        OnActiveSkillChanged?
            .Invoke(
                slot,
                skill);

        // Only the player's registration belongs in the shared HUD cache.
        if (isPlayerOwner)
        {
            SkillManager.Instance?
            .NotifyActiveSkillChanged(
                slot,
                skill);
        }
    }


    /// <summary>공격을 입력하기 전 조준 표시에 사용할 현재 무기의 기본 공격입니다.</summary>
    public ActiveSkill BasicAttackForAim
    {
        get
        {
            if (skillSlotTable != null && skillSlotTable.TryGetValue(nameof(SkillSlot.Default), out var basic))
            {
                return basic;
            }

            return null;
        }
    }

    public bool TryGetRegisteredActiveSkill(
        SkillSlot slot,
        out ActiveSkill skill)
    {
        skill = null;

        // 기본 공격은 내부 전용 슬롯
        if (slot != SkillSlot.SubAction && (slot < SkillSlot.SLOT1 ||
            slot > SkillSlot.SLOT4))
        {
            return false;
        }

        return skillSlotTable.TryGetValue(
                   slot.ToString(),
                   out skill) &&
               skill != null;
    }


    // 실제 스킬 등록
    public void SetActiveSkill(
        string slotName,
        ActiveSkill skill)
    {
        ResolveOwner();
        Awake_SkillSlotTable();
        if (skill != null && rootObject == null)
        {
            Debug.LogError("[SkillComponent] Character owner is missing.", this);
            return;
        }
        if (skillSlotTable.TryGetValue(slotName, out var previousSkill) && ReferenceEquals(previousSkill, skill) == false)
        {
            previousSkill?.EndSkill();
        }

        if (skillSlotTable.ContainsKey(slotName))
        {
            skillSlotTable[slotName] = skill;
        }
        else
        {
            skillSlotTable.Add(
                slotName,
                skill);
        }

        if (skill != null)
        {
            skill.IsBasicAttack = slotName == SkillSlot.Default.ToString();
            skill.IsSubAction = slotName == SkillSlot.SubAction.ToString();
        }

        skillSlotTable[slotName]?.SetOwner(rootObject);
        skillSlotTable[slotName]?.InitializedData();
    }

    private void ResolveOwner()
    {
        var character = GetComponentInParent<Character>(true);
        rootObject = character != null ? character.gameObject : null;
        isPlayerOwner = character is Player;
        isMonsterOwner = character is Enemy;
    }


    // 슬롯에 등록된 스킬 사용
    public void UseSkill(
        SkillSlot slot,
        int phaseIndex = -1)
    {
        UseSkill(
            slot.ToString(),
            phaseIndex);
    }


    public void UseSkill(
        string slotName,
        int phaseIndex = -1)
    {
        if (CanUseSlot(slotName) == false || skillSlotTable == null || skillSlotTable.TryGetValue(
                slotName,
                out var skill) == false ||
            skill == null)
        {
            return;
        }


        int startPhaseIndex = phaseIndex < 0 ? 0 : phaseIndex;
        if (startPhaseIndex >= skill.MaxPhaseCount)
        {
            return;
        }

        if (skill.HasEnoughMana() == false)
        {
            OnSkillUse?.Invoke(false);
            return;
        }


        // 동시 사용 가능 스킬
        if (skill.CanUseConcurrently)
        {
            if (skill.IsOnCooldown || skill.IsActive || skill.IsCasting || skill.IsEnding)
            {
                return;
            }

            skill.Cast(startPhaseIndex);
            NotifyCooldownState(slotName, skill);

            ExecuteConcurrentSkillAsync(
                skill).Forget();

            return;
        }


        if (CanUseSkill(slotName) == false)
        {
            OnSkillUse?.Invoke(false);
            return;
        }


        bool isSubAction = slotName == nameof(SkillSlot.SubAction);
        bool isActionCancel = isSubAction && InAction;
        if (slotName == nameof(SkillSlot.SubAction))
        {
            // Clear buffered attacks before cancellation can publish its end event.
            rootObject.GetComponent<ComboComponent>()?.CancelForSubAction();
            if (isActionCancel)
            {
                CancelCurrentSkill();
            }

            if (InAction)
            {
                return;
            }
        }

        currentSlotName = slotName;

        OnSkillUse?.Invoke(true);

        base.DoAction();

        skill.Cast(startPhaseIndex, isActionCancel);
        if (isSubAction && skill.IsActive)
        {
            SpendSubActionCharge(skill);
        }
        // Movement and defense retain their normal reuse rules; only action cancellation waits seven seconds.
        if (isActionCancel && skill.IsActive)
        {
            subActionCancelCooldownRemaining = Mathf.Max(0f, subActionCancelCooldown);
            OnSubActionCancel?.Invoke();
        }

        NotifyCooldownState(slotName, skill);


        if (useAnimationEvents && skill.HasActionData(
                skill.PhaseIndex) == false)
        {
            SimulateAnimationEventsAsync(
                skill).Forget();
        }
    }


    private async UniTaskVoid SimulateAnimationEventsAsync(ActiveSkill skill)
    {
        if (skill == null || skill.IsActive == false)
        {
            return;
        }

        CancellationToken lifetime = skill.SkillToken;
        try
        {
            while (skill.IsCasting)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: lifetime);
            }

            if (skill.IsActive == false || lifetime.IsCancellationRequested || skill.DoesPhaseControlItself(skill.PhaseIndex))
            {
                return;
            }

            int version = skill.PhaseVersion;
            CancellationToken phaseToken = skill.PhaseToken;
            await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: phaseToken);
            if (skill.IsCurrentPhase(version) == false)
            {
                return;
            }

            skill.Begin_JudgeAttack(null);
            await UniTask.Delay(TimeSpan.FromSeconds(0.1f), cancellationToken: phaseToken);
            if (skill.IsCurrentPhase(version) == false)
            {
                return;
            }

            skill.End_JudgeAttack(null);
            await UniTask.Delay(TimeSpan.FromSeconds(0.1f), cancellationToken: phaseToken);
            if (skill.IsCurrentPhase(version))
            {
                EndDoAction();
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (lifetime.IsCancellationRequested == false)
            {
                skill.EndSkill();
            }
        }
    }

    private async UniTaskVoid ExecuteConcurrentSkillAsync(ActiveSkill skill)
    {
        if (skill == null || skill.IsActive == false)
        {
            return;
        }

        CancellationToken lifetime = skill.SkillToken;
        try
        {
            while (skill.IsCasting)
            {
                await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken: lifetime);
            }

            while (skill.IsActive && lifetime.IsCancellationRequested == false)
            {
                if (skill.DoesPhaseControlItself(skill.PhaseIndex))
                {
                    return;
                }

                int version = skill.PhaseVersion;
                CancellationToken phaseToken = skill.PhaseToken;
                skill.Begin_JudgeAttack(null);
                if (skill.IsCurrentPhase(version) == false)
                {
                    continue;
                }

                skill.End_JudgeAttack(null);
                if (skill.IsCurrentPhase(version) == false)
                {
                    continue;
                }

                await UniTask.Delay(TimeSpan.FromSeconds(0.1f), cancellationToken: phaseToken);
                if (skill.IsCurrentPhase(version))
                {
                    skill.EndPhaseAndNext();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception error)
        {
            Debug.LogException(error);
            if (lifetime.IsCancellationRequested == false)
            {
                skill.EndSkill(false);
            }
        }
    }
    #endregion


    ///////////////////////////////////////////////////////////////////////////
    #region ACTION

    public override void StartAction()
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.StartAction();

        skillSlotTable[currentSlotName]
            ?.Start_DoAction();
    }


    public override void BeginDoAction()
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.BeginDoAction();

        skillSlotTable[currentSlotName]
            ?.Begin_DoAction();

        OnBeginDoAction?.Invoke();

        // SkillManager를 통해 전달
        SkillManager.Instance?
            .NotifySkillUseBegin();
    }


    public override void EndDoAction()
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        ActiveSkill skill =
            skillSlotTable[currentSlotName];

        skill?.End_DoAction();

        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        if (skill != null &&
            skill.IsActive)
        {
            return;
        }

        base.EndDoAction();

        currentSlotName = string.Empty;

        OnEndDoAction?.Invoke();

        // SkillManager를 통해 전달
        SkillManager.Instance?
            .NotifySkillUseEnd();
    }


    public override void BeginJudgeAttack(
        AnimationEvent e)
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.BeginJudgeAttack(e);

        skillSlotTable[currentSlotName]
            ?.Begin_JudgeAttack(e);
    }


    public override void EndJudgeAttack(
        AnimationEvent e)
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.EndJudgeAttack(e);

        skillSlotTable[currentSlotName]
            ?.End_JudgeAttack(e);
    }


    public override void PlaySound()
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.PlaySound();

        skillSlotTable[currentSlotName]
            ?.Play_Sound();
    }


    public override void PlayCameraShake()
    {
        if (string.IsNullOrEmpty(currentSlotName))
        {
            return;
        }

        base.PlayCameraShake();

        skillSlotTable[currentSlotName]
            ?.Play_CameraShake();
    }

    #endregion


    ///////////////////////////////////////////////////////////////////////////
    #region NOTIFY

    public void NotifyBulletInit(int bulletCount)
    {
        SkillManager.Instance.SafeInvoke(v =>
        v.NotifyMagicBulletLoad(
                bulletCount));

    }


    public void NotifyMagicBulletChanged(
        Queue<BulletData> bullets)
    {
        SkillManager.Instance.SafeInvoke(v =>
        v.NotifyMagicBulletChanged(
                bullets));
    }

    #endregion
}
