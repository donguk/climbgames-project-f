using System;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public class FishingActor : MonoBehaviour
    {
        [SerializeField] private FishingCharacter fishingCharacter;
        [SerializeField] private FishingRod fishingRod;
        [SerializeField] private FishingReel fishingReel;
        [SerializeField] private FishingLine fishingLine;
        [SerializeField] private FishingBobber fishingBobber;
        [SerializeField] private FishingHook fishingHook;
        [SerializeField] private FishingSinker fishingSinker;

        private PlayerModel model;      // 표시용 데이터 (원격 플레이어도 같은 모델로 그림)
        private FishingSpot spot;
        private IDisposable dragSubscription;   // 낚시 포인트에 다시 들어올 때마다 Initialize 가 불리므로 이전 구독을 끊음

        public FishingCharacter Character => fishingCharacter;
        public FishingRod Rod => fishingRod;
        public FishingReel Reel => fishingReel;
        public FishingLine Line => fishingLine;
        public FishingHook Hook => fishingHook;
        public FishingBobber Bobber => fishingBobber;

        public async UniTask Initialize(PlayerModel model, FishingSpot spot)
        {
            this.model = model;
            this.spot = spot;

            // init id
            fishingLine.Initialize(model.ID);
            fishingBobber.Initialize(model.ID);
            fishingHook.Initialize(model.ID);
            if (fishingSinker != null)
                fishingSinker.Initialize(model.ID);

            var eulerAngles = spot.SpawnPoint.rotation.eulerAngles;
            transform.SetPositionAndRotation(spot.SpawnPoint.position, Quaternion.AngleAxis(eulerAngles.y, Vector3.up));

            // 착용
            fishingRod.transform.SetParent(fishingCharacter.RodHandle, false);
            fishingRod.transform.localPosition = Vector3.zero;
            fishingRod.ApplyGear(model.Gear);
            fishingLine.ApplyGear(model.Gear);
            fishingReel.ApplyGear(model.Gear);

            // 드랙 노브: 장비 기본값으로 맞추고, 노브가 바뀌면(파이팅 중에도) 바로 릴에 반영
            // 노브가 줄 강도 이상이면 드랙이 줄을 지켜 주지 못함 (UI 경고)
            model.SetDragWarning(fishingLine.BreakForce / FishingPhysics.KgToNewton);
            model.ResetDrag();
            dragSubscription?.Dispose();
            dragSubscription = model.DragKg.Subscribe(fishingReel.SetDrag);
            await UniTask.NextFrame();

            // 라인 생성 (로드 팁은 줄 물리에서 스프링에 묶인 질점으로 풂)
            fishingLine.SetRodTip(fishingRod.Bender != null ? fishingRod.Bender : null);
            fishingLine.Initialize(fishingRod.PoleTip, fishingHook.transform, 1f);
            model.SetLineLength(fishingLine.TotalLength);

            // 채비 설정
            fishingBobber.AttachToLine(fishingLine.BobberPoint);
            fishingHook.AttachToLine(fishingLine.EndPoint);
            if (fishingSinker != null)
                fishingSinker.AttachToLine(fishingLine.SinkerPoint);
        }

        void OnDestroy()
        {
            dragSubscription?.Dispose();
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (model != null && spot != null && model.FishingState.CurrentValue == FishingState.Idle)
            {
                var segmentInfo = spot.GetCastingArea(fishingCharacter.transform);
                if (segmentInfo.IsValid)
                {
                    UnityEditor.Handles.color = Color.red;
                    UnityEditor.Handles.DrawLine(segmentInfo.startPos, segmentInfo.endPos);
                }
            }
        }
#endif
    }
}
