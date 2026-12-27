using System;
using UnityEngine;
using System.Collections.Generic;
using UnityEngine.Scripting.APIUpdating;
using UnityEngine.UIElements;

[MovedFrom(true, null, null, "Module_SpawnEffect")]
[ModuleCategory("Combat/Spawn Object")]
[Serializable]
public class Module_SpawnObject : SkillModule
{
    #region Damage

    [Header("Damage Settings")]
    public DamageApplyType damageApplyType = DamageApplyType.Inherit;

    [Tooltip("Multiply 모드 시 부모 데미지에 곱해질 기본 비율")]
    public float damageMultiplier = 1.0f;

    [Tooltip("Override 모드일 때만 사용하는 전용 데미지")]
    public DamageData damageData;

    #endregion


    #region Spawn

    [Header("Spawn Settings")]

    [Tooltip("SpawnPoint가 없을 경우 사용할 기존 로컬 위치")]
    public Vector3 spawnPosition;

    [SerializeField]
    private Vector3 spawnRotation;

    public Quaternion ValidSpawnQuaternion
    {
        get
        {
            return spawnRotation == Vector3.zero
                        ? Quaternion.identity
                        : Quaternion.Euler(spawnRotation);
        }
    }

    #endregion


    #region Pattern

    [Header("Pattern Settings")]

    [Tooltip("투사체 생성 방향 패턴")]
    public FirePatternType patternType = FirePatternType.RegularFan;

    [Tooltip("기본적으로 생성할 투사체 개수")]
    public int baseSpawnCount = 1;

    [Tooltip("투사체 사이의 각도")]
    public float baseAngleBetween = 0f;

    #endregion


    #region Prefab

    [Header("Spawn Prefab")]

    public GameObject spawnObj;

    public string objectName;

    [Tooltip("투사체 발사마다 동료 공격을 알립니다. 이 페이즈의 애니메이션 공격 알림은 대체됩니다.")]
    public bool broadcastAttackOnSpawn;

    [Tooltip("지정 몬스터의 포물선 포탄을 스킬 취소 시 경고와 함께 회수합니다.")]
    public bool cancelMortarWithSkill;

    [Tooltip("생성물을 현재 페이즈에 묶습니다. 페이즈가 끝나거나 스킬이 취소(스턴 등)되면 함께 비활성화됩니다.")]
    public bool trackUntilPhaseEnd;

    #endregion


    #region Lifetime

    [Header("Lifetime Settings")]

    [Tooltip("0 이하이면 프리팹 기본 수명을 사용")]
    public float baseLifeTime = -1.0f;
    [Tooltip("고정 수명 대신 현재 스킬 레벨의 Duration을 사용합니다.")]
    public bool useLevelDuration;

    [Min(0f), Tooltip("소비한 마탄 1개당 투사체 수명 증가 비율. 0.1 = 10%")]
    public float lifetimeBonusPerBullet;

    [Min(0f), Tooltip("소비한 마탄 1개당 분열 자탄의 사거리 증가 비율. 속도를 유지하고 자탄 수명을 늘립니다.")]
    public float childRangeBonusPerBullet;

    #endregion


    public override void OnNotify(
        Character owner,
        ActiveSkill skill,
        PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null)
        {
            return;
        }

        skill.AimInput.SafeInvoke(input => input.PrepareShot(skill));
        var attackBullets = skill.Runtime.Combat.TakeBulletsForAttack();


        // ============================================================
        // 1. 최종 Spawn Count
        // ============================================================
        //
        // SpawnCount는 SpawnPoint 선택과 완전히 별개다.
        //
        // 예:
        // SpawnPoint 2개
        // SpawnCount 3
        //
        // => 각 SpawnPoint에서 3개씩 생성
        // => 총 6개
        //
        int finalSpawnCount =
            skill.Runtime.PatternCount > 0
                ? skill.Runtime.PatternCount
                : baseSpawnCount;


        // ============================================================
        // 2. 최종 Pattern 값
        // ============================================================

