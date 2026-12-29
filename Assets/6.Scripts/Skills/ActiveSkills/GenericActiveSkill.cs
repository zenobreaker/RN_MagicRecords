using System;
using System.Collections.Generic;
using UnityEngine;

public class GenericActiveSkill : ActiveSkill
{
    private readonly Dictionary<int, Dictionary<SkillTriggerTime, List<SkillModule>>> phaseModuleCache = new();
    private readonly Dictionary<int, List<SkillModule>> phaseModules = new();
    private readonly HashSet<SkillModule> executedModules = new();
    private readonly Dictionary<SkillModule, float> nextMovementTimes = new();

    private Module_Passive_AssistExecutor executorForCast;

    private Module_Passive_AssistExecutor ExecutorModifier
    {
        get
        {
            var modifier = skillComponent?.GetCapability<Module_Passive_AssistExecutor>();
            return modifier != null && modifier.TargetSkillID == SkillID ? modifier : null;
        }
    }

    public override bool CanUseConcurrently => base.CanUseConcurrently || ExecutorModifier != null;

    public GenericActiveSkill(SO_SkillData skillData) : base(skillData)
    {
    }

    public override void SetOwner(GameObject gameObject)
    {
        base.SetOwner(gameObject);
        phaseModuleCache.Clear();
        phaseModules.Clear();
        if (ownerCharacter == null || phaseList == null)
        {
            return;
        }

        for (int i = 0; i < phaseList.Count; i++)
        {
            CacheModules(i, phaseList[i]);
        }
    }

    private void CacheModules(int index, PhaseSkill phase)
    {
        var timingCache = new Dictionary<SkillTriggerTime, List<SkillModule>>();
        var modules = new List<SkillModule>();
        foreach (SkillTriggerTime timing in Enum.GetValues(typeof(SkillTriggerTime)))
        {
            timingCache[timing] = new List<SkillModule>();
        }

        if (phase?.modules != null)
        {
            for (int i = 0; i < phase.modules.Count; i++)
            {
                var module = phase.modules[i]?.Clone();
                if (module == null)
                {
                    continue;
                }

                module.RuntimeKey = $"{index}:{i}";
                module.Init(ownerCharacter);
                modules.Add(module);
                timingCache[module.triggerTime].Add(module);
            }
        }
        phaseModules[index] = modules;
        phaseModuleCache[index] = timingCache;
    }

    protected void NotifyModules(int index, SkillTriggerTime timing)
    {
        if (IsActive == false || phaseModuleCache.TryGetValue(index, out var cache) == false ||
            cache.TryGetValue(timing, out var modules) == false)
        {
            return;
        }

        int version = PhaseVersion;
        foreach (var module in modules)
        {
            if (IsActive == false || PhaseVersion != version || HasPendingPhaseChange)
            {
                break;
            }

            if (IsEnding && timing != SkillTriggerTime.OnEndDoAction)
            {
                break;
            }

            bool once = module.executeOncePerPhase || timing == SkillTriggerTime.OnPhaseTime ||
                            timing == SkillTriggerTime.OnEndDoAction || module is Module_PhaseLoop;
            if (timing == SkillTriggerTime.OnPhaseTime && PhaseElapsedTime < module.GetTriggerDelay(this))
            {
                continue;
            }

            if (once && executedModules.Add(module) == false)
            {
                continue;
            }

            module.OnNotify(ownerCharacter, this, phaseSkill);
        }
        var loop = Runtime.ActivePhaseLoop;
        if (loop != null && loop.triggerTime == timing && IsCurrentPhase(version) && HasPendingPhaseChange == false &&
            Runtime.PhaseLoopTargetIndex == phaseIndex &&
            (timing != SkillTriggerTime.OnPhaseTime || PhaseElapsedTime >= loop.GetTriggerDelay(this)))
        {
            loop.OnNotify(ownerCharacter, this, phaseSkill);
        }
    }

