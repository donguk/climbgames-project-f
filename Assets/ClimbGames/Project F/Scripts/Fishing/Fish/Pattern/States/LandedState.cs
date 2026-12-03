using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 땅·얕은 물: 시퀀스 클립이 아니라 HookedFish.IsStranded 로 끼어드는 상태 (FightStateBase 가 Interrupt, 물로 돌아가면 Resume)
        // - 얕은 물: 클립 추진 값으로 깊은 물 쪽으로 몸부림 (추진력은 잠긴 만큼만)
        // - 마른 땅: 추진력이 없으므로 간격마다 퍼덕임 (깊은 쪽으로 기운 포물선), 줄이 팽팽하면 줄이 잡아 둠
        // - 클립 타이머로 다음 클립으로 넘어가지 않음 (항상 true)
        public class LandedState : FightStateBase
        {
            private float flopTimer;

            protected override FishPatternState State => FishPatternState.Landed;
            FishLandedClip Data => Clip as FishLandedClip;

            public LandedState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                flopTimer = PickFlopInterval();
                if (Fish != null && Data != null)
                    Fish.SetGroundFriction(Data.groundFriction);
            }

            // 물로 돌아가면 땅 마찰을 줄 기본값으로 (물속 바닥에 닿을 때는 줄과 같게)
            protected override void OnExit()
            {
                if (Fish != null)
                    Fish.SetGroundFriction(-1f);
            }

            // 깊은 물 쪽
            protected override Vector3 GetDesiredHeading() => DeepDirection;

            protected override bool SteerInWater => false;

            // 땅에서는 대응할 패턴이 없음: 항상 대응한 것으로 (스태미나는 클립 staminaCost 로 소모)
            public override bool IsCountered() => true;

            Vector3 DeepDirection => Spot.GetDeepWaterDirection(Fish.transform.position, FishForward);

            protected override bool OnProgress(float t)
            {
                if (Fish == null)
                    return true;

                // 깊은 물로 돌아감: 끼어들기 전 클립부터 다시
                if (Fish.IsStranded == false)
                {
                    Pattern.Resume();
                    return true;
                }

                base.OnProgress(t);

                flopTimer -= Time.fixedDeltaTime;
                if (flopTimer <= 0f)
                {
                    Flop();
                    flopTimer = PickFlopInterval();
                }

                return true;
            }

            // 퍼덕임: 깊은 쪽(deepBias)과 무작위 사이 수평 방향으로, flopUpRatio 만큼 위로 기운 포물선
            // 튀는 거리 = flopDistance × 몸길이 × 힘 배율 → 발사 속도 v = √(g·거리 / sin 2θ)
            void Flop()
            {
                FishLandedClip data = Data;
                if (data == null)
                    return;

                float distance = MathUtility.NonNegative(data.flopDistance) * Fish.BodyLength * Model.PowerScale;
                if (MathUtility.IsPositive(distance) == false)
                    return;

                Vector2 random = Random.insideUnitCircle.normalized;
                Vector3 flat = Vector3.Lerp(new Vector3(random.x, 0f, random.y), DeepDirection, Mathf.Clamp01(data.deepBias));
                if (flat.TryFlatNormalize(out flat, MinFlatSqr) == false)
                    flat = DeepDirection;

                float up = Mathf.Clamp(data.flopUpRatio, 0.05f, 0.95f);
                float angle = Mathf.Asin(up);
                float speed = Mathf.Min(Mathf.Sqrt(Mathf.Abs(Physics.gravity.y) * distance / Mathf.Sin(2f * angle)), FishLanding.MaxFlopSpeed);

                Fish.Flop((flat * Mathf.Cos(angle) + Vector3.up * up) * speed);
            }

            // 지칠수록 간격이 길어짐 (힘 배율 1 → 그대로, 0 → 2배)
            float PickFlopInterval()
            {
                float interval = Data != null ? Data.flopInterval.Pick() : 1f;
                return interval * (2f - Mathf.Clamp01(Model.PowerScale));
            }
        }
    }
}
