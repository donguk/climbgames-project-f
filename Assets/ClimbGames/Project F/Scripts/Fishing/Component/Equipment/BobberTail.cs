using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 고무 막대찌 꼬리의 휘는 튜브 (화면만). 아래 끝은 찌고무에 꽂혀 줄 방향, 위 끝은 찌 축을 향하고 그 사이를 고르게 휨
    // - 물리는 줄(노드)의 한 점에서 꺾이는 경첩 + 회전 스프링이다. 튜브는 길이를 지키며 휘므로 찌 모델은 휜 만큼 물리 축에서 옆으로 비켜 그려짐 (최대 튜브 길이 정도)
    // - 본은 아래 끝 → 위 끝 순서로 같은 간격. 맨 아래 본에 꽂힌 끝, 맨 위 본에 곧은 막대 쪽이 붙음
    public class BobberTail : MonoBehaviour
    {
        private const int CurveSteps = 24;          // 휜 곡선을 나누는 수
        private const float SideWeight = 0.3f;      // 거의 반대로 접힐 때 옆으로 휘는 정도 (접히는 쪽을 정함)
        private const float SideTurnSpeed = 720f;   // 접히는 쪽이 도는 속도 상한 (deg/s)

        [Tooltip("튜브 본 (아래 끝 → 위 끝, 같은 간격)")]
        [SerializeField] private Transform[] bones = new Transform[0];
        [Tooltip("휘는 길이 (m): 맨 아래 본 ~ 맨 위 본")]
        [SerializeField, Range(0.001f, 0.2f)] private float length = 0.025f;

        private Quaternion[] restRotations;         // 찌 모델에서 본 본의 회전
        private Vector3[] points;                   // 본 자리 (연결점 기준)
        private Vector3[] tangents;                 // 본 자리의 튜브 방향
        private Vector3 side;                       // 접히는 쪽 (줄 방향에 수직)

        private void Awake()
        {
            restRotations = new Quaternion[bones.Length];
            points = new Vector3[bones.Length];
            tangents = new Vector3[bones.Length];
            for (int i = 0; i < bones.Length; i++)
                restRotations[i] = Quaternion.Inverse(transform.rotation) * bones[i].rotation;
        }

        // lineDirection 줄 방향 (로드 쪽), axis 찌 축 (꼬리 → 머리). 둘 다 단위 벡터
        // 돌려주는 값: 휘어서 찌가 연결점에서 비켜난 양 (m)
        internal Vector3 Bend(Vector3 lineDirection, Vector3 axis, float deltaTime)
        {
            if (bones.Length < 2)
                return Vector3.zero;

            TurnSide(lineDirection, axis, deltaTime);
            Vector3 middle = (lineDirection + axis + side * SideWeight).normalized;
            Vector3 point = Vector3.zero;
            int last = bones.Length - 1;
            int bone = 0;
            for (int step = 0; step <= CurveSteps; step++)
            {
                float ratio = (float)step / CurveSteps;
                while (bone <= last && ratio >= (float)bone / last - 1e-4f)
                {
                    points[bone] = point;
                    tangents[bone] = GetTangent(lineDirection, middle, axis, ratio);
                    bone++;
                }
                if (step < CurveSteps)
                    point += GetTangent(lineDirection, middle, axis, ratio + 0.5f / CurveSteps) * (length / CurveSteps);
            }

            return points[last] - axis * length;
        }

        // 본을 놓음. 찌 모델을 놓은 뒤에 부름. position 연결점
        internal void Apply(Vector3 position)
        {
            if (bones.Length < 2)
                return;

            // 위 끝(찌 축)에서 아래로 내려가며 이웃끼리 가장 짧게 돌림 (튜브가 비틀리지 않게)
            Quaternion turn = Quaternion.identity;
            for (int i = bones.Length - 1; i >= 0; i--)
            {
                if (i < bones.Length - 1)
                    turn = Quaternion.FromToRotation(tangents[i + 1], tangents[i]) * turn;
                bones[i].SetPositionAndRotation(position + points[i], turn * transform.rotation * restRotations[i]);
            }
        }

        static Vector3 GetTangent(Vector3 from, Vector3 middle, Vector3 to, float ratio)
        {
            return Vector3.Slerp(Vector3.Slerp(from, middle, ratio), Vector3.Slerp(middle, to, ratio), ratio);
        }

        // 접히는 쪽을 찌가 기운 쪽으로 돌림. 줄과 나란해질수록 천천히 돌아, 찌가 줄 바로 밑을 지나며 흔들려도 튀지 않음
        void TurnSide(Vector3 lineDirection, Vector3 axis, float deltaTime)
        {
            Vector3 across = Vector3.ProjectOnPlane(axis, lineDirection);
            side = Vector3.ProjectOnPlane(side, lineDirection).normalized;
            if (side == Vector3.zero)
            {
                RigModelShape.GetSideAxes(lineDirection, out Vector3 any, out _);
                side = across.magnitude > 0.01f ? across.normalized : any;
                return;
            }

            float size = across.magnitude;
            if (size < 0.01f)
                return;

            float maxAngle = SideTurnSpeed * Mathf.Min(size, 1f) * deltaTime;
            float angle = Mathf.Clamp(Vector3.SignedAngle(side, across, lineDirection), -maxAngle, maxAngle);
            side = Quaternion.AngleAxis(angle, lineDirection) * side;
        }
    }
}
