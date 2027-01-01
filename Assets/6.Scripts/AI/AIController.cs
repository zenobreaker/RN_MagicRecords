using System.Collections.Generic;
using Unity.Behavior;
using UnityEngine;
using UnityEngine.AI;

public enum AICombatStyle
{
    RANGE,     // 원거리 유지형 (쿨타임이어도 최대 거리에서 대기. 다가오면 근접 공격으로 방어)
    HYBRID,  // 하이브리드 돌진형 (원거리 쏘고 쿨타임이면, 즉시 근접 공격하러 달려감)
}

[RequireComponent(typeof(PerceptionComponent))]
[RequireComponent(typeof(AIBehaviourComponent))]
public class AIController : MonoBehaviour
{
    [Header("AI Settings")]
    [SerializeField] private AICombatStyle combatStyle = AICombatStyle.RANGE;
    [SerializeField] private float defaultStopRange = 1.5f;
    [Tooltip("전용 패턴 순서가 없는 몬스터가 공격을 마친 뒤 다음 공격까지 확보하는 최소 빈틈입니다.")]
    [SerializeField, Min(0f)] private float monsterRecoveryDuration = 0.5f;
    [Tooltip("몬스터가 피격 반응을 마친 뒤 추격과 새 공격을 쉬는 시간입니다.")]
    [SerializeField, Min(0f)] private float hitRecoveryDuration = 0.5f;

    [Header("Group Combat")]
    [SerializeField] private MonsterGroupSettings groupSettings = new();

    [SerializeField] protected List<PatternEntry> patternEntries = new();

    [Header("Ordered Monster Patterns")]
    [Tooltip("비어 있으면 기존 우선순위 AI를 사용합니다. 지정한 몬스터만 순서대로 공격합니다.")]
    [SerializeField] private string[] patternOrder = System.Array.Empty<string>();
    [SerializeField] private string[] latePatternOrder = System.Array.Empty<string>();
    [Tooltip("체력·쿨타임 조건을 만족할 때 기본 순서 사이에 사용하는 추가 패턴입니다. 대기 중에는 기본 순서를 진행합니다.")]
    [SerializeField] private string[] supplementalPatternSlots = System.Array.Empty<string>();
    [SerializeField, Range(0f, 1f)] private float latePatternHealth = 0.5f;
    private int orderedPatternIndex;
    private bool latePatternActive;
    private bool patternsInitialized;
    private Enemy enemy;
    private MovementComponent movement;
    private float recoveryRemaining;

    public bool IsMonsterAI => enemy != null;

    private bool IsMonsterHitReaction => IsMonsterAI && state != null &&
        (state.DamagedMode || (combatStyle == AICombatStyle.HYBRID && state.CurrentHitReaction != HitReactionType.None));

    public bool IsCombatMovementBlocked => IsMonsterAI &&
        (isActiveAndEnabled == false || bgAgent == null || bgAgent.isActiveAndEnabled == false ||
         state == null || state.IdleMode == false || skill.SafeInvoke(value => value.InAction) ||
         IsMonsterHitReaction || recoveryRemaining > 0f);

    protected AIContext context;

    protected BehaviorGraphAgent bgAgent;
    protected PerceptionComponent perception;
    protected AIBehaviourComponent aiBehaivour;
    protected StateComponent state;
    protected SkillComponent skill;
    protected WeaponComponent weapon;

    private PatternEntry currentPattern;
    private PatternEntry waveRush;

    private bool usesAttackTokens;
    private MonsterAttackTokens attackTokens;
    private GameObject tokenTarget;
    private MonsterGroupMovement groupMovement;
    private float fieldRange;
    private float approachDeadline;
    private const float ApproachTimeout = 2f;
    private const float ApproachMargin = 0.5f;
    private const float FocusCooldownRate = 1.6f;

    /// <summary>토큰을 쓰는 몬스터는 행동 트리 대신 무리 이동이 위치를 정합니다.</summary>
    public bool UsesGroupMovement => attackTokens != null && groupMovement != null;

