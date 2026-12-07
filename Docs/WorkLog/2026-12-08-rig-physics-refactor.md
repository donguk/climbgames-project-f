# 채비(줄) 물리 리팩터링 — 2026-12-08

## 목표
- 떨림·덧댄 처리·상태별 예외가 쌓인 옛 줄 물리(촘촘한 줄 점을 Verlet/XPBD 로 푸는 `FishingLine`/`FishingLineBody`)를, 노드 몇 개와 그 사이 구간만 푸는 새 채비 물리로 바꾼다.
- 앞으로 참고할 설계 문서를 남기고 WorkLog·Backlog 를 이 작업부터 새로 시작한다.

## 한 일
- 순수 C# 물리 코어 `Scripts/Fishing/Rig/` 신설(별도 어셈블리): 노드·구간, XPBD 연립 풀이, 힘 모듈(중력·부력·저항·줄 하중·물고기 추진·입질 당김), 릴(잠금·드랙·프리스풀), 로드(팁 스프링·휨 정역학 표), 던지기 계획, 접촉 사건.
- 연결과 화면: `FishingRig`(생성·스텝·보간, 대기·장비 위치 조절·던지기·회수·물고기 붙이기), 보기 전용 `LineChain`/`FishingLineView`, `FishingRodBender`, `RigNodeView`.
- 게임 전환: 낚시 상태 머신·`FishingActor`·`HookedFish`·프리팹을 새 물리로 옮기고 옛 줄 코드(`FishingLine*`, `FishingBobber/Hook/Sinker`, `Component/Core/`) 삭제. 물고기는 줄 끝 노드의 질량·몸체 + 추진 힘 모듈.
- 확인: EditMode 테스트 118개 통과, `rig_test`·`02_World` 에서 측정 (대기 떨림 0.02mm 이하, 스텝 0.05~0.12ms, 로드 정지 던지기 오차 0.7~8.9%).
- 문서: `Docs/Design/rig-physics.md` 작성, `CLAUDE.md` 폴더 설명과 `physics-safety-reviewer` 대상 파일 갱신, 옛 WorkLog 삭제·Backlog 재작성.

## 결정과 이유
- 줄을 점이 아닌 "노드 사이 연결"로 다룸: 팽팽한 줄의 옆 떨림(파동 270~750 m/s)이 서브스텝(2.5ms)보다 빨라 서브스텝을 늘려도 안정되지 않음. (고르지 않은 것: 옛 구조에서 서브스텝·질량 하한 조정)
- 상태별로 섞지 않고 테스트 씬에서 완성 후 한 번에 전환. FixedUpdate 50Hz × 서브스텝 8 유지, 장비 회전은 Rigidbody·조인트 대신 구간 방향으로 계산.
- 애니메이션 던지기의 착수 오차(11~56%)는 그대로 둠: 캐릭터·애니메이션이 임시 데이터라 궤적 굽기는 과함. 비행 중 물리 로드 고정 대안도 지금은 하지 않음.

## 빠진 / 미룬 작업
- Backlog 참고 (정해야 하는 것 11개, 미룬 것 11개)

## 프레임워크 후보
- 구심 Catmull-Rom 보간(`LineSmoothing`), 물리 스텝 사이 스냅샷 보간, 디버그 OnGUI 라벨 유틸.
