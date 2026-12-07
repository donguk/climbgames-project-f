using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 릴: 드랙(줄이 풀리는 힘)과 감기 속도
    // 드랙 힘은 플레이어가 노브로 정함 (PlayerModel.DragKg → SetDrag)
    // 값만 가짐: 드랙은 채비 물리의 릴(ReelModel, FishingRig.SetDrag)에서 동작. 장력이 드랙 힘을 넘으면 넘은 만큼 줄이 풀림 (풀림 속도·감기 효율은 물리 결과)
    public class FishingReel : MonoBehaviour
    {
        [Header("Drag")]
        [Tooltip("드랙 노브 상한 (kg)")]
        [SerializeField, Min(0.1f)] private float maxDragKg = 5f;
        [Tooltip("드랙 힘 (kg): 실제 줄 장력이 이 값을 넘으면 줄이 풀림")]
        [SerializeField, Min(0f)] private float dragKg = 1.2f;

        [Header("Reel")]
        [Tooltip("감기 속도 (m/s)")]
        [SerializeField, Min(0.1f)] private float retrieveSpeed = 1f;

        public float MaxDragKg => maxDragKg;
        public float DragKg => dragKg;
        public float DragForce => dragKg * FishingPhysics.KgToNewton;
        public float RetrieveSpeed => retrieveSpeed;

        // 장비 데이터(릴)로 값을 덮어씀 (직렬화 값은 장비가 없을 때의 기본값)
        public void ApplyGear(FishingGear gear)
        {
            if (gear == null)
                return;

            // 표 값이 NaN 이면 Mathf.Clamp 로 걸러지지 않으므로 그 값만 건너뜀 (직렬화 기본값 유지)
            maxDragKg = MathUtility.ClampFinite(gear.MaxDragKg, 0.1f, 100f, maxDragKg);
            retrieveSpeed = MathUtility.ClampFinite(gear.RetrieveSpeed, 0.1f, 10f, retrieveSpeed);
            dragKg = Mathf.Min(dragKg, maxDragKg);
        }

        // 드랙 노브 (kg, 0 ~ maxDragKg)
        public void SetDrag(float kg)
        {
            dragKg = MathUtility.ClampFinite(kg, 0f, maxDragKg, dragKg);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            dragKg = Mathf.Min(dragKg, maxDragKg);
        }
#endif
    }
}
