using System.Collections.Generic;
using UnityEngine;

/// <summary>헬리오스 주위의 반사경을 관리합니다. 반사경을 부수면 브레이크 게이지가 차고, 그 자리는 백야의 안전지대가 됩니다.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(Enemy))]
[RequireComponent(typeof(StateComponent))]
public sealed class HeliosComponent : MonoBehaviour
{
    private sealed class MirrorSlot
    {
        public Vector3 Position;
        public GlassCrystal Mirror;
        public GameObject SafeZone;
    }

    [Header("Mirror")]
    [SerializeField] private GlassCrystal mirrorPrefab;
    [SerializeField, Min(1)] private int mirrorCount = 4;
    [SerializeField, Min(1f)] private float mirrorDistance = 8f;
    [SerializeField, Range(0f, 1f), Tooltip("반사경 하나를 부쉈을 때 채우는 브레이크 게이지 비율입니다.")]
    private float breakRatioPerMirror = 0.25f;

    [Header("White Night")]
    [SerializeField] private GameObject safeZonePrefab;
    [SerializeField, Min(0.5f)] private float safeRadius = 2.8f;
    [SerializeField, Min(0), Tooltip("반사경이 모두 남아 있어도 안전지대 하나를 보장하는 발동 횟수입니다.")]
    private int guaranteedSafeCasts = 1;
    [SerializeField, Min(1f), Tooltip("충전하는 동안 브레이크 게이지가 차는 배율입니다.")]
    private float chargeBreakMultiplier = 3f;
    [SerializeField, Min(0f), Tooltip("충전을 끊었을 때 늘어나는 무력화 시간(초)입니다.")]
    private float chargeBreakDurationBonus = 2.5f;
    [SerializeField, Min(0f), Tooltip("남아 있는 반사경 하나마다 늘어나는 백야의 피해 비율입니다.")]
    private float damageBonusPerMirror = 0.15f;
    [SerializeField, Tooltip("반사경이 에너지를 공급하는 선입니다.")]
    private LineRenderer[] supplyLines = System.Array.Empty<LineRenderer>();
    [SerializeField] private Vector3 mirrorLightOffset = new Vector3(0f, 1.6f, 0f);
    [SerializeField] private Vector3 coreOffset = new Vector3(0f, 2.9f, 0f);

    [Header("Visual")]
    [SerializeField, Tooltip("브레이크되거나 쓰러지면 멈추는 고리입니다.")]
    private Behaviour[] spinners = System.Array.Empty<Behaviour>();

    private readonly List<MirrorSlot> slots = new();
    private StateComponent state;
    private Enemy enemy;
    private bool needsDeploy;
    private bool isCharging;
    private int whiteNightCount;

    public int ActiveMirrorCount
    {
        get
        {
            int count = 0;
            foreach (MirrorSlot slot in slots)
            {
                if (IsStanding(slot))
                {
                    count++;
                }
            }

            return count;
        }
    }

    private void Awake()
    {
        state = GetComponent<StateComponent>();
        enemy = GetComponent<Enemy>();
    }

    private void OnEnable()
    {
        enemy.OnDead += HandleDead;
        whiteNightCount = 0;
        // 스폰 위치는 활성화된 뒤에 확정되므로 첫 프레임에 배치합니다.
        needsDeploy = true;
    }

    private void OnDisable()
    {
        enemy.OnDead -= HandleDead;
        EndWhiteNight(false);
        HideMirrors();
    }

    private void OnDestroy()
    {
        foreach (MirrorSlot slot in slots)
        {
            if (slot.Mirror != null)
            {
                slot.Mirror.OnShattered -= HandleShattered;
                Destroy(slot.Mirror.gameObject);
            }

            slot.SafeZone.SafeInvoke(Destroy);
        }
    }

    private void Update()
    {
        if (needsDeploy)
        {
            needsDeploy = false;
            DeployMirrors();
        }

        bool canSpin = state.IsBroken == false && state.DeadMode == false;
        foreach (Behaviour spinner in spinners)
        {
            if (spinner != null)
            {
                spinner.enabled = canSpin;
            }
        }

        if (isCharging)
        {
            DrawSupplyLines();
        }
    }

