# Elite_Gomoku_AI

Unity 6000.3.23f1 기반 렌주 기본룰 오목 게임. 로컬 2인 대국과 플레이어 돌을 선택하는 AI 대국, 설계서 7단계까지의 평가·후보·Alpha-Beta·증분 캐시·Zobrist/고정 깊이 TT 및 반복 심화·시간 제한·취소를 구현했다. 실제 AI 대국의 반복 심화는 TT를 사용하지 않으며 강함은 미검증이다.

## 실행

1. Unity에서 `Assets/Scenes/SampleScene.unity`를 연다.
2. Play를 누른다. Sidebar의 `AI 대국`을 켜고 첫 수 전에 `흑 (선공)` 또는 `백 (후공)`을 선택한다. 기본값은 흑이며, 백을 누르면 AI가 중앙 H8에 먼저 둔다. 새 대국마다 다시 선택할 수 있다. OFF에서는 기존 로컬 2인 대국이다.
3. 중앙 H8을 클릭해 흑의 첫 수를 둔다. 모드는 첫 수 이후와 판정·탐색 중 잠기며, 종료 후에는 전환할 수 있다. 금수는 이유를 표시하고 거부한다.
4. AI 대기 중에는 보드 입력이 잠긴다. AI가 착수를 확정하지 못하면 `재시도` 또는 `새 대국 시작`을 사용한다. 사람 판정 시간 초과 시에는 같은 위치 재시도나 다른 위치 선택이 가능하다.
5. `새 대국 시작`은 선택한 모드를 유지하며 진행 중 작업의 이전 결과를 폐기한다.

화면은 SampleScene의 `Gomoku/Canvas` 아래에 배치한 Unity UI 오브젝트를 사용한다. 보드·격자선·화점·좌표·225개 착수 버튼·돌·상태 표시·조작 버튼을 Play 이전부터 Hierarchy에서 편집할 수 있다. 원형 돌은 Unity 내장 UI 스프라이트를 사용하며, 이미지를 새로 생성하지 않는다. `GomokuView`는 Inspector에 연결된 UI의 표시 상태와 입력만 갱신한다.

대국판은 `Gomoku/Canvas/BoardPanel/Board`, 상태와 버튼은 `Gomoku/Canvas/Sidebar`에 있다. 돌은 `Intersections/Row08/H8/Stone`과 같이 각 착수 칸 아래에 미리 배치되어 있으며, 빈 칸에서는 비활성 상태다. 한글은 `Assets/UI/Fonts/NotoSansCJKkr-Regular.otf` 폰트 에셋을 사용한다.

## 검증

Unity의 `Window > General > Test Runner`에서 `EliteGomoku.EditModeTests` 및 `EliteGomoku.PlayModeTests`를 실행한다. 별도의 프로젝트 Editor 작업 도구는 제거했다. 테스트 캡처와 결과 파일은 Git에서 제외된 `Logs`에 저장한다.

설계 기준은 [알고리즘 설계서](Md/Gomoku_AI_Renju_Algorithm_Design.md), 구현 및 검증 범위는 [개발 현황](Md/Development_Status.md)을 참고한다.

## 개발 과정과 AI 활용 기록

[AI 사용 기록](Md/Development_Records/AI_Usage_Log.md) 한 파일에 게임 기능 구현·수정 작업만 작업 지시 대화 요약과 AI 작업 내용 요약으로 남기며, 선택한 방법과 이유 및 주요 수행 과정을 간결한 문장으로 설명한다. 기능명과 날짜를 붙인 절을 이어서 추가하며, 검증 과정과 결과는 AI 활용 기록에 포함하지 않는다.
