using Cysharp.Threading.Tasks;
using Newtonsoft.Json.Bson;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Threading;
using UnityEngine;
using UnityEngine.AI;

public class Enemy
    : Character
    , IDamagable
    , ILaunchable
{
    [Header("Melee Sounds")]
    [SerializeField] private string meleeActionSound;
    [SerializeField] private string meleeImpactSound;
    public string MeleeActionSound => meleeActionSound;
    public string MeleeImpactSound => meleeImpactSound;

    [Header("Material Settings")]
    [SerializeField] private string[] surfaceNames;
    [SerializeField] private Color damageColor;
    [SerializeField] private float changeColorTime = 0.15f;

    private Color[] originColors;
    private Material[] skinMaterials;

    [SerializeField] private bool isBoss = false;
    public bool Boss
    {
        get
        {
            return isBoss;
        }
        set
        {
            isBoss = value;
        }
    }

    public int SpawnVersion
    {
        get;
        private set;
    }

    /// <summary>이 개체를 등록한 스폰 관리자입니다. 증원과 분리 개체를 같은 전투에 등록할 때 사용합니다.</summary>
    public SpawnManager Spawner
    {
        get;
        private set;
    }

    private LaunchComponent launch;

    private BurrowComponent burrow;

    protected SkillComponent skill;
    protected WeaponComponent weapon;


    protected override void Awake()
    {
        base.Awake();

        int index = 0;
        skinMaterials = new Material[surfaceNames.Length];
        originColors = new Color[surfaceNames.Length];
        foreach (string name in surfaceNames)
        {
            Transform surface = transform.FindChildByName(name);
            if (surface == null)
            {
                continue;
            }

            if (surface.TryGetComponent<SkinnedMeshRenderer>(out SkinnedMeshRenderer skin))
            {
                skinMaterials[index] = skin.material;
                originColors[index] = skin.material.color;
            }

            index++;
        }

        launch = GetComponent<LaunchComponent>();
        burrow = GetComponent<BurrowComponent>();
        skill = GetComponent<SkillComponent>();
        weapon = GetComponent<WeaponComponent>();

    }

    protected override void Start()
    {
        base.Start();
        SetGenericTeamId(2);
    }

    protected void OnEnable()
    {
        SpawnVersion++;
        SetCharacterCollidersEnabled(true);
        if (state != null)
        {
            state.OnStateTypeChanged += ChangeType;
        }
    }

    protected override void OnDisable()
    {
        base.OnDisable();

        if (state != null)
        {
            state.OnStateTypeChanged -= ChangeType;
        }

        Spawner = null;
        BattleManager.Instance.SafeInvoke(v => v.UnreistEnemy(this));
        CancelInvoke();
        ObjectPooler.ReturnToPool(gameObject);
    }

    public override void Start_DoAction()
    {
        base.Start_DoAction();
        if (skill.SafeInvoke(v => v.InAction))
        {
            skill.StartAction();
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

    /// <summary>모래 아래에 숨은 동안에는 어떤 피해도 받지 않습니다.</summary>
    protected override bool CanReceiveDamage(DamageEvent damageEvent)
    {
        return IsBurrowed == false;
    }

    /// <summary>잠복 중인 적은 조준 보정 대상에서도 제외합니다.</summary>
    public bool IsBurrowed => burrow.SafeInvoke(value => value.IsBurrowed);

    protected override void OnDamageDeath()
    {
        base.OnDamageDeath();
        rigidbody.isKinematic = true;

        visual.SafeInvoke(v => v.PlayDeadAnimation());
        // OnDisable already cancels invokes, so a pooled reuse cannot inherit this death timer.
        Invoke(nameof(Dead), 2f);
    }

    /// <summary>처치 연출이 끝날 때까지 쓰러진 모습을 유지합니다.</summary>
    public void HoldBodyForEnding()
    {
        CancelInvoke(nameof(Dead));
    }

    /// <summary>처치 연출이 끝난 개체를 기존 사망 처리로 풀에 반환합니다.</summary>
    public void ReleaseBodyAfterEnding()
    {
        Dead();
    }

    public bool KillForCheat()
    {
        if (isActiveAndEnabled == false || healthPoint == null || healthPoint.Dead ||
            state == null || state.DeadMode)
        {
            return false;
        }

        healthPoint.Damage(Mathf.Max(1f, healthPoint.GetCurrentHP));
        state.SetDeadMode();
        OnDamageDeath();
        return true;
    }


    // 💡 IEnumerator -> async UniTaskVoid 로 변경
    private async UniTaskVoid Change_Color(float time, CancellationToken token)
    {
        try
        {
            foreach (Material mat in skinMaterials)
            {
                if (mat != null)
                {
                    mat.color = damageColor;
                }
            }

            await UniTask.Delay(TimeSpan.FromSeconds(time), cancellationToken: token);

            int index = 0;
            foreach (Material mat in skinMaterials)
            {
                if (mat != null)
                {
                    mat.color = originColors[index];
                }

                index++;
            }
        }
        catch (OperationCanceledException)
        {
            // 💡 몹이 죽거나 파괴되어 취소되었을 때 색깔 원상복구
            int index = 0;
            foreach (Material mat in skinMaterials)
            {
                if (mat != null)
                {
                    mat.color = originColors[index];
                }

                index++;
            }
        }
    }

    protected override void Dead()
    {
        // 이미 파괴 절차에 들어간 객체라면 무시! (Missing 에러 방어)
        if (this == null || gameObject == null || gameObject.activeInHierarchy == false)
        {
            return;
        }

        base.Dead();
        gameObject.SafeInvoke(v => v.SetActive(false));
    }

    private void ChangeType(StateType prevType, StateType newType)
    {
        if (newType == StateType.Dead)
        {
            OnDead?.Invoke(this);
        }
    }

    private void LookAttacker(GameObject attacker)
    {
        if (attacker == null)
        {
            return;
        }

        transform.LookAt(attacker.transform, Vector3.up);
    }

    public void ApplyLaunch(GameObject attacker, Weapon causer, DamageEvent devt)
    {
        ApplyLaunch(attacker, causer, devt?.hitData);
    }

    public void ApplyLaunch(GameObject attacker, Weapon causer, HitData hitData)
    {
        launch.SafeInvoke(v => v.ApplyLaunch(attacker, causer, hitData));
    }


    public override void SetGrade(MonsterGrade monsterGrade)
    {
        grade = monsterGrade;
        isBoss = grade == MonsterGrade.BOSS;
    }

    public override void SetGrade(MonsterData data)
    {
        if (data != null)
        {
            SetGrade(data.monsterGrade);
        }
    }

    public void SetSpawner(SpawnManager spawnManager)
    {
        Spawner = spawnManager;
    }

    /// <summary>웨이브 생성 시 풀에서 꺼낸 개체의 사망 상태와 전투 능력치를 초기화합니다.</summary>
    public void SetStatData(MonsterStatData statData)
    {
        if (statData == null || status == null)
        {
            return;
        }

        // 사망 시 물리 이동을 잠근 개체도 이번 스폰부터 다시 이동할 수 있어야 합니다.
        if (rigidbody != null)
        {
            rigidbody.isKinematic = false;
            rigidbody.linearVelocity = Vector3.zero;
            rigidbody.angularVelocity = Vector3.zero;
        }

        status.SetStatusValue(StatusType.ATTACK, statData.attack);
        status.SetStatusValue(StatusType.DEFENSE, statData.defense);
        status.SetStatusValue(StatusType.MOVESPEED, statData.speed);
        status.SetStatusValue(StatusType.ATTACKSPEED, 1.0f);

        if (healthPoint != null)
        {
            healthPoint.ResetForEnemySpawn(statData.hp);
        }
    }

}
