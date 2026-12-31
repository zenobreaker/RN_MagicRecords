using Cysharp.Threading.Tasks;
using System;
using System.Collections;
using System.Collections.Generic;
using Unity.VisualScripting;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(ManaComponent))]
public class Player
    : Character
    , IDamagable
    , ILaunchable
    , IWeaponUser
{

    /// <summary>회피 중 상대의 직접 공격을 피한 순간 알립니다.</summary>
    public event Action OnAttackEvaded;
    /// <summary>회피 직후의 짧은 구간에 공격을 피했을 때 회피 한 번당 한 번만 알립니다.</summary>
    public event Action OnJustEvaded;

    [Header("Just Evade")]
    [SerializeField, Min(0f), Tooltip("회피 시작 후 저스트 회피로 인정하는 시간(초)입니다. 0이면 사용하지 않습니다.")]
    private float justEvadeWindow = 0.13f;
    [SerializeField, Min(0), Tooltip("저스트 회피 시 장전하는 마법탄 수입니다.")]
    private int justEvadeReloadCount = 1;
    [SerializeField, Min(0f), Tooltip("다음 피해 스킬의 피해 증가 비율입니다. 0.3이면 30% 증가합니다.")]
    private float justEvadeDamageBonus = 0.3f;
    [SerializeField, Min(0f), Tooltip("다음 스킬 강화가 유지되는 시간(초)입니다.")]
    private float justEvadeBuffDuration = 3f;

    private float evadeStartTime;
    private bool canJustEvade;

    private ComboComponent comboComponent;
    private WeaponComponent weapon;
    private SkillComponent skill;
    [SerializeField] private SO_ActiveSkillData subActionSkill;
    private LaunchComponent launch;
    private EquipmentComponent equipment;

    private WeaponController weaponController;

    private InputActionMap playerActionMap;
    private Action<InputAction.CallbackContext> onAction;
    private Action<InputAction.CallbackContext> onMove;
    private Action<InputAction.CallbackContext> onDash;
    private Action<InputAction.CallbackContext> onGuideDrone;
    private Action<InputAction.CallbackContext>[] onSkillActions;
    private Action<InputAction.CallbackContext>[] onSkillCancels;
    private bool combatInputEnabled = true;
    public bool CombatInputEnabled => combatInputEnabled;

    /// <summary>튜토리얼에서 무기를 꺼내기 전의 공격과 스킬 입력을 제한합니다.</summary>
    public void SetCombatInputEnabled(bool enabled)
    {
        combatInputEnabled = enabled;
    }

    private bool isStageEnding;

    /// <summary>종료 연출 동안 조작과 피해를 막고, 사망한 모습이 결과창까지 남도록 합니다.</summary>
    public void LockForStageEnding()
    {
        isStageEnding = true;
        SetCombatInputEnabled(false);
        GetComponent<MovementComponent>().SafeInvoke(movement => movement.Stop());
        CancelInvoke(nameof(Dead));
    }


    private int jobID;
    public int JobID
    {
        get
        {
            return jobID;
        }
        set
        {
            jobID = value;
        }
    }

    protected override void Awake()
    {
        base.Awake();

        weaponController = GetComponentInChildren<WeaponController>();
        comboComponent = GetComponent<ComboComponent>();
        weapon = GetComponent<WeaponComponent>();
        Debug.Assert(weapon != null);

        skill = GetComponent<SkillComponent>();
        Debug.Assert(skill != null);

        launch = GetComponent<LaunchComponent>();

        equipment = GetComponent<EquipmentComponent>();

        PlayerInput input = GetComponent<PlayerInput>();
        Debug.Assert(input != null);

        InputActionMap actionMap = input.actions.FindActionMap("Player");
        Debug.Assert(actionMap != null);
        playerActionMap = actionMap;

        onAction = (context) =>
        {
            if (combatInputEnabled == false)
            {
                return;
            }

            if (comboComponent != null)
            {
                comboComponent.InputQueue(InputCommandType.ACTION);
            }
        };

        onDash = (context) =>
        {
            if (combatInputEnabled == false)
            {
                return;
            }

            if (comboComponent != null)
            {
                comboComponent.InputQueue(InputCommandType.DASH);
            }
        };


        onMove = (context) =>
        {
            comboComponent.SafeInvoke(v => v.BreakCombo());
        };

        Awake_SkillAcitonInput(actionMap);
        onGuideDrone = context =>
        {
            if (combatInputEnabled == false || CheatConsoleUI.CapturesInput || TutorialSequence.CapturesInput)
            {
                return;
            }
            GetComponent<GuideDrone>().SafeInvoke(drone => drone.TryActivate());
        };


    }


    private void Awake_SkillAcitonInput(InputActionMap actionMap)
    {
        if (actionMap == null || skill == null)
        {
            return;
        }

        onSkillActions = new Action<InputAction.CallbackContext>[4];
        onSkillCancels = new Action<InputAction.CallbackContext>[4];

        for (int i = 0; i < 4; i++)
        {
            SkillSlot slot = SkillSlot.SLOT1 + i;
            int index = i;
            onSkillActions[i] = (context) =>
            {
                if (combatInputEnabled == false)
                {
                    return;
                }

                comboComponent.InputQueue(InputCommandType.SKILL, index);
            };

            onSkillCancels[i] = (context) =>
            {
                skill.ReleaseSkill(slot.ToString());
            };


        }
    }

    protected override void Start()
    {
        base.Start();

        SetGenericTeamId(1);
        if (skill != null && subActionSkill != null)
        {
            skill.SetActiveSkill(SkillSlot.SubAction, subActionSkill.CreateSkill() as ActiveSkill);
        }
    }
    protected void OnEnable()
    {
        SetInputSubscriptions(true);
        if (state != null)
        {
            state.OnStateTypeChanged += ChangeType;
        }

        if (skill != null)
        {
            skill.OnDoAction += DoAction;
        }

        Debug.Log($"Battle Manager {BattleManager.Instance}");
    }

    protected override void OnDisable()
    {
        base.OnDisable();
        CancelInvoke(nameof(Dead));

        if (state != null)
        {
            state.OnStateTypeChanged -= ChangeType;
        }

        if (skill != null)
        {
            skill.OnDoAction -= DoAction;
        }

        SetInputSubscriptions(false);

        BattleManager.Instance.SafeInvoke(v => v.UnreistPlayer(this));
    }

    private void SetInputSubscriptions(bool subscribe)
    {
        if (playerActionMap == null)
        {
            return;
        }

        void Bind(string name, Action<InputAction.CallbackContext> started,
                    Action<InputAction.CallbackContext> canceled = null)
        {
            var action = playerActionMap.FindAction(name, false);
            if (action == null)
            {
                return;
            }

            if (started != null)
            {
                action.started -= started;
            }

            if (canceled != null)
            {
                action.canceled -= canceled;
            }

            if (subscribe)
            {
                if (started != null)
                {
                    action.started += started;
                }

                if (canceled != null)
                {
                    action.canceled += canceled;
                }
            }
        }
        Bind("Action", onAction);
        Bind("Dash", onDash);
        Bind("Move", onMove);
        Bind("GuideDrone", onGuideDrone);
        if (onSkillActions == null || onSkillCancels == null)
        {
            return;
        }

        for (int i = 0; i < onSkillActions.Length; i++)
        {
            Bind($"SkillAction{i + 1}", onSkillActions[i], onSkillCancels[i]);
        }
    }

    private void DoAction()
    {
        state.SafeInvoke(v => v.SetActionMode());
    }

    public override void Start_DoAction()
    {
        base.Start_DoAction();
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.StartAction();
        }
    }

    public override void Begin_DoAction()
    {
        base.Begin_DoAction();

        OnBeginDoAction?.Invoke();
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.BeginDoAction();
        }
    }

    public override void End_DoAction()
    {
        if (endingAction)
        {
            return;
        }

        endingAction = true;
        try
        {
            if (skill.SafeInvoke(v => v.InAction))
            {
                skill.EndDoAction();
                if (skill.InAction)
                {
                    return;
                }
            }
            bInAction = false;
            if (state != null && state.DamagedMode == false && state.DeadMode == false && state.StopMode == false)
            {
                state.SetIdleMode();
            }

            OnEndDoAction?.Invoke();
        }
        finally
        {
            endingAction = false;

        }
    }
    public override void Begin_JudgeAttack(AnimationEvent e)
    {
        base.Begin_JudgeAttack(e);
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.BeginJudgeAttack(e);
        }
    }

    public override void End_JudgeAttack(AnimationEvent e)
    {
        base.End_JudgeAttack(e);
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.EndJudgeAttack(e);
        }
    }

    public override void Play_Sound()
    {
        base.Play_Sound();
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.PlaySound();
        }
    }

    public override void Play_CameraShake()
    {
        base.Play_CameraShake();
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.PlayCameraShake();
        }
    }

    public WeaponController GetWeaponController()
    {
        return weaponController;
    }

    protected override bool CanReceiveDamage(DamageEvent damageEvent)
    {
        if (isStageEnding)
        {
            return false;
        }

        // Existing direct-hit evade rule does not suppress ongoing DOT damage.
        if (damageEvent.IsDOTEffect() == false && state != null && state.EvadeMode &&
            (skill == null || skill.AllowsDefensiveBenefits))
        {
            TryJustEvade(damageEvent);
            OnAttackEvaded?.Invoke();
            return false;
        }
        return true;
    }

    /// <summary>회피 시작 직후에 피한 공격이면 적을 늦추고 탄환과 다음 스킬 강화를 지급합니다.</summary>
    private void TryJustEvade(DamageEvent damageEvent)
    {
        if (canJustEvade == false || damageEvent.IsStatusEffectDamage || Time.time - evadeStartTime > justEvadeWindow)
        {
            return;
        }

        canJustEvade = false;
        MovableSlower.Instance.SafeInvoke(slower => slower.Start_Slow(this));

        if (skill != null && justEvadeReloadCount > 0)
        {
            skill.GetCapability<IMagicBulletProvider>()?.Reload(justEvadeReloadCount);
        }

        if (justEvadeDamageBonus > 0f && justEvadeBuffDuration > 0f &&
            TryGetComponent<EffectComponent>(out var effects))
        {
            Sprite icon = subActionSkill.SafeInvoke(data => data.skillImage);
            effects.ApplyEffect(new JustEvadeEffect(justEvadeDamageBonus, justEvadeBuffDuration, icon), gameObject, gameObject);
        }

        OnJustEvaded?.Invoke();
    }

    protected override void OnDamageDeath()
    {
        Collider collider = GetComponent<Collider>();
        if (collider != null)
        {
            collider.enabled = false;
        }

        SetCombatInputEnabled(false);
        Invoke(nameof(Dead), 1f);
        visual.SafeInvoke(v => v.PlayDeadAnimation());
    }

    protected override void Dead()
    {
        base.Dead();
        Destroy(gameObject);
    }

    private void ChangeType(StateType prevType, StateType newType)
    {
        if (newType == StateType.Dead)
        {
            OnDead?.Invoke(this);
        }

        canJustEvade = newType == StateType.Evade && justEvadeWindow > 0f;
        if (canJustEvade)
        {
            evadeStartTime = Time.time;
        }

    }

    public void ApplyLaunch(GameObject attacker, Weapon causer, DamageEvent devt)
    {
        ApplyLaunch(attacker, causer, devt?.hitData);
    }

    public void ApplyLaunch(GameObject attacker, Weapon causer, HitData hitData)
    {
        launch.SafeInvoke(v => v.ApplyLaunch(attacker, causer, hitData));
    }

    public void SetActiveSkills()
    {
        AppManager.Instance.SetActiveSkills(CharID, skill);
    }

    public override void SetStatus()
    {
        if (PlayerManager.Instance != null)
        {
            CharStatusData data = gameObject.scene.name == "Stage"
                ? PlayerManager.Instance.GetRunCharacterStatus(CharID)
                : PlayerManager.Instance.GetCharacterStatus(CharID);
            status.SafeInvoke(v => v.SetStatusData(data));
        }
    }

    public void SetEquipments()
    {
        if (PlayerManager.Instance != null)
        {
            CharEquipmentData data = PlayerManager.Instance.GetCharEquipmentData(CharID);
            equipment.SafeInvoke(v => v.SertEquipmentData(data));
        }
    }


}