    /// <summary>풀 반환 시 다음 개체에 공격 권한과 자리를 넘깁니다.</summary>
    private void OnDisable()
    {
        ReleaseAttackToken();
        groupMovement?.Leave();
        movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
        attackTokens = null;
        tokenTarget = null;
    }

    /// <summary>접근 중이거나 공격 중인 토큰을 반환하고 대기 거리를 복원합니다.</summary>
    private void ReleaseAttackToken()
    {
        attackTokens?.Release(this);
        approachDeadline = 0f;
        fieldRange = defaultStopRange;
    }

    /// <summary>연출 전투의 지정 대상을 인식 대상보다 우선합니다. 풀 반환 시 해제합니다.</summary>
    public void SetForcedTarget(GameObject target)
    {
        perception.SafeInvoke(value => value.SetForcedTarget(target));
        aiBehaivour.SafeInvoke(ai => ai.SetTarget(target));
    }

    /// <summary>체력과 관계없이 후반 패턴 순서로 전환합니다. 풀에서 재등장하면 기본 순서로 돌아갑니다.</summary>
    public void SwitchToLatePatterns()
    {
        if (latePatternOrder.Length == 0)
        {
            return;
        }

        latePatternActive = true;
        orderedPatternIndex = 0;
    }

    /// <summary>지정한 슬롯의 패턴을 AI가 선택할 수 있는지 설정합니다.</summary>
    public void SetPatternUsable(string slotName, bool usable)
    {
        PatternEntry entry = patternEntries.Find(pattern => pattern.slotName == slotName);
        entry?.SetruntimeIsUse(usable);
    }

    public StateComponent State
    {
        get
        {
            return state;
        }
    }

    protected virtual void Awake()
    {
        bgAgent = GetComponent<BehaviorGraphAgent>();
        perception = GetComponent<PerceptionComponent>();
        aiBehaivour = GetComponent<AIBehaviourComponent>();
        state = GetComponent<StateComponent>();
        skill = GetComponent<SkillComponent>();
        weapon = GetComponent<WeaponComponent>();
        enemy = GetComponent<Enemy>();
        movement = GetComponent<MovementComponent>();

        context = new AIContext(this.gameObject);
    }

    protected void Start()
    {
        foreach (PatternEntry entry in patternEntries)
        {
            AddPattern(entry);
        }
        if (IsMonsterAI && patternOrder.Length == 0)
        {
            waveRush = patternEntries.Find(entry => entry.slotName == "waveRush");
            usesAttackTokens = waveRush != null || patternEntries.Exists(entry => entry.requiresMeleeToken);
            if (usesAttackTokens && movement != null && TryGetComponent<NavMeshAgent>(out var agent))
            {
                groupMovement = new MonsterGroupMovement(transform, movement, agent, groupSettings);
            }
        }
        patternsInitialized = true;

        if (skill != null)
        {
            skill.OnEndDoAction += OnSkillActionEnded;
        }
    }

    /// <summary>패턴별 쿨타임을 유지하고 일반 AI의 연속 공격 사이에 최소 빈틈을 둡니다.</summary>
    private void OnSkillActionEnded()
    {
        if (currentPattern == null)
        {
            return;
        }

        ReleaseAttackToken();
        currentPattern.ResetCondition(resetCooldown: IsMonsterAI);
        currentPattern = null;
        if (IsMonsterAI && patternOrder.Length == 0 && isActiveAndEnabled)
        {
            recoveryRemaining = Mathf.Max(recoveryRemaining, monsterRecoveryDuration);
            movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
        }
    }

    /// <summary>행동 종료 콜백을 해제합니다.</summary>
    private void OnDestroy()
    {
        if (skill != null)
        {
            skill.OnEndDoAction -= OnSkillActionEnded;
        }
    }

