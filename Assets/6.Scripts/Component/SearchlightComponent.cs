using UnityEngine;

/// <summary>탐조등으로 플레이어를 쫓습니다. 빛 안에 머물면 발각되어 다른 적의 공격이 잠시 집중됩니다.</summary>
[DisallowMultipleComponent]
public sealed class SearchlightComponent : MonoBehaviour
{
    private const float GroundOffset = 0.04f;
    private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

    [Header("Search")]
    [SerializeField, Min(0.1f)] private float spotRadius = 1.8f;
    [SerializeField, Min(0.1f), Tooltip("빛이 플레이어를 쫓는 속도입니다. 플레이어 이동속도보다 느려야 벗어날 수 있습니다.")]
    private float spotSpeed = 5f;
    [SerializeField, Min(1f), Tooltip("드론에서 빛이 닿는 최대 거리입니다.")]
    private float searchRange = 14f;
    [SerializeField, Min(0f), Tooltip("빛 안에 이 시간 동안 머물면 발각됩니다.")]
    private float exposureTime = 0.4f;
    [SerializeField, Min(0.1f), Tooltip("빛에서 벗어난 뒤에도 공격이 집중되는 시간입니다.")]
    private float focusDuration = 3f;
    [SerializeField] private string detectSoundName = "sfx_mon_charge_action";

    [Header("Visual")]
    [SerializeField] private Transform spot;
    [SerializeField] private Renderer spotRenderer;
    [SerializeField] private LineRenderer beam;
    [SerializeField] private Vector3 lampOffset = new Vector3(0f, 1f, 0.3f);
    [SerializeField] private Color searchColor = new Color(1f, 0.95f, 0.6f, 0.35f);
    [SerializeField] private Color detectColor = new Color(1f, 0.15f, 0.1f, 0.5f);

    private AIBehaviourComponent behaviour;
    private StateComponent state;
    private MaterialPropertyBlock block;
    private Vector3 spotPosition;
    private float exposure;
    private bool isDetected;
    private bool isPlaced;

    private void Awake()
    {
        behaviour = GetComponent<AIBehaviourComponent>();
        state = GetComponent<StateComponent>();
        block = new MaterialPropertyBlock();
    }

    private void OnEnable()
    {
        exposure = 0f;
        isDetected = false;
        isPlaced = false;
        SetVisible(false);
    }

    private void Update()
    {
        GameObject target = behaviour.SafeInvoke(value => value.GetTarget());
        if (target == null || state == null || state.DeadMode)
        {
            SetVisible(false);
            isPlaced = false;
            return;
        }

        if (isPlaced == false)
        {
            isPlaced = true;
            spotPosition = transform.position;
            SetVisible(true);
        }

        // 경직되거나 무력화된 동안에는 빛이 그 자리에 멈추고 새로 발각하지 않습니다.
        if (state.StopMode == false && state.DamagedMode == false && state.IsBroken == false)
        {
            Search(target);
        }
    }

    private void Search(GameObject target)
    {
        Vector3 origin = transform.position;
        Vector3 offset = target.transform.position - origin;
        offset.y = 0f;
        Vector3 destination = origin + Vector3.ClampMagnitude(offset, searchRange);
        destination.y = target.transform.position.y;
        spotPosition = Vector3.MoveTowards(spotPosition, destination, spotSpeed * Time.deltaTime);

        Vector3 gap = target.transform.position - spotPosition;
        gap.y = 0f;
        bool isLit = gap.magnitude <= spotRadius;
        exposure = Mathf.Clamp(exposure + (isLit ? Time.deltaTime : -Time.deltaTime), 0f, exposureTime);
        bool detected = isLit && exposure >= exposureTime;
        if (detected)
        {
            MonsterAttackTokens.ForTarget(target).Focus(focusDuration);
        }
        if (detected && isDetected == false)
        {
            SoundManager.Instance.SafeInvoke(manager => manager.PlaySFX(detectSoundName));
        }

        isDetected = detected;
    }

    private void LateUpdate()
    {
        if (isPlaced == false)
        {
            return;
        }

        Color color = isDetected ? detectColor : searchColor;
        Vector3 ground = spotPosition + Vector3.up * GroundOffset;
        if (spot != null)
        {
            // 엘리트로 커져도 실제 판정 크기와 같게 보이도록 부모 크기를 상쇄합니다.
            float scale = spotRadius * 2f / Mathf.Max(0.01f, transform.lossyScale.x);
            spot.SetPositionAndRotation(ground, Quaternion.identity);
            spot.localScale = new Vector3(scale, spot.localScale.y, scale);
        }
        if (spotRenderer != null)
        {
            block.SetColor(BaseColorId, color);
            spotRenderer.SetPropertyBlock(block);
        }
        if (beam != null)
        {
            beam.SetPosition(0, transform.TransformPoint(lampOffset));
            beam.SetPosition(1, ground);
            beam.startColor = color;
            beam.endColor = new Color(color.r, color.g, color.b, color.a * 0.25f);
        }
    }

    private void SetVisible(bool visible)
    {
        spot.SafeInvoke(value => value.gameObject.SetActive(visible));
        beam.SafeInvoke(value => value.gameObject.SetActive(visible));
    }
}
