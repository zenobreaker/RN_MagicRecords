using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>엘리트 한 기에 붙은 수식어를 실행합니다. 스폰할 때 붙으며, 풀로 돌아가면 수식어를 비웁니다.</summary>
[DisallowMultipleComponent]
public sealed class EliteAffixComponent : MonoBehaviour
{
    private const string ShieldEffectID = "EliteAffix_Shield";
    private const string CircleSignTag = "WarningSign_Circle";
    private const float ReinforcementSignRadius = 0.8f;

    /// <summary>원형 예고 표시에 반경만 전달합니다.</summary>
    private sealed class CircleWarningData : IWarningData
    {
        public CircleWarningData(float radius)
        {
            Radius = radius;
        }

        public float Radius
        {
            get;
        }
        public Vector2 RectSize => Vector2.zero;
        public Vector2 MaxRectSize => Vector2.zero;
        public float FanAngle => 0f;
        public float FanRadius => 0f;
    }

    private readonly List<WarningSign> signs = new();
    private readonly List<Vector3> reinforcementPoints = new();
    private SO_EliteAffixSettings settings;
    private SpawnManager spawner;
    private Enemy owner;
    private StateComponent state;
    private HealthPointComponent health;
    private Vector3 originalScale;
    private int monsterID;
    private bool isScaled;
    private bool startPending;
    private bool deathPending;
    private bool isSignaling;
    private float deathActionTime;
    private float nextSignalTime;
    private float signalEndTime;
    private int callCount;

    public EliteAffixType Affix
    {
        get;
        private set;
    }

    private EliteAffixType extraAffix;

    /// <summary>불안정한 기억으로 추가된 두 번째 수식어도 함께 검사합니다.</summary>
    private bool HasAffix(EliteAffixType type) => Affix == type || extraAffix == type;

    /// <summary>활성화하기 전에 이번 등장에 사용할 수식어를 지정합니다.</summary>
    public void Setup(SO_EliteAffixSettings affixSettings, EliteAffixType affix, SpawnManager spawnManager, int id, float scale,
        EliteAffixType secondary = EliteAffixType.None)
    {
        Clear();
        owner = GetComponent<Enemy>();
        state = GetComponent<StateComponent>();
        health = GetComponent<HealthPointComponent>();
        settings = affixSettings;
        spawner = spawnManager;
        monsterID = id;
        Affix = affix;
        extraAffix = secondary;
        startPending = affix != EliteAffixType.None;
        if (scale > 1f)
        {
            originalScale = transform.localScale;
            transform.localScale = originalScale * scale;
            isScaled = true;
        }
    }

    private void OnDisable()
    {
        Clear();
    }

    /// <summary>예고 표시, 웨이브 보류, 크기를 되돌려 다음 등장에 영향을 주지 않게 합니다.</summary>
    private void Clear()
    {
        ClearSigns();
        spawner.SafeInvoke(value => value.ReleaseWave(this));
        if (isScaled)
        {
            transform.localScale = originalScale;
            isScaled = false;
        }

        Affix = EliteAffixType.None;
        extraAffix = EliteAffixType.None;
        settings = null;
        spawner = null;
        startPending = false;
        deathPending = false;
        isSignaling = false;
        callCount = 0;
        reinforcementPoints.Clear();
    }

    private void Update()
    {
        if (Affix == EliteAffixType.None)
        {
            return;
        }
        if (deathPending)
        {
            UpdateDeathAction();
            return;
        }
        if (state == null || state.DeadMode)
        {
            return;
        }
        if (startPending)
        {
            TryStart();
            return;
        }
        if (HasAffix(EliteAffixType.Reinforcement))
        {
            UpdateReinforcement();
        }
    }

    /// <summary>로딩 화면이 끝나고 전투가 시작된 뒤에 안내하고 수식어를 켭니다.</summary>
    private void TryStart()
    {
        if (BattleManager.Instance.SafeInvoke(battle => battle.IsInBattle) == false)
        {
            return;
        }

        startPending = false;
        nextSignalTime = Time.time + settings.ReinforcementInterval;
        string announcement = settings.GetAnnouncement(Affix);
        if (extraAffix != EliteAffixType.None)
        {
            announcement += "\n" + settings.GetAnnouncement(extraAffix);
        }
        if (string.IsNullOrEmpty(announcement) == false)
        {
            UIManager.Instance.SafeInvoke(ui => ui.ShowToast(announcement));
        }
        if (HasAffix(EliteAffixType.Shield))
        {
            ApplyShield();
        }
    }

    /// <summary>기존 피해 흡수 효과를 시간 제한 없이 적용합니다.</summary>
    private void ApplyShield()
    {
        if (TryGetComponent<EffectComponent>(out var effects) == false || health == null)
        {
            return;
        }

        var shield = new RecordShieldEffect(
            ShieldEffectID, settings.ShieldDefinition, health.GetMaxHP * settings.ShieldHealthRatio, 0f);
        effects.ApplyEffect(shield, gameObject, gameObject);
        EffectBoundVisual.Spawn(settings.ShieldVisualTag, gameObject, shield);
    }

    /// <summary>
    /// 사망 처리에서 호출합니다. 마지막 적이었더라도 사망 수식어가 끝날 때까지 웨이브 종료를 보류합니다.
    /// 광역 공격이 적 목록을 순회하는 중일 수 있어 실제 동작은 다음 갱신에서 처리합니다.
    /// </summary>
    public void BeginDeathAction()
    {
        if (deathPending)
        {
            return;
        }

        isSignaling = false;
        ClearSigns();
        if (spawner == null || (HasAffix(EliteAffixType.Split) == false && HasAffix(EliteAffixType.Explosion) == false))
        {
            return;
        }

        deathPending = true;
        deathActionTime = Time.time;
        spawner.HoldWave(this);
        if (HasAffix(EliteAffixType.Explosion))
        {
            deathActionTime += settings.ExplosionDelay;
            SpawnSign(transform.position, settings.ExplosionRadius, settings.ExplosionDelay);
        }
    }

