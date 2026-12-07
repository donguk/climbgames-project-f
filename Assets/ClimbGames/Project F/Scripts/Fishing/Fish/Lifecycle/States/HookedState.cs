using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        // 파이팅: 바늘을 문 물고기를 만들고 파이팅 시퀀스(spec.fightClips)를 실행
        // 스태미나, 줄 끊김, 잡힘(Caught) 판정
        public class HookedState : LifeStateBase
        {
            private HookedFish hookedFish;

            public HookedState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 데이터 초기화 (텐션은 OnFishBite 를 받은 낚시 동작 FightingState 가 초기화)
                hookedFish = null;

                // 물고기 데이터와 클립 준비 (입질에서 준비된 물고기가 있으면 그대로 씀)
                FishModel fish = Fish.Model;
                if (fish.Spec == null || Pattern.HasClips == false)
                    Fish.Prepare(0);

                // 물고기를 만들기 전에 파이팅 클립이 있는지 확인 (입질 클립만 있으면 시작하지 않음)
                FishSpec spec = fish.Spec;
                if (spec == null || Pattern.HasAny<FishFightClip>(spec.fightClips) == false)
                {
                    // OnEnter 안의 전환은 이 진입이 끝난 뒤 실행됨
                    Debug.LogError("[FightState] 파이팅 클립이 없어 Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                    return;
                }

                // 땅·얕은 물 클립은 모든 물고기에 필수 (없으면 땅에 올라와도 퍼덕이지 않음)
                if (Pattern.HasLandedClip == false)
                {
                    Debug.LogError($"[FightState] Landed 클립('{spec.landedClip}')이 없어 Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                    return;
                }

                // 물고기 생성: 플레이어 반대쪽을 보게
                hookedFish = Fish.Spawn(Actor.Rig.EndPosition);
                if ((hookedFish.transform.position - Actor.transform.position).TryFlatNormalize(out Vector3 away, 0.0001f))
                    hookedFish.transform.rotation = Quaternion.LookRotation(away, Vector3.up);

                hookedFish.SetWater(Spot, spec.maxDepthM);

                // 줄 끝 노드에 묶음: 이때부터 물고기 질량·추진력이 줄 장력을 만듦
                if (hookedFish.Bind(Actor.Rig) == false)
                {
                    Debug.LogError("[FightState] 채비가 없어 물고기를 줄에 묶지 못했습니다. Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                    return;
                }

                Events.Publish(new FishingEvent.OnFishBite()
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

                if (Pattern.Play<FishFightClip>(spec.fightClips, mode, hookedFish, fish) == false)
                {
                    // 만든 물고기는 Free 의 Despawn 이 정리
                    Debug.LogError("[FightState] 파이팅 시퀀스가 비어 Idle 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                }
            }

            protected override void OnExit()
            {
                Pattern.Stop();

                // 힘을 빼고 수면 쪽으로: 추진력 0 이라 줄에 끌려옴 (회수 전까지)
                if (hookedFish != null)
                {
                    hookedFish.SetIntent(new FishIntentInfo()
                    {
                        state = FishPatternState.Rest,
                        heading = hookedFish.transform.forward,
                    });
                }
            }

            protected override void OnFixedUpdate()
            {
                LineTensionModel tension = Tension;
                FishModel fish = Fish.Model;
                FishSpec spec = fish.Spec;

                // 스태미나 (0~1): 클립 staminaCost / staminaDurationSec 로 닳음 (대응을 못 해도 staminaDurationSec 면 지침)
                // 패턴에 대응하며 줄이 팽팽하면 최대 CounterDrainMultiplier 배 (휴식 중 감지 않으면 spec.staminaRecoveryRatePerSec 로 회복)
                var current = Pattern.CurrentState as FishPatternStateMachine.FightStateBase;
                var clip = Pattern.Current as FishFightClip;
                if (current != null)
                {
                    bool countered = current.IsCountered();

                    // 줄 당김 세기: 대응 여부와 관계없이 매 스텝 남김 (디버그 표시), 땅·얕은 물은 물 밖이라 줄 상태와 무관하게 1
                    bool landed = clip != null && clip.Type == FishPatternState.Landed;
                    float reference = FishingGearBalance.GetReferenceForce(Actor.Reel.DragForce, Model.Gear.BreakForce);
                    float taut = landed ? 1f : FishingGearBalance.EvaluateTaut(hookedFish != null ? hookedFish.LineTension : 0f, reference);
                    fish.SetTaut(taut);

                    if (clip != null && clip.Type == FishPatternState.Rest && countered == false)
                    {
                        fish.RecoverStamina(MathUtility.NonNegative(spec.staminaRecoveryRatePerSec) * Time.fixedDeltaTime);
                    }
                    else
                    {
                        float cost = clip != null ? MathUtility.NonNegative(clip.staminaCost) : 1f;
                        float drain = 1f;
                        if (countered)
                            drain += (FishingGearBalance.CounterDrainMultiplier - 1f) * taut;
                        fish.DecreaseStamina(cost * drain / Mathf.Max(1f, spec.staminaDurationSec) * Time.fixedDeltaTime);
                    }
                }

                // 줄 끊김
                if (tension.OverTime > Model.Gear.BreakTime)
                {
                    fsm.ChangeState(FishLifeState.Escaped);
                    return;
                }

                // 잡힘: 줄을 잡힘 판정 길이까지, 또는 찌 때문에 더 못 감을 만큼 다 감았을 때 (물속·땅 무관)
                // 거리로 보지 않음: 줄이 풀린 채 다가가도 감아야 잡힘. 힘센 물고기는 드랙이 미끄러져 감기지 않으므로 스태미나 조건도 없음
                FishingRig rig = Actor.Rig;
                if (rig.IsFullyReeled || rig.LineLength <= FishLanding.CaughtLineLength)
                    fsm.ChangeState(FishLifeState.Caught);
            }
        }
    }
}
