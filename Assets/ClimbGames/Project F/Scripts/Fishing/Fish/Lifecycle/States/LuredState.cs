using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        // 입질: 입질 시퀀스를 한 번(Once) 재생하고, 끝나면 확률로 바늘을 완전히 물지(Hooked) 놓을지(Free) 정함
        public class LuredState : LifeStateBase
        {
            public LuredState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                FishModel fish = Fish.Model;

                // 물고기 데이터와 클립 준비 (이미 준비된 물고기가 있으면 그대로 씀)
                if (fish.Spec == null || Pattern.HasClips == false)
                    Fish.Prepare(0);

                bool playing = fish.Spec != null
                    && Pattern.Play<FishBiteClip>(fish.Spec.biteClips, FishPatternEndMode.Once, null, fish);

                // 줄에 들려 찌가 물에서 빠지면 입질하던 물고기는 떠남
                Events.Receive<FishingEvent.OnBaitLifted>().Subscribe(_ => fsm.ChangeState(FishLifeState.Free)).AddTo(this);

                if (playing == false)
                {
                    // OnEnter 안의 전환은 이 진입이 끝난 뒤 실행됨
                    Debug.LogError("[BiteState] 입질 클립이 없어 Free 로 돌아갑니다.");
                    fsm.ChangeState(FishLifeState.Free);
                }
            }

            protected override void OnUpdate()
            {
                if (Pattern.IsFinished == false)
                    return;

                FishSpec spec = Fish.Model.Spec;
                bool hooked = Random.value < spec.takeChance;
                fsm.ChangeState(hooked ? FishLifeState.Hooked : FishLifeState.Free);
            }

            protected override void OnExit()
            {
                Pattern.Stop();
                Actor.Rig.ClearEndPull();
            }
        }
    }
}
