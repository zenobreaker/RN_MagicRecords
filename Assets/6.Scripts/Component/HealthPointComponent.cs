using System;
using UnityEngine;
using UnityEngine.UI;

public class HealthPointComponent : MonoBehaviour
{
    [Header("Health")]
    [SerializeField] private float maxHealthPoint = 100;
    private float currentHealthPoint;

    [Header("Gauge Settings")]
    [SerializeField] private string uiEnemyName = "EnemyHealthbar";
    [SerializeField] private float speed = 2.0f;
    [SerializeField] private float hideTime = 3.0f;
    [SerializeField] private Color breakGaugeColor = new Color(1f, 0.72f, 0.2f, 1f);
    [SerializeField] private Color brokenGaugeColor = new Color(0.45f, 0.95f, 1f, 1f);

    [Header("HUD Hanlder")]
    [SerializeField] private SO_HUDHandler handler;
    private readonly string path = "SO_HUDHandler";

    private Image hpGauge;
    private Image delayGauge;
    private Image breakGauge;
    private Canvas uiEnemyCanvas;
    private Character ownerChar;

    private float currentHideTime;
    private bool isShow;
    private bool isEnemy;
    private bool isBoss;

    public float SetMaxHP
    {
        set
        {
            maxHealthPoint = value;
        }
    }
    public float GetMaxHP
    {
        get
        {
            return maxHealthPoint;
        }
    }
    public float GetCurrentHP
    {
        get
        {
            return currentHealthPoint;
        }
    }
    public float GetCurrentHpRatio
    {
        get
        {
            return currentHealthPoint / maxHealthPoint;
        }
    }

    public bool Dead
    {
        get
        {
            return currentHealthPoint <= 0.0f;
        }
    }
    public event Action<float, float> OnChangedHP_TwoParam;

    private void Start()
    {
        if (handler == null)
        {
            handler = Resources.Load<SO_HUDHandler>(path);
        }
        Debug.Log($"[{gameObject.name}] maxHealthPoint (Awake) = {maxHealthPoint}");
        ownerChar = GetComponent<Character>();
        isShow = false;

        InitCurrentHealth();

        if (ownerChar is Player player && gameObject.scene.name == "Stage")
        {
            AppManager.Instance?.GetExploreManager()?.RegisterRunHealth(player.CharID, this);
        }

        if (ownerChar is Enemy enemyComp)
        {
            isEnemy = true;
            isBoss = enemyComp.Boss;
            if (enemyComp.Boss)
            {
                return;
            }

            uiEnemyCanvas = UIHelpers.CreateBillboardCanvas(uiEnemyName, transform, Camera.main);
            uiEnemyCanvas.gameObject.SetActive(false);

            Transform gauge = uiEnemyCanvas.transform.FindChildByName("Image_Foreground");
            Transform delay = uiEnemyCanvas.transform.FindChildByName("Image_Foreground_Delay");
            hpGauge = gauge.GetComponent<Image>();
            delayGauge = delay.GetComponent<Image>();
            breakGauge = uiEnemyCanvas.transform.FindChildByName("Image_Break")
                .SafeInvoke(value => value.GetComponent<Image>());
            breakGauge.SafeInvoke(value => value.transform.parent.gameObject.SetActive(false));
        }
    }

    /// <summary>엘리트의 머리 위 체력바 아래에 브레이크 게이지를 표시합니다. 일반 몬스터는 숨긴 상태를 유지합니다.</summary>
    public void SetBreakGauge(float ratio, bool isBroken)
    {
        if (breakGauge == null)
        {
            return;
        }

        breakGauge.transform.parent.gameObject.SetActive(true);
        breakGauge.fillAmount = ratio;
        breakGauge.color = isBroken ? brokenGaugeColor : breakGaugeColor;
        if (isBroken)
        {
            isShow = true;
            currentHideTime = hideTime;
            uiEnemyCanvas.SafeInvoke(canvas => canvas.gameObject.SetActive(true));
        }
    }

    private void LateUpdate()
    {
        if (uiEnemyCanvas != null)
        {
            uiEnemyCanvas.transform.rotation = Camera.main.transform.rotation;
        }

        if (isEnemy)
        {
            if (isShow == false)
            {
                return;
            }

            if (currentHideTime > 0.0f)
            {
                currentHideTime -= Time.deltaTime;
            }
            else
            {
                uiEnemyCanvas.gameObject.SetActive(false);
                isShow = false;
                currentHideTime = hideTime;
            }

            if (hpGauge != null)
            {
                if (hpGauge.fillAmount != delayGauge.fillAmount)
                {
                    if (Mathf.Abs(delayGauge.fillAmount) > Mathf.Epsilon)
                    {
                        delayGauge.fillAmount = Mathf.Lerp(delayGauge.fillAmount, hpGauge.fillAmount, Time.deltaTime * speed);
                    }
                    else
                    {
                        delayGauge.fillAmount = hpGauge.fillAmount;
                    }
                }
            }
        }
    }

