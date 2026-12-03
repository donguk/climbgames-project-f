using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 파이팅 클립 공통: 바늘을 문 물고기(HookedFish)의 헤엄 의도를 만듦
        // 의도 = 방향, 원하는 속도, 추진력 상한 (목표 장력은 없음: 장력은 물고기 = 줄 끝 질점인 줄 물리의 결과)
        public abstract class FightStateBase : PatternStateBase
        {
            protected const float MinFlatSqr = 0.0001f;   // 수평 방향을 구할 최소 길이²

            protected HookedFish Fish => Machine.fish;
            protected FishFightClip Fight => Clip as FishFightClip;
            protected float DepthRatio { get; set; }
            protected float Progress { get; private set; }     // 클립 진행 0~1
            protected bool IsReeling => Input.IsReeling;

            // 플레이어(캐릭터) → 물고기 수평 방향
            protected Vector3 AwayDirection
            {
                get => (Fish.transform.position - Actor.transform.position).TryFlatNormalize(out Vector3 away, MinFlatSqr) ? away : Vector3.forward;
            }

            protected Vector3 FishForward
            {
                get => Fish.transform.forward.TryFlatNormalize(out Vector3 forward, MinFlatSqr) ? forward : AwayDirection;
            }

            public FightStateBase(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                Vector2 depthRange = Fight != null ? Fight.depthRange : new Vector2(0.2f, 0.5f);
                DepthRatio = Mathf.Clamp01(Random.Range(depthRange.x, depthRange.y));
                Progress = 0f;
            }

            protected override bool OnProgress(float t)
            {
                // 땅·얕은 물에 올라오면 지금 클립을 멈추고 Landed 가 끼어듦 (시퀀스 위치는 그대로, 물로 돌아가면 Resume)
                if (State != FishPatternState.Landed && Fish != null && Fish.IsStranded && Pattern.Interrupt())
                    return true;

                Progress = Mathf.Clamp01(t);
                if (Fish != null)
                    Fish.SetIntent(BuildIntent());

                return false;
            }

            // 패턴이 원하는 수평 방향 (수역 조향 전)
            protected abstract Vector3 GetDesiredHeading();

            // 위아래 추진 각도 (deg, + 아래): 기본은 클립 값, 하위 상태가 바꿀 수 있음 (Dive 의 bottomHold)
            protected virtual float GetPitchAngle() => Fight != null ? Fight.pitchAngle : 0f;

            // 원하는 방향을 수역 안으로 조향할지 (땅·얕은 물은 이미 깊은 물 쪽을 향하므로 조향하지 않음)
            protected virtual bool SteerInWater => true;

            // 플레이어가 이 패턴에 맞게 대응하고 있는지
            public abstract bool IsCountered();

            FishIntentInfo BuildIntent()
            {
                FishDepthSetting depth = Fish.Depth;
                FishFightClip clip = Fight;

                // 표 값(배율)은 인스펙터 범위를 거치지 않으므로 음수·NaN 을 막음
                float speedRatio = clip != null ? MathUtility.NonNegative(clip.speedRatio) : 0.5f;
                float thrustRatio = clip != null ? MathUtility.NonNegative(clip.thrustRatio) : 0.5f;
                float thrustCurve = clip != null ? clip.EvaluateThrust(Progress) : 1f;

                // 원하는 속도 = cruiseSpeedMps 비율, 추진력 상한 = 지속 최대 추진력 × 클립 비율 × 진행 커브 (모두 스태미나 배율 포함)
                float desiredSpeed = speedRatio * Model.CruiseSpeed;
                float maxThrust = thrustRatio * Model.ThrustNewton * thrustCurve;

                // 수면 정보가 없으면(물 밖, Landed 진입 직전) 조향하지 않음: 앞쪽이 모두 물 밖으로 판정돼 엉뚱한 방향이 나옴
                float lookAhead = Mathf.Max(0.5f, desiredSpeed * 0.5f);
                float surfaceY = Fish.SurfaceHeight;
                Vector3 heading = SteerInWater && float.IsFinite(surfaceY)
                    ? Spot.SteerInWater(Fish.transform.position, GetDesiredHeading(), lookAhead, AwayDirection, surfaceY, depth)
                    : GetDesiredHeading();

                return new FishIntentInfo()
                {
                    state = State,
                    heading = heading,
                    desiredSpeed = desiredSpeed,
                    maxThrust = maxThrust,
                    depthRatio = DepthRatio,
                    pitchAngle = GetPitchAngle(),
                    tailBeatThrustRatio = clip != null ? MathUtility.NonNegative(clip.tailBeatThrustRatio) : 0.15f,
                    surfaceBreach = clip != null ? MathUtility.NonNegative(clip.surfaceBreach) : FishLanding.DefaultSurfaceBreach,
                };
            }

            // away 기준 ±angle 범위에서 수역 여유가 가장 긴 방향
            protected Vector3 FindOpenDirection(Vector3 baseDirection, float angle, float lookDistance, int candidates)
            {
                Vector3 position = Fish.transform.position;
                FishDepthSetting depth = Fish.Depth;
                float surfaceY = Fish.SurfaceHeight;
                Vector3 best = baseDirection;
                float bestScore = float.MinValue;

                candidates = Mathf.Max(1, candidates);
                for (int i = 0; i < candidates; ++i)
                {
                    float t = candidates > 1 ? (float)i / (candidates - 1) : 0.5f;
                    Vector3 direction = Quaternion.AngleAxis(Mathf.Lerp(-angle, angle, t), Vector3.up) * baseDirection;

                    // 약간의 랜덤으로 매번 같은 방향이 되지 않게
                    float score = Spot.GetFreeDistance(position, direction, lookDistance, surfaceY, depth) + Random.Range(0f, 0.5f);
                    if (score > bestScore)
                    {
                        best = direction;
                        bestScore = score;
                    }
                }

                return best;
            }
        }
    }
}
