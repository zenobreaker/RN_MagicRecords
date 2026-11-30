using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace MasterStylizedProjectile
{
    public class Bullet:MonoBehaviour
    {
        public float Speed = 5;
        public ParticleSystem OnHitEffect;
        public AudioClip bulletClip;
        public AudioClip onHitClip;

        public bool isTargeting;
        public Transform target;
        public float rotSpeed = 0;
        [Tooltip("수평 발사 여부입니다. 활성화하면 탄환의 Y축 이동 속도가 0이 되고 위아래로 회전하지 않습니다.")]
        public bool isFlatShoot = false;
        
        private float initialYPosition;
        
        private void Start()
        {
            // 수평 발사 시 높이를 유지하도록 초기 Y좌표를 저장합니다.
            initialYPosition = transform.position.y;
            
            if (bulletClip != null)
            {
                var audio = gameObject.AddComponent<AudioSource>();
                audio.clip = bulletClip;
                audio.Play();
            }
        }
        private void Update()
        {
            if (isTargeting == true && target != null)
            {
                Vector3 targetDirection = target.position - transform.position;
                
                // 수평 발사 시 위아래로 회전하지 않도록 회전을 XZ 평면으로 제한합니다.
                if (isFlatShoot)
                {
                    targetDirection.y = 0;
                    targetDirection = targetDirection.normalized;
                }
                
                transform.forward = Vector3.RotateTowards(transform.forward, targetDirection, rotSpeed * Time.deltaTime, 0.0f);
                
                // 수평 발사 시 전방 방향의 Y성분을 0으로 설정해 XZ 평면을 유지합니다.
                if (isFlatShoot)
                {
                    Vector3 flatForward = transform.forward;
                    flatForward.y = 0;
                    if (flatForward.sqrMagnitude > 0.001f)
                    {
                        flatForward = flatForward.normalized;
                        transform.forward = flatForward;
                    }
                }
            }
            else
            {
                // 대상을 추적하지 않아도 수평 발사 중에는 전방 방향의 Y성분을 0으로 유지합니다.
                if (isFlatShoot)
                {
                    Vector3 flatForward = transform.forward;
                    flatForward.y = 0;
                    if (flatForward.sqrMagnitude > 0.001f)
                    {
                        flatForward = flatForward.normalized;
                        transform.forward = flatForward;
                    }
                }
            }
            
            // 로컬 좌표계(Space.Self)를 기준으로 오브젝트의 전방 방향으로 이동합니다.
            Vector3 forward = Vector3.forward;
            transform.Translate(forward * Speed * Time.deltaTime, Space.Self);
            
            // 수평 발사 시 Y축 이동이 발생하지 않도록 초기 Y좌표를 유지합니다.
            if (isFlatShoot)
            {
                Vector3 pos = transform.position;
                transform.position = new Vector3(pos.x, initialYPosition, pos.z);
            }
        }
        private void OnTriggerEnter(Collider other)
        {

            if (OnHitEffect != null)
            {
                var onHitObj = Instantiate(OnHitEffect, transform.position, Quaternion.identity);
                var onHit = onHitObj.gameObject.AddComponent<AudioTrigger>();
                if (onHitClip != null)
                {
                    onHit.onClip = onHitClip;
                }
                
            }
            Destroy(gameObject);
        }

    }
}
