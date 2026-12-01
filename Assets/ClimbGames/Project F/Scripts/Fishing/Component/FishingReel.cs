using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 릴: 드랙(줄이 풀리는 힘·속도)과 감기 속도
    // 드랙 힘은 플레이어가 노브로 정함 (PlayerModel.DragKg → SetDrag)
    public class FishingReel : MonoBehaviour
    {
        [Header("Drag")]
        [Tooltip("드랙 노브 상한 (kg)")]
        [SerializeField, Min(0.1f)] private float maxDragKg = 5f;
        [Tooltip("드랙 힘 (kg): 실제 줄 장력이 이 값을 넘으면 줄이 풀림")]
        [SerializeField, Min(0f)] private float dragKg = 3f;
        [Tooltip("줄 강도에 닿았을 때 줄이 풀리는 속도 (m/s), 드랙 힘을 넘은 만큼 비례")]
        [SerializeField, Range(0f, 10f)] private float dragSpeed = 1.5f;
        [Tooltip("드랙 중 릴링 효과 배율")]
        [SerializeField, Range(0f, 1f)] private float dragReelScale = 0.3f;

        [Header("Reel")]
        [Tooltip("감기 속도 (m/s)")]
        [SerializeField, Min(0.1f)] private float retrieveSpeed = 1f;

        public float MaxDragKg => maxDragKg;
        public float DragKg => dragKg;
        public float DragForce => dragKg * FishingPhysics.KgToNewton;
        public float DragSpeed => dragSpeed;
        public float DragReelScale => dragReelScale;
        public float RetrieveSpeed => retrieveSpeed;

        // 장비 데이터(릴)로 값을 덮어씀 (직렬화 값은 장비가 없을 때의 기본값)
        public void ApplyGear(FishingGear gear)
        {
            if (gear == null)
                return;

            // 표 값이 NaN 이면 Mathf.Clamp 로 걸러지지 않으므로 그 값만 건너뜀 (직렬화 기본값 유지)
            maxDragKg = Valid(gear.MaxDragKg, maxDragKg, 0.1f, 100f);
            dragSpeed = Valid(gear.DragSpeed, dragSpeed, 0f, 10f);
            dragReelScale = Valid(gear.DragReelScale, dragReelScale, 0f, 1f);
            retrieveSpeed = Valid(gear.RetrieveSpeed, retrieveSpeed, 0.1f, 10f);
            dragKg = Mathf.Min(dragKg, maxDragKg);
        }

        // 드랙 노브 (kg, 0 ~ maxDragKg)
        public void SetDrag(float kg)
        {
            dragKg = Valid(kg, dragKg, 0f, maxDragKg);
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            dragKg = Mathf.Min(dragKg, maxDragKg);
        }
#endif

        static float Valid(float value, float fallback, float min, float max)
        {
            return float.IsFinite(value) ? Mathf.Clamp(value, min, max) : fallback;
        }
    }
}
