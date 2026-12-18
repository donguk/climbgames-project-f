using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 릴: 최대 드랙(노브 범위)과 최대 감기 속도
    // 지금 드랙은 플레이어가 노브로 정함 (PlayerModel.DragKg → FishingRig.SetDrag): 여기서는 보기만
    // 드랙은 채비 물리의 릴(ReelModel)에서 동작. 장력이 드랙 힘을 넘으면 넘은 만큼 줄이 풀림 (풀림 속도 · 감기 효율은 물리 결과)
    // 화면: 모델이 같은 채비에 달린 로드의 릴시트(FishingRod.ReelSeat) 위치 · 회전을 따라감. 로드가 없으면 숨김
    //   부모를 바꾸지 않고 매 프레임 자세만 맞춤 (로드 · 릴 어느 쪽을 먼저 떼거나 없애도 모델이 같이 사라지지 않게)
    // 화면: 감은 길이만큼 로터 · 손잡이가, 드랙으로 풀린 길이만큼 스풀이 돎 (로터는 멈춤, FishingRig 이 스텝마다 모아 Spin 으로 넘김)
    //   줄이 나가는 점(lineExit, 라인 롤러)은 로터의 자식이라 로터와 함께 스풀 둘레를 돌고, 로드 안 화면 줄의 첫 점이 됨
    public class FishingReel : FishingSlotEquipment<ReelData>
    {
        [Tooltip("릴 모델: 원점이 릴 발 윗면, 자세가 릴시트 자세와 같게 만든 모델")]
        [SerializeField] private Transform model;
        [Tooltip("지금 드랙 (kg): 줄 장력이 이 값을 넘으면 줄이 풀림")]
        [SerializeField, ReadOnly] private float dragKg;

        [Header("Line (화면)")]
        [Tooltip("줄이 나가는 점 (라인 롤러, 로터의 자식)")]
        [SerializeField] private Transform lineExit;
        [Tooltip("감을 때 도는 로터 (로컬 Y 축으로 돎)")]
        [SerializeField] private Transform rotor;
        [Tooltip("드랙이 풀릴 때 줄이 풀리는 쪽으로 도는 스풀 (로컬 Y 축으로 돎)")]
        [SerializeField] private Transform spool;
        [Tooltip("감을 때 도는 손잡이 (로컬 X 축으로 돎)")]
        [SerializeField] private Transform handle;
        [Tooltip("기어비: 손잡이 1바퀴에 로터가 도는 수")]
        [SerializeField, Range(2f, 10f)] private float gearRatio = 5.2f;
        [Tooltip("스풀에 감긴 줄 지름 (mm): 로터 1바퀴에 감기는 길이 = 이 둘레")]
        [SerializeField, Range(10f, 100f)] private float spoolLineDiameterMm = 48f;

        private Quaternion rotorRest = Quaternion.identity;     // 처음 자세 (회전은 여기에 축 회전을 곱함)
        private Quaternion spoolRest = Quaternion.identity;
        private Quaternion handleRest = Quaternion.identity;
        private float rotorAngle;       // deg, 0 ~ 360
        private float spoolAngle;
        private float handleAngle;

        // 줄이 나가는 점 (모델이 숨겨져 있으면 null)
        public Transform LineExit => lineExit != null && model != null && model.gameObject.activeSelf ? lineExit : null;
        public float RotorAngle => rotorAngle;
        public float SpoolAngle => spoolAngle;
        public float HandleAngle => handleAngle;
        // 로터 1바퀴에 감기는 길이 (m)
        public float SpoolCircumference => Mathf.PI * Mathf.Clamp(spoolLineDiameterMm, 10f, 100f) * 0.001f;

        void Awake()
        {
            if (rotor != null)
                rotorRest = rotor.localRotation;
            if (spool != null)
                spoolRest = spool.localRotation;
            if (handle != null)
                handleRest = handle.localRotation;
        }

        void LateUpdate()
        {
            FollowSeat();
        }

        // 모델을 릴시트 자세로 (같은 프레임에 여러 번 불러도 같음)
        internal void FollowSeat()
        {
            if (model == null)
                return;

            Transform seat = Rig != null && Rig.Rod != null ? Rig.Rod.ReelSeat : null;
            bool isVisible = seat != null;
            if (model.gameObject.activeSelf != isVisible)
                model.gameObject.SetActive(isVisible);
            if (isVisible)
                model.SetPositionAndRotation(seat.position, seat.rotation);
        }

        // retrieved 이번 프레임에 감은 길이, released 드랙으로 풀린 길이 (m)
        // 로터: 감은 길이 ÷ 스풀 둘레 바퀴, 손잡이: 그 ÷ 기어비, 스풀: 풀린 길이 ÷ 스풀 둘레 바퀴
        internal void Spin(float retrieved, float released)
        {
            float circumference = SpoolCircumference;
            float rotorTurn = float.IsFinite(retrieved) && retrieved > 0f ? retrieved / circumference * 360f : 0f;
            float spoolTurn = float.IsFinite(released) && released > 0f ? released / circumference * 360f : 0f;
            if (rotorTurn <= 0f && spoolTurn <= 0f)
                return;

            rotorAngle = Mathf.Repeat(rotorAngle + rotorTurn, 360f);
            handleAngle = Mathf.Repeat(handleAngle + rotorTurn / Mathf.Clamp(gearRatio, 2f, 10f), 360f);
            spoolAngle = Mathf.Repeat(spoolAngle + spoolTurn, 360f);

            // 방향 (rig_test 에서 확인): 손잡이는 윗부분이 로드 끝 쪽으로, 로터는 앞(팁)에서 볼 때 시계 방향
            // 스풀은 멈춘 로터에 대해 줄이 풀리는 쪽 = 감을 때 로터와 같은 방향 (로터가 감은 것을 스풀이 되돌림)
            if (rotor != null)
                rotor.localRotation = rotorRest * Quaternion.AngleAxis(-rotorAngle, Vector3.up);
            if (handle != null)
                handle.localRotation = handleRest * Quaternion.AngleAxis(handleAngle, Vector3.right);
            if (spool != null)
                spool.localRotation = spoolRest * Quaternion.AngleAxis(-spoolAngle, Vector3.up);
        }

        internal void ShowDrag(float kg)
        {
            dragKg = kg;
        }
    }
}