    /// <summary>모든 반사경을 온전한 상태로 다시 세웁니다.</summary>
    public void DeployMirrors()
    {
        for (int i = 0; i < mirrorCount; i++)
        {
            if (slots.Count <= i)
            {
                slots.Add(new MirrorSlot());
            }

            MirrorSlot slot = slots[i];
            Vector3 direction = Quaternion.Euler(0f, 360f / mirrorCount * (i + 0.5f), 0f) * Vector3.forward;
            slot.Position = transform.position + direction * mirrorDistance;
            // 이전 전투의 씬과 함께 사라졌다면 새로 만듭니다.
            if (slot.Mirror == null)
            {
                slot.Mirror = Instantiate(mirrorPrefab);
                slot.Mirror.OnShattered += HandleShattered;
            }

            if (slot.SafeZone == null)
            {
                slot.SafeZone = Instantiate(safeZonePrefab);
            }

            slot.Mirror.gameObject.SetActive(false);
            slot.Mirror.transform.SetPositionAndRotation(slot.Position, Quaternion.LookRotation(-direction));
            slot.Mirror.gameObject.SetActive(true);
            slot.SafeZone.transform.position = slot.Position + Vector3.up * 0.06f;
            slot.SafeZone.transform.localScale = new Vector3(safeRadius * 2f, 1f, safeRadius * 2f);
            slot.SafeZone.SetActive(false);
        }
    }

    /// <summary>충전을 시작합니다. 부서진 반사경 자리를 안전지대로 보여 주고 브레이크 게이지가 빨리 차게 합니다.</summary>
    public void BeginWhiteNight()
    {
        whiteNightCount++;
        if (whiteNightCount <= guaranteedSafeCasts && slots.Count > 0 && ActiveMirrorCount >= slots.Count)
        {
            slots[Random.Range(0, slots.Count)].Mirror.gameObject.SetActive(false);
        }

        isCharging = true;
        state.BreakGainMultiplier = chargeBreakMultiplier;
        state.BreakDurationBonus = chargeBreakDurationBonus;
        ShowSafeZones();
        DrawSupplyLines();
    }

    /// <summary>안전지대 밖에 있는 대상에게 피해를 줍니다. 남은 반사경이 많을수록 강합니다.</summary>
    public void ReleaseWhiteNight(Character owner, GameObject target, DamageData damageData)
    {
        if (target == null || IsSafe(target.transform.position))
        {
            return;
        }

        DamageData powered = damageData.Clone();
        float multiplier = 1f + damageBonusPerMirror * ActiveMirrorCount;
        powered.baseDamage *= multiplier;
        powered.statCoefficient *= multiplier;
        CombatHelper.ApplyDamage(owner, powered, target, target.transform.position);
    }

    /// <summary>끝까지 발동했다면 반사경을 다시 세우고, 도중에 끊겼다면 부서진 채로 둡니다.</summary>
    public void EndWhiteNight(bool completed)
    {
        if (isCharging == false)
        {
            return;
        }

        isCharging = false;
        state.BreakGainMultiplier = 1f;
        state.BreakDurationBonus = 0f;
        foreach (LineRenderer line in supplyLines)
        {
            line.SafeInvoke(value => value.enabled = false);
        }

        foreach (MirrorSlot slot in slots)
        {
            slot.SafeZone.SafeInvoke(zone => zone.SetActive(false));
        }

        if (completed && state.DeadMode == false)
        {
            DeployMirrors();
        }
    }

    private bool IsSafe(Vector3 position)
    {
        foreach (MirrorSlot slot in slots)
        {
            Vector3 offset = position - slot.Position;
            offset.y = 0f;
            if (IsStanding(slot) == false && offset.magnitude <= safeRadius)
            {
                return true;
            }
        }

        return false;
    }

    private void HandleShattered(GlassCrystal mirror)
    {
        if (isCharging)
        {
            ShowSafeZones();
        }

        Player player = PlayerManager.Instance.SafeInvoke(manager => manager.GetCurrentPlayer());
        state.AddBreakRatio(breakRatioPerMirror, player.SafeInvoke(value => value.gameObject));
    }

    private void HandleDead(Character deadCharacter)
    {
        EndWhiteNight(false);
        HideMirrors();
    }

    private void HideMirrors()
    {
        foreach (MirrorSlot slot in slots)
        {
            slot.Mirror.SafeInvoke(mirror => mirror.gameObject.SetActive(false));
            slot.SafeZone.SafeInvoke(zone => zone.SetActive(false));
        }
    }

    private void ShowSafeZones()
    {
        foreach (MirrorSlot slot in slots)
        {
            slot.SafeZone.SafeInvoke(zone => zone.SetActive(IsStanding(slot) == false));
        }
    }

    private void DrawSupplyLines()
    {
        for (int i = 0; i < supplyLines.Length; i++)
        {
            LineRenderer line = supplyLines[i];
            if (line == null)
            {
                continue;
            }

            line.enabled = i < slots.Count && IsStanding(slots[i]);
            if (line.enabled)
            {
                line.positionCount = 2;
                line.SetPosition(0, slots[i].Position + mirrorLightOffset);
                line.SetPosition(1, transform.position + coreOffset);
            }
        }
    }

    private static bool IsStanding(MirrorSlot slot)
    {
        return slot.Mirror != null && slot.Mirror.isActiveAndEnabled;
    }
}
