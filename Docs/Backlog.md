# Backlog

작업 중 범위에서 빠졌거나 나중으로 미룬 할 일 목록. `work-logger` 에이전트가 갱신한다.

## 진행 대기

- [ ] 멀리 Landed 일 때 "감으세요" 안내 UI — 거리 판정이 없어져 줄 길이 기준 안내로 변경 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 큰 물고기용 무릎 꿇고 잡는 회수 애니메이션 — 범위 밖 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 바위·지면 쓸림 줄 끊김 — 범위 밖 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 지형 기울기(법선)에 맞춰 눕기 — 범위 밖 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 점프(수면 위로 튀어오름) — 바늘 털기와 함께 별도 능력 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 바늘 빠짐(hookHold) 물고기 능력 — 땅에서 느슨할 때의 위험도 여기서 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 줄 최소 길이일 때 발밑 끊김 — 기존 미룬 것 유지 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] idle 처리 — 기존 미룬 것 유지 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] Random 모드 쿨다운 — 기존 미룬 것 유지 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 질주 저장량 — 기존 미룬 것 유지 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] PackageCache 의 framework 사본 두 개(`@363f8ba65722`, `@f979bb983c3f`) 정리 확인 — 중복 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 끼임 안전망 제거 위험: 물고기가 장애물에 걸려 줄이 안 감기면 잡히지 않음 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 짧게 던진 상태(줄 ≤ 2.5m)에서 입질하면 바로 잡힘이 될 수 있음 — 확인 필요 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 로드 길이 데이터 없음: CaughtLineLength 2.5m 는 추정, 로드 스펙이 생기면 연동 검토 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] FishLanding 의 다른 const(Strand* 등) 줄일 수 있는지 검토 — const 가 많다는 지적 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 파이팅 중 캐릭터 회전 속도 상한(초당 120~180°): 화면 드래그로 초당 수천 도까지 돌아 로드 끝이 휘둘려 남은 줄 풀림 발생 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] `UpdateSolveMasses` 질량 올림이 가속되는 줄 점에 가짜 관성을 줄 수 있음 — 로드 끝 첫 구간 장력 몰림과 관련 가능, 필요 시 점검 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 물고기 자신의 물 저항(`HookedFish.OnSubStep`)에 같은 질량 불일치가 드물게 남음 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 장력 큰 줄 점의 떨림 감시 — 떨리면 질량 상한(예: 원래 질량 × 8) · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 퍼덕임을 순간 속도 변화로 넣어 생기는 장력 스파이크(최대 172N) — 짧은 시간의 힘으로 변경 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 로드 모델 끝(ApplyTip)이 땅에 묻힐 때 줄 시작과 시각적 틈 — FishingRodBender.GetTipAnchor 에서도 앵커를 지면 위로 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 팁 위 50m 안의 Ground 레이어 구조물(지붕·부두)을 지면으로 볼 수 있음 — 줄 점 레이캐스트와 같은 기존 성질 · 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
- [ ] 엑셀 로드 시 FishSpec 값 float.IsFinite 검사 — Mathf.Max 가 NaN 을 막지 못함(낮음) · 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [ ] 개체 크기 편차(lengthMinCm/lengthMaxCm) — 기획자 제안, 별도 기획 · 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [ ] FishLandedClip.groundFriction 을 땅 재질 데이터로 — 범위 밖 · 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [ ] 선호 수층(입질·포인트 기획) — 범위 밖 · 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)

## 완료

- [x] 줄 점 장력이 서브스텝 최대값이라 순간 충격에 튐, LineBody 의 TipTension/TipTensionPeak 중복 — 평균은 쌓지 않음: 끊김 판정은 팁 점 `Tip.LowerTension`(같은 값)으로 바꾸고 팁 프로퍼티 삭제, 휴식 깨기는 `RestBreakHoldTime`(0.3초) 유지 시간으로 거름 · 2026-12-04 · 완료 2026-12-04 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [x] RestState breakOut 판정이 팁 장력(LineForce) 사용 — 물고기 줄 점 장력(`HookedFish.LineTension`)으로 변경 · 2026-12-03 · 완료 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [x] 팽팽함 분모가 지친 물고기 추진력이라 지칠수록 같은 장력에서 팽팽함이 커져 소모가 가속됨 — 기준을 스태미나 100% 지속 추진력(BaseThrustNewton)으로 변경 · 2026-12-03 · 완료 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [x] minSwimDepth(몸 높이 유도) > maxDepthM 이면 IsInWater 가 항상 false 가 되어 조향 불가 — `HookedFish.SetWater` 에서 최대 수심을 최소 수심 이상으로 올리고 경고 · 2026-12-03 · 완료 2026-12-03 · [기록](WorkLog/2026-12-03-fishspec-cleanup.md)
- [x] 로드 빠르게 흔들 때 줄 풀림 원인 측정: 줄 물 저항 과대 계산이 원인으로 확인, `GetDragRate` 수정 · 2026-12-03 · 완료 2026-12-03 · [기록](WorkLog/2026-12-03-shore-landing.md)
