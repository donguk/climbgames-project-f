# FishSpec 정리 — 2026-12-03

## 목표
- `FishSpec`(어종 데이터 한 행)에서 어종이 꼭 가질 필요 없는 값을 뺀다.
- 이름만 보고 물고기의 크기·힘·움직임이 느껴지도록 단위가 드러나는 이름으로 정리한다.
- 기획자(fishing-game-designer) 에이전트와 분류한 뒤 사용자가 결정했다.

## 한 일
- `Scripts/Model/FishSpec.cs` — 이름 변경: thrustKg→thrustToWeightRatio, cruiseSpeed→cruiseSpeedMps, turnRate→turnSpeedDegPerSec, tailBeatHz→tailBeatsPerSec, endurance→enduranceType, fightTime→staminaDurationSec, biteChance→takeChance, maxDepth→maxDepthM. lengthCm 은 "기준 체장"으로 주석 명확화. `Depth` 삭제.
- 추진력 의미 변경: 추진력 = thrustToWeightRatio × massKg × g, 기본 0.8. 임시값 2kg 이 0.8kg 으로 바뀌어 장력이 약해진다 (사용자 선택).
- 삭제: surfaceMargin (bodyTop 보정과 클립 surfaceBreach 가 이미 맡음, 수면 상한 5cm 위로), tailBeatAmp (클립 tailBeatScale 배율을 tailBeatThrustRatio 직접 진폭으로 바꾸고 에셋 8개 값 ×0.15).
- 이동: minPowerScale → 지구력 타입 프리셋 (`FishModel.GetExhaustedPower`: Steady 0.2 / Stubborn 0.3 / Sprinter 0.1). missDrainRatio → `FishingPhysics.MissDrainRatio` 0.3. restRecoverPercent → `FishRestClip.recoverPercentPerSec` 2.5 (`Rest.asset` 에도 기록).
- bottomMargin/minSwimDepth → `HookedFish.SetWater` 에서 유도: bodyTop + `FishingPhysics.FishBottomClearance`(0.1), BodyHeight × `FishMinSwimBodyRatio`(1.0).
- `Scripts/Fishing/Info/FishDepthSetting.cs` — struct 를 이쪽으로 옮기고 런타임 값(maxDepth, bottomMargin, minSwimDepth)으로 변경. `HookedFish.Depth` 프로퍼티 추가, `FightStateBase`/`SideRunState` 는 Fish.Depth 사용.
- 수정 파일: `FishSpec.cs`, `FishModel.cs`, `FishingDefine.cs`, `FishingSpot.cs`, `HookedFish.cs`, `HookedState.cs`, `LuredState.cs`, `FightStateBase.cs`, `SideRunState.cs`, `HeadShakeState.cs`(주석), `FishFightClip.cs`, `FishRestClip.cs`, `FishIntentInfo.cs`, `Data/PatternClip/*.asset` 8개.

## 결정과 이유
- const 는 잘 바뀌지 않는 판정·규칙 값에만 쓴다 (사용자 원칙). const 하나로 많은 어종 결과가 바뀌는 구조는 피한다. 그래서 turnSpeedDegPerSec·tailBeatsPerSec 은 체장 공식으로 유도하자는 기획자 안 대신 Spec 에 남겼다.
- surfaceMargin/tailBeatAmp 는 없어도 데이터대로 정확히 표현되므로 삭제했다 (const 로도 남기지 않음).
- landedClip 은 그대로 둔다 (사용자 결정).
- 추진력은 몸무게 대비 비율로 둔다. 나중에 개체 크기 편차를 넣을 때 힘·저항이 같이 따라간다.

## 빠진 / 미룬 작업
- [x] minSwimDepth(몸 높이 유도) > maxDepthM 이면 IsInWater 가 항상 false 가 되어 조향이 안 됨 — 같은 날 처리: 최소 수심은 몸이 들어갈 물리적 하한이라 줄이지 않고, `HookedFish.SetWater` 에서 최대 수심을 최소 수심 이상으로 올리고 `Debug.LogWarning` 으로 어종 데이터 수정을 알림 (사용자 결정)
- [ ] 엑셀 로드 시 FishSpec 값 float.IsFinite 검사 — Mathf.Max 가 NaN 을 막지 못함 (낮음)
- [ ] 개체 크기 편차(lengthMinCm/lengthMaxCm) — 기획자 제안, 별도 기획
- [ ] FishLandedClip.groundFriction 을 땅 재질 데이터로 — 기획자 제안, 범위 밖
- [ ] 선호 수층(입질·포인트 기획) — 범위 밖

---

## 후속 작업: 회전 이름·스태미나 소모식 정리

### 목표
- 회전 값 이름을 정리한다.
- 스태미나 소모식에서 겹치는 요소를 없앤다.
- "줄이 팽팽함" 기준을 팁 장력이 아닌 물고기 쪽 장력으로 바꾼다.

