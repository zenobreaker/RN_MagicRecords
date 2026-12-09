using Cysharp.Threading.Tasks;
using System;
using System.Threading;
using UnityEngine;


[ModuleCategory("Utility/Charge Wait")]
[Serializable]
public class Module_ChargeWait : SkillModule
{
    [Tooltip("Runtime\uc774 \uc5c6\uc744 \ub54c\ub9cc \uc0ac\uc6a9\ud558\ub294 \uc608\ube44 \uac12\uc785\ub2c8\ub2e4. \uc2e4\uc81c \ucd5c\ub300 \ucda9\uc804 \uc2dc\uac04\uc740 \uc2a4\ud0ac\uc758 \ub808\ubca8\ubcc4 chargeTime\uc5d0\uc11c \uc124\uc815\ud569\ub2c8\ub2e4.")]
    public float maxChargeTime = 3.0f;
    private float currentMaxChargeTime;

    private CancellationTokenSource chargeCts;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (skill == null)
        {
            return;
        }

        CancelCharge();

        currentMaxChargeTime = (skill.Runtime?.Cast?.MaxChargeTime ?? maxChargeTime) /
            Mathf.Max(0.01f, skill.Runtime?.Cast?.ChargeSpeedMultiplier ?? 1f);
        chargeCts = CancellationTokenSource.CreateLinkedTokenSource(skill.PhaseToken);

        skill.isWaitingForRelease = true;
        WaitForMaxChargeAsync(skill, chargeCts.Token).Forget();
    }
    private async UniTaskVoid WaitForMaxChargeAsync(ActiveSkill skill, CancellationToken token)
    {
        if (currentMaxChargeTime > 0f)
        {
            // 최대 시간 대기
            bool isCancelled = await UniTask.Delay(TimeSpan.FromSeconds(currentMaxChargeTime)
                , cancellationToken: token)
                .SuppressCancellationThrow();

            // 중간에 유저가 키를 떼서(OnReleaseKey) 캔슬되었다면 조용히 종료!
            if (isCancelled)
            {
                return;
            }
        }
    }

    public override bool ControlsPhaseLifecycle()
    {
        return true;
    }


    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        CancelCharge();
    }

    private void CancelCharge()
    {
        if (chargeCts == null)
        {
            return;
        }

        chargeCts.Cancel();
        chargeCts.Dispose();
        chargeCts = null;
    }
}