    public override void NotifyMovement(SkillTriggerTime timing, float elapsed = 0f)
    {
        int version = PhaseVersion;
        if (IsCurrentPhase(version) == false || HasPendingPhaseChange)
        {
            return;
        }

        if (timing == SkillTriggerTime.OnMovementStart || timing == SkillTriggerTime.OnMovementEnd)
        {
            NotifyModules(phaseIndex, timing);
            return;
        }
        if (timing != SkillTriggerTime.OnMovementProgress ||
            phaseModuleCache.TryGetValue(phaseIndex, out var cache) == false)
        {
            return;
        }

        foreach (var module in cache[timing])
        {
            if (IsCurrentPhase(version) == false || HasPendingPhaseChange)
            {
                break;
            }

            if (nextMovementTimes.TryGetValue(module, out float next) && elapsed < next)
            {
                continue;
            }

            if (module.executeOncePerPhase && executedModules.Add(module) == false)
            {
                continue;
            }

            float interval = module.movementRepeatInterval;
            if (float.IsNaN(interval) || float.IsInfinity(interval))
            {
                interval = 0.1f;
            }

            nextMovementTimes[module] = elapsed + Mathf.Max(0.01f, interval);
            module.OnNotify(ownerCharacter, this, phaseSkill);
        }
    }

    protected override void PrepareCasting()
    {
        executorForCast = ExecutorModifier;
        executedModules.Clear();
        if (executorForCast != null)
        {
            Runtime.Cast.CastingTime = 0f;
            Runtime.Cast.CooldownMultiplier = executorForCast.cooldownMultiplier;
            return;
        }
        NotifyModules(phaseIndex, SkillTriggerTime.OnCastingStart);
    }

    protected override void ApplyEffects()
    {
    }

    protected override void OnPhaseEntered()
    {
        if (executorForCast != null)
        {
            return;
        }
        executedModules.Clear();
        nextMovementTimes.Clear();
        int version = PhaseVersion;
        if (phaseModules.TryGetValue(phaseIndex, out var modules))
        {
            foreach (var module in modules)
            {
                if (IsCurrentPhase(version) == false || HasPendingPhaseChange)
                {
                    break;
                }

                module.OnPhaseEnter(ownerCharacter, this, phaseSkill);
            }
        }
    }

    protected override void OnPhaseExited()
    {
        EndRecoveryPlayback();
        if (executorForCast != null)
        {
            return;
        }
        if (phaseModules.TryGetValue(phaseIndex, out var modules))
        {
            foreach (var module in modules)
            {
                module.OnPhaseExit(ownerCharacter, this, phaseSkill);
            }
        }
    }

    protected override void OnSkillEnding()
    {
        if (executorForCast == null)
        {
            NotifyModules(phaseIndex, SkillTriggerTime.OnEndDoAction);
        }
        executedModules.Clear();
        nextMovementTimes.Clear();
    }

    public override void Update(float deltaTime)
    {
        int version = PhaseVersion;
        base.Update(deltaTime);
        if (IsCurrentPhase(version) == false)
        {
            return;
        }

        NotifyModules(phaseIndex, SkillTriggerTime.OnPhaseTime);
        if (IsCurrentPhase(version) && HasPendingPhaseChange == false && Runtime.Cast.RecoveryDelayOverride >= 0f)
        {
            StartCastRecovery(false);
        }
        if (IsCurrentPhase(version) == false || phaseModules.TryGetValue(phaseIndex, out var modules) == false)
        {
            return;
        }

        foreach (var module in modules)
        {
            if (IsCurrentPhase(version) == false)
            {
                break;
            }

            module.Update(ownerCharacter, this, phaseSkill, deltaTime);
        }
    }

    public override void FixedUpdate(float fixedDeltaTime)
    {
        int version = PhaseVersion;
        if (IsCurrentPhase(version) == false || phaseModules.TryGetValue(phaseIndex, out var modules) == false)
        {
            return;
        }

        foreach (var module in modules)
        {
            if (IsCurrentPhase(version) == false)
            {
                break;
            }

            module.FixedUpdate(ownerCharacter, this, phaseSkill, fixedDeltaTime);
        }
    }

