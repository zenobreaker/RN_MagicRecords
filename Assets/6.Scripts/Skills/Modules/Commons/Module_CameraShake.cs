using System;
using UnityEngine;


[ModuleCategory("Common/Camera Shake")]
[Serializable]
public class Module_CameraShake : SkillModule
{
    [Header("Camera Shake")]
    [Tooltip("스킬 전용 셰이크 프리셋입니다. 지정하면 아래 기존 설정 대신 사용합니다.")]
    public SO_CameraShakePreset preset;

    public Vector3 impulseDirection;

    [Tooltip("Cinemachine NoiseSettings asset")]
    public Unity.Cinemachine.NoiseSettings settings;

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (preset != null)
        {
            MovableCameraShaker.Instance.SafeInvoke(shaker => shaker.PlayPreset(preset));
            return;
        }

        if (MovableCameraShaker.Instance != null)
        {
            MovableCameraShaker.Instance.Play_Impulse(settings);
        }
    }
}