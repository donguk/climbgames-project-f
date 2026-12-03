# project-f

## 프로젝트 설명
- **장르:** 3D 낚시 시뮬레이션
- **핵심 메커니즘:** 
  - 3D 공간 월드에서 낚시포인트로 이동, 뷰 전환 후 1인칭으로 낚시
  - **Verlet Integration** 기반의 로프 물리 및 장력(Tension) 시스템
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

## 작업 기록
- 코드·데이터를 바꾼 작업을 마무리할 때 `work-logger` 서브 에이전트를 호출한다.
- 호출 프롬프트에 목표, 한 일, 결정과 이유, 빠지거나 미룬 작업과 이유를 넣는다.
- 질문 답변·조사만 한 경우는 기록하지 않는다.
- 작업을 시작할 때 `Docs/Backlog.md` 에 관련 항목이 있으면 참고한다.

## 폴더 구조 및 설명
```text
Docs/
├── WorkLog/                        # 작업별 기록 (YYYY-MM-DD-<주제>.md)
└── Backlog.md                      # 빠지거나 미룬 할 일 목록
Assets/
└── ClimbGames/                     
    └── Project F/                  
        ├── Data/                   # 게임 데이터 및 ScriptableObject
        ├── Scenes/                 # 게임 씬 및 월드 nevmesh
        ├── Scripts/                
        │   ├── AppLauncher/        # 앱 시작 체크 작업        
        │   ├── Fishing/            # 낚시 시스템 루트
        │   │   ├── Actor/          # 1인칭 캐릭터 fsm
        │   │   ├── Component/      # 낚시대, 찌, 바늘, 줄에서 사용되는 컴포넌트
        │   │   │   └── Core/       # 낚시 줄 코어 시스템(verlet line)
        │   │   ├── Fish/           # 물고기
        │   │   │   ├── Lifecycle/  # 생애 주기 fsm (Idle → Approach → Bite → Fight → Submit/Flee)
        │   │   │   └── Pattern/    # 행동 클립(SO)과 클립 시퀀서(FishPattern), 클립 실행 fsm
        │   │   └── Info/           # 낚시 시뮬레이션 중 전달되는 정보
        │   ├── Model/              # 메모리 데이터 (FishingPlayerModel, FishModel, FishSpec)
        │   ├── Player/             # 최상위 객체 FishingPlayer (Model·Actor·HookedFish 소유)
        │   ├── UI/                 # UI 컴포넌트
        │   └── World/              # 낚시 월드 및 카메라 스크립트
        └── Sources/                
            ├── Animator/           # 1인칭 캐릭터 애니메이션 컨트롤러 리소스
            └── Prefab/             # 1인칭 캐릭터, 물고기, 낚시 장비, UI 프리팹 리소스
```