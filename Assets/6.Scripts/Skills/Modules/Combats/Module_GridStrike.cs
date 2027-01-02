using System;
using UnityEngine;

/// <summary>시전자를 중심으로 바닥을 바둑판처럼 나눠, 한 칸 건너 한 칸씩 두 번에 걸쳐 공격합니다.</summary>
[Serializable]
[ModuleCategory("Monster/Grid Strike")]
public sealed class Module_GridStrike : SkillModule
{
    [Min(1), Tooltip("한 변의 칸 수입니다.")]
    public int gridSize = 3;
    [Min(1f)] public float cellSize = 8f;
    [Min(0), Tooltip("0이면 중앙과 모서리 칸을, 1이면 나머지 칸을 공격합니다.")]
    public int parity;
    [Tooltip("한 칸의 예고와 공격입니다.")]
    public Module_SpawnWarningSign cellSign = new();

    public override void Init(Character owner)
    {
        cellSign.Init(owner);
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || skill == null)
        {
            return;
        }

        // 시전자가 어느 쪽을 보고 있어도 칸은 항상 지도와 나란히 놓습니다.
        cellSign.startAngleOffset = -owner.transform.eulerAngles.y;
        Vector3 previousTarget = skill.Runtime.Spawn.TargetPosition;
        float center = (gridSize - 1) * 0.5f;
        for (int x = 0; x < gridSize; x++)
        {
            for (int z = 0; z < gridSize; z++)
            {
                if ((x + z) % 2 != parity)
                {
                    continue;
                }

                skill.Runtime.Spawn.TargetPosition = owner.transform.position +
                    new Vector3((x - center) * cellSize, 0f, (z - center) * cellSize);
                cellSign.OnNotify(owner, skill, phaseSkill);
            }
        }

        skill.Runtime.Spawn.TargetPosition = previousTarget;
    }

    public override SkillModule Clone()
    {
        var clone = (Module_GridStrike)base.Clone();
        clone.cellSign = (Module_SpawnWarningSign)cellSign.Clone();
        return clone;
    }
}