### 한 일
- `FishSpec.cs`, `FishModel.cs`, `HookedFish.cs` — turnSpeedDegPerSec → turnDegreePerSec (클립이 정한 방향으로 도는 속도 deg/s, 사용자 제안 이름), `FishModel.TurnSpeedDegPerSec` → `TurnDegreePerSec`, 사용처 수정.
- `HookedState.cs` — 스태미나 소모식 교체. 초당 소모 = 클립 staminaCost / staminaDurationSec × (대응 성공이면 1 + (CounterDrainMultiplier − 1) × 팽팽함, 실패면 1). 팽팽함 = clamp01(물고기 줄 점 장력 / (물고기 지금 지속 추진력 × TautTensionRatio)). Landed 는 팽팽함 1. Rest 에서 대응 못 하면 회복은 그대로.
- 삭제: 노력(effort), AnaerobicCost, MaxEffort, 압박(EvaluatePressure, PressureReference, PressureExponent), MissDrainRatio.
- `FishingDefine.cs` — 새 static class `FishingGearBalance` (CounterDrainMultiplier 2, TautTensionRatio 0.6). 물리가 아니라 장비 영향 값이라 사용자 요청으로 따로 뒀다.
- `HookedFish.cs` — `LineTension` 추가: 물고기 줄 점의 Segment.UpperTension. 팁 장력은 줄 물 저항·로드 흔듦이 섞여 팽팽함 기준으로 부적합하다.
- staminaDurationSec 의미 변경: 대응을 못 해도 이 시간이면 지친다 (staminaCost 1 기준). 기본 30 → 40.
- `Data/PatternClip/*.asset` — 클립 staminaCost: Run 1, Run_Fast 4, HeadShake 2, Dive 1.6, Run_Zigzag 1.4, SideRun 1, Rest 0.15, Landed 1.5. 노력이 하던 클립별 차이를 옮긴 값이다. `FishFightClip.cs` 툴팁 갱신.
- 컴파일 확인: Unity MCP 연결이 끊겨 코드 읽기로만 확인했다.

### 결정과 이유
- 노력과 staminaCost 가 겹쳤다. 에셋 staminaCost 가 Landed 외 모두 1 이라 노력이 사실상 클립별 소모량 역할을 했다. 기획자가 직접 보고 조정하는 staminaCost 만 남겼다.
- 대응 실패여도 줄 상태와 무관하게 staminaDurationSec 에 지친다 (밸런스 보기 쉬움). 대응 + 팽팽이면 최대 2배.
- 수치 예: Run 대응 실패 40초, 대응+팽팽 20초, Run_Fast 대응+팽팽 5초.

### 빠진 / 미룬 작업
- [x] 팽팽함 분모가 지친 물고기 추진력이라 지칠수록 같은 장력에서 팽팽함이 커져 소모가 가속됨 — 같은 날 처리: 기준을 스태미나 100% 지속 추진력(`FishModel.BaseThrustNewton`)으로 바꿔 지쳐도 판정 기준이 같게 함 (사용자 결정)
- [x] RestState breakOut 판정이 여전히 팁 장력(LineForce) 사용 — 같은 날 처리: 물고기 줄 점 장력(`HookedFish.LineTension`)으로 변경, 임계값(breakOutRatio × 지금 추진력, 줄 강도 × 0.95 상한)은 그대로 (사용자 요청)
- [x] 휴식 깨기 기준이 장력이 닿을 수 없는 값이 될 수 있음 (실제 장력 상한은 드랙·줄 강도 중 작은 값, 기본 드랙은 줄 강도의 30%) — 같은 날 처리 (2026-12-04): `FishRestClip.breakOutRatio` 삭제(Rest.asset 포함), 휴식 깨기도 스태미나와 같은 팽팽함 판정 `FishingGearBalance.EvaluateTaut` 를 써서 팽팽함 1 이면 깸. 팽팽함 기준 = min(스태미나 100% 지속 추진력 × 0.6, 지금 장비 최대 장력 × `MaxTensionReachRatio` 0.8) 로 장비 상한을 둬, 줄 강도·물고기 힘과 관계없이 깰 수 있게 함. 같은 식이 스태미나 대응 보너스에도 적용됨 (사용자 결정)
- [x] 팽팽함 기준에 물고기 힘(100% 추진력 × 0.6)이 들어 있어 약한 물고기는 살짝 감아도 팽팽 → Rest 대응(감기)이 곧 휴식 깨기가 됨 — 같은 날 처리 (2026-12-04): 팽팽함은 줄·장비만 봄. 기준 장력 = clamp(지금 드랙, 줄 강도 × 0.1, 줄 강도) (`FishingGearBalance.GetReferenceForce`, 하한은 드랙을 풀어 스태미나를 빼는 꼼수 방지). 스태미나 팽팽함 = 장력 / (기준 × `TautTensionRatio` 0.3), 휴식 깨기는 `RestState.IsRestBreak` (기준 × `RestBreakTensionRatio` 0.8, RestState const). `MaxTensionReachRatio` 삭제 (사용자 결정)
- [x] LineBody `TipTensionPeak` 은 팁 점 `Segment.lowerForce`(드랙 풀림 전 서브스텝 최대값)와 같은 값이고 `TipTension`(풀림 뒤 평균)은 디버그 OnGUI 에서만 씀 — 2026-12-04: 둘 다 삭제, 끊김 판정은 `line.Body.Tip.LowerTension`, 디버그 표시도 같은 값. "풀림 전 값이라 드랙 전 충격까지 잡음" 설명은 `Segment.upperForce/lowerForce` 주석으로 옮김 (사용자 결정)
- [x] 물고기 점 장력도 서브스텝 최대값이라 한 번 튀면 휴식이 바로 깨짐 — 2026-12-04: 평균을 쌓지 않고 `RestState.RestBreakHoldTime`(0.3초) 동안 기준 이상이 이어져야 깨지게 함. 스태미나 보너스는 한 프레임 소모량만 바뀌어 그대로 (사용자 결정)
- [x] 휴식 회복 `FishRestClip.recoverPercentPerSec`(%/s, HookedState 에서 × 0.01f) — 2026-12-04: `FishSpec.staminaRecoveryRatePerSec`(0~1 비율, 기본 0.025)로 옮겨 매직 넘버 0.01f 제거, Rest.asset 에서 값 삭제 (사용자 결정, 이름 사용자 지정)