    public void Update()
    {
        if (SceneLoadingController.IsLoading || ObjectPooler.IsPrewarming)
        {
            return;
        }

        UpdateContext();
        float actionDelta = Time.deltaTime * skill.SafeInvoke(component => component.StageActionRate, 1f);
        if (IsMonsterHitReaction)
        {
            // 경직 중에는 회복 시간을 소모하지 않아, 경직이 끝난 직후 다시 달려들지 않습니다.
            recoveryRemaining = Mathf.Max(recoveryRemaining, hitRecoveryDuration);
        }
        else
        {
            recoveryRemaining = Mathf.Max(0f, recoveryRemaining - actionDelta);
        }

        if (IsMonsterAI)
        {
            // 전투 매니저가 지정한 대상은 시야 밖에서도 유지합니다. 유효하지 않은 대상만 해제합니다.
            if (aiBehaivour.SafeInvoke(value => value.GetTarget()) != context.Target)
            {
                aiBehaivour.SafeInvoke(value => value.SetTarget(context.Target));
            }
            if (attackTokens != null && IsCombatMovementBlocked &&
                (state == null || state.DeadMode || skill == null || skill.InAction == false))
            {
                ReleaseAttackToken();
            }

            if (IsCombatMovementBlocked || context.Target == null)
            {
                movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
            }
        }

        if (aiBehaivour != null)
        {
            // 💡 쿨타임 상황과 무관하게, 이 몬스터의 '전투 포지션'을 세팅.
            float targetRange = GetEngagementRange();
            aiBehaivour.SetAttackDistance(targetRange);
        }

        // 탐조등에 발각된 대상에게는 무리 전체의 공격이 더 자주 돌아옵니다.
        float patternTime = actionDelta;
        if (attackTokens != null && attackTokens.IsFocused)
        {
            patternTime *= FocusCooldownRate;
        }

        foreach (var pattern in patternEntries)
        {
            pattern.Update(patternTime, context);
        }

        // 모든 몬스터는 긴 배회와 별개로 준비된 공격을 검사합니다. 쿨타임과 후딜은 DoAction에서 보장합니다.
        if (patternsInitialized && (IsMonsterAI || patternOrder.Length > 0) && context.Target != null)
        {
            DoAction();
        }

        UpdateGroupMovement();

        if (IsMonsterAI || perception == null || aiBehaivour == null)
        {
            return;
        }

        if (aiBehaivour.GetCanMove() == false)
        {
            return;
        }

        if (aiBehaivour.GetTarget() == null)
        {
            GameObject target = perception.GetTarget();
            aiBehaivour.SetTarget(target);
        }
    }

    /// <summary>공격 차례인 개체는 접근시키고 나머지는 대상을 둘러싸 대기시킵니다.</summary>
    private void UpdateGroupMovement()
    {
        if (UsesGroupMovement == false)
        {
            return;
        }
        if (context.Target == null || state == null || state.DeadMode)
        {
            groupMovement.Leave();
            return;
        }

        bool attacking = approachDeadline > 0f;
        // 원거리 공격은 자리에서 바로 쏠 수 있도록 사거리보다 조금 안쪽에 섭니다.
        float radius = attacking || fieldRange <= defaultStopRange ? fieldRange : fieldRange - ApproachMargin;
        groupMovement.Join(attackTokens.Formation, radius);
        if (IsCombatMovementBlocked)
        {
            groupMovement.Hold();
            return;
        }

        groupMovement.Tick(context.TargetPosition, radius, attacking);
    }

    private void ExecutePattern(PatternEntry patternEntry)
    {
        if (patternEntry == null)
        {
            return;
        }

        currentPattern = patternEntry;
        currentPattern?.UsePattern();

        if (IsMonsterAI)
        {
            movement.SafeInvoke(value => value.SetDirection(Vector2.zero));
        }

        skill.UseSkill(patternEntry.slotName.ToUpper());
    }

