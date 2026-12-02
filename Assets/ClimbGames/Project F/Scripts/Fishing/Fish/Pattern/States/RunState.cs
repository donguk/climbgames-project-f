using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 질주: 플레이어 반대쪽 중 수역 여유가 가장 긴 방향으로 (zigzagAngle 이 있으면 좌우로 흔들며)
        public class RunState : FightStateBase
        {
            private const int Candidates = 7;
            private Vector3 runDirection;
            private float elapsed;
            private float phase;

            protected override FishPatternState State => FishPatternState.Run;
            FishRunClip Data => Clip as FishRunClip;

            public RunState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                runDirection = Data != null
                    ? FindOpenDirection(AwayDirection, Data.runAngle, Data.lookDistance, Candidates)
                    : AwayDirection;
                elapsed = 0f;
                phase = Random.value < 0.5f ? 0f : Mathf.PI;    // 첫 꺾임 방향을 랜덤으로
            }

            protected override Vector3 GetDesiredHeading()
            {
                elapsed += Time.fixedDeltaTime;
                if (Data == null || Data.zigzagAngle <= 0f)
                    return runDirection;

                float period = Mathf.Max(0.2f, Data.zigzagPeriod);
                float angle = Mathf.Sin(elapsed / period * Mathf.PI * 2f + phase) * Data.zigzagAngle;
                return Quaternion.AngleAxis(angle, Vector3.up) * runDirection;
            }

            // 정답: 릴을 멈춤
            public override bool IsCountered() => IsReeling == false;
        }
    }
}
