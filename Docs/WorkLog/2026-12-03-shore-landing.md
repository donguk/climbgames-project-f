# 물가 랜딩 (수역 제한 제거, 패턴 Landed, 생애 주기 CaughtState) — 2026-12-03

## 목표
- 파이팅 중 물고기가 `FishingWaterArea` 원 안에서만 움직이고 위치 clamp 로 수면·바닥에 막히던 것을 없앤다.
- 줄에 끌려 물가·땅으로 자연스럽게 나오게 한다.
- 땅에 올라오면 패턴 Landed 가 끼어들어 퍼덕이고 눕게 한다.
- 생애 주기 LandedState 를 CaughtState 로 바꾸고 잡힘 판정을 새로 정한다.

## 한 일
- `Scripts/Fishing/Fish/HookedFish.cs` — lastInWater 되돌리기·IsAtShore 삭제. y clamp 대신 수면 상한 위/바닥 아래로 미는 추진력 성분만 headroom 으로 줄임(줄은 제한 없이 들어 올림). 수면 높이는 줄에 걸린 동안 segment.waterHeight 하나만 사용.
- `Scripts/Fishing/Fish/HookedFish.cs` — IsStranded 히스테리시스 추가. 진입은 수심 < 0.3×몸높이 또는 잠김 < 0.2 가 0.2초. 탈출은 수심 > 1.3×몸높이 그리고 잠김 ≥ 0.5 가 0.5초.
- `Scripts/Fishing/Fish/HookedFish.cs` — Flop(속도), SetGroundFriction, BodyLength 추가. 눕는 자세(90° 굴림, 2/s, 퍼덕일 때 modelRoot 만 30° 덜 누움).
- `Scripts/Fishing/FishingSpot.cs` — GetDepthRange 에 surfaceY 오버로드, GetDeepWaterDirection 신규.
- `Scripts/Fishing/Fish/Pattern/Clips/FishFightClip.cs`, `Scripts/Fishing/Info/FishIntentInfo.cs` — surfaceBreach(기본 0.15) 추가 후 intent 로 전달.
- `Data/PatternClip/HeadShake.asset` — surfaceBreach 0.35.
- `Scripts/Fishing/Fish/Pattern/FishPattern.cs` — Interrupt()/Resume() 추가. 시퀀스 index 유지, 복귀 시 그 클립 처음부터.
- `Scripts/Fishing/Fish/Pattern/FishPatternStateMachine.cs` — FishPatternState.Landed(enum 맨 끝), LandedState 항상 등록.
- `Scripts/Fishing/Fish/Pattern/States/FightStateBase.cs` — OnProgress 맨 앞에서 IsStranded 면 Interrupt. SteerInWater virtual 추가.
- `Scripts/Fishing/Fish/Pattern/States/LandedState.cs` (신규) — 깊은 물 쪽 헤딩, 수역 조향 끔, 간격마다 Flop(포물선, 속도 상한 8m/s), OnExit 에서 땅 마찰 복원.
- `Scripts/Fishing/Fish/Pattern/Clips/FishLandedClip.cs`, `Data/PatternClip/Landed.asset` (신규) — flopInterval, flopDistance, flopUpRatio, deepBias, groundFriction. 폴더 Addressables 로 자동 등록.
- `Scripts/Model/FishSpec.cs` — landedClip = "Landed" 필수. 없으면 HookedState.OnEnter 에서 LogError 후 Free. 파이팅 시퀀스에 Landed 클립이 있으면 빼고 LogError.
- `Scripts/Fishing/Fish/Lifecycle/FishLifeStateMachine.cs` — FishLifeState.Landed → Caught.
- `Scripts/Fishing/Fish/Lifecycle/States/CaughtState.cs` — LandedState 에서 git mv(guid 유지).
- `Scripts/Fishing/Fish/Lifecycle/States/HookedState.cs` — 잡힘 판정 변경. (A) 패턴 Landed 1초 + 플레이어 수평 3m 이내(스태미나 무관). (B) 스태미나 ≤ 0.3 + 3m 이내. 안전망은 Landed 20초 + 3초 동안 0.2m 미만 이동(끼임), 줄 < 1m. Landed 중 스태미나는 work=1, pressure=1 로 클립 staminaCost(1.5) 만큼 소모.
- `Scripts/Fishing/FishingDefine.cs` — FishLanding static class const 로 조정 수치 모음(추후 Excel). HookedState 의 LandingDistance/LandingStamina/SubmitLineLength 도 이동.
- physics-safety-reviewer 지적 3건 반영: 잠김 탈출 기준 분리(UnstrandSubmerged 0.5), 퍼덕임 속도 상한(MaxFlopSpeed 8), Landed 종료 시 땅 마찰 복원.
- dotnet build 경고 0 오류 0. Play 모드 확인은 아직 안 함. 커밋하지 않음(사용자가 직접).

