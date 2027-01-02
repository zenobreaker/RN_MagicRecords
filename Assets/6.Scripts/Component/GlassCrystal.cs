using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>플레이어가 부술 수 있는 유리 결정입니다. 부서지면 주변 적에게 파편 피해를 주고, 남아 있는 동안에는 레이저를 굴절시킵니다.</summary>
[DisallowMultipleComponent]
public sealed class GlassCrystal : MonoBehaviour, IDamagable, ITeamAgent
{
    private const int EnemyTeamId = 2;
    private static readonly List<GlassCrystal> activeCrystals = new();

    /// <summary>현재 방에 남아 있는 결정입니다.</summary>
    public static IReadOnlyList<GlassCrystal> ActiveCrystals => activeCrystals;

    [SerializeField, Min(1f)] private float durability = 30f;
    [SerializeField, Min(0.1f), Tooltip("레이저가 이 거리 안을 지나면 결정에 부딪혀 굴절됩니다.")]
    private float refractRadius = 0.7f;
    [SerializeField, Min(0.1f)] private float burstRadius = 3.5f;
    [SerializeField, Min(0f)] private float burstDamage = 40f;
    [SerializeField] private string effectTag = "GlassShatter";
    [SerializeField] private string soundName = "Ice_Crack";

    /// <summary>플레이어가 부순 직후 한 번 호출합니다. 코드로 끈 경우에는 호출하지 않습니다.</summary>
    public event Action<GlassCrystal> OnShattered;

    private float remaining;
    private GenenricTeamId teamId = new GenenricTeamId(EnemyTeamId);

    public float RefractRadius => refractRadius;

    private void OnEnable()
    {
        remaining = durability;
        activeCrystals.Add(this);
    }

    private void OnDisable()
    {
        activeCrystals.Remove(this);
    }

    public void SetGenericTeamId(GenenricTeamId id)
    {
        teamId = id;
    }

    /// <summary>적과 같은 편으로 취급해 몬스터의 공격에는 부서지지 않게 합니다.</summary>
    public GenenricTeamId GetGeneriTeamId()
    {
        return teamId;
    }

    public void OnDamage(GameObject attacker, Weapon causer, Vector3 hitPoint, DamageEvent damageEvent)
    {
        if (damageEvent == null || isActiveAndEnabled == false || attacker == null ||
            attacker.TryGetComponent<Player>(out var player) == false)
        {
            return;
        }

        remaining -= damageEvent.BaseDamage;
        if (remaining <= 0f)
        {
            Shatter(player);
        }
    }

    /// <summary>먼저 비활성화해 파편 피해가 같은 결정으로 되돌아오지 않게 합니다.</summary>
    private void Shatter(Player player)
    {
        Vector3 center = transform.position;
        gameObject.SetActive(false);
        ObjectPooler.SpawnFromPool(effectTag, center + Vector3.up * 0.8f);
        SoundManager.Instance.SafeInvoke(sound => sound.PlaySFX(soundName));
        GlassShardBurstComponent.DamageNearby(player, center, burstRadius, burstDamage, 0, null);
        OnShattered?.Invoke(this);
    }
}
