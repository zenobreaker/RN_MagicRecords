using System;
using System.Collections.Generic;
using Unity.Cinemachine;
using Unity.VisualScripting;
using UnityEngine;

[Serializable]
public class HitData
{
    [Tooltip("피해 종류와 독립적인 피격 반응. 미설정 공격은 None입니다.")]
    public HitReactionType Reaction = HitReactionType.None;
    [Tooltip("기존 피해 분류 / 피격 모션 테이블 키. 경직 강도를 결정하지 않습니다.")]
    public DamageType DamageType;
    [Min(0f), Tooltip("Knockback의 수평 속도. 기존 Distance 값을 재사용합니다.")]
    public float Distance;
    [Min(0f), Tooltip("경직이 허용됐을 때 밀리는 수평 거리(월드 단위). 0이면 기존 반응을 유지합니다.")]
    public float PushDistance;
    [Tooltip("플레이어 체력이 감소하면 일반 타격보다 강한 화면 진동을 우선 재생합니다.")]
    public bool StrongHitShake;
    [Tooltip("적중 시 공용 타격 진동을 재생하지 않습니다. 자주 적중하는 장판 공격 등에 사용합니다.")]
    public bool DisableHitShake;
    [Min(0f), Tooltip("엘리트와 보스의 브레이크 게이지를 깎는 배율입니다. 1이면 피해 세기에 따른 기본값, 0이면 깎지 않습니다.")]
    public float BreakMultiplier = 1f;
    [HideInInspector] // Reserved legacy launch data; airborne is outside this feature.
    public float HeightValue;
    public int StopFrame;
    public int HitImpactIndex;
    public string HitSoundName;
    public GameObject HitParticle;
    public Vector3 HitParticlePositionOffset = Vector3.zero;
    public Vector3 HitParticleScaleOffset = Vector3.one;

    public void PlayHitSound()
    {
        SoundManager.Instance.PlaySFX(HitSoundName);
    }

    public bool IsDOTEffect()
    {
        return DamageType == DamageType.DOT_BLEED || DamageType == DamageType.DOT_BURN ||
            DamageType == DamageType.DOT_HATERD || DamageType == DamageType.DOT_POISON;
    }

    public HitData Clone()
    {
        HitData clone = new HitData();
        clone.Reaction = Reaction;
        clone.DamageType = DamageType;
        clone.Distance = Distance;
        clone.PushDistance = PushDistance;
        clone.StrongHitShake = StrongHitShake;
        clone.DisableHitShake = DisableHitShake;
        clone.BreakMultiplier = BreakMultiplier;
        clone.HeightValue = HeightValue;
        clone.StopFrame = StopFrame;
        clone.HitImpactIndex = HitImpactIndex;
        clone.HitSoundName = HitSoundName;
        clone.HitParticle = HitParticle;
        clone.HitParticlePositionOffset = HitParticlePositionOffset;
        clone.HitParticleScaleOffset = HitParticleScaleOffset;
        return clone;
    }
}


[Serializable]
public class DamageData
{
    [NonSerialized] public bool IsBasicAttack;
    [NonSerialized] public bool IsSubAction;
    [NonSerialized] public bool IsJustEvadeCounter;
    [NonSerialized] public bool SuppressRecordTriggers;
    [NonSerialized] public int SpecialBulletMode;
    [NonSerialized] public IReadOnlyList<BulletData> MagicBullets;
    [NonSerialized] public bool CannotCrit;
    [NonSerialized] public IReadOnlyList<string> SkillTags;

    [Header("Power Settings")]
    [HideInInspector] public DamageType damageType; // Legacy serialized field; use hitData.DamageType.

    [Tooltip("스킬 고유의 기본 데미지 (깡뎀)")]
    public float baseDamage = 10.0f;

    [Tooltip("캐릭터 스탯 반영 비율 (1.0 = 공격력의 100%)")]
    public float statCoefficient = 0.0f;

    [Header("Launch & Down Settings")]
    [HideInInspector] public bool bDownable = false;
    [HideInInspector] public bool bLauncher = false;

    [Header("Sound")]
    public string SoundName;

    [Header("Camera Shake")]
    public Vector3 impulseDirection;

    public SO_CameraShakePreset csp;

    [Header("Hit")]
    public HitData hitData = new HitData();

    public float ignoreDefenseRate = 0.0f;

    //public DamageEvent GetMyDamageEvent(GameObject attacker,
    //    bool bFirstHit = false, bool bExtraCrit = false,
    //    float multiplier = 1.0f)
    //{
    //    return GetMyDamageEvent(attacker.GetComponent<StatusComponent>(), bFirstHit,
    //        bExtraCrit, multiplier);
    //}

