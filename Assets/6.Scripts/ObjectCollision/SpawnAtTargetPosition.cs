using UnityEngine;

/// <summary>스킬이 지정한 좌표에서 시작해야 하는 생성물을 활성화 전에 그 위치로 옮깁니다.</summary>
[DisallowMultipleComponent]
public sealed class SpawnAtTargetPosition : MonoBehaviour, ITargetableEffect
{
    /// <summary>Module_SpawnObject가 전달한 지정 좌표로 이동합니다.</summary>
    public void SetTargetPosition(Vector3 targetPosition)
    {
        transform.position = targetPosition;
    }
}
