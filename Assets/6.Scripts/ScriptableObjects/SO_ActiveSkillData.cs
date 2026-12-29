using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public class PhaseSkill
{
    public string phaseName;
    public bool isInstant; // 💡 이 페이즈가 즉시 종료되는지 여부

    [Header("Module")]
    [SerializeReference]
    [SelectImplementationAttribute]
    public List<SkillModule> modules;

    // 오브젝트 풀링 적용 상태라면 굳이 오브젝트 자체를 가질 필요가 없긴함.
    //[Header("Skill Prefab")]
    //public GameObject skillObject;
    //public string objectName;

    //[Header("Skill Sounds")]
    //public string soundName;

    //[Header("Spawn Data")]
    //public Vector3 spawnPosition;

    //[SerializeField]
    //private Quaternion spwanQuaternion;
    //public Quaternion ValidSpawnQuaternion =>
    //    spwanQuaternion.Equals(new Quaternion(0, 0, 0, 0)) ? Quaternion.identity : spwanQuaternion;

    public PhaseSkill()
    {
        modules = new List<SkillModule>();
    }

    public void BeginJudgeAttack(Character owner, ActiveSkill skill)
    {

    }

    public void EndJudgeAttack(Character owner, ActiveSkill skill)
    {
        foreach (var module in modules)
        {
            if (module is Module_HitDetection hitModule)
            {
                hitModule.EndDetection(skill);
            }
        }
    }

    public bool DoesPhaseControlItself()
    {
        foreach (var module in modules)
        {
            if (module != null && module.ControlsPhaseLifecycle())
            {
                return true;
            }
        }

        return false;
    }
}

[CreateAssetMenu(fileName = "SO_SkillData", menuName = "Scriptable Objects/SO_ActiveSkillData")]
public class SO_ActiveSkillData : SO_SkillData
{
    [Header("Skill Settings")]
    [Tooltip("AI용 값이므로 웬만하면 건들지 않는다.")]
    public float range = -1;
    [Range(0f, 90f), Tooltip("정면 기준 좌우 각각의 조준 보정 각도입니다. 0이면 보정하지 않습니다.")]
    public float aimAngle;
    [Min(0f), Tooltip("조준할 적을 찾는 최대 거리입니다.")]
    public float aimDistance;
    [Tooltip("조준 방향을 확정할 시점입니다.")]
    public AimTiming aimTiming;
    [Min(0f), Tooltip("플레이어가 시전을 시작할 때 한 번 소비하는 마나입니다. 모든 스킬 레벨에 동일하게 적용합니다.")]
    public float manaCost;
    [Range(0.1f, 1f), Tooltip("타격 판정이 나온 뒤 동작이 끝날 때까지 걸리는 시간의 배율입니다. 1이면 원래 애니메이션 길이, 0.75면 후딜레이가 25% 짧아집니다. 모듈에 적힌 지연 시간에는 적용하지 않습니다.")]
    public float recoveryTimeMultiplier = 1f;
    //public float cooldown;
    //public float limitCooldown;
    //public float castingTime;

    [Header("동시 사용 가능 스킬 여부")]
    public bool isConcurrentSkill = false;
    public ActionData actionData;

    [Header("Phase")]
    public List<PhaseSkill> phaseList;

    public SO_ActiveSkillData Clone()
    {
        return Instantiate(this);
    }

    public float Range
    {
        get
        {
            return range;
        }
    }
}

/// <summary>플레이어의 사격 방향 확정 시점입니다.</summary>
public enum AimTiming
{
    FirstShot,
    EachShot,
    CastStart,
    ChargeRelease
}