    private void UpdateDeathAction()
    {
        if (Time.time < deathActionTime)
        {
            return;
        }

        deathPending = false;
        try
        {
            if (HasAffix(EliteAffixType.Split))
            {
                Split();
            }
            if (HasAffix(EliteAffixType.Explosion))
            {
                Explode();
            }
        }
        finally
        {
            Affix = EliteAffixType.None;
            extraAffix = EliteAffixType.None;
            spawner.SafeInvoke(value => value.ReleaseWave(this));
        }
    }

    /// <summary>원본 최대 체력의 일부를 가진 개체로 나뉩니다. 분열체에는 수식어가 붙지 않습니다.</summary>
    private void Split()
    {
        int splitID = settings.GetSplitMonsterID(monsterID);
        float splitHealth = Mathf.Max(1f, health.GetMaxHP * settings.SplitHealthRatio);
        for (int i = 0; i < settings.SplitCount; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, 360f / settings.SplitCount * i, 0f) * transform.right;
            spawner.SpawnReinforcement(
                splitID, transform.position + direction * settings.SplitDistance, transform.rotation, splitHealth);
        }
    }

    /// <summary>예고한 범위 안에 남아 있는 플레이어에게 피해를 줍니다. 회피 판정은 플레이어의 기존 규칙을 따릅니다.</summary>
    private void Explode()
    {
        if (string.IsNullOrEmpty(settings.ExplosionEffectTag) == false)
        {
            ObjectPooler.SpawnFromPool(settings.ExplosionEffectTag, transform.position);
        }
        SoundManager.Instance.SafeInvoke(sound => sound.PlaySFX(settings.ExplosionSoundName));

        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        if (player == null || owner == null || owner.Status == null)
        {
            return;
        }

        Vector3 offset = player.transform.position - transform.position;
        offset.y = 0f;
        if (offset.magnitude > settings.ExplosionRadius)
        {
            return;
        }

        float damage = owner.Status.GetStatusValue(StatusType.ATTACK) * settings.ExplosionAttackRatio;
        var damageEvent = new DamageEvent(damage, false, false, settings.ExplosionHit);
        CombatHelper.ApplyDamage(owner, damageEvent, player.gameObject, player.transform.position);
    }

    /// <summary>주기마다 등장 위치를 예고하고, 예고가 끝날 때까지 버티면 증원을 부릅니다.</summary>
    private void UpdateReinforcement()
    {
        if (isSignaling)
        {
            if (state.IsBroken || state.StopMode)
            {
                isSignaling = false;
                ClearSigns();
                nextSignalTime = Time.time + settings.ReinforcementInterval;
                return;
            }
            if (Time.time >= signalEndTime)
            {
                CallReinforcements();
            }

            return;
        }

        if (Time.time < nextSignalTime || callCount >= settings.ReinforcementMaximumCalls || spawner == null ||
            spawner.ActiveEnemyCount >= settings.ReinforcementMaximumActive || state.IsBroken || state.StopMode)
        {
            return;
        }

        BeginSignal();
    }

    private void BeginSignal()
    {
        int count = Mathf.Min(settings.ReinforcementCount,
            settings.ReinforcementMaximumActive - spawner.ActiveEnemyCount);
        isSignaling = true;
        signalEndTime = Time.time + settings.ReinforcementSignalDuration;
        reinforcementPoints.Clear();
        float startAngle = Random.Range(0f, 360f);
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = Quaternion.Euler(0f, startAngle + 360f / count * i, 0f) * Vector3.forward;
            Vector3 point = transform.position + direction * settings.ReinforcementRadius;
            // 실제로 등장할 수 있는 위치에만 예고합니다.
            if (NavMesh.SamplePosition(point, out NavMeshHit hit, 2f, NavMesh.AllAreas) == false)
            {
                continue;
            }

            reinforcementPoints.Add(hit.position);
            SpawnSign(hit.position, ReinforcementSignRadius, settings.ReinforcementSignalDuration);
        }
    }

    private void CallReinforcements()
    {
        isSignaling = false;
        callCount++;
        nextSignalTime = Time.time + settings.ReinforcementInterval;
        foreach (Vector3 point in reinforcementPoints)
        {
            // 예고하는 동안 적이 늘었더라도 인원 상한을 지킵니다.
            if (spawner.ActiveEnemyCount >= settings.ReinforcementMaximumActive)
            {
                break;
            }

            spawner.SpawnReinforcement(settings.ReinforcementMonsterID, point, transform.rotation);
        }

        reinforcementPoints.Clear();
    }

    private void SpawnSign(Vector3 position, float radius, float duration)
    {
        WarningSign sign = ObjectPooler.DeferredSpawnFromPool<WarningSign>(
            CircleSignTag, position + Vector3.up * 0.01f, Quaternion.identity);
        sign.Setup(new CircleWarningData(radius), duration);
        signs.Add(sign);
        // 스스로 끝나 풀로 돌아간 표시는 다른 공격이 재사용할 수 있으므로 더 이상 관리하지 않습니다.
        sign.OnStopped = () => signs.Remove(sign);
        ObjectPooler.FinishSpawn(sign.gameObject);
    }

    private void ClearSigns()
    {
        foreach (WarningSign sign in signs.ToArray())
        {
            sign.SafeInvoke(value => value.gameObject.SetActive(false));
        }

        signs.Clear();
    }
}
