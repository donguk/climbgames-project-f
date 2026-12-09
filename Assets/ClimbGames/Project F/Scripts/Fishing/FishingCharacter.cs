using UnityEngine;
using UnityEngine.AI;

namespace ClimbGames.ProjectF
{
    public class FishingCharacter : MonoBehaviour
    {
        [SerializeField] private Transform tiltPivot;
        [SerializeField] private Transform rightHandle;
        [SerializeField] private Transform leftHandle;

        [Header("Movement")]
        [Tooltip("최대 이동 속도 (m/s)")]
        [SerializeField, Range(0.5f, 10f)] private float moveSpeed = 4f;
        [Tooltip("멈춘 상태에서 최대 속도까지 걸리는 시간 (초)")]
        [SerializeField, Range(0f, 1f)] private float accelerationTime = 0.3f;
        [Tooltip("최대 속도에서 멈추기까지 걸리는 시간 (초). 손이 순간적으로 서면 손에 매달린 바늘이 진자처럼 크게 흔들림 (5cm 줄의 진자 주기 0.45초 가까이면 멈춘 뒤 흔들림이 가장 작음)")]
        [SerializeField, Range(0f, 1f)] private float decelerationTime = 0.45f;

        private Animator _animator;
        private NavMeshAgent navMeshAgent;
        private Quaternion startPanRotation;
        private Vector3 velocity;   // 월드 이동 속도 (m/s)

        public Animator Animator => _animator;
        public Transform CameraTarget => tiltPivot;
        public Transform RodHandle => rightHandle;
        public Transform LeftHandle => leftHandle;
        public int BodyLayer { get; private set; }
        public int ArmsLayer { get; private set; }

        void Awake()
        {
            _animator = GetComponentInChildren<Animator>();
            navMeshAgent = GetComponent<NavMeshAgent>();

            BodyLayer = _animator.GetLayerIndex(FishingAnimation.BodyLayer);
            ArmsLayer = _animator.GetLayerIndex(FishingAnimation.ArmsLayer);

            startPanRotation = transform.localRotation;
        }

        void OnDisable()
        {
            // 다시 켤 때 남은 속도로 미끄러지지 않게
            velocity = Vector3.zero;
        }

        // 입력 방향으로 이동. 속도는 가속·감속 시간에 걸쳐 일정하게 바뀜 (순간 출발·정지 없음)
        public void UpdatePosition(Vector3 movement, float deltaTime)
        {
            if (deltaTime > 0f == false || float.IsFinite(deltaTime) == false)
                return;

            Vector3 target = Vector3.zero;
            if (movement.sqrMagnitude > 0.01f && movement.IsFinite())
                target = Quaternion.AngleAxis(transform.eulerAngles.y, Vector3.up) * movement * moveSpeed;

            float time = target.sqrMagnitude >= velocity.sqrMagnitude ? accelerationTime : decelerationTime;
            velocity = time > 0f ? Vector3.MoveTowards(velocity, target, moveSpeed / time * deltaTime) : target;

            if (velocity.sqrMagnitude > 1e-8f)
                navMeshAgent.Move(velocity * deltaTime);
        }

        public void UpdateRotation(float pan, float tilt)
        {
            transform.localRotation = startPanRotation * Quaternion.AngleAxis(pan, Vector3.up);
            tiltPivot.localRotation = Quaternion.AngleAxis(tilt, Vector3.right);
        }

        public void SetTrigger(string name)
        {
            _animator.SetTrigger(name);
        }

        public void SetParameter(string name, int value)
        {
            _animator.SetInteger(name, value);
        }
    }
}