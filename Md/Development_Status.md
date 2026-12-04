# 오목 개발 현황

- 기준일: 2026-12-05
- 개발 기준: 루트 `AGENTS.md`, 알고리즘 설계서 14장 구현 순서, C# 코딩 규칙 및 Unity 설계 규칙
- 현재 범위: 1단계 `Board / RenjuRules / Game / View`, 로컬 2인 대국
- AI 평가·탐색·강함 측정: 미구현

## 구현

| 파일 | 책임과 동작 |
| --- | --- |
| `Assets/Scripts/Core/GomokuBoard.cs` | 225칸, 중앙 첫 수, 교대 착수, 종료 입력 차단, 착수와 복원, 독립 스냅샷 |
| `Assets/Scripts/Core/RenjuRules.cs` | 흑 정확한 5목, 백 5목 이상, 승리 우선, 장목·사사·재귀 삼삼, 예산 중단 시 Unknown |
| `Assets/Scripts/Runtime/GomokuGame.cs` | 실제 보드 소유, 작업 스레드 판정, 게임·작업·턴·버전 문맥 확인, 재시작과 취소 및 이전 결과 폐기 |
| `Assets/Scripts/Runtime/GomokuView.cs` | 씬에 직렬화된 UI 참조 검증, 착수 버튼 입력 전달, 텍스트와 돌의 색상·활성 상태 및 마지막 수 표식 갱신 |
| `Assets/Scenes/SampleScene.unity` | Canvas, 대국판과 격자·화점·좌표, 225개 착수 칸과 돌, 상태 표시, 재시도·새 대국 버튼, Input System EventSystem |
| `Assets/UI/Fonts/MalgunGothic.ttf` | 씬의 Text 컴포넌트에 연결된 한글 폰트 |

이미지를 새로 생성하지 않고 Unity 내장 UI 원형 스프라이트와 Image·Text·Button 컴포넌트를 사용한다. 한글 표시를 위해 로컬 Windows의 맑은 고딕 폰트를 폰트 에셋으로 가져왔다. 기존 Input System과 URP 2D 및 Windows 타깃을 유지한다. 메타데이터는 Unity가 생성했다.

화면은 `Gomoku/Canvas` 아래에 Play 이전부터 저장되어 있다. `BoardPanel/Board` 아래의 `Grid`, `StarPoints`, `Coordinates`, `Intersections/Row01`부터 `Row15`까지 Hierarchy와 Inspector에서 직접 수정할 수 있다. 각 착수 칸의 `Stone/Highlight`도 미리 배치되어 있으며 빈 칸에서는 Stone이 비활성이다. `Sidebar` 아래에는 대국 상태와 버튼이 있다. 게임 실행 중 그래픽 오브젝트를 생성하거나 Painter2D로 그리지 않는다. 기존 UI Toolkit 에셋과 프로젝트 전용 `Assets/Editor` 도구는 제거했다.

사와 삼은 방향 및 구성 돌 집합으로 중복을 제거한다. 삼의 연장은 양끝이 열린 정확한 5목 완성 가능성과 연장 착수의 재귀 합법성을 확인한다. 즉시 승리 연장은 삼으로 세지 않는다. 규칙 판정에는 지역 캐시나 임의 재귀 깊이 제한을 사용하지 않는다.

사람 착수도 독립 스냅샷에서 최대 2,000ms의 협력적 예산으로 처리한다. 판정과 다음 차례의 합법수 존재 확인이 모두 완료되어야 결과 스냅샷을 적용한다. 중단·취소·거부 시 실제 보드와 차례는 바뀌지 않는다. Unknown은 금수나 합법수 없음으로 취급하지 않으며, 자동 재시도를 하지 않는다.

## 검증 근거

Unity 6000.3.23f1 에디터의 실제 Test Runner에서 실행한다. 결과 원본은 `Logs/GomokuEditModeResults.xml` 및 `Logs/GomokuPlayModeResults.xml`이며 생성 파일은 소스 변경에 포함하지 않는다.

- Edit Mode: 30건 통과, 실패 0건
- Play Mode: 4건 통과, 실패 0건
- 별도 .NET 10 하네스: 초기 순수 C# 규칙 회귀 테스트 29건 통과
- Hierarchy 전환 스크립트의 설치된 Unity DLL 참조 컴파일: 오류 0건, Inspector 할당 필드의 CS0649 경고 발생

Edit Mode는 설계서 15.2장의 합성 좌표, 추가 합성 국면 및 독립 문자열 참조기 비교를 사용한다. 추가 국면의 원본 좌표와 기대값은 `GomokuRulesTests.RuleCases`에 보관한다. 외부 엔진과 비교한 결과가 아니다.

검사 항목은 네 방향 승리, 흑백 비대칭, 5목 우선, 열린 사 중복, 같은 방향 사사, 끊어진 삼, 가짜 삼, 장목·사사·승리·재귀 삼삼으로 인한 연장 제외, 여러 연장 중 하나만 합법인 경우, 회전·반사 대칭, 경계와 행 래핑, 중앙 첫 수, 중복·범위 밖·종료 입력, 무승부 및 합법수 없음이다. 고정 시드 6개 국면은 모든 빈 칸의 흑백 판정을 참조기와 비교한다. 착수·복원 및 판정 중단·취소의 보드·차례·마지막 수·종료 상태·버전 불변도 검사한다.

추가 Edit Mode 검사는 현재 편집 씬을 보존하는 프리뷰 씬에서 Play 이전 그래픽 배치와 225개 버튼·돌·하이라이트 참조, 30개 격자선과 30개 좌표, 5개 화점, 2개 조작 버튼, Input System 연결을 확인한다.

Play Mode는 실제 씬을 로드하여 직렬화 참조, 중복 입력 잠금, 정상 턴과 버튼 재시작, 비활성화·씬 종료 시 취소, 재활성화, 이전 작업 결과 폐기를 검사했다. EventSystem의 실제 UI 레이캐스트와 포인터 클릭 이벤트로 중앙 착수가 전달되는지 확인했다. 돌을 놓아도 Hierarchy 오브젝트 개수가 변하지 않는지와 마지막 수 표식의 돌 중심 위치도 검사했다. Game View 캡처 `Logs/GomokuHierarchyPreview.png`에서 한글, 보드, 흑백 돌, 좌표와 상태 표시를 시각 확인했다. 최종 실행은 Edit Mode 30건 및 Play Mode 4건 모두 통과했다.

## 남은 단계와 검증 한계

- 설계서 2단계: 패턴 참조 구현과 평가
- 이후: 후보 생성, 기본 Negamax, Alpha-Beta, 증분 캐시, Zobrist/TT, 반복 심화, VCF/VCT 순서
- 현재 보드는 증분 평가·후보·해시 캐시가 없는 기준 구현이다. 해당 캐시의 복원 비교는 도입 단계에서 수행한다.
- 금수 참조기는 별도 구현이지만 동일 문서에 기반한다. 알려진 외부 정답 문제군으로 규칙 검증 범위를 계속 확장해야 한다.
- 재귀 판정의 할당 최소화와 성능 개선은 아직 수행하지 않았다. 제한 시간은 협력적 중단이며 엄격한 실시간 보장이 아니다.
- Windows Release 빌드 및 배포, 실제 사람 대국, AI 강함과 성능 수치는 미검증이다.
