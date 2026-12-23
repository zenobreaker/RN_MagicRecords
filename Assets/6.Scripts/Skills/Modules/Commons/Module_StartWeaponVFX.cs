using System;
using System.Collections.Generic;
using UnityEngine;

[ModuleCategory("Common/StartWeaponVFX")]
[Serializable]
public class Module_StartWeaponVFX : Module_SpawnWeaponVFX
{
    [Tooltip("StopWeaponVFX에 같은 ID를 지정하면 이 이펙트들을 제거합니다.")]
    public string effectId = "WeaponVFX";

    [Tooltip("생성된 이펙트가 무기의 생성 지점을 따라갑니다.")]
    public bool followEffectSpawnPoint = true;

    [Tooltip("충전율에 따라 무기 파티클을 파란색에서 보라색으로 바꿉니다.")]
    public bool tintByCharge;

    [NonSerialized] private List<ParticleSystem> chargeParticles;
    [NonSerialized] private ParticleSystem.Particle[] buffer;
    [NonSerialized] private Color currentTint;

    /// <summary>복제된 모듈이 다른 시전의 입자 목록과 버퍼를 공유하지 않도록 합니다.</summary>
    public override SkillModule Clone()
    {
        var clone = (Module_StartWeaponVFX)base.Clone();
        clone.chargeParticles = null;
        clone.buffer = null;
        return clone;
    }

    /// <summary>충전이 끝날 때까지 총구 이펙트를 유지하고 최초 색상을 설정합니다.</summary>
    protected override void OnEffectSpawned(GameObject instance, ActiveSkill skill)
    {
        if (tintByCharge == false || instance == null)
        {
            return;
        }

        if (instance.TryGetComponent<ParticleSystem>(out var root))
        {
            var main = root.main;
            main.stopAction = ParticleSystemStopAction.None;
        }

        chargeParticles ??= new List<ParticleSystem>();
        currentTint = GetTint(skill.Runtime.Cast.ChargeProgress);
        foreach (var particles in instance.GetComponentsInChildren<ParticleSystem>(true))
        {
            chargeParticles.Add(particles);
            ApplyTint(particles);
        }
    }

    /// <summary>충전 단계가 바뀌었을 때만 이미 방출된 입자와 새 입자에 동일한 색을 적용합니다.</summary>
    public override void Update(Character owner, ActiveSkill skill, PhaseSkill phase, float deltaTime)
    {
        if (chargeParticles == null || chargeParticles.Count == 0)
        {
            return;
        }

        Color tint = GetTint(skill.Runtime.Cast.ChargeProgress);
        if (currentTint == tint)
        {
            return;
        }

        currentTint = tint;
        foreach (var particles in chargeParticles)
        {
            if (particles != null)
            {
                ApplyTint(particles);
            }
        }
    }

    /// <summary>절반까지는 파란색, 이후는 보라색, 완충 시에는 밝은 보라색을 사용합니다.</summary>
    private static Color GetTint(float progress)
    {
        if (progress <= 0.5f)
        {
            return new Color(0.07f, 0.48f, 1f);
        }

        return progress < 1f ? new Color(0.65f, 0.1f, 1f) : new Color(0.92f, 0.48f, 1f);
    }

    /// <summary>버텍스 색을 사용하는 파티클 셰이더에 원래 밝기와 투명도를 유지한 색상을 전달합니다.</summary>
    private void ApplyTint(ParticleSystem particles)
    {
        var main = particles.main;
        Color original = main.startColor.color;
        Color color = currentTint * original.maxColorComponent;
        color.a = original.a;
        main.startColor = color;

        int count = particles.particleCount;
        if (count == 0)
        {
            return;
        }
        if (buffer == null || buffer.Length < count)
        {
            buffer = new ParticleSystem.Particle[count];
        }

        count = particles.GetParticles(buffer);
        for (int i = 0; i < count; i++)
        {
            buffer[i].startColor = color;
        }
        particles.SetParticles(buffer, count);
    }

    /// <summary>충전 종료 또는 시전 취소 시 이펙트 참조를 해제합니다.</summary>
    public override void OnPhaseExit(Character owner, ActiveSkill skill, PhaseSkill phase)
    {
        chargeParticles?.Clear();
    }

    protected override string EffectId
    {
        get
        {
            return effectId;
        }
    }
    protected override bool FollowEffectSpawnPoint
    {
        get
        {
            return followEffectSpawnPoint;
        }
    }
    protected override bool ReplaceExistingEffects
    {
        get
        {
            return true;
        }
    }
}
