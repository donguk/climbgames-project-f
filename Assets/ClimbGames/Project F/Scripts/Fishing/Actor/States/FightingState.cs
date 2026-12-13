using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        // 파이팅: 물고기는 줄 끝 노드라 채비 물리가 장력·드랙·로드 휨을 같이 품
        // 드랙 노브는 바뀔 때마다 FishingActor 가 릴에 넘김. 여기서는 감기 속도를 넘기고, 장력 판정을 갱신
        public class FightingState : FishingStateBase
        {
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
                Actor.Rig.SetReeling(0f);
                Tension.Clear();
            }

            protected override void OnFixedUpdate()
            {
                FishingRig rig = Actor.Rig;

                // 감기: 릴이 줄 길이를 줄임 (드랙이 미끄러지는 중이면 그만큼 다시 풀려 나가 결과적으로 덜 감김)
                rig.SetReeling(Input.Reel);

                base.OnFixedUpdate();

                if (Fish.Body == null)
                    return;

                // 텐션: 지난 스텝의 팁 쪽 구간 장력 최대값 (N, 짧은 충격까지)과 드랙으로 풀린 길이
                RigSnapshot snapshot = rig.Snapshot;
                float tipTension = snapshot.TensionPeaks.Count > 0 ? snapshot.TensionPeaks[0] : 0f;
                Tension.Tick(Time.fixedDeltaTime, tipTension, snapshot.ReleasedLength, rig.BreakForce);

                // 로드 휨은 채비 물리의 로드 스프링이 실제 장력으로 만듦
            }
        }
    }
}
