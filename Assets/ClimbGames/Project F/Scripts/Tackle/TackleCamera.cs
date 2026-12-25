using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 씬 카메라: 보는 점을 화면의 3D 영역 가운데에 두고 이동 · 회전 · 확대
    // - 이동은 화면 방향 그대로. 볼 수 있는 범위(릴 ~ 바늘)를 벗어나지만 않게 함
    // - 기본 화면(MoveTo)으로 갈 때는 회전 · 확대도 처음 값으로 돌아감
    public class TackleCamera : MonoBehaviour
    {
        private const float MoveTime = 0.35f;       // 기본 화면으로 옮겨 가는 시간 (초)
        private const float MaxPitch = 70f;
        private const float DragTurnAngle = 180f;   // 화면 높이만큼 끌 때 도는 각 (deg)

        [SerializeField] private Camera target;
        [Tooltip("기본 화면에서 세로로 보이는 길이 (m)")]
        [SerializeField, Range(0.1f, 5f)] private float defaultHeight = 0.7f;
        [SerializeField, Range(0.02f, 1f)] private float minHeight = 0.08f;
        [SerializeField, Range(1f, 20f)] private float maxHeight = 7f;

        private Rect viewport = new Rect(0f, 0f, 1f, 1f);   // 화면에서 3D 영역이 차지하는 부분 (0 ~ 1)
        private Bounds bounds;          // 보는 점이 있을 수 있는 범위
        private Vector3 focus;
        private float height;           // 보는 점 자리에서 세로로 보이는 길이 (m)
        private float yaw;
        private float pitch;
        private Vector3 startFocus;     // 옮겨 가는 중: 처음과 목표
        private Vector3 endFocus;
        private float startHeight;
        private float endHeight;
        private float startYaw;
        private float startPitch;
        private float moveTimer;

        public Camera Camera => target;
        public float DefaultHeight => defaultHeight;
        public Vector3 Focus => focus;
        public float Height => height;
        private float PixelSize => height / Mathf.Max(1, target.pixelHeight);

        void Awake()
        {
            height = defaultHeight;
        }

        void LateUpdate()
        {
            if (moveTimer > 0f)
            {
                moveTimer = Mathf.Max(0f, moveTimer - Time.unscaledDeltaTime);
                float ratio = Mathf.SmoothStep(0f, 1f, 1f - moveTimer / MoveTime);
                focus = Vector3.Lerp(startFocus, endFocus, ratio);
                height = Mathf.Lerp(startHeight, endHeight, ratio);
                yaw = Mathf.Lerp(startYaw, 0f, ratio);
                pitch = Mathf.Lerp(startPitch, 0f, ratio);
            }
            Apply();
        }

        public void SetViewport(Rect value)
        {
            viewport = value;
        }

        public void SetBounds(Bounds value)
        {
            bounds = value;
        }

        // 정면에서 point 를 세로 height(m) 로 보는 화면으로 옮김
        public void MoveTo(Vector3 point, float viewHeight, bool isInstant = false)
        {
            startFocus = focus;
            startHeight = height;
            startYaw = Mathf.DeltaAngle(0f, yaw);
            startPitch = pitch;
            endFocus = point;
            endHeight = Mathf.Clamp(viewHeight, minHeight, maxHeight);
            moveTimer = isInstant ? 0f : MoveTime;
            if (isInstant == false)
                return;

            focus = endFocus;
            height = endHeight;
            yaw = 0f;
            pitch = 0f;
            Apply();
        }

        // 화면을 끈 만큼(픽셀) 옮김
        public void Pan(Vector2 delta)
        {
            moveTimer = 0f;
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            focus = bounds.ClosestPoint(focus - rotation * (Vector3)(delta * PixelSize));
        }

        public void Rotate(Vector2 delta)
        {
            moveTimer = 0f;
            float scale = DragTurnAngle / Mathf.Max(1, target.pixelHeight);
            yaw += delta.x * scale;
            pitch = Mathf.Clamp(pitch - delta.y * scale, -MaxPitch, MaxPitch);
        }

        // ratio 배로 확대 (1 보다 크면 가까이)
        public void Zoom(float ratio)
        {
            if (float.IsFinite(ratio) == false || ratio <= 0f)
                return;

            moveTimer = 0f;
            height = Mathf.Clamp(height / ratio, minHeight, maxHeight);
        }

        void Apply()
        {
            float distance = height * 0.5f / Mathf.Tan(target.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
            // 3D 영역 가운데가 화면 가운데에서 벗어난 만큼 카메라를 옆으로 비킴
            Vector2 shift = new Vector2((0.5f - viewport.center.x) * height * target.aspect, (0.5f - viewport.center.y) * height);
            target.transform.SetPositionAndRotation(focus + rotation * new Vector3(shift.x, shift.y, -distance), rotation);
        }
    }
}
