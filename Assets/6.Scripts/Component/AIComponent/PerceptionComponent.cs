using System;
using System.Collections.Generic;
using System.Linq;
using Unity.VisualScripting;
using UnityEngine;

public class PerceptionComponent
    : MonoBehaviour
{
    [SerializeField] private float distance = 5.0f;
    [SerializeField] private float angle = 45.0f;
    [SerializeField] private float lostTime = 2.0f;
    [SerializeField] private LayerMask layerMask;

    private Dictionary<GameObject, float> percievedTable;
    private GameObject forcedTarget;

    /// <summary>연출 중에는 인식 결과보다 지정 대상을 우선합니다.</summary>
    public void SetForcedTarget(GameObject target)
    {
        forcedTarget = target;
    }

    private void OnDisable()
    {
        forcedTarget = null;
        if (TryGetComponent<Enemy>(out _))
        {
            percievedTable?.Clear();
        }
    }

    public event Action<List<GameObject>> OnPerceptionUpdated;
    public Action OnValueChange;

    private void Reset()
    {
        layerMask = 1 << LayerMask.NameToLayer("Character");
    }

    private void Awake()
    {
        percievedTable = new Dictionary<GameObject, float>();
    }
    private void Update()
    {
        //Collider[] colliders = Physics.OverlapSphere(transform.position, distance, layerMask);

        //Vector3 forward = transform.forward;
        //List<Collider> candidateList = new List<Collider>();

        ////1. 조건에 맞는 후보자 검색
        //foreach (Collider collider in colliders)
        //{
        //    Vector3 direction = collider.transform.position - transform.position;
        //    float signedAngle = Vector3.SignedAngle(forward, direction.normalized, Vector3.up);

        //    if (Mathf.Abs(signedAngle) <= angle)
        //        candidateList.Add(collider);
        //}

        List<Collider> candidateList = new List<Collider>();
        GetLooAtTagetList(angle, ref candidateList);

        //candidateList.ForEach(collider => print(collider.name));

        if (percievedTable == null)
        {
            return;
        }

        //2. 후보자들 시간들 갱신
        foreach (Collider collider in candidateList)
        {
            if (percievedTable.ContainsKey(collider.gameObject) == false)
            {
                percievedTable.Add(collider.gameObject, Time.realtimeSinceStartup);

                continue;
            }

            percievedTable[collider.gameObject] = Time.realtimeSinceStartup;
        }

        //3. 탈락자들 갱신
        List<GameObject> removeList = new List<GameObject>();
        foreach (var item in percievedTable)
        {
            if (Time.realtimeSinceStartup - item.Value >= lostTime)
            {
                removeList.Add(item.Key);
            }
        }

        removeList.RemoveAll(remove => percievedTable.Remove(remove));
    }

    public GameObject GetTarget()
    {
        if (forcedTarget != null)
        {
            return forcedTarget;
        }

        OnPerceptionUpdated?.Invoke(percievedTable.Keys.ToList());
        if (percievedTable != null)
        {
            foreach (var item in percievedTable)
            {
                if (item.Key == null)
                {
                    continue;
                }

                if (item.Key.CompareTag("Player"))
                {
                    return item.Key;
                }
            }
        }

        return null;
    }

    private void GetLooAtTagetList(float angle, ref List<Collider> candidateList)
    {
        Collider[] colliders = Physics.OverlapSphere(transform.position, distance, layerMask);

        //1. 조건에 맞는 후보자 검색
        foreach (Collider collider in colliders)
        {
            if (GetLooAtTarget(angle, collider.transform.position))
            {
                candidateList.Add(collider);
            }
        }
    }

    public bool GetLooAtTarget(float angle, Vector3 targetPos)
    {
        Vector3 forward = transform.forward;
        Vector3 direction = targetPos - transform.position;
        float signedAngle = Vector3.SignedAngle(forward, direction.normalized, Vector3.up);

        if (Mathf.Abs(signedAngle) <= angle)
        {
            return true;
        }

        return false;
    }

#if UNITY_EDITOR

    [SerializeField] private bool bDrawCheckDebug;

    private void OnDrawGizmosSelected()
    {
        if (Application.isPlaying == false)
        {
            return;
        }

        if (bDrawCheckDebug == false)
        {
            return;
        }

        Gizmos.color = Color.green;
        Gizmos.DrawWireSphere(transform.position, distance);

        Gizmos.color = Color.blue;

        Vector3 direction = Vector3.zero;
        Vector3 forward = transform.forward;
        direction = Quaternion.AngleAxis(angle, Vector3.up) * forward;
        Gizmos.DrawLine(transform.position, transform.position + direction.normalized * distance);

        direction = Quaternion.AngleAxis(-angle, Vector3.up) * forward;
        Gizmos.DrawLine(transform.position, transform.position + direction.normalized * distance);


        GameObject player = GetTarget();
        if (player == null)
        {
            return;
        }

        Gizmos.color = Color.red;

        Vector3 position = transform.position;
        position.y += 1.0f;

        Vector3 playerPosition = player.transform.position;
        playerPosition.y += 1.0f;

        Gizmos.DrawLine(position, playerPosition);

    }

#endif
}
