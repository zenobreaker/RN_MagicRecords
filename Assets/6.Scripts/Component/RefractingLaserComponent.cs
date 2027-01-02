using System.Collections.Generic;
using UnityEngine;

/// <summary>조준선과 레이저가 같은 경로를 쓰게 합니다. 경로가 유리 결정에 닿으면 두 갈래로 갈라집니다.</summary>
[DisallowMultipleComponent]
public sealed class RefractingLaserComponent : MonoBehaviour
{
    private readonly struct Segment
    {
        public Segment(Vector3 start, Vector3 end)
        {
            Start = start;
            End = end;
        }

        public Vector3 Start
        {
            get;
        }

        public Vector3 End
        {
            get;
        }
    }

    [SerializeField, Tooltip("본 줄기 하나와 굴절 줄기 둘을 그리는 선입니다.")]
    private LineRenderer[] lines = System.Array.Empty<LineRenderer>();
    [SerializeField] private Vector3 muzzleOffset = new Vector3(0f, 0.9f, 0.5f);
    [SerializeField, Min(1f)] private float length = 18f;
    [SerializeField, Min(1f)] private float refractedLength = 10f;
    [SerializeField, Range(5f, 80f), Tooltip("결정에 부딪힌 레이저가 갈라지는 기본 각도입니다.")]
    private float refractAngle = 35f;
    [SerializeField, Range(5f, 80f)] private float minimumRefractAngle = 15f;
    [SerializeField, Range(5f, 80f)] private float maximumRefractAngle = 65f;
    [SerializeField, Min(0.05f), Tooltip("레이저 중심에서 피해가 닿는 거리입니다. 플레이어 몸 크기를 포함합니다.")]
    private float hitRadius = 0.75f;
    [SerializeField, Min(0.01f)] private float aimWidth = 0.06f;
    [SerializeField, Min(0.01f)] private float lockWidth = 0.18f;
    [SerializeField, Min(0.01f)] private float fireWidth = 0.6f;
    [SerializeField] private Color aimColor = new Color(1f, 0.85f, 0.3f, 0.6f);
    [SerializeField] private Color lockColor = new Color(1f, 0.25f, 0.1f, 0.85f);
    [SerializeField] private Color fireColor = new Color(1f, 0.95f, 0.7f, 1f);

    private readonly List<Segment> path = new();
    private GlassCrystal aimCrystal;
    private GlassCrystal hitCrystal;

    private void OnDisable()
    {
        Hide();
    }

    /// <summary>조준을 시작합니다. 결정을 우선하면 굴절시켜 대상을 맞힐 수 있는 결정을 고르고, 없으면 대상을 직접 노립니다.</summary>
    public void BeginAim(Vector3 target, bool preferCrystal)
    {
        aimCrystal = preferCrystal ? FindCrystal(target) : null;
        Track(target);
    }

    public void Track(Vector3 target)
    {
        if (aimCrystal != null && aimCrystal.isActiveAndEnabled == false)
        {
            aimCrystal = null;
        }

        Vector3 aimPoint = aimCrystal != null ? aimCrystal.transform.position : target;
        Vector3 direction = Flatten(aimPoint - transform.position);
        if (direction.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(direction);
        }

        BuildPath(target);
        Show(aimWidth, aimColor);
    }

    /// <summary>마지막으로 조준한 경로를 고정하고 발사 경고로 바꿉니다.</summary>
    public void Lock()
    {
        Show(lockWidth, lockColor);
    }

    /// <summary>예고한 경로 그대로 발사합니다. 그 사이 결정이 부서졌다면 굴절 줄기는 나가지 않습니다.</summary>
    public void Fire(Character owner, GameObject target, DamageData damageData)
    {
        if (hitCrystal != null && hitCrystal.isActiveAndEnabled == false && path.Count > 1)
        {
            path.RemoveRange(1, path.Count - 1);
        }

        Show(fireWidth, fireColor);
        if (target == null)
        {
            return;
        }

        foreach (Segment segment in path)
        {
            if (DistanceTo(segment, target.transform.position) <= hitRadius)
            {
                CombatHelper.ApplyDamage(owner, damageData, target, target.transform.position);
                return;
            }
        }
    }

