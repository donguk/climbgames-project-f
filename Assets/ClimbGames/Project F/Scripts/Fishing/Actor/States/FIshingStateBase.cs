using UnityEngine;
using UnityEngine.InputSystem;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine : FSM<FishingState>
    {
        public abstract class FishingStateBase : StateBase
        {
            protected FishingPlayer Player { get; private set; }
            protected FishingActor Actor => Player.Actor;
            protected HookedFish Fish => Player.Fish;

            protected FishingStateBase(FishingPlayer player, FishingStateMachine fsm) : base(fsm)
            {
                Player = player;
            }

            protected override void OnUpdate()
            {
                // 테스트
                {
                    if (Keyboard.current.cKey.wasReleasedThisFrame)
                        fsm.ChangeState(FishingState.Catching);

                    if (Keyboard.current.lKey.wasReleasedThisFrame)
                        Player.FishLifeFsm.ChangeState(FishLifeState.Lured);
                }
            }

            protected override void OnFixedUpdate()
            {
                // 회전
                Actor.Character.UpdateRotation(Player.Model.characterPan, Player.Model.characterTilt);

                // 이동
                Actor.Character.UpdatePosition(Player.Model.characterMovement, Time.fixedDeltaTime);

                // 라인 업데이트 (로드 팁 휨도 같이 풂)
                Actor.Line.UpdateLine(Time.fixedDeltaTime);
            }
        }
    }
}