## 결정과 이유
- 프레임워크 FSM Push/Pop 은 만들지 않음. 패턴 머신은 모든 상태를 처음부터 가지고 시퀀스 위치는 FishPattern index 가 가진다(사용자 지적). 히스테리시스도 HookedFish 타이머로 처리.
- 잡힘에 스태미나 조건 없음(기획자). 힘센 고기는 퍼덕여 물로 돌아가 자연히 걸러진다. 단 거리 3m 조건을 둠. 줄이 긴 채 뒤로 걸어 멀리서 끌어 올리면 회수(1.6m 감기)가 순간이동처럼 보이므로 감거나 다가가야 한다.
- Shallow/Beached 두 단계 대신 Landed 하나.
- LandedClip 기본값 폴백 없음. 데이터 누락은 파이팅 클립처럼 오류로 처리.
- "줄을 팽팽히" 요구 안 함. 느슨함의 위험은 물가 근처 퍼덕임 복귀뿐이고, 현실의 주 이유(바늘 빠짐)는 아직 미구현.
- 수면 높이 출처는 segment.waterHeight 하나(SwimFree 만 줄 점이 없어 FishingSpot 값).
- 기획 문서의 flopImpulse 는 의미가 거리라 flopDistance 로 이름 붙임.

## 빠진 / 미룬 작업
- [ ] Play 모드 검증 — 수면에서 등만 드러나는지, 물가→땅 끌려 나옴, 퍼덕임·느슨하면 물로 복귀, Resume 후 시퀀스, 잡힘→회수
- [ ] 멀리 Landed 일 때 "다가가거나 감아오세요" 안내 UI — 3m 조건 때문에 필요
- [ ] 큰 물고기용 무릎 꿇고 잡는 회수 애니메이션 — 범위 밖
- [ ] 바위·지면 쓸림 줄 끊김 — 범위 밖
- [ ] 지형 기울기(법선)에 맞춰 눕기 — 범위 밖
- [ ] 점프(수면 위로 튀어오름) — 바늘 털기와 함께 별도 능력으로
- [ ] 바늘 빠짐(hookHold) 물고기 능력 — 땅에서 느슨할 때의 위험도 여기서 다룸
- [ ] 줄 최소 길이일 때 발밑 끊김 — 기존 미룬 것 유지
- [ ] idle 처리 — 기존 미룬 것 유지
- [ ] Random 모드 쿨다운 — 기존 미룬 것 유지
- [ ] 질주 저장량 — 기존 미룬 것 유지
- [ ] PackageCache 의 framework 사본 두 개(`@363f8ba65722`, `@f979bb983c3f`) 정리 확인

---

# 잡힘 판정 정리 (Play 확인 반영) — 2026-12-03

## 목표
- Play 모드 확인 결과를 반영해 잡힘(Caught) 판정을 하나로 정리한다.

## Play 확인 결과
- 입질 → Hooked → Run, 물가로 끌려옴, 수역 원 제한 없이 땅까지 올라옴, 콘솔 오류 0.
- Landed 진입은 Run → Landed 한 번, 깜빡임 없음. 90° 눕기, Caught → 회수 → 획득 모두 동작.
- 물속에서 입은 수면 아래 0.5m. 끌려올 때 4~8cm 까지만 올라옴(스스로 물 밖으로 나가지 않음).
- 첫 판은 캐릭터 기준 3m 잡힘 거리가 줄 최소 길이(찌 높이 + 5cm ≈ 1.9m) + 로드 길이 때문에 닿지 않아 20초 끼임 안전망으로만 잡혔다. 로드 끝 기준으로 바꾼 뒤 땅에 올라오고 5~10초 안에 잡힘 확인.
- 퍼덕임: flopDistance 0.3 은 안 보여 1.0 으로 올림. 간격 1.5초, 한 번에 약 0.14m(지친 물고기 힘 배율 반영, 계산과 일치).
- 줄을 멈춰도 드랙보다 약한 퍼덕임으로는 줄이 풀리지 않아 물로 돌아가지 않음(설계대로). 물로 돌아가는 동작은 아직 확인 못 함.