    public void Hide()
    {
        path.Clear();
        aimCrystal = null;
        hitCrystal = null;
        foreach (LineRenderer line in lines)
        {
            line.SafeInvoke(value => value.enabled = false);
        }
    }

    /// <summary>굴절 줄기가 대상에게 닿을 수 있는 결정 중 대상과 가장 가까운 것을 고릅니다.</summary>
    private GlassCrystal FindCrystal(Vector3 target)
    {
        GlassCrystal best = null;
        float bestDistance = refractedLength;
        foreach (GlassCrystal crystal in GlassCrystal.ActiveCrystals)
        {
            Vector3 incoming = Flatten(crystal.transform.position - transform.position);
            Vector3 outgoing = Flatten(target - crystal.transform.position);
            float angle = Vector3.Angle(incoming, outgoing);
            if (incoming.magnitude > length || outgoing.magnitude >= bestDistance ||
                angle < minimumRefractAngle || angle > maximumRefractAngle)
            {
                continue;
            }

            best = crystal;
            bestDistance = outgoing.magnitude;
        }

        return best;
    }

    private void BuildPath(Vector3 target)
    {
        path.Clear();
        Vector3 start = transform.TransformPoint(muzzleOffset);
        Vector3 direction = Flatten(transform.forward).normalized;
        hitCrystal = FindCrystalOnPath(start, direction, out float distance);
        if (hitCrystal == null)
        {
            path.Add(new Segment(start, start + direction * length));
            return;
        }

        Vector3 split = start + direction * distance;
        path.Add(new Segment(start, split));
        float angle = refractAngle;
        if (hitCrystal == aimCrystal)
        {
            // 일부러 결정을 노렸다면 한 줄기가 대상을 향하도록 각도를 맞춥니다.
            angle = Mathf.Clamp(Vector3.Angle(direction, Flatten(target - split)), minimumRefractAngle, maximumRefractAngle);
        }

        path.Add(new Segment(split, split + Quaternion.Euler(0f, angle, 0f) * direction * refractedLength));
        path.Add(new Segment(split, split + Quaternion.Euler(0f, -angle, 0f) * direction * refractedLength));
    }

    private GlassCrystal FindCrystalOnPath(Vector3 start, Vector3 direction, out float distance)
    {
        GlassCrystal nearest = null;
        distance = length;
        foreach (GlassCrystal crystal in GlassCrystal.ActiveCrystals)
        {
            Vector3 offset = Flatten(crystal.transform.position - start);
            float along = Vector3.Dot(offset, direction);
            if (along <= 0f || along >= distance || (offset - direction * along).magnitude > crystal.RefractRadius)
            {
                continue;
            }

            nearest = crystal;
            distance = along;
        }

        return nearest;
    }

    private void Show(float width, Color color)
    {
        for (int i = 0; i < lines.Length; i++)
        {
            LineRenderer line = lines[i];
            if (line == null)
            {
                continue;
            }

            line.enabled = i < path.Count;
            if (line.enabled == false)
            {
                continue;
            }

            line.positionCount = 2;
            line.SetPosition(0, path[i].Start);
            line.SetPosition(1, path[i].End);
            line.widthMultiplier = width;
            line.startColor = color;
            line.endColor = color;
        }
    }

    private static float DistanceTo(Segment segment, Vector3 point)
    {
        Vector3 along = Flatten(segment.End - segment.Start);
        Vector3 offset = Flatten(point - segment.Start);
        float ratio = Mathf.Clamp01(Vector3.Dot(offset, along) / Mathf.Max(0.0001f, along.sqrMagnitude));
        return (offset - along * ratio).magnitude;
    }

    private static Vector3 Flatten(Vector3 value)
    {
        value.y = 0f;
        return value;
    }
}
