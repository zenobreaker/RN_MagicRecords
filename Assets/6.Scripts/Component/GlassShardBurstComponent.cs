using System.Collections.Generic;
using UnityEngine;

/// <summary>쓰러질 때 유리 파편을 흩뿌려 주변의 다른 적에게만 피해를 줍니다. 파편에 쓰러진 개체도 정해진 횟수까지 이어서 터집니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Enemy))]
public sealed class GlassShardBurstComponent : MonoBehaviour
{
    private static readonly List<Character> targets = new();

    [SerializeField, Min(0.1f)] private float radius = 2.5f;
    [SerializeField, Range(0f, 2f), Tooltip("이 개체의 최대 체력 대비 파편 피해 비율입니다.")]
    private float healthRatio = 0.6f;
    [SerializeField, Min(0), Tooltip("처음 쓰러진 개체 이후 파편으로 이어질 수 있는 최대 횟수입니다.")]
    private int maximumChain = 2;
    [SerializeField, Range(0f, 1f), Tooltip("쓰러진 뒤 파편이 터지기까지의 시간입니다. 연쇄가 차례로 번지는 간격이 됩니다.")]
    private float burstDelay = 0.12f;
    [SerializeField] private string effectTag = "GlassShatter";
    [SerializeField] private string soundName = "Ice_Crack";

    private Enemy owner;
    private HealthPointComponent health;
    private StateComponent state;
    private bool burstPending;
    private float burstTime;
    private int chainDepth;

    private void Awake()
    {
        owner = GetComponent<Enemy>();
        health = GetComponent<HealthPointComponent>();
        state = GetComponent<StateComponent>();
    }

    /// <summary>풀에서 다시 등장할 때 이전 연쇄 기록을 지우고 사망을 감지합니다.</summary>
    private void OnEnable()
    {
        burstPending = false;
        chainDepth = 0;
        owner.OnDead += RequestBurst;
    }

    private void OnDisable()
    {
        burstPending = false;
        owner.OnDead -= RequestBurst;
    }

    /// <summary>광역 공격이 적 목록을 순회하는 중일 수 있어 실제 파편은 이후 갱신에서 처리합니다.</summary>
    private void RequestBurst(Character deadCharacter)
    {
        burstPending = true;
        burstTime = Time.time + burstDelay;
    }

    private void Update()
    {
        if (burstPending == false || Time.time < burstTime)
        {
            return;
        }

        burstPending = false;
        Burst();
    }

    private void Burst()
    {
        if (string.IsNullOrEmpty(effectTag) == false)
        {
            ObjectPooler.SpawnFromPool(effectTag, transform.position + Vector3.up * 0.4f);
        }
        SoundManager.Instance.SafeInvoke(sound => sound.PlaySFX(soundName));

        // 마지막 연쇄로 쓰러진 개체는 깨지는 연출만 보여 줍니다.
        if (chainDepth >= maximumChain + 1)
        {
            return;
        }

        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        if (health != null)
        {
            DamageNearby(player, transform.position, radius, health.GetMaxHP * healthRatio, chainDepth, owner);
        }
    }

    /// <summary>한 지점에서 튄 유리 파편으로 주변의 적에게만 피해를 줍니다. 부서지는 유리 결정도 같은 규칙을 사용합니다.</summary>
    internal static void DamageNearby(Player player, Vector3 center, float radius, float damage, int chainDepth, Character source)
    {
        BattleManager battle = BattleManager.Instance;
        if (player == null || battle == null)
        {
            return;
        }

        targets.Clear();
        targets.AddRange(battle.CurrentEnemies);
        foreach (Character target in targets)
        {
            if (target != source)
            {
                TryHit(player, target, center, radius, damage, chainDepth);
            }
        }
        targets.Clear();
    }

    /// <summary>범위 안의 살아 있는 적에게 피해를 주고, 그 적이 이어서 터질 때 사용할 연쇄 횟수를 넘깁니다.</summary>
    private static void TryHit(Player player, Character target, Vector3 center, float radius, float damage, int chainDepth)
    {
        if (target == null || target.isActiveAndEnabled == false)
        {
            return;
        }

        Vector3 offset = target.transform.position - center;
        offset.y = 0f;
        if (offset.sqrMagnitude > radius * radius)
        {
            return;
        }

        bool canChain = target.TryGetComponent<GlassShardBurstComponent>(out var next);
        if (canChain && next.state.SafeInvoke(value => value.DeadMode))
        {
            return;
        }
        if (canChain)
        {
            next.chainDepth = chainDepth + 1;
        }

        // 플레이어의 처치로 기록하되, 연쇄마다 역경직·마나 회복·레코드가 발동하지 않게 합니다.
        var damageEvent = new DamageEvent(damage)
        {
            IsStatusEffectDamage = true,
            SuppressRecordTriggers = true,
        };
        CombatHelper.ApplyDamage(player, damageEvent, target.gameObject, target.transform.position);

        if (canChain && next.state.SafeInvoke(value => value.DeadMode) == false)
        {
            next.chainDepth = 0;
        }
    }
}