    public override void Begin_JudgeAttack(AnimationEvent e)
    {
        if (IsActive == false || IsPhaseRunning == false || IsEnding)
        {
            return;
        }
        // Spawn-driven attacks notify companions at the shot itself, not again from animation/delay events.
        bool broadcastOnSpawn = phaseModules.TryGetValue(phaseIndex, out var modules) &&
            modules.Exists(module => module is Module_SpawnObject spawn && spawn.broadcastAttackOnSpawn);
        if (broadcastOnSpawn == false)
        {
            base.Begin_JudgeAttack(e);
        }

        int version = PhaseVersion;
        phaseSkill?.BeginJudgeAttack(ownerCharacter, this);
        NotifyModules(phaseIndex, SkillTriggerTime.OnJudgeAttack);
        if (IsCurrentPhase(version) && HasPendingPhaseChange == false && Runtime.Cast.RecoveryDelayOverride >= 0f)
        {
            StartCastRecovery(true);
        }
        if (IsCurrentPhase(version) && HasPendingPhaseChange == false)
        {
            BeginRecoveryPlayback();
        }
    }

    /// <summary>설치형 시전은 구체 생성 직후부터 후딜을 계산하고, 늦게 온 종료 이벤트와 중복 실행하지 않습니다.</summary>
    private void StartCastRecovery(bool attackTriggered)
    {
        if (phaseModuleCache.TryGetValue(phaseIndex, out var cache) == false)
        {
            return;
        }

        foreach (var module in cache[SkillTriggerTime.OnEndDoAction])
        {
            if (module is not Module_PhaseTransition transition || transition.useCastRecoveryDelay == false)
            {
                continue;
            }

            // 발사와 종료 이벤트가 모두 누락되면 기존 사격 후딜을 대기 상한으로 사용합니다.
            if (attackTriggered == false && PhaseElapsedTime < transition.delayTime)
            {
                continue;
            }
            if (executedModules.Add(transition))
            {
                transition.OnNotify(ownerCharacter, this, phaseSkill);
            }
            return;
        }
    }

    public override void End_JudgeAttack(AnimationEvent e)
    {
        if (IsActive == false || IsPhaseRunning == false || IsEnding)
        {
            return;
        }

        base.End_JudgeAttack(e);
        phaseSkill?.EndJudgeAttack(ownerCharacter, this);
        NotifyModules(phaseIndex, SkillTriggerTime.OnEndJudgeAttack);
    }

    public override void Begin_DoAction()
    {
        NotifyModules(phaseIndex, SkillTriggerTime.OnBeginDoAction);
    }
    public override void Play_Sound()
    {
        NotifyModules(phaseIndex, SkillTriggerTime.OnSoundEvent);
    }
    public override void Play_CameraShake()
    {
        NotifyModules(phaseIndex, SkillTriggerTime.OnCameraShake);
    }

    public override void End_DoAction()
    {
        if (IsActive == false || IsEnding || isCasting)
        {
            return;
        }

        int version = PhaseVersion;
        NotifyModules(phaseIndex, SkillTriggerTime.OnEndDoAction);
        if (PhaseVersion == version && HasPendingPhaseChange == false)
        {
            base.End_DoAction();
        }
    }

    protected override void ExecutePhase(int index)
    {
        if (executorForCast != null)
        {
            executorForCast.execution.OnNotify(ownerCharacter, this, phaseSkill);
            EndSkill(false);
            return;
        }
        int version = PhaseVersion;
        NotifyModules(index, SkillTriggerTime.OnExecute);
        if (IsCurrentPhase(version) == false || HasPendingPhaseChange)
        {
            return;
        }

        NotifyModules(index, SkillTriggerTime.OnPhaseTime);
        if (IsCurrentPhase(version) && HasPendingPhaseChange == false && phaseSkill.isInstant &&
            DoesPhaseControlItself(index) == false)
        {
            EndPhaseAndNext();
        }
    }
}
