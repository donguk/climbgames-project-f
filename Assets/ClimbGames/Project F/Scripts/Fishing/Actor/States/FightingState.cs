using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        // 파이팅: 물고기는 줄 끝 노드라 채비 물리가 장력·드랙·로드 휨을 같이 품
        // 여기서는 드랙 한계(노브)와 감기 속도를 릴에 넘기고, 장력 판정을 갱신
        public class FightingState : FishingStateBase
        {
            private const float MinDragForce = 0.01f;   // 드랙 노브를 다 풀었을 때 (N)

            public FightingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 데이터 초기화
                Tension.Reset();

                // 던진 직후(프리스풀)에 물었으면 프리스풀을 끝내고 드랙으로
                Actor.Rig.StopCast();

                // 물고기 도망
                Events.Receive<FishingEvent.OnFishFlee>().Subscribe(_ => fsm.ChangeState(FishingState.Waiting)).AddTo(this);

                // 물고기 잡음
                Events.Receive<FishingEvent.OnFishCaught>().Subscribe(_ => fsm.ChangeState(FishingState.Catching)).AddTo(this);
            }

            protected override void OnExit()
            {
                FishingRig rig = Actor.Rig;
                rig.SetRetrieveSpeed(0f);
                rig.SetDrag(Actor.Reel.DragForce);
                Tension.Clear();
            }

            protected override void OnFixedUpdate()
            {
                FishingRig rig = Actor.Rig;

                // 드랙 한계는 채비 물리의 릴 안에서 동작: 장력이 드랙 힘을 넘으면 넘은 만큼 팁에서 줄이 풀림
                // 노브는 파이팅 중에도 바뀌므로 매 스텝 넘김 (노브 0 에서도 아주 작은 저항은 남김)
                rig.SetDrag(Mathf.Max(MinDragForce, Actor.Reel.DragForce));

                // 감기: 릴이 줄 길이를 줄임 (드랙이 미끄러지는 중이면 그만큼 다시 풀려 나가 결과적으로 덜 감김)
                rig.SetRetrieveSpeed(Mathf.Max(0f, Input.Reel) * Actor.Reel.RetrieveSpeed);

                base.OnFixedUpdate();

                if (Fish.Body == null)
                    return;

                // 텐션: 지난 스텝의 팁 쪽 구간 장력 최대값 (N, 짧은 충격까지)과 드랙으로 풀린 길이
                RigSnapshot snapshot = rig.Snapshot;
                float tipTension = snapshot.TensionPeaks.Count > 0 ? snapshot.TensionPeaks[0] : 0f;
                Tension.Tick(Time.fixedDeltaTime, tipTension, snapshot.ReleasedLength, Model.Gear.BreakForce);

                // 로드 휨은 채비 물리의 로드 스프링이 실제 장력으로 만듦
            }
        }
    }
}
