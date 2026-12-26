# 채비 시스템 구조 (Rig Architecture)

채비 물리 코어, 그것을 씬에 잇는 `FishingRig`, 화면(View)이 서로 어떻게 참조하고 언제 업데이트되는지 그림으로 정리한 문서다.
물리 계산 · 측정 · 한계는 [rig-physics.md](rig-physics.md) 에 있다.

## 1. 범위와 읽는 법

- 대상 폴더
  - 코어: `Scripts/Fishing/Rig/` (순수 C#, 어셈블리 `ClimbGames.ProjectF.Rig`, Unity 컴포넌트를 모름)
  - 연결 · 화면: `Scripts/Fishing/Component/` (장비 컴포넌트는 `Equipment/`)
  - 바깥에서 쓰는 쪽: `Scripts/Fishing/Actor/`, `Scripts/Fishing/Fish/HookedFish.cs`, `Scripts/Player/FishingPlayer.cs`, `Scripts/Model/FishingGearSpec.cs`
- 그림 기호 (Mermaid `classDiagram`)
  - `A *-- B`: A 가 B 를 만들고 가짐 (B 의 수명이 A 에 묶임)
  - `A --> B`: A 가 B 를 참조하거나 부름 (가지지는 않음)
  - `A ..|> B`: A 가 인터페이스 B 를 구현
  - `A ..> B`: A 가 B 를 그 자리에서만 씀 (정적 함수, 매개변수)
- 클래스마다 관계를 만드는 필드 · 주요 메서드만 적었다. 모든 멤버를 적지 않는다.

## 2. 클래스 관계

### 2.1 코어 내부 (`Rig/`)

```mermaid
classDiagram
    direction TB

    class RigTackle {
        Attachments · Hook : RigAttachment
        Stoppers : RigAttachment (줄 표시)
        Line · Leader · Reel : 장비 데이터
        Simulation
        SetRod() SetLine() SetReel()
        Build() Attach() Detach()
        SetData() SetDistance() Slide()
        FindStopperAbove() SyncSliding()
        SetLoad() ClearLoad()
    }
    class RigAttachment {
        Kind · Distance
        Node · HingedBody : 찌는 둘 다 가짐
        Mark : 찌멈춤의 줄 표시
        IsSliding · IsMark
    }
    class RigGearData {
        <<abstract>>
        RodData · ReelData · LineData
        RigItemData · BobberData (BobberMountData)
    }
    class RigSimulation {
        Nodes : List~RigNode~
        Spans : List~RigSpan~
        Bodies · Segments : 실제로 푸는 노드 · 구간 (줄 점 포함)
        HingedBodies : List~RigHingedBody~
        Forces : List~IRigForce~
        Environment : IFishingEnvironment
        Reel : ReelModel
        Rod : RodModel
        LinePoints : LinePointSettings
        Marks : List~RigLineMark~
        AddNode() AddSpan() AddForce()
        AttachRod() AttachReel() AttachHingedBody()
        GetHingedBody(node) IsInWater(node)
        InsertNode() RemoveNode() Teleport()
        AddMark() RemoveMark()
        Step(dt)
        Clone()
    }
    class RigNode {
        position · velocity · mass
        Shape : RigShape
        Material : RigMaterial
        GroundPoint · GroundNormal
        IsSliding · SlideFriction · SlidLength
        AddForce() AddDrag() SetSliding()
    }
    class RigShape {
        <<struct>>
        축 위 막대: Length · BodyStart · BodyLength
        Diameter · Volume · DragScale
        Point() Sphere() Stick()
    }
    class RigMaterial {
        <<struct>>
        GroundFriction · SurfaceDamping
    }
    class RigHingedBody {
        Node : 연결구 노드 (찌의 줄에 다는 부분)
        Mass · CenterOfMass · BendStiffness
        Shape : RigShape (Stick)
        Material : RigMaterial
        position · velocity (무게중심)
        direction · angularVelocity
        GroundSupport · IsHeadOnGround · IsHeadHeld
    }
    class RigHingedSolver {
        <<static>>
        Sample() Integrate()
        BeginLineSolve() EndLineSolve() 줄 풀이에 몸체 무게
        Solve() 이음 · 머리 접촉
        UpdateVelocity()
    }
    class RigSpan {
        Upper · Lower : RigNode
        RestLength · Tension
        Points : 줄 점 노드
        isSlid : 이번 서브스텝에 줄이 노드를 지나감 (길이 방향 감쇠 끔)
    }
    class SpanSolver {
        Solve(segments, dt)
    }
    class RodModel {
        Tip : RigNode
        SetPose(grip, axis, anchor)
        Configure(RodSettings)
    }
    class ReelModel {
        Span : 팁 쪽 RigSpan
        Mode · DragForce · RetrieveSpeed
    }
    class IRigForce {
        <<interface>>
        Apply(simulation, dt)
    }
    class IFishingEnvironment {
        <<interface>>
        Sample(position) EnvironmentSample
    }
    class RigSnapshot {
        Positions · Tensions · TensionPeaks
        RestLengths · PointPositions
        HingedDirections
        Capture(simulation)
    }
    class RigContactTracker {
        Contacts : 착수 · 착지 · 물에서 나옴
        Update(simulation)
    }
    class RigSlider {
        <<static>>
        Solve(simulation, spans, marks, deltaTime) 캡스턴 마찰로 줄 길이 옮김, 옮겨진 표시가 노드를 밂
    }
    class RigLineMark {
        Distance : 바늘에서의 줄 길이
    }
    class CastPlanner {
        <<static>>
        TryPlan(prepared, target, angle) Launch() Prepare()
    }

    RigTackle *-- RigSimulation : Build 에서 만듦
    RigTackle *-- RigAttachment : 줄 위 장비 · 바늘 · 찌
    RigTackle *-- RigGearData : 복사본
    RigAttachment --> RigNode : 장비의 노드
    RigAttachment --> RigHingedBody : 찌
    RigAttachment --> RigLineMark : 찌멈춤
    RigSimulation *-- RigLineMark : 찌멈춤 (노드 아님)
    RigSimulation ..> RigSlider : 서브스텝마다 릴 풀기 뒤
    RigSlider ..> RigNode : 미끄러지는 노드 양쪽 ShiftLength
    RigSlider ..> RigLineMark : 위 멈춤
    RigSimulation *-- RigNode
    RigSimulation *-- RigSpan
    RigSimulation *-- RigHingedBody : 찌 (로드 · 릴처럼 시뮬레이션이 가짐)
    RigSimulation *-- SpanSolver
    RigSimulation *-- RodModel
    RigSimulation *-- ReelModel
    RigSimulation *-- LinePointSettings
    RigSimulation --> IRigForce : Forces
    RigSimulation --> IFishingEnvironment : 스텝마다 노드당 1번 조회
    RigNode *-- RigShape
    RigNode *-- RigMaterial
    RigHingedBody --> RigNode : 꼬리가 붙은 연결구
    RigHingedBody *-- RigShape
    RigHingedBody *-- RigMaterial
    RigSpan --> RigNode : Upper · Lower
    RodModel --> RigNode : Tip
    ReelModel --> RigSpan : 팁 쪽 구간
    RigSnapshot ..> RigSimulation : Capture
    RigContactTracker ..> RigSimulation : Update
    CastPlanner ..> RigSimulation : 포물선 공식 (위치만 읽음)
    Forces ..> CastPlanner : CastGuideForce 가 먼저 닿을 장비의 자리를 물음

    class Forces["Forces/ 힘 모듈"] {
        GravityForce · BuoyancyForce
        BodyDragForce · LineLoadForce
        HingedBodyForce · EndPullForce
        FishThrustForce · CastGuideForce
    }
    Forces ..|> IRigForce
    FlatEnvironment ..|> IFishingEnvironment
    Forces --> RigHingedBody : HingedBodyForce 가 힘 · 토크를 쌓음
    RigSimulation ..> RigHingedSolver : 서브스텝 · 반복마다
    RigHingedSolver ..> RigHingedBody : 강체 풀이
```

- `RigTackle` 이 코어의 바깥 면이다. 장비 데이터를 받아 시뮬레이션을 만들고 노드를 넣고 뺀다. `RigSimulation` 은 장비를 모른다. 규칙은 [rig-physics.md 3.13](rig-physics.md#313-달린-장비-한-벌-rigtackle).
- 코어는 위쪽으로만 참조한다. `RigNode` · `RigSpan` 은 `RigSimulation` 을 모르고, 힘 모듈은 `Apply` 매개변수로 받은 시뮬레이션만 본다.
- **노드는 질점, 경첩 몸체는 강체다.** `RigNode` 는 위치 · 속도 · 질량을 가진 질점이고, `RigHingedBody`(찌)는 무게중심 위치 · 속도와 축 방향 · 각속도를 가진 막대다. 꼬리는 연결구 노드에 이음 제약으로 붙는다. 노드는 몸체를 모르고, 몸체가 노드를 참조한다. 노드의 몸체는 `GetHingedBody(node)` 로 찾고, 노드나 그 몸체가 물에 닿았는지는 `IsInWater(node)` 로 본다.
- **모양과 재질은 노드 · 몸체가 함께 쓴다.** `RigShape` 는 기준점에서 축을 따라 놓인 막대(부력은 몸통 구간, 찌는 그 구간을 타원체로 봄)다. 노드는 축이 늘 위(`Point` · `Sphere`), 찌는 꼬리 → 머리(`Stick`)다. `RigMaterial` 은 지면 마찰 · 수면 감쇠다.
- 힘 모듈은 `RigTackle.Build` 가 넣는다. 순서: `GravityForce` → `BuoyancyForce` → `BodyDragForce` → `LineLoadForce` → `HingedBodyForce` → `EndPullForce` → `FishThrustForce` → `CastGuideForce`.
- 미끄러짐(구멍찌 · 수중찌)은 정적 클래스 `RigSlider` 다. 노드는 `IsSliding` · 마찰 계수만 가지고, `RigSlider` 가 서브스텝마다 줄 풀이 · 릴 풀기 뒤에 양쪽 구간 줄 길이를 `ShiftLength` 로 옮긴다. 같은 쪽으로 움직인 이웃 노드는 묶어서 한 번 더 옮긴다. 찌와 수중찌가 사이 줄을 같이 쓰므로 노드 전체를 서브스텝마다 3번 맞춘다. 위 멈춤은 줄 표시 `RigLineMark`(찌멈춤)이고 노드가 아니다. 노드는 자기 위 멈춤을 `stopMark` 로 기억해, 표시가 바늘 쪽으로 옮겨지면 함께 밀린다. 규칙은 [rig-physics.md 3.14 · 3.15](rig-physics.md#314-미끄러지는-장비-rigslider).
- 경첩 몸체 풀이는 정적 클래스 `RigHingedSolver` 에 모았다. `RigSimulation` 이 스텝 시작(머리 자리 환경 조회), 예측(`Integrate`), 반복마다(`BeginLineSolve` · `EndLineSolve`: 줄 풀이 앞뒤로 몸체 무게를 연결구에 얹고 되돌림, `Solve`: 꼬리 ↔ 연결구 이음, 머리 ↔ 땅 접촉 · 정지 마찰), 반복 뒤(`UpdateVelocity`: 속도 · 미끄럼 마찰)에 `HingedBodies` 를 돌며 부른다(3.2). 힘 모듈 `HingedBodyForce` 는 힘 · 토크만 쌓는다.

### 2.2 코어와 Unity 쪽

```mermaid
classDiagram
    direction TB

    class FishingRig {
        <<MonoBehaviour · 실행 순서 100>>
        Simulation · Snapshot · RenderPositions
        EndPosition · EndTension · LineLength
        Attach() Detach() Rebuild() Clear()
        Cast() HoldByHand() ReelIn()
        SetDrag() SetReeling() SetEndPull() SetFish()
        event EquipmentChanged
        event RigLanded · RigGrounded · RigLifted
    }
    class FishingEquipment {
        <<MonoBehaviour · 모든 장비>>
        GearData : 인스펙터 값
        Rig · IsAttached
        SetData()
    }
    class FishingSlotEquipment {
        <<교체하는 장비>>
        FishingRod · FishingReel
    }
    class FishingLineItem {
        <<줄에 다는 장비>>
        FishingItem · FishingStopper
        FishingBobber (Inline · Snap · Tube)
        Attachment : RigAttachment
        Distance
    }
    class FishingEquipmentFactory {
        <<static>>
        Create() AttachAll() RemoveAll()
    }
    class FishingRodBender {
        <<화면>>
        GetRodPose() FollowTip()
    }
    class RigNodeView {
        <<노드를 따라가는 장비>>
        Follow() Snap()
    }
    class RigModelShape {
        <<찌 모델의 모양>>
        꼬리 + 축 위 거리: 길이 · 몸통 · 무게중심, 지름
        GetShape() IsValid
    }
    class FishingLineView {
        <<자기 구간을 그리는 줄>>
        FishingLine (원줄 · 목줄)
        Build(구간 범위) Apply() ApplyGuides()
    }
    class HookedFish {
        <<실행 순서 200>>
    }
    class FishingStates {
        Idle · Casting · Waiting · Fighting ...
    }

    FishingPlayer *-- FishingActor
    FishingPlayer *-- FishingStates : FSM
    FishingActor --> FishingRig : Rebuild · SetDrag · 이벤트 구독
    FishingActor ..> FishingEquipmentFactory : 처음 한 번 AttachAll
    FishingStates --> FishingRig : Cast · 릴 · Snapshot
    HookedFish --> FishingRig : SetFish · FishThrust · EndPosition
    FishingEquipmentFactory ..> FishingGear : 스펙의 프리팹 · 데이터
    FishingEquipmentFactory ..> FishingEquipment : 만들어서 닮

    FishingRig --> FishingEquipment : 달린 장비
    FishingRig *-- RigTackle
    RigTackle *-- RigSimulation
    FishingRig *-- RigSnapshot : 지난 것 · 이번 것
    FishingRig *-- RigContactTracker
    FishingRig *-- RaycastFishingEnvironment
    FishingRig --> EndPullForce : 입질 당김
    FishingRig --> FishThrustForce : 물고기 추진
    FishingRig --> CastGuideForce : 던진 채비를 목표로 (비행 중에만)
    RaycastFishingEnvironment ..|> IFishingEnvironment
    RigSimulation --> IFishingEnvironment

    FishingRig --> FishingRodBender : 로드 자세 읽기 · 휨
    FishingEquipment <|-- FishingSlotEquipment
    FishingEquipment <|-- RigNodeView
    RigNodeView <|-- FishingLineItem
    FishingSlotEquipment <|-- FishingLineView
    FishingRig --> FishingLineItem : 보간 위치
    FishingLineItem --> RigAttachment : 달린 상태
    FishingLineItem ..> RigModelShape : 찌의 모양 · 무게중심, 꼬리 · 축
    FishingRig --> FishingLineView : 원줄 · 목줄 구간 범위, 보간 위치
    FishingSlotEquipment --> FishingRodBender : 로드
    FishingLineView ..> RaycastFishingEnvironment : 화면 줄 지면
```

- 연결 방향
  - **코어 → Unity 참조는 없다.** Unity 쪽 값은 `FishingRig` 이 코어에 넣고(로드 자세, 릴 명령, 환경), 결과는 `RigSnapshot` 과 `FishingRig` 의 프로퍼티로 꺼낸다.
  - **화면 → 물리 참조도 없다.** `RigNodeView` · `FishingLineView`(`FishingLine`) · `FishingRodBender.FollowTip` 은 `FishingRig` 이 넘긴 보간 위치만 받는다. 예외는 로드 자세다. 물리가 `FishingRodBender.GetRodPose` 로 로드 뼈 위치를 읽는다.
  - **화면 줄 끝은 장비 고리다.** `FishingRig` 이 장비 모델을 놓은 뒤 `RigNodeView.UpperTie` · `LowerTie`(도래 · 수중찌 위 · 아래 고리)와 구멍찌 위 구멍 `FishingInlineBobber.LineHole` 의 위치를 구간 끝으로 원줄 · 목줄(`FishingLine`, `FishingLineView` 상속)의 `Apply` 에 넘기고, 고리가 둘인 장비의 노드를 `Build` 에 넘겨 그 자리에서 화면 줄을 가닥으로 나눈다. 화면끼리의 참조이고 물리는 모른다.
- `FishingRig` 은 `FishingRig.cs`(만들기 · 스텝 · 보간 · 화면 배포), `FishingRig.Equipment.cs`(장비 달기 · 떼기, 인스펙터 수정 반영), `FishingRig.Handling.cs`(손으로 잡기, 장비 위치, 던지기, 착수 사건, 물고기 붙이기)로 나뉜 한 클래스다.
- **장비의 주인은 `RigTackle` 하나다.** 줄에 다는 장비 컴포넌트(`FishingLineItem`)는 자기가 달린 상태(`RigAttachment`)만 알고, `FishingRig` 은 둘을 짝짓는다.
- `FishingReel` 은 최대 드랙 · 최대 감기 속도 값만 가진다. 지금 드랙의 주인은 `PlayerModel` 노브이고, 실제 줄 풀림은 `ReelModel` 이 한다. 릴 모델은 `LateUpdate` 에서 같은 채비에 달린 로드의 `FishingRod.ReelSeat` 위치 · 회전으로 옮긴다(부모를 바꾸지 않아 로드 · 릴 어느 쪽이 먼저 없어져도 모델이 같이 사라지지 않음, 로드가 없으면 숨김).
- 찌 프리팹은 줄에 다는 부분(`Mount`: 찌고무 · 찌홀더)과 찌 몸체(`Body`)를 함께 가진다. 공통 부분은 `FishingBobber`(abstract)이고, 줄에 다는 방식마다 상속한 컴포넌트가 자기 링크를 가지고 둘을 놓는다: `FishingInlineBobber`(줄이 몸통을 지남, `Mount` 없음), `FishingSnapBobber`(스냅에 검), `FishingTubeBobber`(고무관에 꽂음). 찌홀더는 관이 줄을 따라가고 다리는 찌 쪽으로 돌고 스냅(`snap`)은 물리 찌 축과 나란히 놓이고, 몸체는 그 끝(`joint`)에 놓인다. 고무 막대찌의 휘는 튜브는 `FishingTubeBobber.Follow` 가 `BobberTail` 에 줄 방향과 찌 축을 넘겨 그린다. 둘 다 화면만이고 물리는 모른다.
- 찌는 노드가 아니다. 연결구 노드에 경첩으로 붙은 `RigHingedBody` 이고, 찌 컴포넌트의 `Follow` 가 연결구 위치 + 몸체 축으로 그린다. 구멍찌는 줄이 몸통을 지난다(`BobberMountData.IsLinePassing`). 위 구간의 아래 끝이 노드 대신 찌의 위 구멍(`RigNode.UpperLinePoint`)이라, 줄이 찌를 직접 당겨 세운다(`RigHingedSolver` 가 위 구멍 값을 정하고 `SpanSolver` 가 씀).
- 찌멈춤(`FishingStopper`)도 노드가 아니다. 코어의 줄 표시 `RigLineMark` 이고, `FishingRig.ApplyStoppers` 가 줄을 그린 뒤 그 거리의 자리를 그린 줄에서 찾아 놓는다(풀린 줄보다 멀면 숨김).
- 찌 모양은 찌 모델에 붙은 `RigModelShape` 가 정한다(편집은 `Scripts/Editor/RigModelShapeEditor`: 슬라이더 · 씬 핸들 · 모델에 맞추기). 찌를 달 때 `FishingBobber` 가 모델 값을 미터로 읽어 장비 데이터의 길이 · 몸통 · 지름 · 무게중심을 덮는다(질량 · 부력은 데이터). 화면도 같은 꼬리 · 축으로 모델을 놓는다. 값이 범위 밖이면(`IsValid` 거짓) 물리만 장비 데이터 모양을 쓴다. 물리 코어는 이 컴포넌트를 모르고 `RigShape` 값만 받는다.

### 2.3 채비 씬

`03_Tackle` 씬에서 장비를 고르고 줄에 단다. 고치는 것은 데이터(`FishingGear` + `RigSetup`)이고, 물리는 시뮬레이션을 볼 때만 만든다.

```mermaid
classDiagram
    direction LR

    class TackleScene {
        <<MonoScene>>
        완료: PlayerModel.SetTackle
        취소: 저장하지 않음
    }
    class TackleBench {
        <<작업대: 상태와 명령>>
        Gear · Setup · 선택 · 되돌리기
        BeginDrag() Drag() EndDrag()
        ShiftSelected() ToggleSimulation()
    }
    class TackleRigView {
        <<설치 화면: 물리 없음>>
        Show(RigSetup) Pick()
    }
    class TackleLayout {
        <<순수 계산 · 코어 어셈블리>>
        실제 거리 ↔ 화면 자리
    }
    class TackleCamera {
        <<이동 · 회전 · 확대>>
    }
    class UIPanelTackle {
        <<화면 UI>>
        카테고리 · 장비 목록 · 이름표 · 눈금(UITackleScale)
    }

    UIPanelWorld ..> TackleScene : 월드 지도의 채비 버튼
    TackleScene --> TackleBench
    TackleScene ..> UIPanelTackle : 띄우고 없앰
    UIPanelTackle --> TackleBench : 명령, 상태 읽기
    TackleBench --> RigSetup : 규칙은 RigSetup.Edit
    TackleBench --> TackleRigView
    TackleBench --> TackleCamera
    TackleRigView --> TackleLayout
    TackleRigView --> FishingRig : 로드 · 릴, 시뮬레이션
    TackleBench ..> FishingEquipmentFactory : 시뮬레이션에서 AttachAll
```

- **설치 화면의 줄은 늘 0.5m 다.** 위에서 4cm 아래가 4m(`RigSetup.MaxItemDistance`), 맨 아래가 바늘이고, 자리는 거리에 비례한다(2m 가 가운데 근처). 줄 오른쪽 눈금(`UITackleScale`, 10cm · 50cm · 1m)이 같은 자리를 쓴다. 자리는 실제 거리만으로 정하므로 다른 장비를 달고 떼도 바뀌지 않는다. 줄은 로드의 끝 가이드 링(`FishingRod.LineTip`)에서 내려온다.
- **눈금에 맞는 점은 모델의 가운데다.** 채비의 m 와 같은 기준이라(줄에 직접 달리는 모델의 가운데, 바늘만 줄이 묶이는 점. `rig-physics.md` 4.1절) 채비 씬 · 시뮬레이션 · 게임이 맞는다. 모델은 실제 크기인데 줄은 4m 를 0.46m 로 줄여 그리므로, 모델의 양 끝은 눈금보다 약 9배 길게 보인다(알찌 4cm 가 0.35m).
- **옮기는 장비가 다른 장비를 피한다.** `TackleLayout` 은 먼저 놓은 장비부터(`RigItem.placedOrder`, 장비마다 다른 번호, 저장하지 않음) 하나씩 끼워 넣는다. 모델 사이 간격은 최소 5mm(눈금으로 약 0.04m)라 모델이 거의 닿을 때만 비켜 그린다. 나중에 놓은 장비는 위아래 장비에 닿으면 그 앞에서 멈춰 그려지고, 숫자만 바뀌다가 거리가 다른 장비를 지나면 반대쪽으로 넘어간다. 다른 장비는 그대로다.
  - 두 장비 사이에 들어갈 틈이 없을 때만 위쪽 장비가 모자란 만큼 비켜난다. 비켜나는 양은 순서와 모델 크기로만 정해져, 그 사이에서 거리를 바꿔도 더 움직이지 않는다.
  - 비켜 그려진 장비는 이웃을 잡아도 튀지 않는다. 지난번에 그린 자리(`TackleRigView.lastPositions`)에서 시작해, 막던 이웃이 멀어지는 만큼만 제자리까지 따라간다. 이웃이 돌아와도 다시 밀려나지 않고, 이웃이 넘어가거나 떼어지면 바로 제자리로 간다.
  - 기억한 자리는 끌기를 취소하면 끌기 전으로 되돌리고, 되돌리기 · 시뮬레이션 전환 때는 지워 새로 놓는다.
  - 처음 채비의 순서는 봉돌 · 찌멈춤이 나중이다(`RigSetup.ResetPlacedOrder`). 가까이 몰리면 그린 자리가 눈금과 어긋나므로 정확한 값은 이름표다. 끌 때는 그린 자리가 아니라 실제 거리에서 시작한다.
- **이름표도 모델처럼 다룬다.** 누르기 · 끌기를 `UITackleViewArea` 하나가 받고, `UIPanelTackle.PickItem` 이 이름표를 먼저, 모델을 다음에 찾는다. 이름표를 잡으면 이름표와 줄 사이에서는 떼기로 보지 않는다(`TackleBench.dragSide`). 릴 이름표와 시뮬레이션 중의 이름표는 보기만 한다.
- **찌멈춤만 4m 를 넘는다**(10m, `MaxStopperDistance`). 4m 위에서는 자리가 맨 위에 멈추고 숫자만 바뀐다.
- **고른 장비만 움직인다.** 다른 장비의 거리는 바뀌지 않고, 가까우면(2cm, 미끄러지는 장비는 5cm) 다음 빈자리로 넘어간다(`RigSetup.TryFindFree`). −/+ 는 누른 쪽, 끌기는 가까운 쪽이다. 바늘에서는 5cm 부터.
- **미끄러지는 찌 · 수중찌도 놓은 거리 그대로 저장한다.** 채비 씬 시뮬레이션은 그 자리에서 시작해 아래 장비까지 내려가는 것을 보여 주고, 게임(`FishingActor`)은 다 내려간 복사본(`RigSetup.CreateSettled`)으로 시작한다.
- **시뮬레이션**은 게임과 같은 순서로 채비를 만든다(`AttachAll` → `Rebuild`). 줄 길이는 찌멈춤을 빼고 정하고, 멀리서 보므로 줄 흐리게 하기를 끈다(`FishingLineView.SetFading`).
- **저장:** 완료를 누르면 `PlayerModel.SetTackle` 이 장비와 채비 복사본을 넣는다. 월드로 돌아가면 `FishingActor` 가 새로 만들어지며 그 채비를 단다.
- **UI 는 씬이 바뀌어도 남는 `UIManager` 아래에 있다.** 그래서 `UIPanelTackle` 은 `TackleScene.Deactivate`, `UIPanelWorld` 는 `WorldManager.OnDestroy`, 조이스틱은 `PlayerController.OnDestroy` 가 없앤다.

## 3. 한 프레임의 흐름

### 3.1 Unity 이벤트 순서

```mermaid
sequenceDiagram
    autonumber
    participant In as FishingInputHandler
    participant U as FSMUpdater (프레임워크)
    participant A as FishingActor
    participant R as FishingRig (100)
    participant S as RigSimulation
    participant F as HookedFish (200)
    participant V as 화면 (RodBender · NodeView · FishingLine)

    rect rgba(127,127,127,0.12)
    note over In,V: Update (프레임마다)
    In->>In: 입력 읽기 (릴 · 회전 · 이동)
    U->>U: FSM Update: 캐릭터 회전 · 이동 (OnUpdate)
    end

    rect rgba(80,140,255,0.12)
    note over In,V: FixedUpdate (0.02초마다, 프레임당 0 ~ 여러 번)
    U->>R: FSM FixedUpdate (실행 순서 0): 상태가 릴 명령 · 던지기 · 끝 당김을 넣음, 지난 스텝 장력 · 줄 길이를 읽음
    A->>R: (실행 순서 0, 에디터 테스트 키만) 줄 길이 · 찌 위치
    R->>S: ApplyChanges: 인스펙터에서 고친 장비 값
    R->>R: GetStepPose: 기록한 로드 자세에서 스텝 시각의 값 추정
    R->>S: Rod.SetPose (팁이 고정이면 SetKinematicTarget)
    R->>R: UpdateHandling: 손 노드 · 장비 미끄러짐 · 대기 줄 길이 · 착수 뒤 처리
    R->>S: Step(0.02)
    R->>R: 스냅샷 교대 후 Capture, 팁 로드 기준 위치 기록
    R->>R: 감은 길이 · 드랙으로 풀린 길이를 더해 둠 (릴 회전 화면용)
    R->>R: UpdateContacts: RigContactTracker → RigLanded · RigGrounded · RigLifted
    R-->>A: 이벤트 → FishingEvent 발행
    F->>R: 방금 스텝의 노드 상태로 질량 · 추진 값 갱신 (SetFish, FishThrust)
    end

    rect rgba(80,200,120,0.12)
    note over In,V: LateUpdate (프레임마다, 애니메이션 뒤)
    R->>R: RecordPose: 로드 자세 · 손 위치를 시각과 함께 기록
    R->>R: Interpolate: 두 스냅샷 사이 보간 (팁은 지금 로드 자세에 붙임)
    R->>V: FishingRodBender.FollowTip(팁)
    R->>V: FishingLineItem.Follow (찌는 축 방향)
    R->>V: FishingReel.FollowSeat · Spin (릴시트 자세, 모은 길이만큼 로터 · 손잡이 · 스풀 회전)
    R->>V: 원줄 · 목줄 FishingLine.Apply (노드 · 줄 점 · 줄 길이, 자기 구간만)
    R->>V: 원줄 FishingLine.ApplyGuides (릴 롤러 → 가이드 → 끝 가이드 링)
    R->>V: ApplyStoppers: 찌멈춤을 그린 줄 위 표시 자리에 (풀린 줄보다 멀면 숨김)
    F->>F: EndPosition 을 따라 물고기 모델 배치
    end
```

- FSM 은 프레임워크 `FSMUpdater`(실행 순서 0)가 돌린다. `FishingPlayer` 가 `FishingStateMachine` → `FishLifeStateMachine` → 패턴 FSM 을 부모 · 자식으로 이어, 이 순서로 업데이트된다.
- 그래서 고정 스텝 안의 순서는 **FSM · `FishingActor`(둘 다 0, 둘 사이 순서는 정해지지 않음) → `FishingRig`(100) → `HookedFish`(200)** 이다.
  - FSM 이 읽는 장력 · 줄 길이는 지난 스텝 값이다.
  - `HookedFish` 는 방금 끝난 스텝을 읽는다.
- 화면은 고정 스텝과 프레임이 어긋나므로 늘 **두 스냅샷 사이를 보간한 위치**를 쓴다(최대 한 스텝 늦음). 기즈모는 보간하지 않은 마지막 스텝 위치다.

### 3.2 `RigSimulation.Step` 안

```mermaid
flowchart TD
    A[줄 점 넣기 · 빼기 UpdateLinePoints] --> B[푸는 노드 · 구간 목록 RebuildBodies]
    B --> C[고정 노드 이번 스텝 이동]
    C --> D[환경 조회 SampleEnvironment<br/>노드당 1번: 수면 · 지면 점과 법선 · 바람 · 물살<br/>경첩 몸체는 머리 자리에서 1번]
    D --> E[구간 · 릴 · 로드 BeginStep]
    E --> S{{서브스텝 × 8}}
    S --> F[힘 모듈 Apply → 로드 스프링<br/>HingedBodyForce: 찌 힘 · 토크]
    F --> G[풀이 역질량 · 위치 예측 Integrate<br/>찌 예측 RigHingedSolver.Integrate]
    G --> H[릴 감기 Wind]
    H --> I{{반복 × 2}}
    I --> I1[찌 무게를 연결구에 얹음 RigHingedSolver.BeginLineSolve]
    I1 --> J[구간 길이 SpanSolver]
    J --> J1[얹은 무게를 되돌리고 찌를 따라 옮김 RigHingedSolver.EndLineSolve]
    J1 --> K[지면 접촉 SolveContacts]
    K --> L[찌 이음 · 머리 접촉 RigHingedSolver.Solve]
    L --> I
    I --> M[릴 풀기 Release]
    M --> M1[미끄러짐 RigSlider.Solve<br/>미끄러지는 노드 양쪽 줄 길이를 캡스턴 한도로 옮김<br/>노드 전체를 3번 맞춤<br/>지나간 조각은 isSlid 로 다음 풀이 감쇠를 끔]
    M1 --> N[속도 UpdateVelocities]
    N --> O[찌 속도 · 각속도 상한, 머리 미끄럼 마찰<br/>망가지면 되돌림 → InvalidCount<br/>RigHingedSolver.UpdateVelocity]
    O --> P[구간 장력 쌓기]
    P --> S
    S --> Q[구간 장력 평균 · 최대, 로드 EndStep]
```

자세한 계산은 [rig-physics.md 3.2](rig-physics.md#32-한-스텝) 이후에 있다.

## 4. 값은 누가 쓰고 누가 읽나

| 값 | 쓰는 곳 | 읽는 곳 | 읽는 시점 |
|---|---|---|---|
| 노드 위치 · 속도 | `RigSimulation.Step` (손 · 팁 고정 노드는 `SetKinematicTarget`) | `RigSnapshot.Capture`, `RigContactTracker`, `HookedFish` (노드 직접) | FixedUpdate, 스텝 직후 |
| 화면 노드 · 줄 점 위치 | `FishingRig.Interpolate` (두 스냅샷 보간 + 팁 · 손 · 그립 이동 보정) | `RigNodeView`, `FishingLine`(`FishingLineView`), `FishingRodBender.FollowTip`, `HookedFish` (`EndPosition`) | LateUpdate |
| 구간 장력 (평균 · 최대) | `RigSimulation.Step` | `RigSnapshot.TensionPeaks` → `FightingState` (팁 쪽, `LineTensionModel.Tick`), `FishingRig.EndTension` → `HookedFish.LineTension` | FixedUpdate (지난 스텝) |
| 구간 줄 길이 | `ReelModel` (감기 · 풀기), `FishingRig.Handling` (대기 · 회수 길이 맞춤, 장비 미끄러짐) | 스냅샷 → 화면 줄, `FishingRig.LineLength` → `PlayerModel.SetLineLength` (FSM) | FixedUpdate · LateUpdate |
| 찌 축 (`RigHingedBody`) | `RigHingedSolver` (예측 · 이음 · 머리 접촉) | 스냅샷 `HingedDirections` → 보간 → 찌 컴포넌트의 `Follow` | LateUpdate |
| `GroundSupport` · `IsHeadOnGround` · `IsHeadHeld` | `RigHingedSolver` | `FishingRig.OnDrawGizmos` (머리 구 기즈모: 닿음 · 붙잡힘)만 | 에디터 기즈모 |
| `InvalidCount` | `RigSimulation.Step` (노드 위치 · 경첩 몸체 위치 · 축이 망가져 되돌린 횟수) | 테스트, `RigTestDriver` | 테스트 |
| 로드 자세 (그립 · 축 · 앵커) | `FishingRodBender.GetRodPose` (로드 뼈) | `FishingRig.RecordPose` (LateUpdate 기록) → `GetStepPose` (FixedUpdate 추정) → `RodModel.SetPose` | LateUpdate 기록, FixedUpdate 사용 |
| 로드 휨 (화면) | `FishingRig` 이 보간한 팁 위치 | `FishingRodBender.FollowTip` | LateUpdate |
| 릴 드랙 · 감기 속도 | `PlayerModel.DragKg` 구독 → `FishingActor.SetDrag` → `FishingRig.SetDrag`, FSM 상태 (`SetReeling`) | `ReelModel` | 다음 스텝 |
| 장비 값 (`RigGearData`) | `FishingEquipmentFactory` (스펙에서 채움), 인스펙터 | `FishingRig.ApplyChanges` → `RigTackle` (복사해서 가짐) | 다음 스텝 |
| 화면 줄 색 · 굵기 (`LineData.color` · `diameterMm`) | 인스펙터, `FishingLineSpec` | 원줄 · 목줄 `FishingLine.Apply` 가 자기 `Data` 를 읽음 (가닥 색, 카메라 거리로 굵기 · 불투명도 곡선). 어느 구간이 목줄인지는 `FishingRig.OnTopologyChanged` 가 정함 (가장 아래 도래 아래) | LateUpdate |
| 감은 · 풀린 길이 (릴 회전 화면) | `ReelModel` (스텝마다) → `RigSnapshot.RetrievedLength` · `ReleasedLength` | `FishingRig` 이 스텝마다 더함(풀린 길이는 `Drag` 모드만) → `FishingReel.Spin` 후 0 | FixedUpdate 누적, LateUpdate 사용 |
| 장비 자리 (`RigAttachment.Distance`) | `RigTackle` (이웃 사이로 자름). 미끄러지는 장비는 `RigSlider` 가 정한 지금 자리(`SyncSliding`) | `FishingRig.SyncDistances` → 인스펙터, `Slide` | 바뀔 때, 스텝마다 |
| 찌멈춤 거리 (`RigLineMark.Distance`, 수심) | `FishingRig.SetItemDistance` (구멍찌 · 수중찌 종류면 위 찌멈춤) → `RigTackle.SetDistance` | `RigSlider` (위 멈춤), `FishingRig.ApplyStoppers` (화면) | 다음 스텝, LateUpdate |
| 장비 달림 · 떨어짐 · 값 바뀜 | `FishingRig.EquipmentChanged` | `FishingActor` (드랙 노브 범위 · 기본값) | 바뀐 직후 |
| 입질 당김 · 물고기 | `BiteState` → `FishingRig.SetEndPull` → `EndPullForce`, `HookedFish` → `SetFish` · `FishThrust` | 힘 모듈 (`Apply`) | 다음 스텝 |
| 수면 · 지면 · 바람 · 물살 | `RaycastFishingEnvironment.Sample` (레이캐스트, 바람 · 물살은 값) | `RigSimulation.SampleEnvironment` (스텝마다 노드당 1번), `FishingLine` (`TrySampleGround`, 프레임마다 그린 점마다) | FixedUpdate · LateUpdate |
| 착수 · 착지 · 물에서 나옴 | `RigContactTracker.Update` (`RigSimulation.IsInWater`: 노드나 그 경첩 몸체) | `FishingRig` 이벤트 → `FishingActor` → `FishingEvent` | FixedUpdate, 스텝 직후 |

## 5. 만들기와 다시 만들기

```mermaid
sequenceDiagram
    participant P as FishingPlayer
    participant A as FishingActor
    participant R as FishingRig
    participant E as FishingEquipmentFactory
    participant T as RigTackle
    participant S as RigSimulation
    participant V as 화면

    P->>A: Initialize(model, spot)
    A->>R: 이벤트 구독 (EquipmentChanged · RigLanded · RigGrounded · RigLifted)
    opt 처음 한 번
        A->>E: AttachAll(rig, gear, setup, 손)
        loop 장비마다 (로드 · 줄 · 릴 · 목줄 · 줄에 다는 장비)
            E->>E: 프리팹 생성, 스펙 데이터로 채움
            E->>R: Attach
            R->>T: SetRod · SetLine · SetReel · Attach
            R-->>A: EquipmentChanged → 드랙 노브 범위
        end
    end
    A->>R: Rebuild(lineLength)
    R->>V: FishingRodBender.GetRodPose
    R->>T: Build
    T->>S: new RigSimulation, 환경, 줄 점 켬, AddForce × 7
    T->>S: 팁 · 장비 · 줄 끝 노드와 구간, 찌 AttachHingedBody, 릴 잠금
    R->>V: 스냅샷 두 개 다시 찍기, 노드 ↔ 모델 연결, 원줄 · 목줄 FishingLine.Build(spans, 자기 구간 범위)
```

- **물리가 있을 때 달기 · 떼기:** 다시 만들지 않는다. 줄 위 장비는 `InsertNode` · `RemoveNode`, 찌는 `AttachHingedBody` · `DetachHingedBody`, 릴 · 목줄은 값만 바꾼다. 로드 · 줄을 떼면 물리가 사라지고, 다시 달면 기억한 줄 길이 · 자세 · 릴 모드로 만든다(`Suspend` · `Resume`).
- **노드 목록이 바뀔 때** (장비 달기 · 떼기, 손으로 잡기 · 놓기의 `InsertNode` · `RemoveNode`, 만들기): `OnTopologyChanged` 가 스냅샷 두 개를 지금 상태로 다시 찍는다. 이 프레임은 보간 없이 지금 위치로 그리고, 노드 ↔ 모델 연결과 화면 줄을 다시 준비한다. `RemoveNode` 는 그 노드에 붙은 경첩 몸체도 뺀다.
- **줄 점** (`LinePointSettings`): 스텝 시작(`UpdateLinePoints`)에 구간 길이 · 장력에 따라 넣고 뺀다. 노드 목록(`Nodes`)은 그대로이고, 푸는 목록(`Bodies` · `Segments`)만 바뀐다. 화면은 스냅샷의 `PointStarts` · `PointCounts` 로 구간별 점을 찾는다.
- **던지기** (`FishingRig.Cast`)
  - 복제본에 던질 준비(`Prepare`)를 하고 `CastPlanner.TryPlan` 이 포물선 공식으로 속도를 정한다. 미리 돌려 보지 않는다. 실패하면 실제 채비는 그대로다.
  - `CastPlanner.Launch` 가 실제 시뮬레이션에 그 속도를 넣고, `CastGuideForce.Activate` 가 비행 중 보정을 켠다. 착수 · 감기 · 회수 · 던지기 끝(`EndCast`)에서 끈다.
  - 착수 · 착지는 `RigContactTracker` 사건으로 끝난다.
- **순간 이동 · 속도 지정** (`RigSimulation.Teleport` · `SetVelocity`): 노드를 옮기고 그 노드에 붙은 경첩 몸체를 꼬리가 노드에 오게 옮기며(순간 이동), 몸체 속도를 노드 속도로 · 각속도를 0 으로 둔다(`ResetMotion`).
- **없애기** (`FishingRig.Clear`, `OnDisable`): 시뮬레이션만 버리고 모델 · 화면 줄을 숨기고 로드 휨을 푼다. 달린 장비와 인스펙터에서 고친 값은 남아 `Rebuild` 때 다시 쓴다. 장비까지 없애려면 `FishingEquipmentFactory.RemoveAll`.