    public DamageEvent GetMyDamageEvent(
        StatusComponent attackerStatus,
        bool isFirstHit = false,
        bool extraCrit = false,
        float multiplier = 1f)
    {
        return DamageCalculator.GetMyDamageEvent(attackerStatus, this, isFirstHit, extraCrit, multiplier);
    }
    public void PlayHitSound()
    {
        if (hitData == null)
        {
            return;
        }

        hitData.PlayHitSound();
    }

    public DamageData Clone()
    {
        DamageData clone = new DamageData();
        clone.damageType = this.damageType;
        clone.baseDamage = this.baseDamage;
        clone.statCoefficient = this.statCoefficient;
        clone.bDownable = bDownable;
        clone.bLauncher = bLauncher;
        clone.SoundName = SoundName;
        clone.impulseDirection = impulseDirection;
        clone.csp = csp;
        clone.hitData = this.hitData?.Clone() ?? new HitData();
        clone.ignoreDefenseRate = this.ignoreDefenseRate;
        clone.IsBasicAttack = IsBasicAttack;
        clone.IsSubAction = IsSubAction;
        clone.IsJustEvadeCounter = IsJustEvadeCounter;
        clone.SuppressRecordTriggers = SuppressRecordTriggers;
        clone.SpecialBulletMode = SpecialBulletMode;
        clone.MagicBullets = MagicBullets;
        clone.CannotCrit = CannotCrit;
        clone.SkillTags = SkillTags;
        return clone;
    }
}

[Serializable]
public class DamageSequence
{
    public float hitDelay = -1.0f;
    public List<DamageData> damageDatas = new List<DamageData>();
}


[Serializable]
public class ActionData
{
    [SerializeField]
    private string subStateName;
    public string SubStateName
    {
        get
        {
            return subStateName;
        }
    }

    [SerializeField]
    private string stateName;
    private string state;
    public string StateName
    {
        get
        {
            return state;
        }
    }

    [SerializeField]
    private string layerName;
    public string LayerName
    {
        get
        {
            return layerName;
        }
    }

    [SerializeField] private float actionSpeed = 1.0f;
    public float ActionSpeed
    {
        get
        {
            return actionSpeed;
        }
        set
        {
            actionSpeed = value;
        }
    }

    public DroneAttackType droneReactionType = DroneAttackType.Normal;

    // StateName을 해시 값으로 저장
    private int actionSpeedHash = -1;
    public int ActionSpeedHash
    {
        get
        {
            if (actionSpeedHash == -1)
            {
                actionSpeedHash = Animator.StringToHash("ActionSpeed");
            }

            return actionSpeedHash;
        }
    }

    [SerializeField]
    private string weaponActionName;
    public string WeaponActionName
    {
        get
        {
            return weaponActionName;
        }
    }

    [Header("Sound")]
    public string SoundName;

    [Header("Camera Shake")]
    public Vector3 impulseDirection;

    public SO_CameraShakePreset csp;

    [Header("ETC")]
    public bool bCanMove;
    //public bool bFixedCamera;

    public virtual ActionData Clone()
    {
        ActionData actionData = new ActionData();
        Initialize();
        actionData = (ActionData)MemberwiseClone();
        actionData.droneReactionType = droneReactionType;
        actionData.csp = csp;
        return actionData;
    }

    public void Initialize()
    {
        if (string.IsNullOrEmpty(SubStateName) == false)
        {
            state = stateName + '.' + SubStateName;
            return;
        }
        state = stateName;
    }

    public void Play_Sound()
    {
        SoundManager.Instance.PlaySFX(SoundName);
    }

    public void Play_CameraShake()
    {
        if (MovableCameraShaker.Instance != null && csp != null)
        {
            MovableCameraShaker.Instance.Play_Impulse(csp.settings);
        }
    }
}

//public class MissingHPDamageModifier
//{
//    // 비례율 (예: 0.05)
//    public float Ratio { get; set; }

//    // 최대 피해 상한선 (0 또는 음수면 상한 없음)
//    public float DamageCap { get; set; }

//    // 이 모디파이어의 출처 (디버깅용: "Passive_Woe", "Item_Blade")
//    public string SourceId { get; set; }
//}

public class DamageEvent
{
    public bool IsBasicAttack;
    public bool IsSubAction;
    public bool IsJustEvadeCounter;
    public bool SuppressRecordTriggers;
    public bool KilledTarget;
    public bool IsStatusEffectDamage;
    public int SpecialBulletMode;
    // 이 피해에 소모된 탄환입니다. 탄환을 쓰지 않은 공격은 null입니다.
    public IReadOnlyList<BulletData> MagicBullets;
    public IReadOnlyList<string> SkillTags;

    public float BaseDamage;
    public bool isCrit;
    public bool isFisrtHit;

    public HitData hitData;

