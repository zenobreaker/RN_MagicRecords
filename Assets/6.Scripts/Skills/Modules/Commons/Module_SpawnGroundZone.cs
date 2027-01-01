using System;
using UnityEngine;

/// <summary>대상 위치나 시전자 발밑에 장판을 남깁니다. 돌진 중에는 이동 진행 시점마다 실행해 자국을 만듭니다.</summary>
[Serializable]
[ModuleCategory("Monster/Spawn Ground Zone")]
public sealed class Module_SpawnGroundZone : SkillModule
{
    private const float GroundOffset = 0.02f;

    public string poolTag = "SwampZone";
    [Tooltip("켜면 스킬의 대상 위치에, 끄면 시전자 발밑에 만듭니다.")]
    public bool useTargetPosition = true;
    [Min(0.1f)] public float startRadius = 2.5f;
    [Min(0.1f)] public float endRadius = 5f;
    [Min(0f)] public float growTime = 4f;
    [Min(0.1f)] public float lifetime = 16f;
    [Min(0), Tooltip("시전자 한 기가 동시에 유지하는 최대 개수입니다. 0이면 제한하지 않습니다.")]
    public int maximumCount = 3;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null)
        {
            return;
        }

        Vector3 position = useTargetPosition ? skill.Runtime.Spawn.TargetPosition : owner.transform.position;
        position.y = owner.transform.position.y + GroundOffset;
        GroundZone zone = ObjectPooler.DeferredSpawnFromPool<GroundZone>(poolTag, position, Quaternion.identity);
        if (zone == null)
        {
            return;
        }

        zone.Setup(owner, startRadius, endRadius, growTime, lifetime);
        ObjectPooler.FinishSpawn(zone.gameObject);
        if (maximumCount > 0)
        {
            GroundZone.LimitCount(owner, maximumCount);
        }
    }
}
