# Elite_Gomoku_AI

Unity 6000.3.23f1 기반 렌주 기본룰 오목 게임. 로컬 2인 대국과 설계서 14장 2단계의 패턴 참조 분류·평가 함수를 구현했다. AI 착수 탐색과 강함 검증은 후속 단계다.

## 실행

1. Unity에서 `Assets/Scenes/SampleScene.unity`를 연다.
2. Play를 누르고 중앙 H8을 클릭해 흑의 첫 수를 둔다.
3. 흑과 백이 번갈아 빈 교차점에 착수한다. 금수는 이유를 표시하고 착수를 거부한다.
4. `새 대국 시작`으로 초기화한다. 판정 시간 초과 시 같은 위치 재시도 또는 다른 위치 선택이 가능하다.

화면은 SampleScene의 `Gomoku/Canvas` 아래에 배치한 Unity UI 오브젝트를 사용한다. 보드·격자선·화점·좌표·225개 착수 버튼·돌·상태 표시·조작 버튼을 Play 이전부터 Hierarchy에서 편집할 수 있다. 원형 돌은 Unity 내장 UI 스프라이트를 사용하며, 이미지를 새로 생성하지 않는다. `GomokuView`는 Inspector에 연결된 UI의 표시 상태와 입력만 갱신한다.

대국판은 `Gomoku/Canvas/BoardPanel/Board`, 상태와 버튼은 `Gomoku/Canvas/Sidebar`에 있다. 돌은 `Intersections/Row08/H8/Stone`과 같이 각 착수 칸 아래에 미리 배치되어 있으며, 빈 칸에서는 비활성 상태다. 한글은 `Assets/UI/Fonts/MalgunGothic.ttf` 폰트 에셋을 사용한다.

## 검증

Unity의 `Window > General > Test Runner`에서 `EliteGomoku.EditModeTests` 및 `EliteGomoku.PlayModeTests`를 실행한다. 별도의 프로젝트 Editor 작업 도구는 제거했다. 테스트 캡처와 결과 파일은 Git에서 제외된 `Logs`에 저장한다.

설계 기준은 [알고리즘 설계서](Md/Gomoku_AI_Renju_Algorithm_Design.md), 구현 및 검증 범위는 [개발 현황](Md/Development_Status.md)을 참고한다.

## 개발 과정과 AI 활용 기록

[AI 사용 기록](Md/Development_Records/AI_Usage_Log.md) 한 파일에 게임 기능 구현·수정 작업만 작업 지시 대화 요약과 AI 작업 내용 요약으로 남기며, 선택한 방법과 이유 및 주요 수행 과정을 간결한 문장으로 설명한다. 기능명과 날짜를 붙인 절을 이어서 추가하며, 검증 과정과 결과는 AI 활용 기록에 포함하지 않는다.