    public HitReactionType Reaction
    {
        get
        {
            return IsDOTEffect() ? HitReactionType.None :
        hitData?.Reaction ?? HitReactionType.None;
        }
    }

    //TODO : 잃은 체력 비례 데미지의 대한 상한 조건이 서로 상이할 경우 사용
    //public List<MissingHPDamageModifier> MissingHPModifiers { get; } = new List<MissingHPDamageModifier>();
    public float MissingHPRatio; // 잃은 체력 비례 데미지
    public float MissingHPDamageShare; // 최종 피해 중 잃은 체력 비례 데미지가 차지하는 비율(표시용)
    public float IgnoreDefenseRate;  // 방어력 무시 데미지
    public float MaxHPRatio; // 최대 체력 비례 데미지
    public float DamageAmp;

    public int AttackInstanceID
    {
        get;
        set;
    }

    public DamageEvent(float value, bool isCrit = false, bool isFisrtHit = false, HitData hitData = null)
    {
        this.BaseDamage = value;
        this.isCrit = isCrit;
        this.isFisrtHit = isFisrtHit;
        MissingHPRatio = 0f;
        IgnoreDefenseRate = 0f;
        MaxHPRatio = 0f;
        DamageAmp = 0f;

        // Each hit owns its snapshot, including when an attack hits several targets.
        this.hitData = hitData?.Clone() ?? new HitData();
    }

    public bool IsDOTEffect()
    {
        if (hitData == null)
        {
            return false;
        }

        return hitData.IsDOTEffect();
    }
}

public interface IAttackOriginProvider
{
    IReadOnlyList<Transform> GetAttackOrigins();
}

public class Weapon : MonoBehaviour
{
    public bool bDebug = false;

    [Header("Weapon Settings")]
    [SerializeField] protected WeaponType type;
    public WeaponType Type
    {
        get
        {
            return type;
        }
    }

    [SerializeField] protected SO_ActiveSkillData defaultSkill;

    [SerializeField] protected SO_Action so_Action;
    public SO_Action GetActionData
    {
        get
        {
            return so_Action;
        }
    }

    protected List<ActionData> actionDatas;

    private bool bEquipped;
    public bool Equipped
    {
        get
        {
            return bEquipped;
        }
    }


    //private bool bDirtyMove = false;

    protected GameObject rootObject;    // 무기를 가진 대상
    protected Character ownerCharacter;
    protected WeaponController weaponController;

    protected StateComponent state;
    protected StatusComponent status;


    public event Action<GameObject> OnLastAttackExecuted;

    protected virtual void Awake()
    {
        rootObject = transform.root.gameObject;
        Debug.Assert(rootObject != null);

        state = rootObject.GetComponent<StateComponent>();
        status = rootObject.GetComponent<StatusComponent>();
        ownerCharacter = rootObject.GetComponent<Character>();

        if (so_Action != null)
        {
            actionDatas = so_Action.actionDatas;
        }
    }

    protected virtual void Start()
    {
        foreach (var actionData in actionDatas)
        {
            actionData.Initialize();
        }
    }

    protected virtual void InvokeLastAttackEvent()
    {
        OnLastAttackExecuted?.Invoke(rootObject);
    }

    public void Equip()
    {
        Debug.Log($"Equip : {type.ToString()}");

        //TODO : 장착 애니메이션이 없으므로 여기서 이 함수를 콜함

        if (rootObject.TryGetComponent(out IWeaponUser user))
        {
            weaponController = user.GetWeaponController();
        }

        if (defaultSkill != null && rootObject != null)
        {
            if (rootObject.TryGetComponent<SkillComponent>(out
                var skillComponent))
            {
                skillComponent.SetActiveSkill(SkillSlot.Default,
                    defaultSkill.CreateSkill() as ActiveSkill);

                Debug.Log($"{rootObject.name} is set default skill complete.");
            }
        }

        Begin_Equip();
    }

    public virtual void Begin_Equip()
    {
    }

    public virtual void End_Equip()
    {
        bEquipped = true;
    }

    public virtual void Unequip()
    {
        bEquipped = false;
    }

    //public virtual void DoAction(int index = 0)
    //{
    //    if (state.IdleMode == false)
    //        return;

    //    state.SetActionMode();
    //    //CheckStop(index);
    //}

    //public virtual void Begin_DoAction() { }

    //public virtual void End_DoAction()
    //{
    //    state.SetIdleMode();

    //    if (bDirtyMove)
    //    {
    //        bDirtyMove = false;
    //        //Move();
    //    }
    //}

    //public virtual void Begin_JudgeAttack(AnimationEvent e) { }
    //public virtual void End_JudgeAttack(AnimationEvent e) { }

    //public virtual void Play_PlaySound() { }

    //public virtual void Play_CameraShake() { }


}
