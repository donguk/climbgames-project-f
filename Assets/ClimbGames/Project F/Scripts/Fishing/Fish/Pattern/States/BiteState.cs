using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 입질 클립: 물고기가 바늘을 당김 (채비가 물에 있을 때만, 찌의 잠김·기울기와 로드 팁의 떨림은 채비 물리가 만듦)
        // 바늘을 문 물고기(HookedFish)가 아직 없어도 동작
        public class BiteState : PatternStateBase
        {
            // 당김 상한 (kg): 옛 줄 물리에서 가벼운 바늘 점이 튀지 않게 두었던 값을 그대로 둠
            private const float MaxPullLoad = 0.05f;

            private Vector3 pullDirection;

            // 생애 단계의 BiteState 와 FSM 로그에서 구분
            public override string Name => "PatternBite";

            protected override FishPatternState State => FishPatternState.Bite;
            FishBiteClip Data => Clip as FishBiteClip;

            public BiteState(FishingContext context) : base(context)
            {
            }

            // 같은 타입이 이어지면 다시 진입하므로 방향은 여기서 정함
            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                pullDirection = GetPullDirection(Data != null ? Data.pullAngle : 70f);
            }

            protected override bool OnProgress(float t)
            {
                // 클립 값은 kg 무게 환산 → N
                FishingRig rig = Actor.Rig;
                if (Data != null && Data.pull != null && rig.IsInWater)
                    rig.SetEndPull(pullDirection, Mathf.Clamp(MathUtility.OrDefault(Data.pull.Evaluate(t), 0f), -MaxPullLoad, MaxPullLoad) * FishingPhysics.KgToNewton);
                else
                    rig.ClearEndPull();

                return false;
            }

            protected override void OnExit()
            {
                Actor.Rig.ClearEndPull();
            }

            // 입질 당김 방향: 랜덤 방위를 pullAngle 만큼 아래로 기울인 단위벡터
            Vector3 GetPullDirection(float pullAngle)
            {
                float azimuth = Random.Range(0f, 2f * Mathf.PI);
                float pitch = pullAngle * Mathf.Deg2Rad;
                Vector3 horizontal = new Vector3(Mathf.Cos(azimuth), 0f, Mathf.Sin(azimuth));
                return horizontal * Mathf.Cos(pitch) + Vector3.down * Mathf.Sin(pitch);
            }
        }
    }
}
