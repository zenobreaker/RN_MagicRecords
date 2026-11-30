using System;
using UnityEngine;
using UnityEngine.AI;

/// <summary>드론 포격 한 번의 착탄 지점을 미리 확정하고 서로 겹치지 않는 위치만 사용합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Bombardment Target")]
public sealed class Module_MonsterBombardmentTarget : SkillModule
{
    public bool generatePositions;
    [Min(1)] public int count = 6;
    [Min(1f)] public float areaRadius = 12f;
    [Min(0f)] public float impactRadius = 3f;
    [Min(0f)] public float safeGap = 1.5f;
    [Min(0)] public int targetIndex;

    /// <summary>최초 예고 때 위치를 고정하고 후속 포탄은 저장된 지점을 순서대로 사용합니다.</summary>
    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null)
        {
            return;
        }

        var positions = skill.Runtime.Spawn.TargetPositions;
        if (generatePositions)
        {
            positions.Clear();
            Vector3 center = skill.Runtime.Spawn.TargetPosition;
            if (NavMesh.SamplePosition(center, out var centerHit, 2f, NavMesh.AllAreas) == false)
            {
                skill.EndPhaseAndNext();
                return;
            }

            center = centerHit.position;
            float separation = impactRadius * 2f + safeGap;
            for (int attempt = 0; attempt < count * 40 && positions.Count < count; attempt++)
            {
                Vector2 offset = UnityEngine.Random.insideUnitCircle * areaRadius;
                Vector3 candidate = center + new Vector3(offset.x, 0f, offset.y);
                if (NavMesh.SamplePosition(candidate, out var hit, 1f, NavMesh.AllAreas) == false ||
                    Mathf.Abs(hit.position.y - center.y) > 1f ||
                    NavMesh.Raycast(center, hit.position, out _, NavMesh.AllAreas))
                {
                    continue;
                }

                candidate = hit.position;
                bool separated = true;
                foreach (Vector3 existing in positions)
                {
                    if ((candidate - existing).sqrMagnitude < separation * separation)
                    {
                        separated = false;
                        break;
                    }
                }

                if (separated)
                {
                    positions.Add(candidate);
                }
            }
        }

        // 좁은 방에서는 겹치는 포탄을 억지로 추가하지 않고 배치하지 못한 발사를 생략합니다.
        if (targetIndex >= positions.Count)
        {
            skill.EndPhaseAndNext();
            return;
        }

        skill.Runtime.Spawn.TargetPosition = positions[targetIndex];
    }
}