    public void InitCurrentHealth()
    {
        currentHealthPoint = maxHealthPoint;

        if (GetComponent<Player>() != null)
        {
            handler.SafeInvoke(v => v.OnInitValue_HP(currentHealthPoint));
        }
    }

    /// <summary>풀 재사용 시에도 이번 웨이브의 최대 체력과 현재 체력, 머리 위 게이지를 함께 복구합니다.</summary>
    public void ResetForEnemySpawn(float maximum)
    {
        SetHealthPoint(maximum);
        isShow = false;
        currentHideTime = 0f;
        hpGauge.SafeInvoke(gauge => gauge.fillAmount = 1f);
        delayGauge.SafeInvoke(gauge => gauge.fillAmount = 1f);
        breakGauge.SafeInvoke(gauge => gauge.transform.parent.gameObject.SetActive(false));
        uiEnemyCanvas.SafeInvoke(canvas => canvas.gameObject.SetActive(false));
    }

    public void SetHealthPoint(float value)
    {
        maxHealthPoint = value;
        InitCurrentHealth();
    }
    public void UpdateMaxHealthPreservingCurrent(float value)
    {
        maxHealthPoint = Mathf.Max(1, value);
        currentHealthPoint = Mathf.Clamp(currentHealthPoint, 0, maxHealthPoint);
        OnChangedHP_TwoParam?.Invoke(currentHealthPoint, maxHealthPoint);
        if (GetComponent<Player>() != null)
        {
            handler.SafeInvoke(v => v.OnChangeValue_HP(currentHealthPoint, maxHealthPoint));
        }
    }

    public void Damage(float amount)
    {
        if (amount < 1.0f)
        {
            return;
        }

        currentHealthPoint += (amount * -1.0f);
        currentHealthPoint = Mathf.Clamp(currentHealthPoint, 0, maxHealthPoint);

        if (isEnemy == false)
        {
            handler.SafeInvoke(v => v.OnChangeValue_HP(currentHealthPoint, maxHealthPoint));
        }

        if (isEnemy && isBoss)
        {
            handler.SafeInvoke(v => v.OnChangedValue_BossHP(ownerChar, currentHealthPoint, maxHealthPoint));
        }

        if (hpGauge != null)
        {
            isShow = true;
            currentHideTime = hideTime;

            hpGauge.fillAmount = currentHealthPoint / maxHealthPoint;
            uiEnemyCanvas.SafeInvoke(v => v.gameObject.SetActive(true));
        }

        OnChangedHP_TwoParam?.Invoke(currentHealthPoint, maxHealthPoint);
    }

    public static float HealedValue(float current, float maximum, float amount)
    {
        return current <= 0 ? 0 : Mathf.Clamp(current + Mathf.Max(0, amount), 0, maximum);
    }

    public void Heal(float amount)
    {
        if (Dead)
        {
            return;
        }

        StatusComponent currentStatus = GetComponent<StatusComponent>();
        float bonus = currentStatus != null ? currentStatus.GetStatusValue(StatusType.HEALING_BONUS) : 0f;
        RestoreCurrentHealth(HealedValue(currentHealthPoint, maxHealthPoint, amount * Mathf.Max(0f, 1f + bonus)));
    }

    public void RestoreCurrentHealth(float value)
    {
        currentHealthPoint = Mathf.Clamp(value, 0, maxHealthPoint);
        // 적의 회복이 플레이어 체력 HUD를 덮어쓰지 않도록 각자의 게이지만 갱신합니다.
        if (isEnemy == false)
        {
            handler.SafeInvoke(v => v.OnChangeValue_HP(currentHealthPoint, maxHealthPoint));
        }
        else if (isBoss)
        {
            handler.SafeInvoke(v => v.OnChangedValue_BossHP(ownerChar, currentHealthPoint, maxHealthPoint));
        }
        else if (hpGauge != null)
        {
            hpGauge.fillAmount = currentHealthPoint / maxHealthPoint;
        }

        OnChangedHP_TwoParam?.Invoke(currentHealthPoint, maxHealthPoint);
    }
}
