using UnityEngine;

/// <summary>몸체에서 여러 방향으로 뻗는 레이저를 그리고, 닿은 대상에게 일정 간격으로 피해를 줍니다.</summary>
[DisallowMultipleComponent]
public sealed class RadialBeamComponent : MonoBehaviour
{
    private const float TargetRadius = 0.4f;

    [SerializeField, Tooltip("한 줄기를 그리는 선입니다. 줄기 수만큼 필요합니다.")]
    private LineRenderer[] lines = System.Array.Empty<LineRenderer>();
    [SerializeField, Min(0f), Tooltip("몸체 중심에서 레이저가 시작되는 거리입니다.")]
    private float startDistance = 1.5f;
    [SerializeField] private float height = 1f;

    private int count;
    private float yaw;
    private float length;
    private float width;
    private float nextHitTime;

    private void OnDisable()
    {
        Hide();
    }

    public void Show(int beamCount, float startYaw, float beamLength, float beamWidth)
    {
        count = Mathf.Min(beamCount, lines.Length);
        yaw = startYaw;
        length = beamLength;
        width = beamWidth;
        nextHitTime = 0f;
        Draw();
    }

    public void Rotate(float degrees)
    {
        yaw += degrees;
        Draw();
    }

    /// <summary>레이저에 닿아 있으면 피해를 주고, 다음 피해까지 간격을 둡니다.</summary>
    public void TryHit(Character owner, GameObject target, DamageData damageData, float interval)
    {
        if (target == null || Time.time < nextHitTime || IsTouching(target.transform.position) == false)
        {
            return;
        }

        nextHitTime = Time.time + interval;
        CombatHelper.ApplyDamage(owner, damageData, target, target.transform.position);
    }

    public void Hide()
    {
        count = 0;
        foreach (LineRenderer line in lines)
        {
            line.SafeInvoke(value => value.enabled = false);
        }
    }

    private bool IsTouching(Vector3 point)
    {
        Vector3 offset = point - transform.position;
        offset.y = 0f;
        for (int i = 0; i < count; i++)
        {
            Vector3 direction = GetDirection(i);
            float along = Vector3.Dot(offset, direction);
            if (along >= 0f && along <= length && (offset - direction * along).magnitude <= width * 0.5f + TargetRadius)
            {
                return true;
            }
        }

        return false;
    }

    private Vector3 GetDirection(int index)
    {
        return Quaternion.Euler(0f, yaw + 360f / count * index, 0f) * Vector3.forward;
    }

    private void Draw()
    {
        Vector3 center = transform.position + Vector3.up * height;
        for (int i = 0; i < lines.Length; i++)
        {
            LineRenderer line = lines[i];
            if (line == null)
            {
                continue;
            }

            line.enabled = i < count;
            if (line.enabled == false)
            {
                continue;
            }

            Vector3 direction = GetDirection(i);
            line.positionCount = 2;
            line.widthMultiplier = width;
            line.SetPosition(0, center + direction * startDistance);
            line.SetPosition(1, center + direction * length);
        }
    }
}