    public void DoAction()
    {
        if (SceneLoadingController.IsLoading || ObjectPooler.IsPrewarming)
        {
            return;
        }
        if (IsMonsterAI && (patternsInitialized == false || IsCombatMovementBlocked))
        {
            return;
        }
        // 상태가 Idle이 아니면 실행 불가 (기절, 피격 등 방어)
        if (state != null && state.IdleMode == false)
        {
            return;
        }

        // 이미 평타를 치고 있거나 스킬을 쓰는 중(InAction)이라면,
        // 새로운 패턴을 찾거나 덮어쓰지 않고 즉시 리턴합니다!
        if (skill == null || skill.InAction)
        {
            return;
        }

        UpdateContext();
        if (IsMonsterAI && context.Target == null)
        {
            return;
        }
        if (patternOrder.Length > 0)
        {
            ExecuteOrderedPattern();
            return;
        }
        if (attackTokens != null)
        {
            SelectFieldAttack();
            return;
        }

        foreach (var pattern in patternEntries)
        {
            if (pattern.CheckUsePattern(context) &&
                skill.CanUseSkill(pattern.slotName.ToUpper()))
            {
                ExecutePattern(pattern);
                break;
            }
        }
    }

    /// <summary>대기 중에는 기존 배회 반경을 넓히고, 허가된 개체만 근접 사거리까지 접근합니다.</summary>
    private void SelectFieldAttack()
    {
        float distance = Vector3.Distance(context.SelfPosition, context.TargetPosition);
        fieldRange = combatStyle == AICombatStyle.RANGE ? GetMaxRange() : defaultStopRange;

        if (approachDeadline > 0f && Time.time >= approachDeadline)
        {
            ReleaseAttackToken();
            return;
        }

        foreach (var pattern in patternEntries)
        {
            bool rush = pattern == waveRush;
            if (rush && (distance < defaultStopRange - ApproachMargin || attackTokens.CanRush == false))
            {
                continue;
            }
            if (pattern.IsReadyToUse(context) == false || skill.CanUseSkill(pattern.slotName.ToUpper()) == false)
            {
                continue;
            }

            float range = pattern.GetAttackRange();
            bool inRange = pattern.CheckUsePattern(context);
            if (rush == false && pattern.requiresMeleeToken == false)
            {
                if (inRange)
                {
                    ReleaseAttackToken();
                    ExecutePattern(pattern);
                    return;
                }

                if (combatStyle == AICombatStyle.HYBRID && fieldRange == defaultStopRange)
                {
                    fieldRange = range;
                }
                continue;
            }

            if (rush && inRange == false)
            {
                // 원거리형도 돌진이 준비되면 평소 사격 거리에서 돌진 거리까지 접근합니다.
                fieldRange = range;
                continue;
            }
            float waitingRange = Mathf.Max(defaultStopRange, UsesGroupMovement ? groupMovement.SlotRadius : 0f);
            if (inRange == false && (combatStyle == AICombatStyle.RANGE || distance > waitingRange + ApproachMargin))
            {
                continue;
            }
            if (attackTokens.TryReserve(this) == false)
            {
                return;
            }
            if (inRange == false)
            {
                if (approachDeadline == 0f)
                {
                    approachDeadline = Time.time + ApproachTimeout;
                }
                fieldRange = range;
                return;
            }

            approachDeadline = 0f;
            attackTokens.BeginAttack(this, rush);
            ExecutePattern(pattern);
            if (skill.InAction == false)
            {
                ReleaseAttackToken();
            }
            return;
        }

        attackTokens.Release(this);
        approachDeadline = 0f;
    }

    /// <summary>현재 공격을 마친 뒤 체력 구간에 맞는 고정 순서로 다음 패턴을 선택합니다.</summary>
    private void ExecuteOrderedPattern()
    {
        if (patternsInitialized == false || context.Target == null)
        {
            return;
        }

        bool useLate = latePatternOrder.Length > 0 && context.CurrentHP <= latePatternHealth;
        if (useLate && latePatternActive == false)
        {
            latePatternActive = true;
            orderedPatternIndex = 0;
        }

        PatternEntry supplemental = GetReadySupplementalPattern();
        if (supplemental != null && supplemental.CheckUsePattern(context))
        {
            ExecutePattern(supplemental);
            return;
        }

        string[] order = latePatternActive ? latePatternOrder : patternOrder;
        string slot = order[orderedPatternIndex % order.Length];
        PatternEntry next = patternEntries.Find(entry => entry.slotName == slot);
        if (next != null && next.CheckUsePattern(context) && skill.CanUseSkill(slot.ToUpper()))
        {
            orderedPatternIndex = (orderedPatternIndex + 1) % order.Length;
            ExecutePattern(next);
        }
    }