        float finalAngleBetween =
            skill.Runtime.PatternAngle != 0f
                ? skill.Runtime.PatternAngle
                : baseAngleBetween;


        // ============================================================
        // 3. Damage 데이터 (Runtime 배율은 SetDamageInfo에서 별도로 전달)
        // ============================================================
        bool isCrit =
            skill.Runtime.Combat.IsCritical;
        foreach (var bullet in attackBullets)
        {
            isCrit |= bullet.isCrit;
        }

        DamageData finalDamageData =
            GetEffectiveDamageData(
                skill);


        // ============================================================
        // 4. 사용할 SpawnPoint 결정
        // ============================================================

        if (skill.Runtime.Spawn.SelectedSpawnPointIndices != null &&
            skill.Runtime.Spawn.SelectedSpawnPointIndices.Count > 0)
        {
            SpawnFromSelectedPoints(
                owner,
                skill,
                finalSpawnCount,
                finalAngleBetween,
                finalDamageData,
                isCrit,
                attackBullets);
        }
        else
        {
            // SpawnPoint 선택 모듈을 사용하지 않은 기존 스킬의
            // 하위 호환용 fallback
            SpawnFromOwnerTransform(
                owner,
                skill,
                finalSpawnCount,
                finalAngleBetween,
                finalDamageData,
                isCrit,
                attackBullets);
        }
        if (broadcastAttackOnSpawn)
        {
            owner.BroadcastAttack(skill.actionData, owner);
        }
    }


    // ====================================================================
    // Selected SpawnPoint 기반 생성
    // ====================================================================

    private void SpawnFromSelectedPoints(
        Character owner,
        ActiveSkill skill,
        int spawnCount,
        float angleBetween,
        DamageData damageData,
        bool isCrit,
        IReadOnlyList<BulletData> attackBullets)
    {
        var spawnContext = skill.Runtime.Spawn;

        foreach (int spawnPointIndex
                 in spawnContext.SelectedSpawnPointIndices)
        {
            if (spawnPointIndex < 0 ||
                spawnPointIndex >= spawnContext.SpawnPoints.Count)
            {
                Debug.LogWarning(
                    $"[{GetType().Name}] 잘못된 SpawnPoint Index: {spawnPointIndex}");

                continue;
            }


            SpawnPointData spawnPoint =
                spawnContext.SpawnPoints[spawnPointIndex];


            // --------------------------------------------------------
            // SpawnPoint의 위치 / 방향
            // --------------------------------------------------------

            Vector3 basePosition =
                spawnPoint.position;

            Quaternion baseRotation =
                spawnPoint.rotation;


            // --------------------------------------------------------
            // 해당 SpawnPoint에서 SpawnCount만큼 생성
            // --------------------------------------------------------

            SpawnProjectiles(
                owner,
                skill,
                basePosition,
                baseRotation,
                spawnCount,
                angleBetween,
                damageData,
                isCrit,
                attackBullets);
        }
    }


    // ====================================================================
    // 기존 방식 fallback
    // ====================================================================

    private void SpawnFromOwnerTransform(
        Character owner,
        ActiveSkill skill,
        int spawnCount,
        float angleBetween,
        DamageData damageData,
        bool isCrit,
        IReadOnlyList<BulletData> attackBullets)
    {
        Vector3 basePosition =
            owner.transform.TransformPoint(spawnPosition);

        Quaternion baseRotation =
            owner.transform.rotation *
            ValidSpawnQuaternion;


        SpawnProjectiles(
            owner,
            skill,
            basePosition,
            baseRotation,
            spawnCount,
            angleBetween,
            damageData,
            isCrit,
            attackBullets);
    }


    // ====================================================================
    // 실제 생성
    // ====================================================================

    private void SpawnProjectiles(
        Character owner,
        ActiveSkill skill,
        Vector3 basePosition,
        Quaternion baseRotation,
        int spawnCount,
        float angleBetween,
        DamageData damageData,
        bool isCrit,
        IReadOnlyList<BulletData> attackBullets)
    {
        if (spawnCount <= 0)
        {
            return;
        }

        for (int i = 0; i < spawnCount; i++)
        {
            // --------------------------------------------------------
            // 1. 발사 방향 계산
            // --------------------------------------------------------

            Quaternion finalRotation;

            switch (patternType)
            {
                case FirePatternType.RegularFan:

                    finalRotation =
                        PositionHelpers.GetDirection(
                            owner.transform,
                            i,
                            spawnCount,
                            angleBetween,
                            0f);

                    break;


                case FirePatternType.RandomSpread:

                    finalRotation =
                        PositionHelpers.GetRandomSpread(
                            baseRotation,
                            angleBetween);

                    break;


                default:

                    finalRotation =
                        baseRotation;

                    break;
            }


            // --------------------------------------------------------
            // 2. 실제 Spawn
            // --------------------------------------------------------

            //GameObject obj = SpawnObject(
            //    skill,
            //    basePosition,
            //    finalRotation);

            bool isPoolerSpawn = false;
            string finalName =
          (string.IsNullOrEmpty(
              skill.Runtime.Spawn.OverridePrefabName) == false)
                  ? skill.Runtime.Spawn.OverridePrefabName
                  : objectName;

            GameObject obj = ObjectPooler.DeferredSpawnFromPool(
                finalName,
                basePosition,
                finalRotation);


            isPoolerSpawn = true;
            if (obj == null)
            {
                // ------------------------------------------------------------
                // Instantiate
                // ------------------------------------------------------------

                if (spawnObj != null)
                {
                    obj = UnityEngine.Object.Instantiate(
                        spawnObj,
                        basePosition,
                        finalRotation);
                    isPoolerSpawn = false;
                }
                else
                {
                    continue;
                }
            }

            // --------------------------------------------------------
            // 3. ISkillEffect 초기화
            // --------------------------------------------------------

            if (skill.Runtime.Cast.MaxChargeTime > 0f && obj.TryGetComponent<HyperBeamCartoonVFX>(out var beamVFX))
            {
                beamVFX.SetChargeProgress(skill.Runtime.Cast.ChargeProgress);
            }

            if (obj.TryGetComponent<BaseProjectile>(out var bulletProjectile))
            {
                bulletProjectile.SetMagicBullets(attackBullets, skill.Runtime.Combat.BulletApplyMode);
            }

            if (obj.TryGetComponent<ISkillEffect>(
                    out var skillEffect))
            {
                skillEffect.SetDamageInfo(
                    owner,
                    damageData,
                    isCrit,
                    skill.Runtime.DamageMultiplier);

                skillEffect.AddIgnore(owner);
            }


            // --------------------------------------------------------
            // 4. Target Position
            // --------------------------------------------------------

            if (obj.TryGetComponent<BulletRainZone>(out var rain))
            {
                rain.SetRadiusMultiplier(skill.Runtime.Spawn.BulletRainRadiusMultiplier);
            }

            if (obj.TryGetComponent<ITargetableEffect>(
                    out var targetable))
            {
                if (cancelMortarWithSkill && obj.TryGetComponent<ParabolicProjectile_UniTask>(out var mortar))
                {
                    mortar.BindSkillLifetime(skill);
                }
                targetable.SetTargetPosition(
                    skill.Runtime.Spawn.TargetPosition);
            }


            // --------------------------------------------------------
            // 5. Lifetime
            // --------------------------------------------------------

            if (obj.TryGetComponent<AssistDrone>(out var assistDrone))
            {
                assistDrone.SetPoolSpawn(isPoolerSpawn);
                assistDrone.SetFollowDamage(damageData, isCrit, skill.Runtime.DamageMultiplier);
                assistDrone.SetLifetimeBuffIcon(skill.Icon);
            }

            if ((useLevelDuration || baseLifeTime > 0f) &&
                obj.TryGetComponent<ILifetimeSetup>(
                    out var lifetime))
            {
                lifetime.SetLifeTime(useLevelDuration ? skill.Runtime.Spawn.Lifetime : baseLifeTime);
            }

            if (attackBullets.Count > 0)
            {
                if (lifetimeBonusPerBullet > 0f && obj.TryGetComponent<AbstractProjectile>(out var projectile))
                {
                    projectile.ScaleLifeTime(1f + attackBullets.Count * lifetimeBonusPerBullet);
                }

                if (childRangeBonusPerBullet > 0f && obj.TryGetComponent<SplitMotherProjectile>(out var mother))
                {
                    mother.SetChildRangeMultiplier(1f + attackBullets.Count * childRangeBonusPerBullet);
                }
            }


            // --------------------------------------------------------
            // 6. Owner
            // --------------------------------------------------------

            if (obj.TryGetComponent<IOwnerSetup>(
                    out var ownerSetup))
            {
                ownerSetup.SetupOwner(owner);
            }


            // --------------------------------------------------------
            // 7. Passive OnSpawn
            // --------------------------------------------------------

            if (skillEffect != null)
            {
                AppManager.Instance.SafeInvoke(
                    v => v.GetPassiveSystem()
                        ?.BroadcastOnSpawnObject(
                            skillEffect,
                            skill));
            }

            if (isPoolerSpawn)
            {
                ObjectPooler.FinishSpawn(obj);
            }
            else
            {
                ObjectPooler.NotifySpawnActivated(obj);
            }

            if (trackUntilPhaseEnd)
            {
                skill.AddTrackedEffect(obj);
            }
        }
    }


    //// ====================================================================
    //// Object 생성
    //// ====================================================================

    //private GameObject SpawnObject(
    //    ActiveSkill skill,
    //    Vector3 position,
    //    Quaternion rotation)
    //{
    //    string finalName =
    //        !string.IsNullOrEmpty(
    //            skill.Runtime.Spawn.OverridePrefabName)
    //                ? skill.Runtime.Spawn.OverridePrefabName
    //                : objectName;


    //    // ------------------------------------------------------------
    //    // Pool
    //    // ------------------------------------------------------------

    //    if (!string.IsNullOrEmpty(finalName))
    //    {
    //        GameObject obj =
    //            ObjectPooler.DeferredSpawnFromPool(
    //                finalName,
    //                position,
    //                rotation);

    //        if (obj != null)
    //        {
    //            ObjectPooler.FinishSpawn(obj);
    //        }

    //        return obj;
    //    }


    //    // ------------------------------------------------------------
    //    // Instantiate
    //    // ------------------------------------------------------------

    //    if (spawnObj != null)
    //    {
    //        return UnityEngine.Object.Instantiate(
    //            spawnObj,
    //            position,
    //            rotation);
    //    }


    //    Debug.LogWarning(
    //        $"[{GetType().Name}] Spawn할 Object가 없습니다.");

    //    return null;
    //}


    // ====================================================================
    // Damage
    // ====================================================================

    private DamageData GetEffectiveDamageData(ActiveSkill skill)
    {
        var source = damageApplyType == DamageApplyType.Override ? damageData : skill?.damageData;
        if (source == null)
        {
            return new DamageData();
        }

        float ignoreBonus = skill?.Runtime?.Combat?.IgnoreDefenseBonus ?? 0f;
        var result = skill != null ? skill.CreateDamageSnapshot(source) : source.Clone();
        if (damageApplyType == DamageApplyType.Multiply)
        {
            result.baseDamage *= damageMultiplier;
            result.statCoefficient *= damageMultiplier;
        }
        result.ignoreDefenseRate = Mathf.Clamp01(result.ignoreDefenseRate + ignoreBonus);
        // Runtime multiplier is passed separately to SetDamageInfo, exactly once.
        return result;
    }

    public override SkillModule Clone()
    {
        Module_SpawnObject clone =
            (Module_SpawnObject)base.Clone();

        if (damageData != null)
        {
            clone.damageData =
                damageData.Clone();
        }

        return clone;
    }
}
