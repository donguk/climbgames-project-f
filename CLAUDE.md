# project-f

## 프로젝트 설명
- **장르:** 3D 낚시 시뮬레이션
- **핵심 메커니즘:** 
  - 3D 공간 월드에서 낚시포인트로 이동, 뷰 전환 후 1인칭으로 낚시
  - **채비 물리:** 노드(로드 팁·찌·봉돌·바늘·물고기)와 그 사이 줄 구간을 XPBD 로 푸는 순수 C# 코어. 줄 장력·드랙·로드 휨이 결과로 나옴 (설계: `Docs/Design/rig-physics.md`)
  - **FSM(Finite State Machine)** 기반의 캐릭터 및 물고기 행동 패턴 제어

## 기술 스택
- **Engine:** Unity6.3
- **Language:** C# 9.0.312
- **Render Pipeline:** Universal Render Pipeline (URP)
- **Framework:** ClimbGames Framework 커스텀 패키지 ([GitHub Repository](https://github.com/donguk/climbgames-framework/tree/develop))

### ClimbGames Framework 구현 항목
- UniTask 기반 비동기 씬 전환 매니저
- `(Mono)Singleton` 구조 및 제네릭 FSM 시스템
- 카메라 스택 기반 UIManager 레이어 관리
- **프로젝트 구현시 Framework 에 포함되어야 한다고 판단되는 부분은 보고**

## 코딩 및 개발 규칙 (Coding Conventions)
- **C# Naming:**
  - Private fields: `camelCase` (`fieldName`)
  - Properties & Public Methods: `PascalCase` (`UpdateTension`)
- **Namespace:** `Assets/ClimbGames/Project F` 폴더의 스크립트는 모두 `namespace ClimbGames.ProjectF`
- **Architecture:**
  - 비동기 작업은 `UniTask` 사용
- Field, Property, Method 순서로 위치

## 작업 진행 방식
- 코드·데이터·설정 파일을 바꾸는 작업은 권한 모드(자동 포함)와 상관없이, 편집 전에 계획 모드로 들어가 계획을 보여주고 승인을 받은 뒤 진행한다.
- 계획에는 바꿀 파일, 바꿀 내용, 확인 방법을 적는다.
- 승인 후 작업 중 계획과 크게 달라지면 멈추고 다시 확인받는다.
- 질문 답변·조사·읽기만 하는 작업은 계획 없이 바로 한다.
- 채비 물리(`Scripts/Fishing/Rig/`, `FishingRig`, 화면 줄, 로드 휨)를 바꾸거나 그 위에 기능을 올릴 때는 `Docs/Design/rig-physics.md` 를 먼저 읽고, 구조·한계·기준 값이 달라지면 그 문서도 함께 고친다.

## 작업 기록
- 사용자가 요청한 작업 전체가 끝났다고 할 때(예: "끝", "마무리", "기록해줘") 한 번만 `work-logger` 서브 에이전트를 호출한다. 작업 도중 대화마다 호출하지 않는다.
- 끝났는지 애매하면 호출하지 않는다.
- 호출 프롬프트에 목표, 한 일, 결정과 이유, 사용자가 나중으로 미룬 작업과 이유를 넣는다 (고르지 않은 선택지는 결정과 이유에).
- 질문 답변·조사만 한 경우는 기록하지 않는다.
- 작업을 시작할 때 `Docs/Backlog.md` 에 관련 항목이 있으면 참고한다.

## 폴더 구조 및 설명
```text
Docs/
├── Design/                         # 설계 문서 (rig-physics.md: 채비 물리 참고 문서, rig-architecture.md: 채비 시스템 클래스 관계 · 업데이트 순서)
├── WorkLog/                        # 작업별 기록 (YYYY-MM-DD-<주제>.md)
└── Backlog.md                      # 빠지거나 미룬 할 일 목록
Art/
└── Blender/                        # 모델 원본 (FishingGear.blend: 로드 · 릴 · 찌(알찌 · 고리 막대찌 · 고무 막대찌) · 찌고무 · 찌홀더 · 도래 · 봉돌 · 바늘 · 찌멈춤, FBX 로 내보내 Sources/Models/Fishing 에 둠)
Assets/
└── ClimbGames/                     
    └── Project F/                  
        ├── Data/                   # 게임 데이터 및 ScriptableObject
        ├── Scenes/                 # 게임 씬 및 월드 nevmesh (03_Tackle: 채비 씬, Test/: 채비 물리 테스트 씬 rig_test)
        ├── Scripts/                
        │   ├── AppLauncher/        # 앱 시작 체크 작업        
        │   ├── Fishing/            # 낚시 시스템 루트
        │   │   ├── Actor/          # 1인칭 캐릭터 fsm
        │   │   ├── Component/      # 채비 물리 연결(FishingRig)과 화면: 로드 휨, 장비 모델 · 모델 모양(찌), 줄 그리기
        │   │   │   └── Equipment/  # 하나씩 달고 떼는 장비 컴포넌트 (로드, 릴, 줄, 찌, 연결구, 봉돌 · 도래 · 바늘 · 수중찌, 찌멈춤)와 프리팹 생성(FishingEquipmentFactory)
        │   │   ├── Rig/            # 채비 물리 코어 (순수 C#, 어셈블리 ClimbGames.ProjectF.Rig)
        │   │   │   ├── Forces/     # 힘 모듈 (중력, 부력, 저항, 줄 하중, 물고기 추진, 입질 당김)
        │   │   │   └── Gear/       # 장비 데이터(RigGearData)와 지금 달린 장비 한 벌(RigTackle)
        │   │   ├── Fish/           # 물고기
        │   │   │   ├── Lifecycle/  # 생애 주기 fsm (Idle → Approach → Bite → Fight → Submit/Flee)
        │   │   │   └── Pattern/    # 행동 클립(SO)과 클립 시퀀서(FishPattern), 클립 실행 fsm
        │   │   └── Info/           # 낚시 시뮬레이션 중 전달되는 정보
        │   ├── Model/              # 메모리 데이터 (FishingPlayerModel, FishModel, FishSpec), 장비 스펙과 채비 조합 (FishingGearSpec)
        │   ├── Player/             # 최상위 객체 FishingPlayer (Model·Actor·HookedFish 소유)
        │   ├── Scene/              # 씬 진입점 (MonoScene)
        │   ├── Tackle/             # 채비 씬: 작업대(TackleBench), 설치 화면(TackleRigView), 카메라
        │   ├── UI/                 # UI 컴포넌트
        │   └── World/              # 낚시 월드 및 카메라 스크립트
        ├── Tests/
        │   └── EditMode/           # 채비 물리 코어 EditMode 테스트
        └── Sources/                
            ├── Animators/          # 1인칭 캐릭터 애니메이션 컨트롤러 리소스
            └── Prefabs/            # 1인칭 캐릭터, 물고기, 낚시 장비(Fishing/Equipment: 장비마다 하나), UI 프리팹 리소스
```