## 한 일
- `Scripts/Fishing/Fish/Lifecycle/States/HookedState.cs` — 잡힘 판정을 하나로. 줄을 `FishLanding.CaughtLineLength`(2.5m) 이하로 감았거나 `FishingLine.IsFullyReeled` 이면 잡힘. Landed 여부·스태미나와 무관. landedTime/stuck 필드 삭제.
- `Scripts/Fishing/FishingDefine.cs` — 잡힘 const 7개 → 1개(`CaughtLineLength`). CaughtHoldTime/CaughtDistance/CaughtStamina/StuckTime/StuckCheckTime/StuckMoveDistance 삭제.
- `Scripts/Fishing/Component/FishingLine.cs` — `MinLength`, `IsFullyReeled`(totalLength <= MinLength + 0.01) 공개.
- `Data/PatternClip/Landed.asset` — flopDistance 1.0 (데이터만).
- 삭제한 판정: 로드 팁 3m + Landed 1초, 3m + 스태미나 0.3, 끼임 20초 안전망, 줄 < 1m 안전망.
- dotnet build 경고 0 오류 0. 새 판정은 아직 Play 확인 안 함. 커밋하지 않음.

## 결정과 이유
- 잡힘은 줄 길이 하나로 판정(사용자 결정). 패턴 Landed(퍼덕임·눕기)는 연출만 맡고 잡힘과 분리.
- 이유: 줄이 많이 풀린 채 플레이어가 물고기 쪽으로 걸어가면 거리 판정이 감지 않아도 잡힘을 만든다. 줄 < 1m 안전망은 줄 최소 길이 때문에 걸리지 않는다. const 가 너무 많다는 사용자 지적.
- 2.5m 는 로드 길이 약 2m + 여분의 추정값.

## 빠진 / 미룬 작업
- [ ] 끼임 안전망 제거 위험 — 물고기가 장애물에 걸려 줄이 안 감기면 잡히지 않음
- [ ] 짧게 던진 상태(줄 ≤ 2.5m)에서 입질하면 바로 잡힘이 될 수 있음 — 확인 필요
- [ ] 로드 길이 데이터 없음 — 2.5m 는 추정, 로드 스펙이 생기면 연동 검토
- [ ] 물로 돌아가는 동작(느슨한 줄) Play 확인 — 캐릭터가 걸어가 줄을 느슨하게 해야 볼 수 있음
- [ ] `FishLanding` 의 다른 const(Strand* 등)도 줄일 수 있는지 검토 — 사용자가 const 가 많다고 함
- [ ] 새 잡힘 판정 Play 확인 — 아직 안 함

---

# 로드 끝이 땅속에 들어가 생기던 줄 풀림·가짜 장력 수정 — 2026-12-03

## 목표
- 파이팅 중 물고기와 무관하게 줄이 풀리는 현상과, 로드를 낮출 때 UI 장력이 비정상으로 높아지는 현상을 고친다.

## Play 관찰과 원인
- 줄이 끝없이 풀림: 일시정지 상태에서 줄 점 전체를 읽음. 로드 끝(segment 0)이 지면 아래 16cm, 다음 줄 점은 땅 접촉으로 지면 위. 팁 구간만 늘어나 장력 11.4N(=드랙). 드랙(ApplyTensionRelease)이 계속 줄을 풂. 팁은 고정점(IsPinned)이라 UpdateContactHeights(i=1부터)와 ClampContacts 에서 빠져 있었음.
- 로드를 땅 쪽으로 낮추면 UI 장력 29kg: 팁 스프링 앵커가 지면 아래 39cm. 반복마다 SolveTipAnchor 가 팁을 끌어내리고 땅 제한이 되돌림. 실제로는 느슨한(거리 0 < 길이 0.058) 팁 구간에 λ 만 쌓여 284N. 줄은 안 풀리지만 UI 와 LineTensionModel(TipTensionPeak 로 끊김 누적)에 들어가 가짜로 줄이 끊길 위험.
- 막 걸린 물고기(thrustKg 2 테스트 값)는 추진력 18~54N 으로 드랙 11.8N 을 넘어 줄이 풀림. 이쪽은 진짜 장력.

