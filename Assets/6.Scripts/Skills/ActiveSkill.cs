using Cysharp.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.AI;


public enum SkillPhase
{
    Start = 0,
    Casting,
    Action,
    Finish,
    MAX,
}

[System.Serializable]
public abstract class ActiveSkill
    : Skill
    , ICooldownable
{
    [Header("Skill Action")]
    public ActionData actionData;

    [Header("Damage Data")]
    public DamageData damageData;
    public bool IsBasicAttack
    {
        get;
        internal set;
    }

    public bool IsSubAction
    {
        get;
        internal set;
    }

    [Header("Option List")]
    public List<int> bonusOptionList;

    protected int phaseIndex;
    protected List<PhaseSkill> phaseList;
    protected PhaseSkill phaseSkill;
    protected float currentCooldown;

    protected GameObject ownerObject;
    protected Character ownerCharacter;
    public Character Owner
    {
        get
        {
            return ownerCharacter;
        }
    }
    protected WeaponController weaponController;
    protected SkillComponent skillComponent;
    protected StateComponent state;
    protected StatusComponent status;
    public StatusComponent Status
    {
        get
        {
            return status;
        }
    }

    protected List<GameObject> trackedEffects = new List<GameObject>();
    private readonly List<GameObject> skillTrackedEffects = new();
    private readonly HashSet<object> completionHolds = new();
    private bool completionRequested;

    // Normal completion can wait for parallel work; EndSkill remains immediate cancellation.
    public Action HoldCompletion()
    {
        if (IsActive == false || IsEnding)
        {
            return () =>
            {
            };
        }

        var key = new object();
        completionHolds.Add(key);
        return () =>
        {
            if (completionHolds.Remove(key) == false)
            {
                return;
            }

            if (completionRequested && completionHolds.Count == 0 && IsActive && IsEnding == false)
            {
                EndSkill();
            }
        };
    }

    public void CompleteWhenReady(bool notifyOwner = true)
    {
        if (IsActive == false || IsEnding)
        {
            return;
        }

        if (completionHolds.Count > 0)
        {
            completionRequested = true;
        }
        else
        {
            EndSkill(notifyOwner);
        }
    }

    /// <summary>
    /// AI가 사용할 때 해당 스킬 패턴의 기준을 정리하는 값
    /// </summary>
    protected float range = 0.0f;
    public float Range
    {
        get
        {
            return range;
        }
    }

    public bool IsOnCooldown
    {
        get
        {
            return currentCooldown > 0;
        }
    }
    protected float limitCooldown;
    protected float maxCooldown;
    protected float castingTime;
    protected float currentCastingTime;
    private float castingStartedAt;
    private float castAttackSpeed = 1f;
    protected bool isCasting = false;
    protected int expectedAnimEventPhaseIndex = 0;
    public bool isWaitingForRelease = false;

    /// <summary>캐스팅이 끝나기 전에 키를 뗐는지 여부입니다. 캐스팅 뒤에 조준하는 스킬이 바로 확정할 때 사용합니다.</summary>
    public bool ReleasedDuringCast
    {
        get;
        private set;
    }
    private double? chargeStartTime;
    private float initialCharge;

    public bool IsCasting
    {
        get
        {
            return isCasting;
        }
        set
        {
            isCasting = value;
        }
    }
    public event Action<ActiveSkill> OnCastingCompleted;

    /// <summary>실제 시전·충전 시간에서 HUD 진행률을 계산합니다.</summary>
    public bool TryGetCastProgress(out float progress)
    {
        progress = 0f;
        if (IsActive == false || IsEnding || concurrentCast)
        {
            return false;
        }
        if (isCasting && currentCastingTime > 0f)
        {
            progress = Mathf.Clamp01((Time.time - castingStartedAt) / currentCastingTime);
            return true;
        }
        if (isWaitingForRelease && Runtime.Cast.MaxChargeTime > 0f)
        {
            progress = Runtime.Cast.ChargeProgress;
            return true;
        }
        return false;
    }
    public float CurrentCooldown
    {
        get
        {
            return currentCooldown;
        }
    }
    public float MaxCooldown
    {
        get
        {
            return maxCooldown;
        }
    }
    public SkillRuntimeContext Runtime
    {
        get;
        protected set;
    } = new SkillRuntimeContext();
    public bool IsPhaseRunning
    {
        get;
        protected set;
    }
    public int MaxPhaseCount
    {
        get
        {
            return (phaseList != null && phaseList.Count > 0) ? phaseList.Count : 1;
        }
    }
    public int PhaseIndex
    {
        get
        {
            return phaseIndex;
        }
        set
        {
            phaseIndex = value;
        }
    }
    // 이 스킬이 다른 행동 중에도 쓸 수 있는 '즉발/동시 사용' 스킬인가?
    public bool isConcurrentSkill = false;
    private bool concurrentCast;
    public virtual bool CanUseConcurrently => isConcurrentSkill;
    // 각 페이즈별로 애니메이션 유무를 미리 저장해둘 캐싱 배열
    private bool[] cachedActionDataFlags;

    // 모듈들의 비동기 타이머를 관리할 토큰 소스
    protected CancellationTokenSource phaseCts;
    private CancellationTokenSource skillCts;
    public CancellationToken SkillToken
    {
        get
        {
            return skillCts?.Token ?? new CancellationToken(true);
        }
    }
    public CancellationToken PhaseToken
    {
        get
        {
            return phaseCts?.Token ?? new CancellationToken(true);
        }
    }
    public bool IsActive
    {
        get;
        private set;
    }
    public bool IsEnding
    {
        get;
        private set;
    }
    public float PhaseElapsedTime
    {
        get;
        private set;
    }
    public int PhaseVersion
    {
        get;
        private set;
    }
    private bool enteringPhase;
    private int pendingPhaseIndex = -1;
    private int transitionFrame = -1;
    private int transitionsThisFrame;

    public bool IsValidPhaseIndex(int index)
    {
        return phaseList != null && index >= 0 && index < phaseList.Count;
    }
    public bool IsInstantPhase(int index)
    {
        return IsValidPhaseIndex(index) && phaseList[index].isInstant;
    }
    public bool IsCurrentPhase(int version)
    {
        return IsActive && IsEnding == false && IsPhaseRunning && PhaseVersion == version;
    }

    protected readonly ActiveSkillData activeSkillData;
    internal readonly SO_ActiveSkillData AimSettings;
    internal PlayerInputComponent AimInput
    {
        get;
        private set;
    }
    private readonly float manaCost;
    public float ManaCost => manaCost;

    /// <summary>플레이어의 유료 스킬만 마나를 확인하며 AI와 무료 스킬은 기존 동작을 유지합니다.</summary>
    public bool HasEnoughMana()
    {
        if (ownerCharacter is not Player || manaCost == 0f)
        {
            return true;
        }

        return ownerCharacter.SafeInvoke(character => character.GetComponent<ManaComponent>())
            .SafeInvoke(mana => mana.CanSpendMana(manaCost));
    }

    /// <summary>후속 페이즈나 투사체가 아닌 시전 시작 시점에만 마나를 한 번 소비합니다.</summary>
    private bool TrySpendCastMana()
    {
        if (ownerCharacter is not Player || manaCost == 0f)
        {
            return true;
        }

        return ownerCharacter.SafeInvoke(character => character.GetComponent<ManaComponent>())
            .SafeInvoke(mana => mana.TrySpendMana(manaCost));
    }

    public ActiveSkill(SO_SkillData skillData)
        : base(skillData)
    {

        if (skillData is SO_ActiveSkillData activeSkillData)
        {
            AimSettings = activeSkillData;
            manaCost = activeSkillData.manaCost;
            phaseList = activeSkillData.phaseList;
            this.isConcurrentSkill = activeSkillData.isConcurrentSkill;
            LevelDatas = activeSkillData.levelDatas;

            if (LevelDatas.Count > 0)
            {
                ApplyLevelData(LevelDatas[0]);
            }
        }
    }

    public override void SetLevel(int level)
    {
        base.SetLevel(level);

        int index = GetSkillLevel();

        if (LevelDatas.Count > 0)
        {
            ApplyLevelData(LevelDatas[index]);
        }
    }

    protected virtual void ApplyLevelData(SkillLevelData levelData)
    {
        int overLevel = Mathf.Max(0, skillLevel - LevelDatas.Count - 1);

        range = levelData.range;

        limitCooldown = levelData.limitMinCooldown;
        maxCooldown = levelData.cooldown;
        castingTime = levelData.castingTime;

        damageData = CreateDamageSnapshot(levelData.damageData);
        // TODO : 레벨이 초과된 상태라면 데미지를 추가부여할지 ...
        //damageData.baseDamage = damageData.baseDamage * (1f + overLevel * 0.1f);
        //damageData.statCoefficient = damageData.statCoefficient + overLevel * 0.05f;


        bonusOptionList = levelData.bonusOptionList;
    }

    /// <summary>기본 공격 구분을 포함한 런타임 피해 스냅샷을 생성합니다.</summary>
    public DamageData CreateDamageSnapshot(DamageData source)
    {
        DamageData snapshot = source != null ? source.Clone() : new DamageData();
        snapshot.IsBasicAttack = IsBasicAttack;
        snapshot.IsSubAction = IsSubAction;
        snapshot.IsJustEvadeCounter = Runtime?.Combat != null && Runtime.Combat.IsJustEvadeCounter;
        snapshot.SkillTags = Keywords;
        return snapshot;
    }

    public virtual void NotifyMovement(SkillTriggerTime timing, float elapsed = 0f)
    {
    }

    public virtual void SetOwner(GameObject gameObject)
    {
        if (gameObject == null || gameObject.GetComponent<Character>() == null)
        {
            ownerObject = null;
            ownerCharacter = null;
            Debug.LogWarning($"[Skill] {Name}: SetOwner requires a Character.");
            return;
        }
        ownerObject = gameObject;
        ownerCharacter = gameObject.GetComponent<Character>();
        state = gameObject.GetComponent<StateComponent>();
        status = gameObject.GetComponent<StatusComponent>();

        if (ownerObject.TryGetComponent(out IWeaponUser user))
        {
            weaponController = user.GetWeaponController();
        }

        skillComponent = ownerObject.GetComponent<SkillComponent>();

        actionData?.Initialize();

        CacheActionDataFlags();
    }

    private void CacheActionDataFlags()
    {
        if (phaseList == null)
        {
            return;
        }

        // 페이즈 개수만큼 배열을 만듭니다.
        cachedActionDataFlags = new bool[phaseList.Count];

        for (int i = 0; i < phaseList.Count; i++)
        {
            // 아까 만들었던 그 복잡한 2중 검사 로직을 여기서 '딱 한 번만' 돌립니다.
            cachedActionDataFlags[i] = CalculateHasActionData(i);
        }
    }

    private bool CalculateHasActionData(int index)
    {
        var phase = phaseList[index];

        if (phase.isInstant)
        {
            return false;
        }

        if (actionData != null && string.IsNullOrEmpty(actionData.SubStateName) == false)
        {
            return true;
        }

        if (phase.modules != null)
        {
            foreach (var module in phase.modules)
            {
                if (module != null && module.HasAnimationData())
                {
                    return true;
                }
            }
        }
        return false;
    }

    public bool HasActionData(int index)
    {
        if (cachedActionDataFlags != null && index >= 0 && index < cachedActionDataFlags.Length)
        {
            // 루프? 검사? 아무것도 안 합니다. 그냥 미리 구해둔 정답지를 제출합니다! O(1)
            return cachedActionDataFlags[index];
        }
        return false;
    }

    protected void SetCurrentPhaseSkill(int phaseIndex)
    {
        if (phaseIndex < 0 || phaseIndex >= phaseList.Count)
        {
            return;
        }

        IsPhaseRunning = true;
        this.phaseIndex = phaseIndex;
        phaseSkill = phaseList[phaseIndex];
    }

    public void InitializedData()
    {
        int index = GetSkillLevel();
        if (LevelDatas.Count <= 0)
        {
            return;
        }

        ApplyLevelData(LevelDatas[index]);

        maxCooldown = LevelDatas[index].cooldown;
        limitCooldown = LevelDatas[index].limitMinCooldown;

        currentCastingTime = castingTime;
    }

    private void SetCooldown()
    {
        float recordCooldownMultiplier = status != null ? status.GetCooldownMultiplier() : 1f;
        maxCooldown = Mathf.Max(0f, limitCooldown, Runtime.Base.Cooldown * recordCooldownMultiplier / castAttackSpeed);
        maxCooldown *= Mathf.Max(0f, Runtime.Cast.CooldownMultiplier);
        currentCooldown = maxCooldown;
    }

    private void ApplyAttackSpeedTiming()
    {
        float speed = status != null ? status.GetStatusValue(StatusType.ATTACKSPEED) : 1f;
        castAttackSpeed = float.IsNaN(speed) || float.IsInfinity(speed) ? 1f : Mathf.Max(0.01f, speed);
        if (Runtime.Cast.CastingTime > 0f)
        {
            Runtime.Cast.CastingTime /= castAttackSpeed;
        }

        if (status != null)
        {
            Runtime.Cast.CastingTime /= Mathf.Max(0.01f, 1f + status.GetStatusValue(StatusType.CAST_SPEED_BONUS));
            // 피해 커브의 충전 기준 시간은 유지하고 누적 속도를 높여 최대 위력도 빨리 도달하게 합니다.
            float chargeTimeRatio = Mathf.Clamp01(1f - status.GetStatusValue(StatusType.CHARGE_TIME_REDUCTION));
            if (chargeTimeRatio <= 0f)
            {
                Runtime.Cast.IsInstantCast = true;
            }
            else
            {
                Runtime.Cast.ChargeSpeedMultiplier /= chargeTimeRatio;
            }
        }

        Runtime.Cast.MaxCastingTime = Runtime.Cast.CastingTime;
    }

    /// <summary>현재 남은 쿨다운을 비율만큼 줄입니다.</summary>
    public void ReduceRemainingCooldown(float ratio)
    {
        currentCooldown *= Mathf.Clamp01(1f - ratio);
    }

    public void Update_Cooldown(float deltaTime)
    {
        currentCooldown = Mathf.Max(0f, currentCooldown - Mathf.Max(0f, deltaTime));
    }

    public void Cast(int startPhaseIndex = 0, bool isActionCancel = false, bool suppressDefensiveBenefits = false)
    {
        if (ownerCharacter == null || ObjectPooler.IsPrewarming || SceneLoadingController.IsLoading)
        {
            return;
        }

        if (IsOnCooldown || isCasting || IsActive || IsEnding)
        {
            return;
        }

        if (phaseList == null || startPhaseIndex < 0 || startPhaseIndex >= phaseList.Count)
        {
            return;
        }

        if (TrySpendCastMana() == false)
        {
            return;
        }

        CancelToken(ref phaseCts);
        CancelToken(ref skillCts);
        skillCts = ownerCharacter != null
            ? CancellationTokenSource.CreateLinkedTokenSource(ownerCharacter.GetCancellationTokenOnDestroy())
            : new CancellationTokenSource();
        concurrentCast = CanUseConcurrently;
        if (concurrentCast == false)
        {
            ownerCharacter.Visual?.BeginActionAnimationScope();
        }
        IsActive = true;
        phaseCts = CancellationTokenSource.CreateLinkedTokenSource(SkillToken);

        // 새 사용은 이전 종료 경로에 남은 페이즈를 이어받지 않습니다.
        phaseIndex = startPhaseIndex;
        expectedAnimEventPhaseIndex = startPhaseIndex;
        phaseSkill = phaseList[startPhaseIndex];
        IsPhaseRunning = false;

        SetRunTimeContext();
        Runtime.Cast.IsActionCancel = isActionCancel;
        AimInput = null;
        if (ownerCharacter is Player && concurrentCast == false && AimSettings != null &&
            AimSettings.aimAngle > 0f && AimSettings.aimDistance > 0f)
        {
            AimInput = ownerCharacter.GetComponent<PlayerInputComponent>();
            AimInput.SafeInvoke(input => input.BeginAim(this));
        }
        Runtime.Cast.SuppressDefensiveBenefits = suppressDefensiveBenefits;

        if (isCasting == false)
        {
            SkillUseEvent evt = new SkillUseEvent
            {
                Skill = this,
                SkillID = this.skillID,
                SkillName = this.skillName,
                Owner = this.ownerCharacter
            };

            PassiveSystem ps = AppManager.Instance.SafeInvoke(v => v.GetPassiveSystem());
            ps?.BroadcastOnSkillCast(evt, this.Runtime);
        }

        if (IsBasicAttack == false && IsSubAction == false && SpawnsDamageObject())
        {
            JustEvadeEffect.ConsumeForCast(ownerCharacter, Runtime);
        }

        isWaitingForRelease = false;
        ReleasedDuringCast = false;
        chargeStartTime = null;

        PrepareCasting();
        if (IsActive == false || IsEnding)
        {
            return;
        }

        ApplyAttackSpeedTiming();

        if (Runtime.Cast.CastingTime > 0f)
        {
            isCasting = true;
            castingStartedAt = Time.time;
            currentCastingTime = Runtime.Cast.CastingTime;
            WaitForCastingAsync(Runtime.Cast.CastingTime, SkillToken).Forget();
        }
        else
        {
            BeginSkillAction();
        }

        // 쿨타임
        SetCooldown();
        // 사용이 성립한 시점에만 충전하며 탄환 생성이나 후속 페이즈에서는 중복 지급하지 않습니다.
        ownerCharacter.SafeInvoke(character => character.GetComponent<GuideDrone>())
            .SafeInvoke(drone => drone.OnSkillUsed(this));
    }

    /// <summary>
    /// 이번 시전에서 바로 피해를 주는 스킬인지 구분합니다. 보호막 스킬과,
    /// 소환 내내 강화가 남는 어시스트 웨폰은 한 번짜리 강화 버프를 소모하지 않습니다.
    /// </summary>
    private bool SpawnsDamageObject()
    {
        foreach (PhaseSkill phase in phaseList)
        {
            if (phase?.modules != null && phase.modules.Exists(module => module is Module_SpawnObject spawn &&
                spawn.spawnObj.SafeInvoke(prefab => prefab.GetComponent<AssistDrone>() != null) == false))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>레코드와 능력치가 반영된 재사용 시간의 기본값 대비 비율입니다.</summary>
    public float CooldownRatio
    {
        get
        {
            float baseCooldown = LevelDatas != null && LevelDatas.Count > 0 ? LevelDatas[GetSkillLevel()].cooldown : 0f;
            return baseCooldown > 0f ? maxCooldown / baseCooldown : 1f;
        }
    }

    protected virtual void PrepareCasting()
    {
    }

    private async UniTaskVoid WaitForCastingAsync(float duration, CancellationToken token)
    {
        bool isCancelled = await UniTask.Delay(
            TimeSpan.FromSeconds(duration),
            cancellationToken: token).SuppressCancellationThrow();

        if (isCancelled || token.IsCancellationRequested || IsActive == false)
        {
            return;
        }

        isCasting = false;
        currentCastingTime = 0f;
        BeginSkillAction();
        OnCastingCompleted?.Invoke(this);
    }

    /// <summary>타격 판정이 나온 뒤의 남은 동작만 빠르게 재생해 후딜레이를 줄입니다. 선딜레이와 발사 시점은 바뀌지 않습니다.</summary>
    protected void BeginRecoveryPlayback()
    {
        if (concurrentCast || AimSettings == null || AimSettings.recoveryTimeMultiplier >= 1f)
        {
            return;
        }

        float speed = 1f / Mathf.Max(0.1f, AimSettings.recoveryTimeMultiplier);
        ownerCharacter.SafeInvoke(character => character.Visual).SafeInvoke(visual => visual.SetRecoverySpeedMultiplier(speed));
    }

    /// <summary>페이즈나 스킬이 끝나면 재생 속도를 원래대로 되돌립니다.</summary>
    protected void EndRecoveryPlayback()
    {
        if (concurrentCast)
        {
            return;
        }

        ownerCharacter.SafeInvoke(character => character.Visual).SafeInvoke(visual => visual.SetRecoverySpeedMultiplier(1f));
    }

    private void BeginSkillAction()
    {
        if (concurrentCast)
        {
            EnterPhase(PhaseIndex);
            return;
        }

        if (ownerObject.TryGetComponent<NavMeshAgent>(out var agent) && agent.isActiveAndEnabled)
        {
            agent.updateRotation = false;
            agent.isStopped = true;
            agent.velocity = Vector3.zero;
        }

        if (state != null)
        {
            state.SetActionMode();
        }

        EnterPhase(PhaseIndex);
    }

    private void SetRunTimeContext()
    {
        int index = GetSkillLevel();

        Runtime = new SkillRuntimeContext();

        if (LevelDatas.Count > 0)
        {
            // Base
            Runtime.Base = new BaseValues
            {
                PatternCount = LevelDatas[index].spawnCount,
                PatternAngle = LevelDatas[index].angle,
                TotalShots = 0,

                Damage = LevelDatas[index].damageData,
                Range = LevelDatas[index].range,
                Cooldown = LevelDatas[index].cooldown,
            };

            // Cast
            Runtime.Cast = new CastContext
            {
                CastingTime = LevelDatas[index].castingTime,
                MaxCastingTime = LevelDatas[index].castingTime,
                MaxChargeTime = LevelDatas[index].chargeTime,
            };
        }

        // Spawn
        Runtime.Spawn = new SpawnContext
        {
            SearchRadius = 0f,
            ChainCount = 0,
            ExplosionRadius = 0f,
            Lifetime = LevelDatas.Count > 0 ? LevelDatas[index].duration : 0f,
            TargetPositions = new List<Vector3>(),
        };

        // Combat
        Runtime.Combat = new CombatContext
        {
            PatternCountBonus = 0,
            PatternAngleBonus = 0f,
            TotalShotsBonus = 0,
            FireIntervalMultiplier = 1.0f,
            BonusMultipiler = 1.0f,
            CriticalDamageMultiplier = 1.5f,
            IsCritical = false,
        };

        Runtime.Modifier = new ModifierContext();
    }

    public virtual void Update(float deltaTime)
    {
        if (IsActive == false || IsEnding)
        {
            return;
        }

        if (IsPhaseRunning)
        {
            PhaseElapsedTime += Mathf.Max(0f, deltaTime);
        }

        if (isWaitingForRelease)
        {
            RefreshCharge();

            if (Runtime.Cast.IsInstantCast ||
               (Runtime.Cast.AutoFireOnMaxCharge &&
               Runtime.Cast.ChargedTime >= Runtime.Cast.MaxChargeTime))
            {
                // 플레이어가 물리적으로 마우스를 떼지 않았어도, 내부적으로 뗀 것으로 간주하고 강제 실행!
                Debug.Log($"Active skill released by runtime");
                OnReleaseKey();
            }
        }
    }

    public virtual void FixedUpdate(float fixedDeltaTime)
    {

    }

    public virtual void EndPhaseAndNext()
    {
        if (IsActive == false || IsEnding || isCasting || IsPhaseRunning == false)
        {
            return;
        }

        if (IsValidPhaseIndex(phaseIndex + 1))
        {
            ChangePhase(phaseIndex + 1);
        }
        else
        {
            CompleteWhenReady();
        }
    }

    public void JumpToPhase(int index)
    {
        ChangePhase(index);
    }

    public bool ChangePhase(int index)
    {
        if (IsActive == false || IsEnding || isCasting || IsPhaseRunning == false || IsValidPhaseIndex(index) == false)
        {
            return false;
        }

        EnterPhase(index);
        return true;
    }

    public bool RestartCurrentPhase()
    {
        if (IsActive == false || IsEnding || isCasting || IsPhaseRunning == false)
        {
            return false;
        }

        EnterPhase(phaseIndex);
        return true;
    }

    // Change/restart both retire the previous generation before notifying new modules.
    private void EnterPhase(int index)
    {
        if (IsActive == false || IsEnding || IsValidPhaseIndex(index) == false)
        {
            return;
        }

        completionRequested = false;
        pendingPhaseIndex = index;
        if (enteringPhase)
        {
            return;
        }

        enteringPhase = true;
        try
        {
            while (pendingPhaseIndex >= 0 && IsActive && IsEnding == false)
            {
                if (transitionFrame != Time.frameCount)
                {
                    transitionFrame = Time.frameCount;
                    transitionsThisFrame = 0;
                }
                if (++transitionsThisFrame > 64)
                {
                    Debug.LogError($"[{Name}] Too many phase transitions in one frame. Check instant phase cycles.");
                    EndSkill();
                    break;
                }
                int next = pendingPhaseIndex;
                pendingPhaseIndex = -1;
                CancelToken(ref phaseCts);
                if (IsPhaseRunning)
                {
                    OnPhaseExited();
                }

                ClearTrackedEffects();
                Runtime.Hit.End();
                phaseCts = CancellationTokenSource.CreateLinkedTokenSource(SkillToken);
                PhaseVersion++;
                PhaseElapsedTime = 0f;
                isWaitingForRelease = false;
                expectedAnimEventPhaseIndex = next;
                SetCurrentPhaseSkill(next);
                OnPhaseEntered();
                ExecutePhase(next);
            }
        }
        finally
        {
            enteringPhase = false;

        }
    }

    protected bool HasPendingPhaseChange
    {
        get
        {
            return pendingPhaseIndex >= 0;
        }
    }
    protected virtual void OnPhaseEntered()
    {
    }
    protected virtual void OnPhaseExited()
    {
    }
    protected virtual void OnSkillEnding()
    {
    }
    protected virtual void ExecutePhase(int index)
    {
    }

    private static void CancelToken(ref CancellationTokenSource source)
    {
        var previous = source;
        source = null;
        if (previous == null)
        {
            return;
        }

        previous.Cancel();
        previous.Dispose();
    }
    protected abstract void ApplyEffects();     // 개별 효과 적용


    /// <summary>충전 단계 진입 시점과 모디파이어로 선충전된 양을 기록한다.</summary>
    public void BeginCharge(float fallbackTime)
    {
        var cast = Runtime.Cast;
        if (cast.MaxChargeTime <= 0f)
        {
            cast.MaxChargeTime = Mathf.Max(0f, fallbackTime);
        }

        initialCharge = cast.ChargedTime;
        chargeStartTime = Time.timeAsDouble;
        isWaitingForRelease = true;
    }

    /// <summary>키 해제가 업데이트보다 먼저 들어와도 같은 시각의 충전량으로 판정한다.</summary>
    private void RefreshCharge()
    {
        if (chargeStartTime.HasValue == false)
        {
            return;
        }

        var cast = Runtime.Cast;
        float elapsed = Mathf.Max(0f, (float)(Time.timeAsDouble - chargeStartTime.Value));
        cast.ChargedTime = Mathf.Min(cast.MaxChargeTime, initialCharge + elapsed * cast.ChargeSpeedMultiplier);
    }

    /// <summary>키를 놓은 시점의 충전량으로 다음 단계를 실행한다.</summary>
    public virtual void OnReleaseKey()
    {
        if (isCasting)
        {
            ReleasedDuringCast = true;
        }

        // 차징 중(0페이즈)일 때 키를 뗐다면?
        if (isWaitingForRelease)
        {
            RefreshCharge();
            AimInput.SafeInvoke(input => input.LockChargeAim(this));
            isWaitingForRelease = false;

            // 💡 즉발(Instant) 모듈이 켜졌을 때만 '풀차징' 보너스를 강제로 줍니다.
            if (Runtime.Cast.IsInstantCast)
            {
                Runtime.Cast.ChargedTime = Runtime.Cast.MaxChargeTime;
            }

            EndPhaseAndNext();
        }
    }


    //현재 페이즈가 장판처럼 "스스로 페이즈를 끝내는" 능력이 있는지 확인.
    public bool DoesPhaseControlItself(int index)
    {
        if (index < 0 || index >= phaseList.Count)
        {
            return false;
        }

        return (Runtime.ActivePhaseLoop != null && Runtime.PhaseLoopTargetIndex == index) || phaseList[index].DoesPhaseControlItself();
    }

    // 모듈이 무언가를 소환하면 여기에 신고(등록)하게 만듭니다.
    public void AddTrackedEffect(GameObject effect, bool untilSkillEnd = false)
    {
        if (untilSkillEnd)
        {
            if (effect != null && skillTrackedEffects.Contains(effect) == false)
            {
                skillTrackedEffects.Add(effect);
            }

            return;
        }
        if (effect != null && trackedEffects.Contains(effect) == false)
        {
            trackedEffects.Add(effect);
        }
    }

    public virtual void Start_DoAction()
    {

    }

    public void RemoveTrackedEffect(GameObject effect)
    {
        trackedEffects.Remove(effect);
        skillTrackedEffects.Remove(effect);
    }
    public virtual void Begin_DoAction()
    {

    }
    // Animation completion is not necessarily skill completion (charge/loop/timer phases).
    public virtual void End_DoAction()
    {
        if (IsActive == false || IsEnding || isCasting)
        {
            return;
        }

        if (IsPhaseRunning && DoesPhaseControlItself(phaseIndex))
        {
            return;
        }

        CompleteWhenReady(false);
    }

    private void ClearTrackedEffects()
    {
        var effects = trackedEffects.ToArray();
        trackedEffects.Clear();
        foreach (var effect in effects)
        {
            if (effect != null && effect.activeInHierarchy)
            {
                effect.SetActive(false);
            }
        }
    }

    public void EndSkill(bool notifyOwner = true)
    {
        if (IsActive == false || IsEnding)
        {
            return;
        }

        IsEnding = true;
        completionRequested = false;
        completionHolds.Clear();
        pendingPhaseIndex = -1;
        try
        {
            CancelToken(ref phaseCts);
            CancelToken(ref skillCts);
            OnSkillEnding();
            if (IsPhaseRunning)
            {
                OnPhaseExited();
            }

            ClearTrackedEffects();
            var remainingEffects = skillTrackedEffects.ToArray();
            skillTrackedEffects.Clear();
            foreach (var effect in remainingEffects)
            {
                if (effect != null && effect.activeInHierarchy)
                {
                    effect.SetActive(false);
                }
            }

            Runtime.Hit.End();
            Runtime.ResetPhaseLoopCounts();
            IsPhaseRunning = false;
            IsActive = false;
            isCasting = false;
            currentCastingTime = 0f;
            isWaitingForRelease = false;
            pendingPhaseIndex = -1;
            phaseIndex = 0;
            expectedAnimEventPhaseIndex = 0;
            phaseSkill = null;
            PhaseElapsedTime = 0f;
            if (ownerCharacter != null && ownerCharacter.TryGetComponent<SkillVFXComponent>(out var vfx))
            {
                vfx.RemoveSkillEffects(this);
            }

            if (concurrentCast == false && ownerObject != null)
            {
                var agent = ownerObject.GetComponent<NavMeshAgent>();
                if (agent != null && agent.isActiveAndEnabled)
                {
                    agent.updateRotation = true;
                    agent.isStopped = false;
                }
                // A canceled movement-locking skill must not leave the next action rooted.
                if (ownerObject.TryGetComponent<MovementComponent>(out var movement) &&
                    (ownerObject.GetComponent<StatusEffectComponent>()?.GetMovableCondition() ?? true))
                {
                    movement.Move();
                }

                if (state != null && state.DamagedMode == false && state.DeadMode == false && state.StopMode == false)
                {
                    state.SetIdleMode();
                }
            }
            if (notifyOwner && concurrentCast == false && skillComponent != null)
            {
                skillComponent.CompleteSkillAction(this);
            }
        }
        finally
        {
            IsEnding = false;

        }
    }
    public virtual void Begin_JudgeAttack(AnimationEvent e)
    {
        if (ownerCharacter != null)
        {
            ownerCharacter.BroadcastAttack(actionData, ownerCharacter);
        }
    }
    public virtual void End_JudgeAttack(AnimationEvent e)
    {
    }

    public virtual void Play_Sound()
    {
        actionData?.Play_Sound();
    }
    public virtual void Play_CameraShake()
    {
        actionData?.Play_CameraShake();
    }
}
