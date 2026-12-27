using System;
using UnityEngine;

[ModuleCategory("Utility/Charge Wait")]
[Serializable]
public class Module_ChargeWait : SkillModule
{
    [Tooltip("Runtime\uc774 \uc5c6\uc744 \ub54c\ub9cc \uc0ac\uc6a9\ud558\ub294 \uc608\ube44 \uac12\uc785\ub2c8\ub2e4. \uc2e4\uc81c \ucd5c\ub300 \ucda9\uc804 \uc2dc\uac04\uc740 \uc2a4\ud0ac\uc758 \ub808\ubca8\ubcc4 chargeTime\uc5d0\uc11c \uc124\uc815\ud569\ub2c8\ub2e4.")]
    public float maxChargeTime = 3.0f;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (skill == null)
        {
            return;
        }

        skill.BeginCharge(maxChargeTime);
    }

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }
}