    /// <summary>추가 패턴의 거리 외 조건을 검사합니다. 기본 순서와 추적 사거리가 같은 선택을 사용합니다.</summary>
    private PatternEntry GetReadySupplementalPattern()
    {
        if (patternsInitialized == false || skill == null)
        {
            return null;
        }

        foreach (string slot in supplementalPatternSlots)
        {
            PatternEntry entry = patternEntries.Find(pattern => pattern.slotName == slot);
            if (entry != null && entry.IsReadyToUse(context) && skill.CanUseSkill(slot.ToUpper()))
            {
                return entry;
            }
        }

        return null;
    }

    /// <summary>풀에서 재등장할 때 이전 전투의 순서와 재사용 대기 상태를 초기화합니다.</summary>
    private void OnEnable()
    {
        if (IsMonsterAI == false && patternOrder.Length == 0)
        {
            return;
        }

        orderedPatternIndex = 0;
        latePatternActive = false;
        currentPattern = null;
        recoveryRemaining = 0f;
        foreach (var entry in patternEntries)
        {
            entry.ResetCondition();
        }
    }

    private void UpdateContext()
    {
        if (context == null)
        {
            context = new AIContext(this.gameObject);
        }
        context.Target = perception.SafeInvoke(value => value.GetTarget());
        if (IsMonsterAI)
        {
            // 감지는 전투 대상의 유일한 공급원이 아닙니다. 전투 참가 시 지정된 추적 대상을 재사용합니다.
            if (IsValidCombatTarget(context.Target) == false)
            {
                context.Target = aiBehaivour.SafeInvoke(value => value.GetTarget());
            }
            if (IsValidCombatTarget(context.Target) == false)
            {
                context.Target = null;
            }

            if (usesAttackTokens && ReferenceEquals(tokenTarget, context.Target) == false)
            {
                ReleaseAttackToken();
                tokenTarget = context.Target;
                attackTokens = tokenTarget != null ? MonsterAttackTokens.ForTarget(tokenTarget) : null;
            }
        }
    }

    /// <summary>시야 이탈은 추적 종료 사유가 아니며, 비활성화되거나 사망한 대상만 제외합니다.</summary>
    private bool IsValidCombatTarget(GameObject target)
    {
        return target != null && target.activeInHierarchy &&
            target.GetComponent<StateComponent>().SafeInvoke(value => value.DeadMode) == false;
    }

    private void AddPattern(PatternEntry entry)
    {
        if (skill == null)
        {
            return;
        }

        if (entry == null)
        {
            return;
        }

        entry.InitiaizePattern();
        skill.SetActiveSkill(entry.slotName.ToUpper(), entry.GetActiveSkill());
    }