## 한 일
- `Scripts/Fishing/Component/FishingLineBody.cs` — UpdateContactHeights 가 팁도 땅 높이(groundOffset 포함)를 측정.
- `Scripts/Fishing/Component/FishingLineBody.cs` — ClampTipToGround(static) 추가. 팁 y 를 지면 아래로 두지 않고 수직 속도 0(previous.y = ground).
- `Scripts/Fishing/Component/FishingLineBody.cs` — ClampTipToGround 호출: ClampContacts 앞, SolveLength 반복 루프 뒤(수렴 조기 종료 대비), SolveTipAnchor 끝(로드 궤적 투영 뒤, early return 제거), SnapTip(줄 점 2개 이상일 때만. 아니면 땅 높이가 낡음).
- `Scripts/Fishing/Component/FishingLineBody.cs` — Step 에서 UpdateContactHeights 직후 tipPosition, tipAnchorStart, tipAnchorEnd, tipAnchor 의 y 를 팁 땅 높이 이상으로 올림(스프링이 땅속으로 끌지 않음).
- const 추가 없음.
- physics-safety-reviewer 2회 지적 반영: SnapTip 위로 튀는 속도, 조기 종료 시 팁 잔류, Count<2 낡은 높이.
- 검증(Play, 감시 스크립트): 로드를 낮춰 팁이 지면(0.528~0.530)에 닿은 채 20초 동안 팁 구간 장력 0~2N, 줄 길이 4.87 그대로, 오류 0.
- dotnet build 경고 0 오류 0. 커밋하지 않음.

## 빠진 / 미룬 작업
- [ ] 로드를 좌우로 빠르게 흔들 때 줄 풀림 원인 측정 — 감시를 여러 번 걸었으나 초당 30° 넘는 로드 회전이 기록되지 않아 판단 못 함. 진짜 장력이면 파이팅 중 회전 속도 제한 검토, 줄 물 저항 몫이 크면 줄 저항 모델 점검
- [ ] 퍼덕임을 순간 속도 변화로 넣어 생기는 장력 스파이크(최대 172N 관측) — 짧은 시간의 힘으로 바꾸는 안
- [ ] 로드 모델 끝(ApplyTip, 본 휨 한계)이 땅에 묻힐 때 줄 시작과 시각적 틈 — FishingRodBender.GetTipAnchor 에서도 앵커를 지면 위로 올리는 안
- [ ] 팁 위 50m 안의 Ground 레이어 구조물(지붕·부두)을 지면으로 볼 수 있음 — 줄 점 레이캐스트와 같은 기존 성질

---

# 물속·수면 줄 저항 과대 계산 수정 (+ 로드 흔들기 측정 결과) — 2026-12-03

## 목표
- 로드를 좌우로 빠르게 흔들 때 줄이 풀리는 원인을 측정하고 고친다.

## 측정과 원인
- 측정 조건: 캐릭터 회전 최대 초당 2189°, 로드 끝 15~75m/s.
- 바늘 쪽 장력은 5~13N(물고기 힘 수준)인데 줄 중간은 13~20N, 순간 최대 30~75N. 줄 자체 몫이 컸다.
- 사용자 관찰: 수면·물속 줄이 물 저항으로 안 끌려오고, 그 장력으로 줄이 풀림.
- 원인: `UpdateSolveMasses` 가 장력이 크면 길이 제약 풀이에서만 줄 점 질량을 올림(stability 2 × T × Δt² / 간격, 장력 12N 이면 약 150배). 물 저항(`GetDragRate`)은 원래 가벼운 질량으로 속도를 깎고, 길이 제약이 무거운 질량으로 되돌려 저항 몫 장력이 실제(줄 1m·1m/s 약 0.17N)의 수십 배로 계산됨. 장력 증가 → 질량 증가 → 장력 증가 되먹임.

