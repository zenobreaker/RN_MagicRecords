using UnityEngine;

/// <summary>웅크린 동안 정면에서 들어온 공격의 피해와 경직을 막습니다. 등 뒤 공격은 그대로 받습니다.</summary>
[DisallowMultipleComponent]
public sealed class FrontalGuardComponent : MonoBehaviour
{
    [SerializeField, Range(0f, 1f), Tooltip("정면에서 받은 피해를 줄이는 비율입니다. 0.7이면 30%만 받습니다.")]
    private float damageReduction = 0.7f;
    [SerializeField, Range(0f, 360f), Tooltip("정면으로 인정하는 전체 각도입니다.")]
    private float guardAngle = 150f;
    [SerializeField, Tooltip("정면 공격을 막았을 때 재생하는 효과음입니다.")]
    private string blockSoundName = "sfx_mon_dull_hit_01";
    [SerializeField, Min(0f), Tooltip("연사 공격을 막을 때 효과음이 겹치지 않게 하는 최소 간격입니다.")]
    private float blockSoundInterval = 0.12f;

    private float nextBlockSoundTime;

    public bool IsGuarding
    {
        get;
        private set;
    }

    private void OnDisable()
    {
        EndGuard();
    }

    public void BeginGuard()
    {
        IsGuarding = true;
    }

    public void EndGuard()
    {
        IsGuarding = false;
    }

    /// <summary>공격자가 정면 각도 안에 있는 직접 공격인지 확인합니다. 지속 피해는 막지 않습니다.</summary>
    public bool IsBlocking(GameObject attacker, DamageEvent damageEvent)
    {
        if (IsGuarding == false || attacker == null || damageEvent == null ||
            damageEvent.IsDOTEffect() || damageEvent.IsStatusEffectDamage)
        {
            return false;
        }

        Vector3 direction = attacker.transform.position - transform.position;
        direction.y = 0f;
        Vector3 forward = transform.forward;
        forward.y = 0f;
        return Vector3.Angle(forward, direction) <= guardAngle * 0.5f;
    }

    /// <summary>막은 피해에 감소 비율을 적용하고 효과음을 재생합니다.</summary>
    public float ReduceDamage(float damage)
    {
        if (Time.time >= nextBlockSoundTime)
        {
            nextBlockSoundTime = Time.time + blockSoundInterval;
            SoundManager.Instance.SafeInvoke(manager => manager.PlaySFX(blockSoundName));
        }

        return damage * (1f - damageReduction);
    }
}
