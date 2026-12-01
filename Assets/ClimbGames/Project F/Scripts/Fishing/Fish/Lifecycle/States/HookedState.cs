using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        // 파이팅: 바늘을 문 물고기를 만들고 파이팅 시퀀스(spec.fightClips)를 실행
        // 스태미나, 줄 끊김·바늘 빠짐, 다 끌어옴 판정
        public class HookedState : LifeStateBase
        {
            private const float SubmitLineLength = 1f;      // 안전망: 스태미나가 남은 채 발밑까지 끌려온 경우
            private const float LandingDistance = 3f;       // 랜딩 범위: 캐릭터와 물고기의 수평 거리 (m)
            private const float LandingStamina = 0.3f;      // 이 스태미나 이하로 지쳐야 랜딩
            private const float SettleRestoreGain = 4f;     // 끝난 뒤 줄에 끌려오는 정도

            private HookedFish hookedFish;

            public HookedState(FishingPlayer player, FishLifeStateMachine fsm) : base(player, fsm)
            {
            }

            protected override void OnEnter()
            {
                // 데이터 초기화
                hookedFish = null;
                FishingPlayerModel model = Player.Model;
                model.tensionOverTime = 0f;
                model.slackOverTime = 0f;
                model.isDragging = false;

                // 물고기 데이터와 클립은 ApproachState 에서 준비됨 (없으면 한 번 더 시도)
                FishModel fish = model.Fish;
                if (fish.Spec == null || Pattern.HasClips == false)
                    Player.PrepareFish(0);

                // 물고기를 만들기 전에 파이팅 클립이 있는지 확인 (입질 클립만 있으면 시작하지 않음)
                FishSpec spec = fish.Spec;
                if (spec == null || Pattern.HasAny<FishFightClip>(spec.fightClips) == false)
                {
                    // OnEnter 안의 전환은 이 진입이 끝난 뒤 실행됨
                    Debug.LogError("[FightState] 파이팅 클립이 없어 Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                    return;
                }

                // 물고기 생성: 플레이어 반대쪽을 보게
                hookedFish = Player.CreateHookedFish(Actor.Hook);
                Vector3 away = hookedFish.transform.position - Actor.transform.position;
                away.y = 0f;
                if (away.sqrMagnitude > 0.0001f)
                    hookedFish.transform.rotation = Quaternion.LookRotation(away.normalized, Vector3.up);

                hookedFish.SetWater(Player.Spot, spec.Depth, spec.verticalSpeed);

                Player.MessageBroker.Publish(new FishingEvent.OnFishBite()
                {
                    hookedFish = hookedFish
                });

                // 파이팅 시퀀스 시작 (파이팅은 끝나는 시점이 판정으로 정해지므로 Once 는 쓰지 않고 Loop 로)
                FishPatternEndMode mode = spec.fightEndMode;
                if (mode == FishPatternEndMode.Once)
                {
                    Debug.LogWarning($"[FightState] 파이팅 시퀀스는 Once 를 쓸 수 없어 Loop 로 실행합니다. (fish {spec.id})");
                    mode = FishPatternEndMode.Loop;
                }

                if (Pattern.Play<FishFightClip>(spec.fightClips, mode, Player, hookedFish, fish) == false)
                {
                    // 만든 물고기는 Idle 의 DeleteHookedFish 가 정리
                    Debug.LogError("[FightState] 파이팅 시퀀스가 비어 Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                }
            }

            protected override void OnExit()
            {
                Pattern.Stop();

                // 힘을 빼고 수면 쪽으로, 줄에는 끌려옴 (회수 전까지)
                if (hookedFish != null)
                {
                    hookedFish.SetIntent(new FishIntentInfo()
                    {
                        state = FishPatternState.Rest,
                        heading = hookedFish.transform.forward,
                        restoreGain = SettleRestoreGain,
                    });
                }
            }

            protected override void OnFixedUpdate()
            {
                FishingPlayerModel model = Player.Model;
                FishModel fish = model.Fish;
                FishSpec spec = fish.Spec;

                // 스태미나 (0~1): 패턴에 맞게 대응하면 빠르게, 아니면 missDrainRatio 만큼만 소모 (휴식 중 감지 않으면 회복)
                // 압박 계수: 줄 장력이 물고기 힘에 비해 약하면(장비 열세, 느슨한 줄) 덜 지침
                var current = Pattern.CurrentState as FishPatternStateMachine.FightStateBase;
                var clip = Pattern.Current as FishFightClip;
                if (current != null)
                {
                    bool countered = current.IsCountered();

                    if (clip != null && clip.Type == FishPatternState.Rest && countered == false)
                    {
                        fish.RecoverStamina(Mathf.Max(0f, spec.restRecoverPercent) * 0.01f * Time.fixedDeltaTime);
                    }
                    else
                    {
                        float cost = clip != null ? clip.staminaCost : 1f;
                        float accuracy = countered ? 1f : Mathf.Clamp01(spec.missDrainRatio);
                        float pressure = EvaluatePressure(model.lineForce, fish.PullNewton);
                        fish.DecreaseStamina(cost * accuracy * pressure / Mathf.Max(1f, spec.fightTime) * Time.fixedDeltaTime);
                    }
                }

                // 줄 끊김 / 바늘 빠짐
                FishingRod rod = Actor.Rod;
                if (model.tensionOverTime > rod.BreakTime || model.slackOverTime > rod.SlackTime)
                {
                    fsm.ChangeState(FishLifeState.Escaped);
                    return;
                }

                // 다 끌어옴: 지친 물고기가 랜딩 범위에 들어오거나 물가까지 끌려옴
                // (줄 길이로 보면 로드 팁이 수면 위라 그 전에 물고기가 공중에 뜸, 캐릭터가 물가 뒤 땅에 있으면 물가에서 막힘)
                bool landing = false;
                if (hookedFish != null && fish.Stamina <= LandingStamina)
                {
                    Vector3 offset = hookedFish.transform.position - Actor.transform.position;
                    offset.y = 0f;
                    landing = offset.sqrMagnitude <= LandingDistance * LandingDistance || hookedFish.IsAtShore;
                }

                if (landing || Actor.Line.TotalLength < SubmitLineLength)
                    fsm.ChangeState(FishLifeState.Landed);
            }

            // 압박 계수 (0~1): 물고기가 지금 낼 수 있는 힘 대비 줄 장력 비율 r 이 PressureReference 이상이면 1
            static float EvaluatePressure(float lineForce, float fishPullNewton)
            {
                // 물고기 힘이 없거나 NaN 이면 압박 판정을 하지 않음
                if (float.IsFinite(fishPullNewton) == false || fishPullNewton <= 0.01f)
                    return 1f;

                float r = Mathf.Max(0f, lineForce) / fishPullNewton;
                float t = Mathf.Min(1f, r / FishingPhysics.PressureReference);
                return Mathf.Pow(t, FishingPhysics.PressureExponent);
            }
        }
    }
}
