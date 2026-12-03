using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 휴식: 힘을 빼고 끌려옴. 세게 당기면 다시 질주
        public class RestState : FightStateBase
        {
            private const float RestBreakTensionRatio = 0.8f;   // 기준 장력(지금 드랙·줄 강도)의 이 비율 이상 당기면 휴식을 깸 (물고기 쪽 장력은 팁보다 줄 물 저항만큼 작아 1 이 아님)
            private const float RestBreakHoldTime = 0.3f;       // 기준 이상 당김이 이 시간(초) 이어져야 휴식을 깸 (물고기 점 장력은 서브스텝 최대값이라 순간 충격으로 깨지지 않게)

            private float breakHoldTimer;                       // 기준 이상 당김이 이어진 시간 (초)

            protected override FishPatternState State => FishPatternState.Rest;

            public RestState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);
                breakHoldTimer = 0f;
            }

            protected override Vector3 GetDesiredHeading() => FishForward;

            // 정답: 이때 감기
            public override bool IsCountered() => IsReeling;

            protected override bool OnProgress(float t)
            {
                if (base.OnProgress(t))
                    return true;

                // 세게 당기는 것이 RestBreakHoldTime 이어지면 휴식을 일찍 끝냄 (다른 타입 클립으로, 없으면 휴식 유지 → false)
                breakHoldTimer = IsRestBreak() ? breakHoldTimer + Time.fixedDeltaTime : 0f;
                return breakHoldTimer >= RestBreakHoldTime && Pattern.BreakOut();
            }

            // 휴식 깨기: 물고기 줄 점 장력이 기준 장력 × RestBreakTensionRatio 이상 (장력은 드랙에서 멈추므로 장비·물고기 힘과 관계없이 닿을 수 있음)
            bool IsRestBreak()
            {
                float reference = FishingGearBalance.GetReferenceForce(Actor.Reel.DragForce, Actor.Line.BreakForce);
                return MathUtility.NonNegative(Fish.LineTension) >= reference * RestBreakTensionRatio;
            }
        }
    }
}
