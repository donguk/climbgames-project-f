using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
#if UNITY_EDITOR
using UnityEngine.InputSystem;
#endif

namespace ClimbGames.ProjectF
{
    // 낚시하는 캐릭터와 장비 (캐릭터, 로드, 릴, 채비)
    // 채비 물리(FishingRig)의 사건을 낚시 이벤트(FishingEvent)로 내보내고, 회수 이벤트를 받아 줄을 감음
    public class FishingActor : MonoBehaviour
    {
        private const float StartTipLength = 0.25f;     // 처음 놓을 때 팁 ~ 첫 장비 줄 길이 (m): Idle 진입에서 대기 자세가 다시 정함
        private const float PullOutLineLength = 1.6f;   // 회수할 때 감아 올리는 줄 길이 (m)
        private const float PullOutTime = 1f;           // 회수할 때 감는 시간 (초)

        [SerializeField] private FishingCharacter fishingCharacter;
        [SerializeField] private FishingRod fishingRod;
        [SerializeField] private FishingReel fishingReel;
        [SerializeField] private FishingRig fishingRig;

        private PlayerModel model;      // 표시용 데이터 (원격 플레이어도 같은 모델로 그림)
        private FishingSpot spot;
        private MessageBroker events;
        private readonly CompositeDisposable disposables = new CompositeDisposable();   // 낚시 포인트에 다시 들어올 때마다 Initialize 가 불리므로 이전 구독을 끊음
        private bool isSubscribedToRig;

        public FishingCharacter Character => fishingCharacter;
        public FishingRod Rod => fishingRod;
        public FishingReel Reel => fishingReel;
        public FishingRig Rig => fishingRig;

        public async UniTask Initialize(PlayerModel model, FishingSpot spot)
        {
            this.model = model;
            this.spot = spot;
            events = FishingEvent.GetBroker(model.ID);

            var eulerAngles = spot.SpawnPoint.rotation.eulerAngles;
            transform.SetPositionAndRotation(spot.SpawnPoint.position, Quaternion.AngleAxis(eulerAngles.y, Vector3.up));

            // 착용
            fishingRod.transform.SetParent(fishingCharacter.RodHandle, false);
            fishingRod.transform.localPosition = Vector3.zero;
            fishingReel.ApplyGear(model.Gear);

            // 노브가 줄 강도 이상이면 드랙이 줄을 지켜 주지 못함 (UI 경고)
            model.SetDragWarning(model.Gear.BreakKg);
            model.ResetDrag();
            await UniTask.NextFrame();

            // 채비 생성 (로드 팁은 채비 물리에서 스프링에 묶인 노드로 풂). 대기 자세는 Idle 진입에서 정함.
            if (fishingRig.Build(model.Gear, model.Rig, GetFarthestDistance(model.Rig) + StartTipLength) == false)
                Debug.LogError("[FishingActor] 채비를 만들지 못했습니다. (로드 본 정보·장비 데이터 확인)");
            model.SetLineLength(fishingRig.LineLength);

            // 드랙 노브: 장비 기본값으로 맞추고, 노브가 바뀌면(파이팅 중에도) 바로 릴에 반영
            disposables.Clear();
            model.DragKg.Subscribe(SetDrag).AddTo(disposables);

            // 회수: 줄을 감아 채비(와 물고기)를 들어 올림
            events.Receive<FishingEvent.OnPullOut>().Subscribe(OnPullOut).AddTo(disposables);

            SubscribeRig();
        }

        void OnDestroy()
        {
            disposables.Dispose();
            UnsubscribeRig();
        }

        void SubscribeRig()
        {
            if (isSubscribedToRig || fishingRig == null)
                return;

            isSubscribedToRig = true;
            fishingRig.RigLanded += OnRigLanded;
            fishingRig.RigGrounded += OnRigGrounded;
            fishingRig.RigLifted += OnRigLifted;
        }

        void UnsubscribeRig()
        {
            if (isSubscribedToRig == false || fishingRig == null)
                return;

            isSubscribedToRig = false;
            fishingRig.RigLanded -= OnRigLanded;
            fishingRig.RigGrounded -= OnRigGrounded;
            fishingRig.RigLifted -= OnRigLifted;
        }

        // 채비에서 가장 먼 장비의 바늘에서의 거리 (m)
        static float GetFarthestDistance(RigSetup setup)
        {
            float farthest = 0f;
            if (setup == null || setup.items == null)
                return farthest;

            for (int i = 0; i < setup.items.Count; i++)
            {
                if (setup.items[i] != null && float.IsFinite(setup.items[i].distance))
                    farthest = Mathf.Max(farthest, setup.items[i].distance);
            }
            return farthest;
        }

        void SetDrag(float kg)
        {
            fishingReel.SetDrag(kg);
            fishingRig.SetDrag(fishingReel.DragForce);
        }

        void OnRigLanded(RigContact contact)
        {
            events.Publish(new FishingEvent.OnRigLanded() { waterHeight = contact.WaterHeight, position = contact.Position });
        }

        void OnRigGrounded(RigContact contact)
        {
            events.Publish(new FishingEvent.OnRigGrounded() { position = contact.Position });
        }

        void OnRigLifted(RigContact contact)
        {
            events.Publish(new FishingEvent.OnBaitLifted());
        }

        // 물고기가 걸려 있으면 줄 끝에 그대로 둠: 물 밖으로 나오면 몸무게가 줄 장력·로드 휨으로 이어짐 (묶임은 Idle 진입에서 풂)
        void OnPullOut(FishingEvent.OnPullOut param)
        {
            fishingRig.ClearEndPull();
            fishingRig.ReelIn(PullOutLineLength, PullOutTime);
            if (param.hookedFish != null)
                param.hookedFish.BeginPullOut();
        }

#if UNITY_EDITOR
        private const float DebugReelSpeed = 0.25f;     // 테스트 키로 감고 푸는 속도 (m/s)
        private const float DebugSlideSpeed = 0.25f;    // 테스트 키로 찌를 옮기는 속도 (m/s)

        // 테스트 키: PageUp / PageDown 으로 줄을 감고 풂, Ctrl 과 함께면 찌 위치 (바늘에서의 거리)
        void FixedUpdate()
        {
            if (fishingRig == null || fishingRig.IsBuilt == false || Keyboard.current == null)
                return;

            float direction = (Keyboard.current.pageUpKey.isPressed ? 1f : 0f) - (Keyboard.current.pageDownKey.isPressed ? 1f : 0f);
            if (direction == 0f)
                return;

            if (Keyboard.current.ctrlKey.isPressed)
            {
                float distance = fishingRig.GetItemDistance(RigItemKind.Bobber);
                if (distance >= 0f)
                    fishingRig.SetItemDistance(RigItemKind.Bobber, distance + direction * DebugSlideSpeed * Time.fixedDeltaTime);
                return;
            }

            // 대기 자세(손이 잡거나 오버헤드)에서는 자세가 줄 길이를 정하므로 바꾸지 않음
            if (fishingRig.IsHeld || fishingRig.IsOverhead || fishingRig.IsReelingIn)
                return;

            RigSpan tipSpan = fishingRig.Simulation.Spans[0];
            tipSpan.SetRestLength(tipSpan.RestLength - direction * DebugReelSpeed * Time.fixedDeltaTime);
        }

        void OnDrawGizmos()
        {
            if (spot != null)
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
