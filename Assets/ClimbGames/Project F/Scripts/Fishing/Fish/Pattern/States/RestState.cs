using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 휴식: 힘을 빼고 끌려옴. 너무 세게 당기면 다시 질주
        public class RestState : FightStateBase
        {
            protected override FishPatternState State => FishPatternState.Rest;
            FishRestClip Data => Clip as FishRestClip;

            public RestState(FishingPlayer player, FishPatternStateMachine fsm) : base(player, fsm)
            {
            }

            protected override Vector3 GetDesiredHeading() => FishForward;

            // 정답: 이때 감기
            public override bool IsCountered() => IsReeling;

            protected override bool OnProgress(float t)
            {
                if (base.OnProgress(t))
                    return true;

                // 강하게 당기면 휴식을 일찍 끝냄 (다른 타입 클립으로, 없으면 휴식 유지 → false)
                float breakOut = Data != null ? Data.breakOutTension : 0.9f;
                return Player.Model.currentTension > breakOut && Pattern.BreakOut();
            }
        }
    }
}
