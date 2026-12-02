using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public class FishingEquipment : MonoBehaviour
    {
        private int id;
        private MessageBroker messageBroker;
        private CompositeDisposable disposables = new CompositeDisposable();

        protected MessageBroker MessageBroker => messageBroker;

        public void Initialize(int id)
        {
            this.id = id;

            disposables.Clear();
            messageBroker = FishingEvent.GetBroker(id);

            // 낚시 포인트에 다시 들어올 때마다 Initialize 가 불리므로 Clear 로 해제되는 disposables 에 담음
            messageBroker.Receive<FishingEvent.OnCastingTypeChanged>().Subscribe(_ => OnCastingTypeChanged(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnCastingThrow>().Subscribe(_ => OnCastingThrow(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnBobberEnterWater>().Subscribe(_ => OnBobberEnterWater(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnHookGrounded>().Subscribe(_ => OnHookGrounded(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnFishBite>().Subscribe(_ => OnFishBite(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnFishFlee>().Subscribe(_ => OnFishFlee(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnFishCaught>().Subscribe(_ => OnFishCaught(_)).AddTo(disposables);
            messageBroker.Receive<FishingEvent.OnPullOut>().Subscribe(_ => OnPullOut(_)).AddTo(disposables);
        }

        protected virtual void OnDestroy()
        {
            disposables.Dispose();
        }

        protected virtual void OnCastingTypeChanged(FishingEvent.OnCastingTypeChanged param)
        {
        }

        protected virtual void OnCastingThrow(FishingEvent.OnCastingThrow param)
        {
        }

        protected virtual void OnBobberEnterWater(FishingEvent.OnBobberEnterWater param)
        {
        }

        protected virtual void OnHookGrounded(FishingEvent.OnHookGrounded param)
        {
        }

        protected virtual void OnFishBite(FishingEvent.OnFishBite param)
        {
        }

        protected virtual void OnFishFlee(FishingEvent.OnFishFlee param)
        {
        }

        protected virtual void OnFishCaught(FishingEvent.OnFishCaught param)
        {
        }

        protected virtual void OnPullOut(FishingEvent.OnPullOut param)
        {
        }
    }
}