    public void InjectCompanionSkills(List<SO_ActiveSkillData> equippedSkills)
    {
        // 1. 기존 에디터에 세팅된 멍청한 패턴을 싹 지웁니다.
        patternEntries.Clear();
        //skill.ClearAllSkills(); // (스킬 컴포넌트 내부의 슬롯 초기화 함수가 있다고 가정)

        // 2. 장착된 스킬들을 순회하며 AI가 쓸 수 있는 '패턴'으로 변환합니다.
        for (int i = 0; i < equippedSkills.Count; i++)
        {
            var equippedSkill = equippedSkills[i];
            if (equippedSkill == null)
            {
                continue;
            }

            // 새로운 패턴 껍데기 생성
            PatternEntry dynamicPattern = new PatternEntry();
            dynamicPattern.slotName = $"COMPANION_SKILL_{i}"; // 슬롯 이름 동적 할당
            dynamicPattern.skill = equippedSkill;

            // 💡 [핵심] 스킬 데이터에 적힌 사거리(Range) 값을 읽어와서,
            // "타겟과의 거리가 사거리 이하일 때 발동해라" 라는 조건을 코드로 달아줍니다!
            PatternCondition distanceCondition = new PatternCondition
            {
                type = PatternConditionType.Distance,
                ctype = ComparisonType.LessThanOrEqual,
                value = equippedSkill.Range // 스킬의 고유 사거리
            };
            dynamicPattern.conditions.Add(distanceCondition);

            // 💡 [추가] 쿨타임 조건도 코드로 추가 (스킬에 쿨타임 데이터가 있다면)
            PatternCondition cooldownCondition = new PatternCondition
            {
                type = PatternConditionType.Cooldown,
                ctype = ComparisonType.GreaterThanOrEqual,
                value = equippedSkill.GetCooldown()
            };
            dynamicPattern.conditions.Add(cooldownCondition);

            // 3. 완성된 패턴을 AIController에 등록!
            AddPattern(dynamicPattern);
        }

        // BT가 이 동적으로 변한 사거리를 읽어갈 수 있도록 갱신
        if (bgAgent != null)
        {
            aiBehaivour.SetAttackDistance(GetCurrentReadyAttackRange());
        }
    }

    /// <summary>추격과 배회가 동일한 접근 허용 거리를 사용합니다.</summary>
    public float GetEngagementRange()
    {
        if (attackTokens != null)
        {
            return fieldRange;
        }

        if (patternOrder.Length > 0)
        {
            PatternEntry supplemental = GetReadySupplementalPattern();
            if (supplemental != null)
            {
                return supplemental.GetAttackRange();
            }

            string[] order = latePatternActive ? latePatternOrder : patternOrder;
            string slot = order[orderedPatternIndex % order.Length];
            PatternEntry next = patternEntries.Find(entry => entry.slotName == slot);
            return next != null ? next.GetAttackRange() : defaultStopRange;
        }

        if (combatStyle == AICombatStyle.HYBRID)
        {
            // [마법검사 성향] : 지금 당장 때릴 수 있는 스킬의 사거리로 계속 파고듭니다.
            return GetCurrentReadyAttackRange();
        }
        else
        {
            // [스나이퍼 성향] : 쿨타임과 무관하게 자기가 가진 가장 긴 사거리를 유지합니다.
            return GetMaxRange();
        }
    }


    private float GetMaxRange()
    {
        float maxRange = defaultStopRange;
        foreach (var pattern in patternEntries)
        {
            if (IsMonsterAI && (pattern.skill == null || pattern.IsReadyToUse(context, ignoreCooldown: true) == false))
            {
                continue;
            }
            float range = pattern.GetAttackRange();
            if (range > maxRange)
            {
                maxRange = range;
            }
        }
        return maxRange;
    }

    private float GetCurrentReadyAttackRange()
    {
        // 1. 특수 패턴(스킬)들 중 쿨타임이 다 돌았고, 사용 가능한 상태인 첫 번째 패턴의 사거리를 찾습니다.
        // (PatternEntry 클래스 내부에 Range 속성과 IsReady() 같은 쿨타임 체크 함수가 있다고 가정)
        foreach (var pattern in patternEntries)
        {
            // 거리 조건(CheckUsePattern)이 아니라, 단순히 쿨타임/마나 등 '준비 상태'만 체크합니다.
            if (pattern.IsReadyToUse(context) && skill != null &&
                skill.CanUseSkill(pattern.slotName.ToUpper()))
            {
                return pattern.GetAttackRange(); // ex) 원거리 스킬이 준비되었으면 10 반환
            }
        }

        // 근접·혼합형은 준비된 원거리 공격이 없으면 기존 근접 접근 거리를 사용합니다.
        return defaultStopRange;
    }

}
