using System;
using UnityEngine;

/// <summary>설치물과 탄환의 생성 시점에만 적용하는 사수 모디파이어입니다.</summary>
[Serializable]
public abstract class ShooterAreaModifier : PassiveModule
{
    public int targetSkillID;
    public override int TargetSkillID => targetSkillID;

    protected ShooterAreaModifier()
    {
        triggerTime = PassiveTriggerTime.OnSpawnObject;
    }

    protected bool Matches(ActiveSkill skill)
    {
        return skill != null && skill.SkillID == targetSkillID;
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/레일건 잔류 전류")]
public sealed class Module_Passive_RailgunResidual : ShooterAreaModifier
{
    [Min(0.05f)] public float tickInterval = 0.5f;
    [Min(1)] public int tickCount = 4;
    [Min(0f)] public float tickMultiplier = 0.15f;

    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is RailgunShot shot)
        {
            shot.ConfigureCurrent(tickInterval, tickCount, tickMultiplier, false);
        }
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/레일건 과부하 축전")]
public sealed class Module_Passive_RailgunOverload : ShooterAreaModifier
{
    [Min(1)] public int equivalentTicks = 4;
    [Min(0f)] public float equivalentTickMultiplier = 0.15f;

    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is RailgunShot shot)
        {
            shot.ConfigureCurrent(0.5f, equivalentTicks, equivalentTickMultiplier, true);
        }
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/충전 중 이동")]
public sealed class Module_Passive_ChargeMovement : PassiveModule
{
    public int targetSkillID;
    [Range(0f, 1f)] public float speedMultiplier = 0.7f;
    public override int TargetSkillID => targetSkillID;

    public Module_Passive_ChargeMovement()
    {
        triggerTime = PassiveTriggerTime.OnSkillCast;
    }

    /// <summary>충전 시간은 변경하지 않고 이번 시전의 충전 중 이동만 허용합니다.</summary>
    public override void OnSkillCast(SkillUseEvent evt, SkillRuntimeContext context)
    {
        if (evt.SkillID != targetSkillID)
        {
            return;
        }

        context.Cast.ChargeMovementSpeedMultiplier = Mathf.Clamp01(speedMultiplier);
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/극악무도 블랙홀")]
public sealed class Module_Passive_BusterBlackHole : ShooterAreaModifier
{
    [Min(0f)] public float pullSpeed = 5f;

    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is BusterShotProjectile shot)
        {
            shot.SetBlackHole(pullSpeed);
        }
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/극악무도 마력 융합")]
public sealed class Module_Passive_BusterFusion : ShooterAreaModifier
{
    [Min(1f)] public float sizeMultiplier = 1.25f;
    [Min(0f)] public float damageMultiplier = 1.6f;

    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is BusterShotProjectile shot)
        {
            shot.SetFusion(sizeMultiplier, damageMultiplier);
        }
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/불릿레인 유동성 재해")]
public sealed class Module_Passive_RainTracking : ShooterAreaModifier
{
    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is BulletRainZone zone)
        {
            zone.ConfigureTracking();
        }
    }
}

[Serializable]
[ModuleCategory("Passive/Skill Modifier/불릿레인 응집된 마나")]
public sealed class Module_Passive_RainConcentrated : ShooterAreaModifier
{
    [Min(0.1f)] public float warningDuration = 0.8f;

    public override void OnSpawnObject(ISkillEffect spawnedObject, ActiveSkill casterSkill)
    {
        if (Matches(casterSkill) && spawnedObject is BulletRainZone zone)
        {
            zone.ConfigureConcentrated(warningDuration);
        }
    }
}
