using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>대상의 옆자리로 뛰어 이동한 뒤 다음 페이즈로 넘어갑니다. 양옆이 모두 막혀 있으면 제자리에서 바로 이어 갑니다.</summary>
[Serializable]
[ModuleCategory("Movement/Flank Hop")]
public sealed class Module_FlankHop : SkillModule
{
    [Min(0.1f), Tooltip("대상에게서 옆으로 떨어진 착지 거리입니다.")]
    public float sideDistance = 3f;
    [Min(0.05f)] public float duration = 0.4f;

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null || skill.IsActive == false || skill.IsEnding)
        {
            return;
        }

        Vector3 origin = owner.transform.position;
        if (owner.TryGetComponent<MovementComponent>(out var movement) == false ||
            TryFindLanding(origin, skill.Runtime.Spawn.TargetPosition, out Vector3 landing) == false)
        {
            skill.EndPhaseAndNext();
            return;
        }

        int version = skill.PhaseVersion;
        Vector3 offset = landing - origin;
        offset.y = 0f;
        movement.MoveOverTime(offset, offset.magnitude, duration, true, onFinished: _ =>
        {
            if (skill.IsCurrentPhase(version))
            {
                skill.EndPhaseAndNext();
            }
        }, cancellationToken: skill.PhaseToken);
    }

    /// <summary>무작위로 고른 쪽을 먼저 확인하고, 막혀 있으면 반대쪽을 사용합니다.</summary>
    private bool TryFindLanding(Vector3 origin, Vector3 target, out Vector3 landing)
    {
        landing = origin;
        Vector3 toTarget = target - origin;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude <= 0.01f ||
            NavMesh.SamplePosition(origin, out NavMeshHit start, 1f, NavMesh.AllAreas) == false)
        {
            return false;
        }

        Vector3 side = Vector3.Cross(Vector3.up, toTarget.normalized) * sideDistance;
        if (UnityEngine.Random.value < 0.5f)
        {
            side = -side;
        }

        return TrySide(start.position, target + side, out landing) || TrySide(start.position, target - side, out landing);
    }

    private static bool TrySide(Vector3 start, Vector3 candidate, out Vector3 landing)
    {
        landing = candidate;
        if (NavMesh.SamplePosition(candidate, out NavMeshHit hit, 0.7f, NavMesh.AllAreas) == false ||
            NavMesh.Raycast(start, hit.position, out _, NavMesh.AllAreas))
        {
            return false;
        }

        landing = hit.position;
        return true;
    }
}