## 한 일
- `Scripts/Fishing/Component/FishingLineBody.cs` — `GetDragRate` 의 질량을 max(원래 질량, 1/solveInverseMass(지난 서브스텝))로 변경. 저항이 빼앗는 힘 = 길이 제약이 되돌리는 힘. 저항 공식·장력 안정화는 그대로.
- dotnet build 경고 0 오류 0.
- physics-safety-reviewer: 결함 없음. 가능성 3건(아래 미룬 작업).
- Play 측정(수정 후): 줄 중간·바늘 쪽 장력 0~4N(수정 전 줄 중간 13~20N). 로드를 안 흔들 때 물속 줄 점 옆 속도 약 2m/s, 떨림 징후 없음.
- 남은 줄 풀림은 로드를 초당 300~1500° 로 흔든 프레임에서만 발생. 장력이 로드 끝 첫 구간(11.8N, 드랙)에만 몰리고 다른 구간은 0~3N.
- 커밋하지 않음.

## 결정과 이유
- 저항 수정만 진행(사용자 선택). 파이팅 중 회전 속도 상한은 보류.

## 빠진 / 미룬 작업
- [ ] 파이팅 중 캐릭터 회전 속도 상한(초당 120~180°) — 화면 드래그로 초당 수천 도까지 돌아 로드 끝이 비현실적으로 휘둘림. 남은 줄 풀림의 원인
- [ ] `UpdateSolveMasses` 질량 올림이 빠르게 가속되는 줄 점에 가짜 관성을 줄 수 있음 — 로드 끝 첫 구간 장력 몰림과 관련 가능, 필요 시 점검
- [ ] 물고기 자신의 물 저항(`HookedFish.OnSubStep`)에 같은 질량 불일치가 드물게 남음
- [ ] 장력 큰 줄 점의 떨림 감시 — 떨리면 질량 상한(예: 원래 질량 × 8) 적용. 1~2 서브스텝 지연도 있음

---

## 수면 높이 근거 단일화

### 목표
- 수면 높이 근거를 하나로. `FishingSpot.GetSurfaceHeight` 는 waterArea Center.y 를, `HookedFish` 헤엄 범위는 줄 점 `segment.waterHeight` 를 써서 두 개였음.

### 한 일
- `Scripts/Fishing/Fish/HookedFish.cs` — `SurfaceHeight` 프로퍼티 추가(줄 끝 점 waterHeight, 없으면 NaN). `SwimFree` 삭제. `FixedUpdate` 에서 줄이 없으면 위치 그대로.
- `Scripts/Fishing/FishingSpot.cs` — `GetSurfaceHeight` 와 수면 인자 없는 `GetDepthRange` 오버로드 삭제. `IsInWater`/`GetFreeDistance`/`SteerInWater` 가 surfaceY 를 받음. 앞쪽 lookAhead 지점도 물고기 위치의 수면을 씀(같은 물이라 평평하다고 봄). 유한하지 않으면 `IsInWater` false.
- `Scripts/Fishing/Fish/Pattern/States/FightStateBase.cs` — `BuildIntent` 에서 수면 정보가 없으면(물 밖, Landed 진입 직전 0.2초) 조향 안 함. `FindOpenDirection` 도 surfaceY 전달.
- `Scripts/Fishing/Fish/Pattern/States/SideRunState.cs` — `OnEnter` 가 surfaceY 전달(수면 없으면 여유 0, 랜덤 점수).
- `GetCastingArea` 의 Center.y 는 수면이 아니라 거리 점수용이라 그대로 둠.
- dotnet build 경고·오류 0. `GetSurfaceHeight`·`SwimFree` 참조 0.
- 커밋하지 않음.

### 결정과 이유
- 사용자 결정: Segment 의 waterHeight 만 쓰고 `HookedFish.SwimFree` 삭제.
- `SwimFree` 는 줄에서 풀리면 Escaped/Free 가 바로 Despawn 하므로 실제로 거의 안 돌던 코드.
- 수면 정보가 없을 때 조향을 끔: 전에는 앞쪽이 모두 물 밖이라 엉뚱한 fallback 방향이 나왔음.

### 빠진 / 미룬 작업
- [ ] Play 확인 — 수역 가장자리 조향, SideRun 방향, Landed 진입·복귀
