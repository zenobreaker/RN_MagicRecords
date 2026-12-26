using Unity.Cinemachine;
using UnityEngine;


[CreateAssetMenu(fileName = "SO_CameraShakePreset ", menuName = "Scriptable Objects/SO_CameraShakePreset ")]
public class SO_CameraShakePreset : ScriptableObject
{
    [Tooltip("충격에 뒤따르는 잔진동 노이즈입니다. 실제 진폭은 충격 세기에 비례합니다.")]
    public NoiseSettings settings;

    [Header("Impulse")]
    [Tooltip("카메라 기준 충격 방향입니다. (X: 좌우, Y: 상하, Z: 앞뒤)")]
    public Vector3 direction = Vector3.down;

    [Min(0f), Tooltip("충격 세기입니다. MovableCameraShaker의 전체 진동 강도가 곱해집니다.")]
    public float force = 0.3f;

    [Min(0f), Tooltip("같은 프리셋을 다시 재생할 수 있는 최소 간격(초)입니다.")]
    public float minimumInterval = 0.05f;

    [Tooltip("충격의 형태와 지속 시간입니다.")]
    public CinemachineImpulseDefinition impulse = new CinemachineImpulseDefinition
    {
        ImpulseChannel = 1,
        ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Recoil,
        ImpulseDuration = 0.2f,
        ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform
    };
}
