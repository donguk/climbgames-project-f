using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        // 파이팅: 바늘을 문 물고기를 만들고 파이팅 시퀀스(spec.fightClips)를 실행
        // 스태미나, 줄 끊김, 잡힘(Caught) 판정
        public class HookedState : LifeStateBase
        {
            private const float MaxEffort = 3f;             // 노력(추진력 / 지속 최대) 상한: 클립 thrustRatio 상한과 같음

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
                hookedFish = Fish.Spawn(Actor.Hook.transform.position);
                if ((hookedFish.transform.position - Actor.transform.position).TryFlatNormalize(out Vector3 away, 0.0001f))
                    hookedFish.transform.rotation = Quaternion.LookRotation(away, Vector3.up);

                hookedFish.SetWater(Spot, spec.Depth);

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

                // 힘을 빼고 수면 쪽으로: 추진력 0 이라 줄 끝 질점으로 끌려옴 (회수 전까지)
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

                // 스태미나 (0~1): 패턴에 맞게 대응하면 빠르게, 아니면 missDrainRatio 만큼만 소모 (휴식 중 감지 않으면 회복)
                // 노력: 지금 추진력 / 지금 낼 수 있는 지속 최대 추진력, 유산소(지속, 1 까지)와 무산소(1 초과 순간 질주, AnaerobicCost 배)로 나눔
                // 클립 staminaCost 는 클립별 예외 배율 (기본 1, 순간 질주 비용은 노력이 이미 반영)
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
                        float thrustNewton = fish.ThrustNewton;
                        float effort = hookedFish != null && thrustNewton > 0.01f ? Mathf.Clamp(hookedFish.CurrentThrust / thrustNewton, 0f, MaxEffort) : 1f;
                        float work = Mathf.Min(effort, 1f) + FishingPhysics.AnaerobicCost * Mathf.Max(0f, effort - 1f);
                        float pressure = EvaluatePressure(tension.LineForce, thrustNewton);

                        // 땅·얕은 물: 추진력 대신 퍼덕임, 물 밖이라 줄 압박과 무관하게 지침 (소모량은 클립 staminaCost)
                        if (clip != null && clip.Type == FishPatternState.Landed)
                        {
                            work = 1f;
                            pressure = 1f;
                        }
                        fish.DecreaseStamina(cost * work * accuracy * pressure / Mathf.Max(1f, spec.fightTime) * Time.fixedDeltaTime);
                    }
                }

                // 줄 끊김
                if (tension.OverTime > Actor.Line.BreakTime)
                {
                    fsm.ChangeState(FishLifeState.Escaped);
                    return;
                }

                // 잡힘: 줄을 잡힘 판정 길이까지, 또는 찌 때문에 더 못 감을 만큼 다 감았을 때 (물속·땅 무관)
                // 거리로 보지 않음: 줄이 풀린 채 다가가도 감아야 잡힘. 힘센 물고기는 드랙이 미끄러져 감기지 않으므로 스태미나 조건도 없음
                FishingLine line = Actor.Line;
                if (line.IsFullyReeled || line.TotalLength <= FishLanding.CaughtLineLength)
                    fsm.ChangeState(FishLifeState.Caught);
            }

            // 압박 계수 (0~1): 물고기가 지금 낼 수 있는 힘 대비 줄 장력 비율 r 이 PressureReference 이상이면 1
            static float EvaluatePressure(float lineForce, float fishThrustNewton)
            {
                // 물고기 힘이 없거나 NaN 이면 압박 판정을 하지 않음
                if (float.IsFinite(fishThrustNewton) == false || fishThrustNewton <= 0.01f)
                    return 1f;

                float r = Mathf.Max(0f, lineForce) / fishThrustNewton;
                float t = Mathf.Min(1f, r / FishingPhysics.PressureReference);
                return Mathf.Pow(t, FishingPhysics.PressureExponent);
            }
        }
    }
}
