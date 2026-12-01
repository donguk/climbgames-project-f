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
                // 기준은 줄 강도가 아니라 물고기 최대 당김: 굵은 줄로 바꿔도 같은 힘에서 탈출
                float breakOut = Data != null ? Data.breakOutTension : 0.9f;
                // 줄보다 센 물고기는 기준이 줄 강도를 넘어 탈출하지 못하므로 끊김 직전(0.95)까지로 제한
                float breakForce = Actor.Rod.BreakForce;
                float lineForce = Player.Model.currentTension * breakForce;
                float maxPull = Mathf.Max(0f, Spec.pullKg) * FishingPhysics.KgToNewton;
                float threshold = Mathf.Min(breakOut * maxPull, breakForce * 0.95f);
                return lineForce > threshold && Pattern.BreakOut();
            }
        }
    }
}
