using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 측면 질주: 줄(플레이어 → 물고기) 방향 기준 sideAngle 로 (90 = 수직, 플레이어를 중심으로 호를 그림)
        public class SideRunState : FightStateBase
        {
            private float side;                    // +1: 오른쪽, -1: 왼쪽 (위에서 볼 때)
            private Vector3 rodStartForward;        // 패턴 시작 때 로드 방향 (가만히 있으면 대응으로 치지 않음)

            protected override FishPatternState State => FishPatternState.SideRun;
            FishSideRunClip Data => Clip as FishSideRunClip;

            public SideRunState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                // 여유가 더 긴 쪽으로
                Vector3 away = AwayDirection;
                Vector3 right = Vector3.Cross(Vector3.up, away);
                Vector3 position = Fish.transform.position;
                FishDepthSetting depth = Fish.Depth;
                float lookDistance = Data != null ? Data.lookDistance : 6f;

                float surfaceY = Fish.SurfaceHeight;
                float rightDistance = Spot.GetFreeDistance(position, right, lookDistance, surfaceY, depth);
                float leftDistance = Spot.GetFreeDistance(position, -right, lookDistance, surfaceY, depth);
                side = rightDistance + Random.Range(-0.5f, 0.5f) >= leftDistance ? 1f : -1f;
                rodStartForward = RodForward;
            }

            Vector3 RodForward
            {
                get
                {
                    return Actor.Rig.Rod != null && Actor.Rig.Rod.transform.forward.TryFlatNormalize(out Vector3 forward, 0.0001f) ? forward : Vector3.zero;
                }
            }

            protected override Vector3 GetDesiredHeading()
            {
                // 바깥 방향에서 side 쪽으로 sideAngle 만큼 돌린 방향
                float angle = Data != null ? Data.sideAngle : 90f;
                return Quaternion.AngleAxis(angle * side, Vector3.up) * AwayDirection;
            }

            // 정답: 패턴 시작 때보다 로드를 물고기가 달리는 반대쪽으로 틂
            // (가만히 있어도 물고기가 옆으로 가면 줄 기준 각도는 생기므로, 로드 자체의 회전으로 판정)
            public override bool IsCountered()
            {
                Vector3 rodForward = RodForward;
                if (rodForward == Vector3.zero || rodStartForward == Vector3.zero)
                    return false;

                // 시작 방향 기준 로드 회전 (오른쪽 +)
                float rodTurn = Vector3.SignedAngle(rodStartForward, rodForward, Vector3.up);
                return rodTurn * side < 0f && Mathf.Abs(rodTurn) >= (Data != null ? Data.counterAngle : 15f);
            }
        }
    }
}
