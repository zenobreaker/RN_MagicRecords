using System;
using UnityEngine;

/// <summary>
/// 레일건 총열. 시전자의 무기 메시(남생이: "Weapon")를 찾아 그 자리에 같은 모양의 좌우 분할 총열을 겹쳐 띄우고,
/// 원래 무기는 숨긴다. 총열은 충전 동안 갈라졌다가 발사·취소 후 닫히면 스스로 제거되며 원래 무기를 다시 보이게 한다.
/// 해당 무기 메시가 없는 캐릭터(휠러 등)에는 아무것도 만들지 않는다.
/// 닫히는 연출이 끊기지 않도록 SkillVFXComponent에는 등록하지 않는다.
/// </summary>
[ModuleCategory("Combat/Railgun Barrel")]
[Serializable]
public class Module_RailgunBarrel : SkillModule
{
    [Tooltip("RailgunBarrelVFX가 붙은 총열 프리팹")]
    public GameObject barrelPrefab;

    [Tooltip("갈라질 원래 무기 렌더러 이름. 시전자에게 없으면 총열을 만들지 않는다")]
    public string weaponRendererName = "Weapon";

    [Tooltip("총열 프리팹 메시의 앞뒤 길이 (Blender에서 맞춘 값)")]
    public float barrelMeshLength = 1.25f;

    [Tooltip("총열 프리팹 메시의 앞 끝 로컬 Z (Blender에서 맞춘 값)")]
    public float barrelMeshFrontZ = 0.38f;

    [NonSerialized] private Mesh bakeBuffer;

    public override SkillModule Clone()
    {
        Module_RailgunBarrel clone = (Module_RailgunBarrel)base.Clone();
        clone.bakeBuffer = null;
        return clone;
    }

    public override void OnNotify(Character owner, ActiveSkill skill, PhaseSkill phaseSkill)
    {
        if (owner == null || owner.isActiveAndEnabled == false || barrelPrefab == null)
        {
            return;
        }

        Renderer weapon = FindWeaponRenderer(owner);
        if (weapon == null)
        {
            return;
        }

        Vector3 forward = owner.transform.forward;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f)
        {
            return;
        }

        forward.Normalize();
        if (TryMeasureWeapon(weapon, forward, out Vector3 front, out float length) == false)
        {
            return;
        }

        // 총열 메시의 앞 끝이 원래 무기의 앞 끝에, 길이가 원래 무기 길이에 맞도록 배치한다
        float scale = length / Mathf.Max(0.01f, barrelMeshLength);
        Vector3 position = front - forward * (barrelMeshFrontZ * scale);
        GameObject instance = UnityEngine.Object.Instantiate(barrelPrefab, position, Quaternion.LookRotation(forward, Vector3.up));
        instance.transform.localScale = Vector3.one * scale;
        instance.transform.SetParent(GetFollowTransform(weapon), true);

        RailgunBarrelVFX barrel = instance.GetComponent<RailgunBarrelVFX>();
        if (barrel == null)
        {
            UnityEngine.Object.Destroy(instance);
            return;
        }

        barrel.Bind(skill, owner, weapon);
    }

    private Renderer FindWeaponRenderer(Character owner)
    {
        if (string.IsNullOrEmpty(weaponRendererName))
        {
            return null;
        }

        Renderer[] renderers = owner.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            if (renderers[i] != null && renderers[i].name == weaponRendererName)
            {
                return renderers[i];
            }
        }

        return null;
    }

    /// <summary>
    /// 무기 메시의 현재 자세에서 앞 방향 기준 앞 끝 위치와 길이를 잰다.
    /// 월드 AABB는 대각선으로 서 있을 때 길이가 부풀므로 실제 정점으로 계산한다.
    /// </summary>
    private bool TryMeasureWeapon(Renderer weapon, Vector3 forward, out Vector3 front, out float length)
    {
        front = Vector3.zero;
        length = 0f;

        Vector3[] vertices = null;
        Transform space = weapon.transform;
        SkinnedMeshRenderer skinned = weapon as SkinnedMeshRenderer;
        bool scaleBaked = false;
        if (skinned != null)
        {
            if (bakeBuffer == null)
            {
                bakeBuffer = new Mesh();
                bakeBuffer.name = "RailgunWeaponBake";
            }

            skinned.BakeMesh(bakeBuffer, false);
            vertices = bakeBuffer.vertices;
            scaleBaked = true;
        }
        else
        {
            MeshFilter filter = weapon.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                vertices = filter.sharedMesh.vertices;
            }
        }

        if (vertices == null || vertices.Length == 0)
        {
            return false;
        }

        Vector3 right = Vector3.Cross(Vector3.up, forward);
        float minF = float.MaxValue;
        float maxF = float.MinValue;
        float minR = float.MaxValue;
        float maxR = float.MinValue;
        float minU = float.MaxValue;
        float maxU = float.MinValue;

        for (int i = 0; i < vertices.Length; i++)
        {
            // BakeMesh(useScale: false) 결과는 뼈대 스케일이 이미 반영된 좌표라 회전·위치만 더한다
            Vector3 world = scaleBaked
                ? space.position + space.rotation * vertices[i]
                : space.TransformPoint(vertices[i]);
            float f = Vector3.Dot(world, forward);
            float r = Vector3.Dot(world, right);
            float u = world.y;
            minF = Mathf.Min(minF, f);
            maxF = Mathf.Max(maxF, f);
            minR = Mathf.Min(minR, r);
            maxR = Mathf.Max(maxR, r);
            minU = Mathf.Min(minU, u);
            maxU = Mathf.Max(maxU, u);
        }

        length = maxF - minF;
        if (length <= 0.001f)
        {
            return false;
        }

        front = forward * maxF + right * ((minR + maxR) * 0.5f) + Vector3.up * ((minU + maxU) * 0.5f);
        return true;
    }

    /// <summary>무기 뼈대를 따라 흔들리도록 총열을 붙일 대상</summary>
    private static Transform GetFollowTransform(Renderer weapon)
    {
        SkinnedMeshRenderer skinned = weapon as SkinnedMeshRenderer;
        if (skinned != null && skinned.rootBone != null)
        {
            return skinned.rootBone;
        }

        return weapon.transform;
    }
}
