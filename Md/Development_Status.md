# 오목 개발 현황

- 기준일: 2026-12-05
- 최신 10단계 검증: [성능 재검증](#10단계-성능-재검증-2026-12-05) — 정확성 통과, 성능 미승인, 기본 옵션 OFF 유지
- 개발 기준: 루트 `AGENTS.md`, 알고리즘 설계서 14장 구현 순서, C# 코딩 규칙 및 Unity 설계 규칙
- 현재 범위: 1단계 로컬 2인 대국, 2단계 패턴 참조 분류·평가, 3단계 후보 생성·기본 Negamax, 4단계 Alpha-Beta·탐색 정렬, 5단계 착수·복원 증분 캐시와 LUT, 6단계 Zobrist 해시와 TT, 7단계 반복 심화·시간 제한·취소와 AI 턴 연결, 8단계 VCF 공격·방어, 9단계 VCT 공격·방어와 전술 확장 (이번 판단 보완 필수 회귀 통과)
- AI 착수 탐색: 기존 고정 깊이 API 보존, TT OFF 반복 심화와 VCF·VCT 공격·방어 및 제한 전술 확장, AI 대국에서 플레이어 흑·백 선택 연결 구현. 강함 측정은 미수행

AI 활용 이력은 [AI 사용 기록](Development_Records/AI_Usage_Log.md) 한 파일에 게임 기능 구현·수정 작업의 지시 대화와 AI 작업 내용을 문장으로 요약한다. 현재 문서는 구현·검증 범위를 관리한다. 검증 자료 보관용 폴더는 별도로 만들지 않는다.

## 구현

| 파일 | 책임과 동작 |
| --- | --- |
| `Assets/Scripts/Core/GomokuBoard.cs` | 225칸, 중앙 첫 수, 교대 착수, 종료 입력 차단, 착수와 복원, 독립 스냅샷, 거리 2 후보·방향별 패턴·잠재력 집계·즉시 승리 증분 캐시와 64비트 Zobrist 키 |
| `Assets/Scripts/Core/RenjuRules.cs` | 흑 정확한 5목, 백 5목 이상, 승리 우선, 장목·사사·재귀 삼삼, 예산 중단 시 Unknown |
| `Assets/Scripts/Core/PositionEvaluator.cs` | 65,536개 기하학적 LUT, 증분 정적 평가와 전체 재계산 참조, 합법 후속 완성점·연장에 기반한 후보 정렬 정보와 필터 없는 참조 경로 |
| `Assets/Scripts/Core/GomokuAI.cs` | 정확한 합법 후보, 선택적/완전 참조 정책, 스냅샷 기반 고정 깊이 Negamax/Alpha-Beta 및 TT OFF 반복 심화, 단일 시간·작업·누적 노드 예산, 착수 후 보드 확정과 취소 우선 |
| `Assets/Scripts/Core/ThreatSearch.cs` | 최대 24 ply의 실제 교대 VCF OR/AND 증명, 모든 합법 응수 확인, 실제 방어 착수 후 전체 상대 VCF 재탐색, 중단·예외 복원 |
| `Assets/Scripts/Core/TranspositionTable.cs` | 호출 전용 고정 슬롯 TT, 전체 키·정책 문맥, 깊이·경계·메이트 거리 정규화와 후보 힌트 |
| `Assets/Scripts/Runtime/GomokuGame.cs` | 실제 보드·모드 소유, 사람 판정과 흑·백 AI 작업, 게임·작업·턴·버전·모드 문맥 확인, 확정 보드 적용과 복구·재시도·취소 |
| `Assets/Scripts/Runtime/GomokuView.cs` | 씬에 직렬화된 UI 참조 검증, 착수 버튼 입력 전달, 텍스트와 돌의 색상·활성 상태 및 마지막 수 표식 갱신 |
| `Assets/Scenes/SampleScene.unity` | Canvas, 대국판과 격자·화점·좌표, 225개 착수 칸과 돌, 상태 표시, 재시도·새 대국 버튼과 AI 대국 모드 토글, Input System EventSystem |
| `Assets/UI/Fonts/NotoSansCJKkr-Regular.otf` | 씬의 Text 컴포넌트에 연결된 한글 폰트 |

이미지를 새로 생성하지 않고 Unity 내장 UI 원형 스프라이트와 Image·Text·Button 컴포넌트를 사용한다. 한글 표시는 공식 Noto Sans CJK 2.004 한국어판 Regular 원본 폰트를 사용한다. 동봉 LICENSE 원문은 `Assets/StreamingAssets/ThirdPartyLicenses/NotoSansCJKkr-LICENSE.txt`에 배치하여 빌드에 포함한다. 기존 Input System과 URP 2D 및 Windows 타깃을 유지한다. 메타데이터는 Unity가 생성했다.

화면은 `Gomoku/Canvas` 아래에 Play 이전부터 저장되어 있다. `BoardPanel/Board` 아래의 `Grid`, `StarPoints`, `Coordinates`, `Intersections/Row01`부터 `Row15`까지 Hierarchy와 Inspector에서 직접 수정할 수 있다. 각 착수 칸의 `Stone/Highlight`도 미리 배치되어 있으며 빈 칸에서는 Stone이 비활성이다. `Sidebar` 아래에는 대국 상태와 버튼이 있다. 게임 실행 중 그래픽 오브젝트를 생성하거나 Painter2D로 그리지 않는다. 기존 UI Toolkit 에셋과 프로젝트 전용 `Assets/Editor` 도구는 제거했다.

사와 삼은 방향 및 구성 돌 집합으로 중복을 제거한다. 삼의 연장은 양끝이 열린 정확한 5목 완성 가능성과 연장 착수의 재귀 합법성을 확인한다. 즉시 승리 연장은 삼으로 세지 않는다. 규칙 판정에는 지역 캐시나 임의 재귀 깊이 제한을 사용하지 않는다.

사람 착수도 독립 스냅샷에서 최대 2,000ms의 협력적 예산으로 처리한다. 판정과 다음 차례의 합법수 존재 확인이 모두 완료되어야 결과 스냅샷을 적용한다. 중단·취소·거부 시 실제 보드와 차례는 바뀌지 않는다. Unknown은 금수나 합법수 없음으로 취급하지 않으며, 자동 재시도를 하지 않는다.

### 2026-12-05 폰트 교체 검증

Noto Sans CJK 2.004의 `07_NotoSansCJKkr.zip`에서 Regular OTF와 LICENSE만 원문 추출했고 두 파일의 SHA-256이 ZIP 엔트리와 일치한다. Unity가 신규 메타데이터를 생성했다. SampleScene의 UGUI Text 53곳은 폰트 GUID만 교체했으며 옛 폰트 경로·GUID는 소스 검색에서 발견되지 않았다.

이번 실행: Unity 6000.3.23f1의 임시 프로젝트 복사본으로 Windows x64 빌드 성공 (`Logs/NotoFontBuild.log`). 빌드 StreamingAssets의 라이선스 원문 해시 일치. Windows 실행 화면에서 초기 한글 상태 문구, AI 대국 토글의 켜짐·꺼짐, 새 대국 버튼 표시 확인. 에디터 Play Mode는 사용자 입력 감지로 화면 조작이 차단되어 미검증이며, 재시도 버튼은 오류 복구 상태를 재현하지 않아 실제 표시 미검증. 과거 AI·규칙 검증 결과와 별개인 폰트 교체 검증이다.

## 검증 근거

Unity 6000.3.23f1 에디터의 실제 Test Runner에서 실행한다. 결과 원본은 `Logs/GomokuEditModeResults.xml` 및 `Logs/GomokuPlayModeResults.xml`이며 생성 파일은 소스 변경에 포함하지 않는다.

- 1단계 최종 Edit Mode: 30건 통과, 실패 0건
- 1단계 최종 Play Mode: 4건 통과, 실패 0건
- 별도 .NET 10 하네스: 초기 순수 C# 규칙 회귀 테스트 29건 통과
- Hierarchy 전환 스크립트의 설치된 Unity DLL 참조 컴파일: 오류 0건, Inspector 할당 필드의 CS0649 경고 발생

Edit Mode는 설계서 15.2장의 합성 좌표, 추가 합성 국면 및 독립 문자열 참조기 비교를 사용한다. 추가 국면의 원본 좌표와 기대값은 `GomokuRulesTests.RuleCases`에 보관한다. 외부 엔진과 비교한 결과가 아니다.

검사 항목은 네 방향 승리, 흑백 비대칭, 5목 우선, 열린 사 중복, 같은 방향 사사, 끊어진 삼, 가짜 삼, 장목·사사·승리·재귀 삼삼으로 인한 연장 제외, 여러 연장 중 하나만 합법인 경우, 회전·반사 대칭, 경계와 행 래핑, 중앙 첫 수, 중복·범위 밖·종료 입력, 무승부 및 합법수 없음이다. 고정 시드 6개 국면은 모든 빈 칸의 흑백 판정을 참조기와 비교한다. 착수·복원 및 판정 중단·취소의 보드·차례·마지막 수·종료 상태·버전 불변도 검사한다.

추가 Edit Mode 검사는 현재 편집 씬을 보존하는 프리뷰 씬에서 Play 이전 그래픽 배치와 225개 버튼·돌·하이라이트 참조, 30개 격자선과 30개 좌표, 5개 화점, 2개 조작 버튼, Input System 연결을 확인한다.

Play Mode는 실제 씬을 로드하여 직렬화 참조, 중복 입력 잠금, 정상 턴과 버튼 재시작, 비활성화·씬 종료 시 취소, 재활성화, 이전 작업 결과 폐기를 검사했다. EventSystem의 실제 UI 레이캐스트와 포인터 클릭 이벤트로 중앙 착수가 전달되는지 확인했다. 돌을 놓아도 Hierarchy 오브젝트 개수가 변하지 않는지와 마지막 수 표식의 돌 중심 위치도 검사했다. Game View 캡처 `Logs/GomokuHierarchyPreview.png`에서 한글, 보드, 흑백 돌, 좌표와 상태 표시를 시각 확인했다. 최종 실행은 Edit Mode 30건 및 Play Mode 4건 모두 통과했다.

## 2단계 평가 계약과 검증

`Evaluate`는 색상별 교차점의 기하학적 기여를 0~30으로 제한한 전체 재계산이다. 높은 전술 점수와 종료 점수는 정적 평가에 합산하지 않는다. `ClassifyLine`은 홀수 길이의 중앙 X를 포함하는 X·빈 칸·경계 문자열을 기하학적으로 분류하며, 합법성이나 진짜 삼의 판정 결과가 아니다.

`ScoreMove`는 초기 후보 및 후속 착수의 최종 합법성을 기존 RenjuRules에 위임한다. 같은 사의 양쪽 완성점과 같은 삼의 여러 연장을 병합하고, 전술 정렬 점수만 반환한다. 미완료이면 부분 위협 정보와 점수를 버리고 Unknown을 반환한다. 호출자의 보드와 턴을 수정하지 않는다. 이 API는 전술 분석용이므로 실제 첫 수·차례·종료 입력 제약은 기존 게임 착수 API에서 확인해야 한다.

추가 검사는 열린 사와 끊어진 사·삼, 경계, 사삼·백 사사·백 삼삼, 흑 금수 제외, 가짜 연장, 위협 중복 제거, 방향 변환, 정적 평가 상한·부호·결정성 및 중단 시 원본 불변을 포함한다. 기존 금수 참조기 차등 검사도 함께 실행한다. 결과는 `Logs/StageTwoUnityResults.xml` 및 별도 하네스의 `Logs/StageTwoChecks.log`에 저장한다.

2단계 최종 결과는 Unity 6000.3.23f1 Edit Mode 53건 통과·실패 0건이며, 별도 .NET 10 하네스는 씬 배치 검사 1건을 제외한 52건 통과·실패 0건이다. Unity 컴파일과 신규 스크립트의 메타 생성도 확인했다. 이번 변경은 순수 평가·테스트 코드이며, Play Mode 검사는 이번 단계에서 다시 실행하지 않았다. 임시 검사 실행 파일은 제거했고 `Assets/Editor` 폴더는 추가하지 않았다.

2단계 당시에는 LUT와 증분 캐시 없이 전체 재계산 기준 구현을 사용했다. 5단계에서는 이 참조 계산을 보존하고 LUT와 증분 집계를 도입했다. 전술 보상이 없는 기하학적 모양에는 보수적인 잠재력만 부여한다. 아래 5단계의 제한된 측정과 실제 대국 강함을 구분한다.

## 3단계 후보 생성과 기본 Negamax

작업 지시와 수행 내용 요약은 [3단계 AI 활용 기록](Development_Records/AI_Usage_Log.md)에 보관한다.

`GomokuAI.CollectCandidates`는 자신의 즉시 승리와 유일한 합법 차단점을 우선한다. 그 외에는 검증된 전술 공격·반격을 보존하고 거리 2 일반 후보를 루트 32개·내부 16개까지 선택한다. 같은 점수는 인덱스로 결정한다. 완전 참조 모드는 중앙 첫 수 제약을 유지하면서 거리·개수·전술 후보 축소를 해제해 전체 합법수를 생성한다. 후보가 없다는 판정은 전체 합법성 확인 후에만 반환한다. 3단계 당시에는 전체 재계산을 사용했다. 5단계부터 기하학적 파생 자료에 증분 캐시를 사용하며 최종 금수는 요청 시 판정한다. 3단계 당시 TT는 없었고, 아래 6단계에서 선택적으로 추가했다.

3단계 도입 당시 `FindBestMove`는 입력 스냅샷을 한 번 복제하고 자식 착수는 기존 `TryPlay`와 `Undo`를 사용한다. 모든 선택 후보를 탐색하는 기본 Negamax를 구현했다. 이 모드는 4단계에서도 비교 기준으로 유지한다. 승리 거리를 점수에 반영하고 깊이 경계에서도 즉시 승리와 합법수 부재를 전수 검사한다. 추가 연속 전술 확장은 후속 단계다. 원본은 바꾸지 않으며 중단된 깊이의 부분 결과는 폐기한다. 고정 깊이 1~64를 명시해 호출하며 자동 반복 심화·fallback은 아직 없다.

`GomokuAITests`는 후보·전술·독립 참조 탐색·중단/취소·종료 상태를 검사한다. 3단계 당시 Unity 6000.3.23f1 Edit Mode 최종 실행은 기존 53건과 신규 14건을 합해 67건 통과·실패 0건이며, 별도 .NET SDK 10.0.401 하네스는 씬 배치 검사 1건을 제외한 66건 통과·실패 0건이다. 열린 원본 에디터를 보존하기 위해 동일 소스의 임시 복사본에서 실행했고 두 신규 C# 파일의 SHA-256 일치를 확인했다. Unity 컴파일 및 Unity 생성 meta 2개도 확인했다. 게임 ID·작업 수명과 AI 결과 적용을 연결하는 Runtime/UI 변경은 이번에 하지 않았고 실제 사람 대 AI 대국은 아직 검증하지 않았다.

## 4단계 Alpha-Beta와 탐색 정렬

작업 지시와 수행 내용 요약은 [4단계 AI 활용 기록](Development_Records/AI_Usage_Log.md)에 보관한다.

`FindBestMove`의 기본 탐색은 `SearchAlgorithm.AlphaBeta`와 `MoveOrdering.Tactical`이다. `algorithm: SearchAlgorithm.Negamax, ordering: MoveOrdering.None`으로 가지치기와 후보 확정 이후의 추가 정렬을 끌 수 있다. 후보 범위의 `CandidatePolicy.Selective/FullReference`는 이 옵션과 별개이며, 점수 비교는 같은 후보 정책·깊이·평가에서 수행한다. FullReference+Negamax는 전체 합법수의 가지치기 없는 기준 탐색이다.

Alpha-Beta는 자식 창을 `[-beta,-alpha]`로 반전하고 착수 복원 후 컷오프한다. 정렬은 이미 확정된 후보의 순서만 바꾸며 즉시 승리·상대 승리점 차단·검증된 공격/반격 점수 순이다. 같은 정렬 점수는 인덱스 순서, 탐색 점수 동점은 먼저 찾은 최선 수를 유지한다. 경계 동점을 정확한 동점으로 오해해 다른 수로 교체하는 오류를 피한다. 모드마다 최적 착수가 다를 수 있으나 검사한 점수와 반환 착수의 실제 값은 같다. 4단계 당시 TT/PV/Killer/History는 없었다. TT는 아래 6단계에서 추가했고 나머지는 미구현이다.

이번 최종 Unity 6000.3.23f1 Edit Mode는 81건 통과·실패/스킵 0, .NET SDK 10.0.401 하네스는 씬 배치 1건을 제외한 80건 통과·실패 0이다. 기존 67건 Unity 회귀와 신규 14건을 함께 재실행했다. 두 C# 파일의 해시가 일치하는 기존 임시 검증 프로젝트에서 컴파일·검사했다. 후보·알고리즘·정렬 교차 192개 실행, 비균일 전술 국면, 깊이4의 독립 Minimax, 반환 수 값 재탐색, 후보 집합 불변, 중단·예외 주입의 작업 보드 복원을 확인했다. 신규 Assets/meta와 씬·패키지·설정 변경은 없다.

동일 i5-12500H / Windows 11 / .NET 10.0.12 Release / 전체 합법수 / 고정 깊이의 소규모 3문제 A/B에서 점수를 보존하며 기본 Negamax 대비 Alpha-Beta+정렬 노드가 517→83, 493→71, 224→44로 감소했다. 준비 실행 후 모드당 5회 측정했다. 이는 과거 실행의 요약이며 Unity 플레이어 성능·실전 강함으로 일반화하지 않는다. 화면 AI 연결·Play Mode·Release 빌드는 이번에 검증하지 않았다.
## 5단계 착수·복원 증분 캐시와 LUT

작업 지시와 반영 내용은 [5단계 AI 활용 기록](Development_Records/AI_Usage_Log.md)에 이어서 작성했다. 아래 결과는 이번 실행이며 위 단계별 수치는 과거 실행 이력이다.

`GomokuBoard`가 거리 2 돌 참조 횟수와 활성 후보 집합, 양색·4방향 패턴, 교차점 잠재력과 양색 집계 총점, 방향별 즉시 승리 비트와 승리 집합을 소유한다. 후보와 승리 집합은 고정 배열·역인덱스·swap-back으로 관리하며 집합 순서를 탐색 동점 정책에 사용하지 않는다. 착수·Undo·미완료 복원은 같은 갱신 경로를 사용한다. 복제는 모든 배열과 이력을 독립 복사한다.

패턴 LUT는 주변 ±4의 여덟 칸을 빈 칸·자기 돌·상대 돌·경계의 2비트로 인코딩한 65,536개 입력을 시작 시 한 번 생성한다. 중앙은 가상 자기 돌이며 결과는 기하학적 분류뿐이다. 착수·복원에서는 네 직선의 ±5까지만, 그중 바뀐 방향만 다시 계산한다. 중앙은 점유 상태가 바뀌므로 양색 네 방향을 모두 갱신한다. ±5는 흑 정확한 오목과 여섯째 돌의 의존 범위를 포함한다. 실제 승리 정보는 RenjuRules의 연속 길이 계산을 공유하며 LUT의 Five만으로 확정하지 않는다.

`Evaluate`는 집계 총점으로 O(1) 조회하고 `PointPotential`은 교차점 캐시를 읽는다. `EvaluateFull`·`PointPotentialFull`·문자열 `ClassifyLine`은 캐시 없는 비교 기준으로 유지한다. 후보 생성은 활성 집합과 상대 즉시 승리 집합을 참조하되 실제 후보 합법성과 위협은 RenjuRules로 확인한다. `ScoreMove`는 삼·사의 기하학적 필요조건이 없는 후보만 후속 열거를 생략하며, `ScoreMoveFull`은 이 필터 없이 기존 전체 후속 수 열거를 유지한다. 최종 금수·진짜 삼·고득점 전술 MoveInfo는 지역 캐시에 저장하지 않는다. Unknown도 저장하지 않는다. 5단계 당시 Zobrist와 TT는 후속 6단계 범위로 남겼다.

### 이번 정확성 검증

- Unity 6000.3.23f1 Edit Mode: 93건 통과, 실패·스킵 0. 기존 81건과 신규 12건을 실행했다. 원본은 `Logs/StageFiveUnityResults.xml`, 컴파일·실행 로그는 `Logs/StageFiveUnity.log`다.
- Unity Play Mode: 기존 씬의 입력·재시작·취소·늦은 결과 폐기 회귀 4건 통과, 실패·스킵 0. 원본은 `Logs/StageFivePlayModeResults.xml`과 `Logs/StageFivePlayMode.log`다.
- .NET SDK 10.0.401 / .NET 10.0.12 Release: 씬 배치 검사 1건을 제외한 92건 통과, 실패 0. `dotnet run --project Temp/StageOneChecks/RulesChecks.csproj -c Release --no-restore`로 실행했고 원본은 `Logs/StageFiveChecks.log`다.

원본 프로젝트는 Unity 시작 직후 종료되어 기존 생성 폴더 `Temp/StageThreeUnity`에 변경한 소스를 동기화해 실제 Unity 컴파일과 Test Runner를 실행했다. 변경한 C# 6개 파일의 SHA-256이 원본과 일치함을 확인했다. 새 Assets·meta, 씬·패키지·프로젝트 설정 변경은 없다.

LUT 65,536개 입력을 문자열 참조와 전수 비교하고 반사를 검사했다. 비대칭 경계 국면을 보드 회전·반사 8종으로 검사했다. 시드 501·502·503으로 각각 최대 60수의 합법 착수와 전부 Undo를 실행하고, 매 단계 및 복제·복제 Undo에서 모든 칸의 주변 참조 횟수·후보 집합·양색 네 방향 패턴·잠재력·양색 총점·최종 평가·즉시 승리 집합을 전체 재계산과 비교했다. 즉시 승리 집합은 LUT를 쓰지 않는 독립 렌주 참조기와 대조했다. 불일치는 없었다.

추가로 네 방향의 ±5 갱신, 흑 장목과 백 승리 비대칭, 교차 방향 승리 우선, 밀집·경계 국면, 중복·범위 밖·금수·종료 입력, 취소, 백 착수 후 흑 합법수 확인의 모든 작업 예산 중단 지점, 기존 자식 탐색 예외 주입의 캐시 복원을 검사했다. 시드 506의 빈 보드와 무작위 국면 및 합성 전술에서 LUT 필터와 전체 전술 열거의 판정·위협 수·완성점 수·정렬 점수를 비교했다. 기존 완전 참조 Minimax의 말단 평가는 `EvaluateFull`을 사용하며 Alpha-Beta·정렬·후보 정책별 점수 회귀도 통과했다. 5단계 당시 해시는 미구현이었으므로 당시 비교 대상이 아니었다.

### 이번 제한된 성능 측정

기준은 변경 전 커밋 `d0fa87baaee8b3dc792cdd10abf6e1e407440067`과 이번 작업 소스다. 동일 Intel Core i5-12500H / Windows 11 build 26300 / .NET SDK 10.0.401·런타임 10.0.12 / Release / 단일 스레드 / `DOTNET_TieredCompilation=0`에서 측정했다. 렌주 중앙 첫 수·승리 우선 규칙과 시간·작업 한도 없는 예산을 양쪽에 동일 적용했다. Unity 플레이어 측정이 아니다.

시드 5050의 `Random`으로 중앙 첫 수 후 `TryPlay`를 반복해 15수 국면을 만들고, 처음 발견한 Legal 칸으로 착수·평가·Undo를 반복했다. 깊이 3 탐색 국면은 `((x + 2*y) % 4 < 2)`로 흑백을 채운 뒤 시드 4107로 서로 다른 6칸을 비웠으며 백 차례·FullReference·AlphaBeta·Tactical 정렬을 사용했다. 각 작업은 표의 반복 횟수만큼 준비 실행 후 독립 5회 측정했다. 매 표본 전 GC 수집을 수행했으며 아래 시간은 반복 묶음의 중앙값, 괄호는 최댓값이다. 할당은 같은 표본의 반복 묶음 총량이며 측정용 Stopwatch 40B와 탐색 결과 출력 등 하네스 비용을 포함한다.

| 작업 / 표본당 반복 | 변경 전 ms (최대) | 이번 ms (최대) | 변경 전 → 이번 할당 B |
| --- | ---: | ---: | ---: |
| 평가 / 1,000회 | 16.9084 (18.4094) | 0.0028 (0.0028) | 26,584,040 → 40 |
| 착수·평가·Undo / 200회 | 3.6148 (3.6347) | 0.8987 (1.1409) | 5,728,040 → 160,040 |
| 복제 / 1,000회 | 0.2945 (0.4282) | 0.8600 (2.8687) | 7,544,040 → 16,720,040 |
| 전체 합법수 깊이 3 탐색 / 1회 | 5.6017 (5.7791) | 1.3986 (1.8360) | 8,812,296 → 383,800 |

양쪽 탐색은 모두 Completed·점수 0·착수 73·45노드·완료 깊이 3이며 전체 작업 체크섬도 -130800으로 같았다. 이 국면에서는 평가와 탐색 비용이 줄었지만 캐시 배열을 복사하는 Clone 비용과 할당은 증가했다. 탐색 노드마다 복제하지 않는 구조를 유지하며 다른 국면·Unity Release 플레이어 성능이나 AI 강함으로 일반화하지 않는다. 5개 표본은 사고 시간 P95 보장이나 실전 승률 근거가 아니다.

하네스는 기존 생성 폴더 용도의 `Temp/StageFiveBenchmark/Program.cs`와 `Bench.csproj`이며 별도 검증 자료 폴더를 만들지 않았다. `BaseCore`는 위 커밋의 Core 소스를 `git show`로 추출한 것이다. `DOTNET_TieredCompilation=0`을 설정하고 `dotnet build Temp/StageFiveBenchmark/Bench.csproj -c Release --no-incremental -p:CoreRoot=BaseCore` 후 DLL에 `baseline` 인수를 주어 실행했다. 이어 같은 명령에서 CoreRoot 옵션을 빼고 빌드해 `incremental` 인수로 실행했다. 원시 5개 표본·225칸 입력·결과는 `Logs/StageFiveBaselineBenchmark.log`와 `Logs/StageFiveIncrementalBenchmark.log`, 빌드 출력은 `Logs/StageFiveBenchmarkBuild.log`에 남겼다. Temp·Logs는 생성물로 Git에 포함하지 않는다.

## 6단계 Zobrist 해시와 TT (2026-12-05)

작업 지시와 반영 내용은 [6단계 AI 활용 기록](Development_Records/AI_Usage_Log.md#zobrist-해시와-tt-2026-12-05)에 기록했다. 아래는 이번 실행 결과이며 위 1~5단계 수치와 실행 환경은 과거 이력이다. 첨부 지시서 기준 HEAD `c7da54d`와 현재 코드의 전제가 일치하고 6단계가 미구현인 것을 확인한 뒤 작업했다.

### 구현 범위와 점수 계약

- 보드 키는 지정된 SplitMix64 초기 상태와 생성 순서의 돌 450개·백 차례·렌주 중앙 첫 수 문맥으로 구성한다. 착수와 단일 복원 경로에서 같은 키를 XOR하고, Clone은 키를 복사하며 FromPosition과 빈 보드만 전체 계산한다. `RecomputeZobristKey`는 실제 돌과 차례만 읽는 테스트 비교 경로다.
- `FindBestMove` 마지막 선택 인자 `useTranspositionTable = false`로 기존 호출과 기본 동작을 유지한다. Alpha-Beta의 on 호출마다 독립 테이블을 생성하며 off와 Negamax는 테이블을 만들거나 조회하지 않는다. 보드·AI 인스턴스나 정적 필드에 테이블을 남기지 않는다.
- 524,288개 고정 슬롯의 전체 64비트 키와 규칙/오프닝·평가·후보 버전, 후보 정책, 루트/내부, 정렬, 거리·상한, 확장 없음·예산 0 문맥을 비교한다. 깊이 우선 교체와 동깊이 Exact 보존, Occupied로 키 0 저장, 메이트 거리 정규화, 센티널 저장 거부를 적용한다.
- 루트는 TT 점수로 건너뛰지 않는다. 내부 FullReference는 같은 남은 깊이의 Exact 또는 기존 창의 컷오프를 증명하는 Lower/Upper만 사용한다. 그 외 경계로 창을 좁히지 않는다. Selective는 점수 재사용 없이 확정 합법 후보 안의 수를 Tactical 정렬 후 앞으로 옮기는 힌트만 허용한다. None은 순서를 유지한다.
- 자식의 finally 복원과 저장 직전 예산 확인을 거친 완료 노드만 저장한다. 중단·취소·예외는 부분 착수와 점수를 폐기한다. 호출 종료 시 숫자 진단만 복사하고 테이블은 남기지 않는다. 반복 심화, 시간 정책, Runtime/UI, 규칙·평가·후보 기준은 변경하지 않았다.

### 이번 정확성 검증

| 실행 | 실제 결과 | 원본 근거 |
| --- | --- | --- |
| Unity 6000.3.23f1 컴파일·Edit Mode | 116건 통과, 실패·스킵 0; 기존 93건 + 신규 23건 | `Logs/StageSixEditModeResults.xml`, `Logs/StageSixEditMode.log` |
| Unity 6000.3.23f1 Play Mode | 기존 4건 통과, 실패·스킵 0 | `Logs/StageSixPlayModeResults.xml`, `Logs/StageSixPlayMode.log` |
| .NET SDK 10.0.402 / 10.0.13 Release 보조 검사 | 115건 통과, 실패·스킵 0; Unity 씬 직렬화 1건 제외 | `Logs/StageSixDotNetResults.xml`, `Logs/StageSixDotNet.log` |

원본의 기존 설정 변경과 실행 중인 Editor를 보존하기 위해 `Temp/StageSixUnity`에 Assets·Packages·ProjectSettings를 복사하고 검증했다. 변경 C# 5개의 원본·복사본 SHA-256 일치 근거는 `Logs/StageSixSourceHashes.json`이다. 신규 meta 2개는 이 Unity가 생성한 파일을 복사했다. 원본의 기존 `ProjectSettings/EditorBuildSettings.asset`와 `ProjectSettings/ProjectSettings.asset`은 시작 시 해시와 동일하며, 그 밖의 허용 목록 밖 추적 파일은 변경하지 않았다.

실행 명령은 아래와 같다. Unity는 PowerShell `Start-Process -WindowStyle Hidden`으로 실행했으며 제한 환경에서 로그 없이 종료되는 문제 때문에 실행 권한을 확장했다. Unity 결과를 별도 .NET 결과로 대체하지 않았다.

```powershell
$unity = 'C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe'
# 아래 인수로 Start-Process 실행, 모든 상대 경로는 저장소 루트 기준
& $unity -batchmode -nographics -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform EditMode -assemblyNames EliteGomoku.EditModeTests -testResults "$PWD/Logs/StageSixEditModeResults.xml" -logFile "$PWD/Logs/StageSixEditMode.log"
& $unity -batchmode -nographics -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform PlayMode -assemblyNames EliteGomoku.PlayModeTests -testResults "$PWD/Logs/StageSixPlayModeResults.xml" -logFile "$PWD/Logs/StageSixPlayMode.log"
dotnet run --project Temp/StageSixChecks/Checks.csproj -c Release --no-restore
```

- H1: 명세 순서의 빈 보드·중앙·백 착수 고정 키, 차례 차이, 합법 순서 교환, Clone·복제 Undo·전체 Undo를 확인했다.
- H2: 시드 601·602·603에서 최대 60수 또는 종료까지 매 착수·역순 Undo의 해시·진행 상태와 기존 전체 재계산/독립 참조 기반 후보·패턴·집계 검사를 수행했다. 원본·복제에 다른 착수를 적용하는 키 독립성도 확인했다.
- H3: 범위 밖·중복·흑 금수·종료 후 입력, 가상 규칙·전술 질의, 취소, 백 착수 후 흑 합법수 확인의 모든 예산 중단 지점에서 해시와 상태를 검사했다. 기존 자식 예외 주입 회귀에도 해시 검사를 추가했다.
- T1~T2: 키 0·빈 슬롯·같은 슬롯의 다른 키, 깊이·Exact 교체, 문맥 구성 요소별 불일치, 깊이 불일치, Exact/Lower/Upper의 경계 포함 여부, 양음 메이트 거리와 일반 값·센티널을 검사했다.
- T3~T4: Selective 힌트의 후보 집합·상대 순서 보존과 점수 컷오프 0, None 순서 불변, 금수·후보 밖·다른 문맥 힌트 무시를 확인했다. 흑/백·양 후보 정책·양 정렬·TT on/off의 작은 국면과 즉시 승리·유일 방어·금수 방어점의 승리 반격을 비교했다. FullReference는 기존 독립 Minimax, Selective는 같은 후보의 가지치기 없는 참조와 비교하고 반환 착수도 재평가했다.
- T5: 전이 국면은 모든 칸을 `((x+2*y)%4<2)`이면 흑, 아니면 백으로 채우고 `37,73,103,115,147,199`를 비운 백 차례·깊이 5다. 합법 경로 `37→73→103→115`와 `103→73→37→115`가 종료 없이 같은 돌·차례·해시로 만나는 것을 고정했다. 실제 탐색은 조회 57·적중 10·동일 깊이 내부 점수 컷오프 10이며 off 121노드와 on 91노드의 결과·반환 착수 가치가 일치했다.
- T6: 시간·작업 예산, 취소, 공개 Error 예외 주입, 자식 예외·작업 중단의 작업 보드·턴·해시 복원과 미완료 결과의 착수 -1·완료 깊이 0을 확인했다. 중단 루트 항목 미저장과 새 호출의 동일 진단 재현, 종료·합법수 없음의 조회·저장 생략도 검사했다.

### 이번 TT off/on 제한 측정

동일 AMD Ryzen 7 9800X3D / Windows build 10.0.26300 / x64 / .NET SDK 10.0.402·런타임 10.0.13 / Release / 단일 스레드 / `DOTNET_TieredCompilation=0`에서 비교했다. CPU·SDK 원본은 `Logs/StageSixMachine.log`다. 렌주 중앙 첫 수 규칙, 백 차례·FullReference·AlphaBeta·Tactical과 시간·작업 한도 없는 RuleBudget을 동일 적용했다. 5단계와 다른 머신/런타임이므로 과거 시간과 직접 비교하지 않는다.

5단계의 밀집 깊이 3 국면은 반복 무늬에 시드 4107로 여섯 칸을 비운 동일 입력이며 T5는 그 입력의 깊이 5다. 각 깊이·모드별 준비 실행 1회 후 off/on 교대로 5회씩 실행했다. 표본 전 GC 수집은 측정 밖이며 한 번의 `FindBestMoveWithDiagnostics` 전체를 시간·현재 스레드 관리 할당 범위로 삼았다. 보드 복제·RuleBudget·TT 할당·숫자 진단을 포함하고 결과 출력은 제외했다. 실행 중인 검증용 Unity가 끝난 뒤 측정했다.

| 깊이 / TT | 시간 중앙값 ms (최대) | 관리 할당 B | 노드 / NPS 중앙값 | 적중/조회 (적중률) | 점수 컷오프 |
| --- | ---: | ---: | ---: | ---: | ---: |
| 3 / off | 1.1039 (1.2193) | 383,112 | 45 / 40,764.6 | 0/0 (조회 없음) | 0 |
| 3 / on | 1.2648 (1.6328) | 17,160,416 | 45 / 35,578.7 | 0/17 (0.00%) | 0 |
| 5 / off | 2.0322 (2.2956) | 603,544 | 121 / 59,541.4 | 0/0 (조회 없음) | 0 |
| 5 / on | 1.6928 (2.3204) | 17,303,808 | 91 / 53,757.1 | 10/57 (17.54%) | 10 |

모든 표본은 Completed·점수 0·착수 73이며 완료 깊이는 입력 깊이와 같았다. 할당량은 각 모드의 5개 표본에서 동일했고 NPS는 표본별 값의 중앙값이다. 기본 TT의 실제 관리 Entry 크기는 32B, 배열 자료 영역은 16,777,216B(16MiB)다. 배열·테이블 객체 헤더는 이 자료 영역 값에서 제외하지만 위 탐색 할당량에는 포함한다. off는 테이블 메모리 0이다. 이 표본의 노드 감소나 시간으로 P95 2초·승률·실전 강함·다른 국면의 성능 향상을 보장하지 않는다.

```powershell
$env:DOTNET_TieredCompilation = '0'
dotnet build Temp/StageSixBenchmark/Bench.csproj -c Release --no-restore --no-incremental
dotnet Temp/StageSixBenchmark/bin/Release/net10.0/EliteGomoku.EditModeTests.dll
```

원시 20개 표본·225칸 입력·검색 설정은 `Logs/StageSixBenchmark.log`, 빌드 출력은 `Logs/StageSixBenchmarkBuild.log`에 있다. 원시 4수 경로 탐색 근거는 `Logs/StageSixFixture.log`다. 실행 도구는 이미 무시되는 `Temp/StageSixChecks`와 `Temp/StageSixBenchmark` 안에만 두고 검증 자료 폴더나 추적 기록 파일을 추가하지 않았다.

필수 H1~H3·T1~T6와 Unity 두 테스트 어셈블리 및 A/B 측정의 실패·미실행 항목은 없다. 6단계 완료 기준인 동일 고정 깊이의 TT on/off 결과와 반환 착수 가치 일치를 확인했다. Unity Windows Release 플레이어 성능, 실제 사람 대국과 강함·P95 목표는 이번 단계의 필수 검증 밖이므로 실행하지 않았으며 미검증으로 남긴다. 후속은 7단계이며 이번에 구현하지 않았다.

## 7단계 반복 심화·시간 제한·취소와 AI 턴 연결 (2026-12-05)

### 이번 구현과 계약

작업 시작 HEAD는 지시서의 기준인 `4afd72e773b1e6b002c5be2a50294ba8afc3b9a1`이고 시작 작업 트리는 깨끗했다. 이번 기능 이력은 [AI 사용 기록](Development_Records/AI_Usage_Log.md#반복-심화시간-제한취소와-ai-턴-연결-2026-12-05)에 연결한다. 앞의 1~6단계 검증은 과거 실행이며 아래 수치는 이번 실행이다.

- `FindTimedMove`는 Selective + AlphaBeta + Tactical + TT OFF다. 하나의 RuleBudget과 토큰·경과 시간·작업 한도 및 누적 노드 수를 스냅샷 준비부터 모든 반복과 결과 보드 확정까지 공유한다. 목표 1,800ms 이후 새 깊이를 시작하지 않고 최대 2,000ms에서 협력적으로 중단한다. 깊이는 남은 빈 칸 이하로 제한한다.
- 중앙 또는 좌표 인덱스 순서의 검증된 기본수를 보관한다. 검색과 같은 예산의 착수 후 스냅샷 확정이 모두 끝난 반복만 결과를 교체한다. 첫 반복에는 이전 깊이 힌트가 없고, 이후에는 직전 완료 수가 현재 루트 후보에 포함될 때만 순서를 옮긴다. 기존 고정 깊이 API와 TT on/off 정책은 유지했다.
- 7단계 당시 깊이 0 Completed는 점수 0의 검증된 기본수다. 8단계부터는 Source로 기본수와 VCF를 구분한다. 기본수도 없으면 Unresolved, 전수 검사 결과 합법수가 없으면 NoLegalMove, 원래 종료/만석이면 Terminal이다. 취소는 확정 착수보다 우선하며 예외는 기존 착수 없이 Error와 원인을 반환한다.
- GomokuGame이 모드와 실제 보드 및 작업 수명을 소유한다. AI는 독립 작업에서 확정한 NextBoard만 반환하며 활성 객체·게임/요청 ID·버전·수·색·모드·빈 칸·판정·착수 후 문맥을 검사한 뒤 한 번 교체한다. 메인 스레드 AI 적용 경로에는 TryPlay/IsLegal이 없다.
- 직렬화된 Sidebar 토글은 초기 OFF이며 ON에서는 사람 흑·AI 백이다. 첫 수 이후와 작업 중에는 잠기고, 새 대국은 모드를 유지한다. AI 대기/복구에서는 보드를 잠그고 새 대국을 유지하며, 복구 재시도만 새 독립 작업을 시작한다. 취소된 과거 결과와 finally는 새 작업의 보드·UI·입력 상태를 변경하지 않는다. 신규 테스트 meta는 검증용 Unity가 생성한 파일을 복사했다.

### 이번 실제 검증

| 실행 | 실제 최종 결과 | 원본 근거 |
| --- | --- | --- |
| Unity 6000.3.23f1 컴파일·EliteGomoku.EditModeTests | 126건 통과, 실패·스킵 0 (기존 116 + 신규 10) | `Logs/StageSevenEditModeResults.xml`, `Logs/StageSevenEditMode.log` |
| Unity 6000.3.23f1 EliteGomoku.PlayModeTests | 12건 통과, 실패·스킵 0 (기존 4 + 신규 기능 7 + 측정 1) | `Logs/StageSevenPlayModeResults.xml`, `Logs/StageSevenPlayMode.log` |
| .NET SDK 10.0.402 / .NET 10.0.13 Release 보조 검사 | 125건 통과, 실패·스킵 0; Unity 씬 직렬화 1건 제외 | `Logs/StageSevenDotNetResults.xml`, `Logs/StageSevenDotNet.log`, `Logs/StageSevenDotNetEnvironment.log` |

- E1: 흑/백의 밀집·즉시 승리·유일 방어 국면에서 깊이 1·2·3의 완료 깊이·점수·착수 가치와 합법성 및 착수 후 보드를 기존 고정 깊이와 비교했다. 원본 돌·턴·버전·해시·증분 캐시 불변도 확인했다.
- E2: 고정 밀집 백 국면, 최대 깊이 3에서 maxChecks=1은 기본수 전 Unresolved다. 기본수 후 83, 루트 검색 완료 후 3,626, 착수 후 보드 준비 후 3,666에서 예산을 제한하면 모두 이전 기본수 Completed/0을 보존했다. 깊이 1의 누적 7노드 한도와 8노드에서 높은 반복 중단은 모두 깊이 1 결과를 보존했다. 실제 카운트는 Edit Mode XML의 TestContext 원문에도 있다. Sleep이나 장치 속도는 이 경계를 결정하지 않는다.
- E3: 사전·기본수 후·완료 깊이 후 취소, 작업 한도와 취소의 동시 경계, 기본수/완료 깊이 후 예외, 종료·만석·전체 금수와 미완료 구분 및 잘못된 인자 거부를 확인했다.
- E4: 실제 32개 루트 후보의 집합·상한·힌트 외 상대 순서를 보존했다. 기존 6단계 TT on/off·독립 참조 탐색·자식 예외/중단 복원 회귀도 전체 실행에 포함했다.
- P1: 실제 SampleScene EventSystem의 레이캐스트와 포인터 클릭으로 OFF의 두 사람 착수, 토글 ON, 중앙 흑 한 수와 자동 백 한 수 및 흑 차례 복귀를 확인했다. 토글과 라벨·보드 직렬화 참조, 첫 판정 중 토글 잠금, 모드 유지 재시작을 확인했다.
- P2: 완료 신호로 대기시킨 AI에서 클릭·직접 호출·중복 재시도를 차단했다. Unresolved·Error·문맥 불일치·예기치 않은 Terminal/NoLegalMove·작업 예외 모두 실제 보드/백 턴을 보존하고 복구 UI를 표시했다. 재시도는 새 작업 하나만 생성하며 복구 중 재활성화는 자동 재시도하지 않는다.
- P3: AI 대기 중 새 대국·비활성화/재활성화·씬 교체 후 예전 결과를 제어된 순서로 반환해 새 작업의 UI·입력 잠금·보드 불변과 토큰 취소를 확인했다. 사람 승리 뒤에는 AI가 시작되지 않으며 종료 입력 거부와 종료 후 모드 전환도 확인했다.

초기 Unity 제한 실행은 로그 없이 종료되어 같은 Temp 복사본 실행 권한을 확장했다. 첫 컴파일의 테스트 Object 이름 충돌은 수정했고, 첫 Play Mode는 10/11 통과로 Sidebar 포인터가 실패했다. 기존 16:9 기준 씬에 맞춰 검증용 Game View의 16:9 표시 항목을 선택한 뒤 11/11 통과했고, 최종 보강 소스는 위 126/12 통과다. 첫 Play 실패 원본은 `Logs/StageSevenPlayModeFirstResults.xml`·`Logs/StageSevenPlayModeFirst.log`, 중간 통과는 `Logs/StageSevenPlayModeSecondResults.xml`·`Logs/StageSevenPlayModeSecond.log`에 보존했다. 초기 컴파일 실패 로그는 재실행에서 덮어써 별도 원본을 보존하지 못했다. 보조 환경 조회의 `dotnet --info`는 Service Control Manager 접근 제한으로 실패하여 `dotnet --version`과 `dotnet --list-runtimes`로 SDK/런타임을 기록했다. 테스트 실행 실패와는 별개다.

검증은 기존 가져오기 캐시가 있는 `Temp/StageSixUnity`에 허용된 최종 소스와 씬·테스트를 동기화하여 수행했다. 원본 프로젝트 설정에는 최종 변경이 없다. 마지막 범위 점검에서 ShaderGraphSettings.asset에 내용 차이 없는 LF 변경 표시가 나타나 시작 상태의 CRLF로 복원했고 허용 목록 밖 변경이 사라진 것을 확인했다. 최종 8개 코드·씬·테스트·신규 meta의 원본/검증 복사본 SHA-256 일치는 `Logs/StageSevenSourceHashes.json`에 있다. 최종 Play Mode는 작은 토큰 캡처·요청 타이머 위치 수정과 테스트 공백 정리까지 포함하여 전체 컴파일·실행했다. 전체 원본/복사본 대조에서 ProjectSettings.asset와 ShaderGraphSettings.asset의 바이트 차이는 줄바꿈/인코딩 차이뿐이며 `git diff --no-index` 내용 차이는 없었다. 원본 Assets·Packages의 다른 내용 차이는 없었다.

실행 명령 (PowerShell Start-Process -WindowStyle Hidden, 상대 경로는 저장소 루트 기준):

```powershell
$unityPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe'
# 각 인수 목록으로 Start-Process 실행, 두 Unity 실행은 순차 실행
& $unityPath -batchmode -nographics -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform EditMode -assemblyNames EliteGomoku.EditModeTests -testResults "$PWD/Logs/StageSevenEditModeResults.xml" -logFile "$PWD/Logs/StageSevenEditMode.log"
& $unityPath -batchmode -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform PlayMode -assemblyNames EliteGomoku.PlayModeTests -testResults "$PWD/Logs/StageSevenPlayModeResults.xml" -logFile "$PWD/Logs/StageSevenPlayMode.log"
dotnet run --project Temp/StageSevenChecks/Checks.csproj -c Release --no-restore
git diff --check
git status --short
```

### 이번 Unity TT OFF 시간 측정

AMD Ryzen 7 9800X3D 8-Core Processor / Windows 11 build 10.0.26300 / Unity 6000.3.23f1 Windows x64 Editor Mono / batchmode Play Mode Test Runner다. Release 플레이어나 별도 .NET 시간 측정이 아니다. 모든 표본은 target=1800ms, maximum=2000ms, maxDepth=16, maxNodes=maxChecks=long.MaxValue, Selective + AlphaBeta + Tactical + TT OFF다. 깊이 상한은 빈 칸 수로 다시 제한한다.

각 입력에서 첫 측정 호출 1회(cold-first-fixture), 준비 1회(warmup), 준비 후 5회(warm1~5)를 실행했다. 여기의 냉간은 해당 입력의 첫 측정 호출이며 프로세스 재시작·LUT 초기화를 분리한 냉간 측정은 아니다. 입력·차례·21개 전체 표본의 상태·깊이·노드·기본수 여부·중단 원인은 `Logs/StageSevenUnityBenchmark.log`와 Play Mode XML의 `StageSevenTimedMeasurements` 출력에 남겼다.

- empty: 225칸 빈 보드, 흑 차례. 사람 첫 수 규칙상 Runtime AI 요청이 없으므로 작업 스레드의 Core만 측정하고 요청→적용 시간은 해당 없음(-1)이다.
- middle: 중앙부터 인덱스 `112,113,97,127,98,126,81,141,95,129,65`를 교대로 합법 착수한 11수·백 차례다.
- dense4107: 모든 칸을 `(x+2*y)%4<2`이면 흑, 아니면 백으로 채운 뒤 `37,73,103,115,147,199`를 비운 기존 6단계 시드 4107 국면, 백 차례다.

작업 시간은 Task.Run 진입부터 엔진 결과 반환까지다. middle/dense의 요청→적용은 GomokuGame 요청 진입의 스냅샷 준비 전부터 메인 스레드 NextBoard 교체와 UI 갱신 후까지다. 이 두 국면은 비직렬화된 측정 연결점으로 같은 실제 엔진과 토큰을 호출하며 실제 게임의 적용·표시 경로를 거친다. 연결점 없는 기본 엔진 경로는 P1에서 별도로 검증했다.

| 입력 | 첫 호출 작업 / 적용 ms | 준비 후 작업 중앙값 (최대) ms | 준비 후 요청→적용 중앙값 (최대) ms | 완료 깊이 / 준비 후 노드 범위 | 중단 원인 |
| --- | ---: | ---: | ---: | ---: | --- |
| empty | 2002.339 / 해당 없음 | 2000.083 (2000.150) | 해당 없음 | 4 / 3519~3793 | MaximumTime |
| middle | 2000.399 / 2002.246 | 2000.067 (2000.111) | 2002.091 (2002.437) | 2 / 1683~2060 | MaximumTime |
| dense4107 | 16.193 / 17.456 | 15.451 (17.073) | 16.362 (18.324) | 6 / 396~396 | DepthLimit |

21개 표본 모두 Completed이고 깊이 0 기본수 사용은 없었다. 최대 시간 중단에서 이미 확정된 마지막 완료 깊이를 반환했다. 2,000ms를 조금 넘는 실제 경과 시간은 OS 스케줄링·GC·협력적 검사 지점의 영향을 포함하며 하드 실시간 보장이 아니다. 5회 표본으로 P95 2초·승률·실전 강함이나 기존 버전 대비 성능 향상을 주장하지 않는다.

### 미실행 및 남은 범위

7단계의 E1~E4·P1~P3와 Unity 두 어셈블리 및 지정 세 국면 측정은 위 범위에서 실행했으며 최종 실패·스킵은 없다. Unity Windows Release 플레이어 빌드·배포, 사람이 직접 조작하는 수동 장치 대국, 프로세스 재시작 냉간 성능·P95·승률·강함은 실행하지 않았다. 빈 보드의 Runtime AI 요청→적용은 사람 흑 첫 수 계약상 해당 없음이다. 기존 화면의 다른 종횡비 대응은 수정하지 않았으며 포인터 회귀는 16:9에서 수행했다. 7단계 당시에는 8단계 VCF/VCT·전술 확장 및 커밋·푸시·PR을 수행하지 않았다.

## 8단계 VCF 공격·방어 (2026-12-05)

작업 요약은 [VCF 공격·방어 AI 활용 기록](Development_Records/AI_Usage_Log.md#vcf-공격방어-2026-12-05)에 연결한다. 시작 HEAD는 지시서의 `8ddf8576c9ad155b0d62a55e41b0fb7f55d93951`이며 시작 변경은 없었다. 이번 작업은 허용한 코드 3개·테스트 3개·현황/활용 기록 2개와 Unity 생성 신규 meta 2개에 한정했다. Runtime·UI·씬·프로젝트 설정과 규칙 판정 로직은 변경하지 않았다.

### 구현 계약

- ThreatSearch는 고정 공격자와 최대 24 ply(남은 빈 칸 이하)를 사용한다. 종료를 깊이보다 먼저 처리하며 진행 국면 깊이 0은 NotProven이다. 즉시 승리 후보는 실제 TryPlay로 우선 확인하고, 나머지 공격은 착수 후 공격자의 합법 완성점이 존재하는 수만 허용한다. 방어는 즉시 승리 반격과 모든 합법 응수를 전수 확인한다. 두 완성점이나 경로 하나만으로 증명을 단축하지 않는다.
- 성공·실패·Unknown·취소·예외에서 모든 자식의 finally/Undo로 보드·턴·결과·버전·해시·증분 캐시를 복원한다. 반환 직전에도 공유 마감과 취소를 재확인한다. 위협 캐시와 TT는 사용하지 않는다.
- FindTimedMove는 기존 동일 RuleBudget·Stopwatch·토큰·작업 카운트·누적 노드를 사용한다. 기본수 확보 후 자기 공격 → 상대 차례의 가상 확인 → 실제 내 수 이후 상대 전체 VCF 재탐색 순서다. 가상 보드는 실제 패스나 적용에 사용하지 않는다. 상대 NotProven은 이 깊이의 재증명 부재이며 일반적인 안전이나 무승부가 아니다.
- VCF 구간은 min(전체 마감, 진입 시각 + floor(최대 시간/4)) 안에 한정한다. 기본 전체 2,000ms에 별도 시간을 더하지 않는다. finally에서 구간 마감만 제거하며 하위 마감 중단 후 남은 전체 예산으로 반복 심화를 계속한다. 준비된 자기 VCF → 확인한 방어 → 마지막 완료 반복 → 기본수 순서다. 취소는 모두 폐기하며 예외는 원인을 보존한 Error다.
- 결과 Source는 None/Fallback/Iterative/VcfWin/VcfDefense다. VCF는 Completed, 일반 탐색 완료 깊이 0, 점수 0이며 착수 후 NextBoard까지 같은 구간에서 준비한 결과만 사용한다. VCF OFF는 기존 깊이·점수·착수 가치와 예산 경계 경로를 보존하고 FindBestMove는 VCF를 호출하지 않는다.

### 최종 실제 실행

| 실행 | 실제 결과 | 원본 |
| --- | --- | --- |
| Unity 6000.3.23f1 컴파일 / EliteGomoku.EditModeTests 전체 | 143건 통과, 실패·스킵 0 | `Logs/StageEightEditModeResults.xml`, `Logs/StageEightEditMode.log` |
| Unity 6000.3.23f1 EliteGomoku.PlayModeTests 전체 | 13건 통과, 실패·스킵 0 | `Logs/StageEightPlayModeResults.xml`, `Logs/StageEightPlayMode.log` |
| .NET 10 Release 보조 실행 | 142건 통과, 실패·스킵 0. 마지막 반환 직전 Check와 참조 만석 처리 보강 전 중간 소스의 보조 결과이며 Unity 최종 실행과 구분 | `Logs/StageEightDotNetResults.xml`, `Logs/StageEightDotNet.log` |

- V1: 흑/백 즉시 승리(깊이 1), 열린 사(깊이 3), 진행 국면 깊이 0, 다중 사의 깊이 3 NotProven / 깊이 5 ProvenWin과 반환 첫 수를 독립 참조로 재생했다. 다중 사는 흑 (0,7), 백 (1,7),(2,7),(4,7),(3,5),(3,6), 백 차례다.
- V2: 수비자의 즉시 승리, 막으면서 열린 사를 만드는 반격, 여러 합법 응수, 유일 차단점의 흑 장목 금수, 흑 금수 공격과 합법 완성점 부재, 백 장목 및 교차 방향 흑 정확히 5 우선 규칙을 확인했다. 국면의 전체 좌표·차례·공격자·깊이·기대 결과는 GomokuVcfTests에 기록했다.
- V3: 실제 방어 이후 상대 VCF의 완료된 NotProven, 독립적인 두 VCF 중 첫 경로만 막는 가짜 방어, 모든 후보에도 방어 없음, 방어 검증 중단을 구분했다. 가짜 방어 뒤 다른 경로를 독립 참조로 확인했으며 전체 FindDefense는 -1을 반환했다. 실제 AI 결과에서 유효 방어는 VcfDefense이고 가짜 방어/중단은 그 출처로 선택하지 않았다. 방어 확인 실패만으로 패배를 만들지 않았다.
- V4~V5: 공격 OR·방어 AND의 고정 노드 한도, 실제 RuleBudget 작업 한도, 제어된 취소·예외와 부분 결과 폐기 및 전체 상태 복원을 확인했다. 같은 시계의 구간 마감을 0으로 설정하는 결정적 주입으로 하위 마감 제거 후 Iterative 재개를 확인했다. VCF 준비 직후 실제 작업 한도와 취소, 방어 시작 취소, 전체/노드 한도와 기본수 보존, 증명 부재, Error 원인·착수 없음 및 VCF OFF의 7단계 깊이·점수·착수 가치·누적 한도·취소 회귀를 확인했다. Sleep은 사용하지 않았다.
- V6: 실제 SampleScene의 기본 엔진이 만든 VcfWin 결과가 NextBoard 적용 경로를 통해 백돌 한 수만 추가하고 흑 차례/백 승리 종료로 전환했다. 종료 후 추가 입력도 거부했다. 기존 로컬 2인·AI 재시도·새 대국·지연 결과·씬 종료 회귀도 위 전체 실행에 포함했다.

독립 ReferenceVcf는 byte 배열과 기존 ReferenceRenjuRules의 전체 빈 칸 판정을 사용하며 구현측 캐시·후보 생성·ThreatSearch를 오라클로 호출하지 않는다. 필승의 반환 첫 수와 모든 합법 응수를 별도로 재생했으며 불일치 0건이다. 외부 엔진이나 100문제 해결률 검증이 아니다.

첫 .NET 컴파일은 테스트에서 기존 private 헬퍼를 호출해 실패했으며 새 테스트 내부의 착수 재생 비교로 수정했다. 이 컴파일 실패 로그는 재실행에서 덮어써 별도로 보존하지 못했다. 첫 Unity 실행은 제한 환경에서 로그 없이 종료되어 Temp 검증 복사본 실행 권한을 확장했다. 첫 Unity Edit Mode는 137건 중 136건 통과였다. 노드 1개로 즉시 승리 증명이 가능한 국면에 기본수를 기대한 테스트를 여러 노드가 필요한 열린 사 국면으로 수정했다. 최초 실패 원본은 `Logs/StageEightEditModeFirstResults.xml`·`Logs/StageEightEditModeFirst.log`·`Logs/StageEightDotNetFirstResults.xml`에 남겼다. 중간 통과 로그는 Second/Third/BeforeAllocation 접미사로 보존했다. 최종 소스와 검증 복사본의 SHA-256은 `Logs/StageEightSourceHashes.json`에 보관한다. 신규 두 meta는 같은 Unity가 생성한 파일을 원본에 복사했다. 전체 실행 뒤 마지막 변경은 함수·분기 사이 공백 정리뿐이며 Unity 재컴파일과 다중 사 독립 참조 검사 1건도 다시 통과했다(Logs/StageEightSpacingResults.xml, Logs/StageEightSpacing.log). 범위 점검에서 ShaderGraphSettings.asset의 내용이 동일한 자동 LF 변경을 확인하여 원래 CRLF로 복원했고 최종 허용 목록 밖 변경은 없다.

### VCF OFF / ON 제한 비교

AMD Ryzen 7 9800X3D(8코어/16스레드), Windows 11 build 10.0.26300, Windows x64 Unity 6000.3.23f1 Editor Mono, batchmode Edit Mode Test Runner의 동일 런타임·빌드에서 측정했다. Release 플레이어·수동 대국 측정이 아니다. CPU/조건은 `Logs/StageEightCpu.json`·`Logs/StageEightMachine.json`에 있다. 기본 target=1,800ms / maximum=2,000ms / maxDepth=16 / maxNodes=maxChecks=long.MaxValue / Selective·AlphaBeta·Tactical·TT OFF / 고정 좌표·난수 없음이다.

각 입력의 OFF와 ON에서 준비 1회(sample=0) 후 OFF→ON을 5회 교대했다. 시간은 같은 테스트 스레드에서 FindTimedMove 진입 직전부터 반환까지이며 결과 출력과 집계는 밖이다. VCF 시간은 공유 시계의 구간 진입~finally 경과이며 노드는 같은 누적 카운터의 차이다. 관리 할당량은 현재 스레드 GC.Alloc 발생 횟수이며 작은 측정 하네스 비용을 포함한다. Mono 바이트 API가 모든 표본에서 0을 반환해 이를 실제 0B로 해석하지 않았고 최종 allocBytes=-1로 표시했다. 대신 Unity [공식 ProfilerRecorder 예제](https://docs.unity3d.com/6000.3/Documentation/ScriptReference/Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame.html)의 SumAllSamplesInFrame·CollectOnlyOnCurrentThread·Stop 후 sample.Count로 횟수를 기록했다. 바이트 단위 정확한 Unity 누적 할당량은 미측정이며 .NET 중간 보조 로그의 바이트 값과 혼합하지 않는다. 초기 alloc=0 측정은 최종 비교에서 제외했다.

- middle: 중앙부터 인덱스 112,113,97,127,98,126,81,141,95,129,65를 합법 교대 착수한 11수·백 차례.
- multi5: 위 V1 다중 사 좌표, 백 차례.
- defense: 흑 (1,7),(2,7),(3,7),(4,7), 백 (0,7), 백 차례. 첫 확인과 실제 방어 후 전체 재검사는 모두 최대 24 ply(남은 칸 수 제한).

| 입력 / 모드 | 작업 ms 중앙값 (최대) | VCF ms 중앙값 (최대) | VCF / 전체 노드 범위 | 출처 / 완료 깊이 | GC.Alloc 횟수 중앙값 (최대) |
| --- | ---: | ---: | --- | --- | ---: |
| middle / OFF | 2000.088 (2000.138) | 0 (0) | 0~0 / 1637~1846 | Iterative / 2 | 2362199 (2393529) |
| middle / ON | 14.205 (20.339) | 14 (20) | 315~315 / 315~315 | VcfWin / 0 | 4202 (4202) |
| multi5 / OFF | 2000.053 (2000.257) | 0 (0) | 0~0 / 1376~1577 | Iterative / 2 | 2337993 (2392874) |
| multi5 / ON | 34.151 (42.567) | 34 (42) | 745~745 / 745~745 | VcfWin / 0 | 10132 (10132) |
| defense / OFF | 2000.059 (2000.148) | 0 (0) | 0~0 / 1694~1930 | Iterative / 4 | 2493521 (2559415) |
| defense / ON | 13.227 (16.092) | 13 (16) | 108~108 / 108~108 | VcfDefense / 0 | 3267 (3267) |

전체 36표본의 입력 225칸·차례·시간·VCF 시간/노드·전체 노드·상태·출처·깊이·중단 사유·관리 할당 횟수는 `Logs/StageEightUnityBenchmark.log`·`Logs/StageEightUnityBenchmark.json`와 Edit Mode XML에 있다. 준비 후 전부 Completed이며 OFF는 MaximumTime, ON은 VcfWin 또는 VcfDefense 완료다. 이번 세 입력은 VCF 구간 중단을 측정하지 않았으며 중단 경계는 별도 결정적 회귀에서 확인했다. 5표본의 시간이나 할당 횟수로 엄격한 2초 보장·P95·승률·강함 또는 일반적인 성능 개선을 주장하지 않는다.

재현 명령(저장소 루트, 각 Unity 실행은 순차):

```powershell
$unityPath = 'C:\Program Files\Unity\Hub\Editor\6000.3.23f1\Editor\Unity.exe'
# Start-Process -WindowStyle Hidden, 최종 허용 소스를 Temp/StageSixUnity에 먼저 동기화
& $unityPath -batchmode -nographics -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform EditMode -assemblyNames EliteGomoku.EditModeTests -testResults "$PWD/Logs/StageEightEditModeResults.xml" -logFile "$PWD/Logs/StageEightEditMode.log"
& $unityPath -batchmode -projectPath "$PWD/Temp/StageSixUnity" -runTests -testPlatform PlayMode -assemblyNames EliteGomoku.PlayModeTests -testResults "$PWD/Logs/StageEightPlayModeResults.xml" -logFile "$PWD/Logs/StageEightPlayMode.log"
git diff --check
git status --short
```

### 미실행과 남은 범위

지시서의 독립 참조·Unity 전체 검사·세 국면 OFF/ON 비교는 위 범위에서 실행했다. 관리 할당은 발생 횟수로 측정했으며 Unity 누적 바이트는 API 한계로 미측정이다. Windows Release 플레이어·배포, 수동 장치 대국, 100문제 VCF 해결률, 외부 엔진/사람 상대 승률, P95·엄격한 시간 보장은 실행하지 않았다. 9단계 VCT·전술 확장과 커밋·푸시·PR은 수행하지 않았다.

## 남은 단계와 검증 한계

- 7단계 당시 결과는 위 이력과 구분한다. 8단계 VCF 구현과 위 회귀 검증을 수행했다. 관리 할당은 횟수로 측정했으며 정확한 바이트 수는 미측정이다.
- 이후 단계: 9단계 VCT·전술 확장. 이번 작업에서는 진행하지 않았다.
- 기하학적 증분 캐시와 전체 재계산 비교 및 해시·TT의 문맥·정책별 분리와 복원은 앞의 5·6단계 기록을 따른다. 해당 기존 회귀도 이번 8단계 전체 테스트에 포함했다.
- 금수 참조기는 별도 구현이지만 동일 문서에 기반한다. 알려진 외부 정답 문제군으로 규칙 검증 범위를 계속 확장해야 한다.
- 재귀 판정의 할당 최소화와 성능 개선은 아직 수행하지 않았다. 제한 시간은 협력적 중단이며 엄격한 실시간 보장이 아니다.
- Unity Windows Release 플레이어 빌드·배포, 실제 사람 대국, AI 강함과 실전 성능은 미검증이다. 위 .NET 국면별 측정과 구분한다.


## 9단계 VCT·전술 확장 — 검증 진행 중 (2026-12-05)

기준 HEAD는 `4b8982e65ce999961989bb1f7ebc1adc3f8883d3`이다. 기존 `ProjectSettings/ShaderGraphSettings.asset` 변경은 보존한다. 기능 기록은 [VCT 공격·방어와 전술 확장](Development_Records/AI_Usage_Log.md#vct-공격방어와-전술-확장-2026-12-05)을 따른다. 앞의 8단계 검증은 과거 이력이며 이번 실행과 구분한다.

- `ThreatSearch.cs`: VCF 전용 진입점과 24 ply를 유지하고, VCT 전용 진입점과 최대 12 ply를 추가했다. 후보의 진짜 열린 삼은 선별 조건일 뿐이며 모든 합법 방어의 실제 교대 재생이 끝나야 ProvenWin이다. 방어는 실제 착수 후 VCF와 VCT의 완료된 NotProven을 모두 요구한다. 이는 해당 상한의 증명 부재이며 안전 보장이 아니다.
- `GomokuAI.cs`: 기본수 확보 후 같은 전체 1,800/2,000ms 예산·시계·토큰·작업량·누적 노드를 공유한다. VCF+VCT는 진입 시점부터 300/500ms 하위 마감을 사용한다. 확정 보드까지 준비된 결과만 VctWin/VctDefense로 공개한다. 고정 깊이 API와 TT OFF 시간 제한 경로를 유지한다.
- `TacticalExtension.cs`: depth 0의 기존 평가를 먼저 확보하고, 필수 방어는 전수 합법수, 공격은 실제 사·열린 삼만 확장한다. 잎당 +2 ply, 절대 64 ply·남은 빈칸, 턴 전체 자식 128개·100ms를 공유한다. 모든 확장 값은 휴리스틱 범위로 제한하고, 전용 한도에서만 기존 평가로 복귀한다. 규칙 Unknown·전체 한도·취소는 반복 중단으로 전파한다.

이 절은 기존 9단계 구현 당시의 기록이다. 이번 판단 보완의 재현 조건과 실제 실행 결과는 다음 절을 따른다.

## 9단계 백 열린 삼 대응 판단 보완 (2026-12-05)

기준은 GitHub 읽기 전용 조회 git ls-remote origin refs/heads/main으로 확인한 최신 main과 같은 HEAD 8d5f79441863998be270fde24b132d3c66479f13이다. 루트 AGENTS.md와 관련 설계·코딩 규칙을 적용했다. 이번 변경은 9단계 판단 보완이며 머신러닝과 10단계 PVS·Killer·History는 구현하지 않았다. 기능 기록은 [백 열린 삼 대응 판단 보완](Development_Records/AI_Usage_Log.md#백-열린-삼-대응-판단-보완-2026-12-05)을 따른다.

### 재현 국면과 확인된 원인

기보가 제공되지 않아 모두 **합성 국면**이다. 현우님 실전 판의 재현이나 실전 대국 이력의 합법성을 확인한 결과가 아니다. 좌표는 0-based, 나머지는 빈 칸, 모두 백 착수 직전이다. 전체 225칸·후보·실제 선택·출처·완료 깊이·중단 이유는 XML의 WHITE 출력에 남겼다.

- real: 흑 (5,7),(6,7),(7,7), 백 (10,10),(11,10). 수정 전에도 일반 깊이 3에서 방어했다.
- busy: 위 흑 삼에 흑 (2,2),(3,3),(11,3),(12,4) 추가, 백 (9,9),(10,10),(5,3),(3,5),(10,2),(2,10). 기본 최대 깊이 16에서 수정 전 실제 실패를 재현했다.
- horizon: busy와 같은 보드·2초 예산, 최대 일반 깊이만 1로 제한해 깊은 완료 반복에 의존하지 않는 회귀를 고정했다.
- fake: 흑 (5,7),(6,7),(7,7), 백 (3,7),(9,7). 독립 합법 연장 열거에서 진짜 열린 삼이 아니다.
- counter: 같은 흑 삼과 백 (0,10),(1,10),(2,10),(3,10). 백의 즉시 승리를 직접 방어보다 먼저 선택한다.
- counterFour: 같은 흑 삼과 백 (5,10),(6,10),(7,10). 백의 열린 사 반격이 더 먼저 이김을 다음 차례부터 2 ply의 전수 응수로 확인했다.
- opening: 흑 (7,7) 한 수, 백 첫 수. (5,7)은 한 칸을 띄운 합법수다. 정상 선택 (5,5)는 Iterative/깊이 3이고 MaximumTime으로 종료했다. 별도 결정적 마감 주입의 첫 합법수 (0,0)/Fallback/깊이 0/Interrupted와 구분하며, 주입을 실제 2초 시간 초과로 보고하지 않는다.

독립 참조는 byte 배열과 ReferenceRenjuRules로 합법 연장 및 실제 교대 응수를 전수 재생하며 구현측 LUT·후보·ThreatSearch를 정답으로 호출하지 않는다. real/busy/horizon에서는 백의 3 ply 내 더 빠른 위협 승리가 없고 (4,7)의 합법 방어가 존재함을 별도로 확인한다. 잘못 선택한 뒤 흑은 열린 사를 만들고 백의 모든 합법 응수 뒤 승리한다.

수정 전 Unity busy의 선택은 **(4,4), Iterative, 완료 깊이 2, MaximumTime**이었다. (4,7)·(8,7)은 후보에서 탈락하지 않았고 삼 판정도 독립 참조와 일치했다. VCF와 VCT는 각각 Aborted:SectionTime, 확장은 128자식 소진 후 ExtensionLimit이었다. 확장 시간은 약 10ms로 100ms 시간 상한 소진이 아니었다. 얕은 일반 탐색이 백의 느린 반격을 선택하고 흑의 다음 열린 사를 놓친 경로가 확인됐으므로 후보 제한·금수·평가 가중치나 확장 상한을 바꾸지 않았다. 수정 전 .NET 10에서는 기본 깊이 3까지 완료해 방어했고, 깊이 1을 고정한 horizon은 실패했다. 이를 Unity 기본 설정 실패와 구분한다.

### 반영한 판단 계약

GomokuAI는 VCT ON 시간 제한 경로에서 기본수와 완료 반복 선택의 실제 다음 보드에 기존 VCF 증명기의 최대 3 ply 전수 응수를 적용한다. 확장 128자식 한도와 별개로 같은 전체 시간·토큰·작업량·누적 노드를 공유한다. 짧은 강제 패배가 확인된 기본수는 전수 합법 후보를 전술 순서로 검사해 실제 착수 후 완료된 NotProven 수로 바꾼다. 확인된 패배를 허용하는 반복 선택은 기존 방어를 덮어쓰지 않는다.

짧은 방어 출처 TacticalDefense는 일반 완료 깊이·점수 0이며 전체 VCT 방어 완료나 일반 안전을 뜻하지 않는다. 방어 확정 전 중단은 알려진 패배 기본수로 되돌아가지 않고 Unresolved다. 확정 후 중단은 준비된 방어를 보존하며 취소와 예외는 착수를 폐기한다. VCT OFF·고정 깊이·TT 정책·규칙·후보 생성·전술 확장 상한은 유지했다. 긴 VCT 강제승 전부에 대한 안전 보장은 아니다.

### 같은 2초 조건의 수정 전후

AMD Ryzen 7 9800X3D 8C/16T, Windows 11 Pro 10.0.26300 x64, Unity 6000.3.23f1 Editor Mono, 동일 검증용 프로젝트의 batchmode Edit Mode다. target=1800ms / maximum=2000ms / maxDepth=16(horizon만 1) / maxNodes=maxChecks=long.MaxValue / 고정 좌표·난수 없음 / Selective·AlphaBeta·Tactical·TT OFF / VCF·VCT·전술 확장 ON이다. CPU·OS 원본은 Logs/WhiteThreeCpu.json·Logs/WhiteThreeMachine.json이다.

아래는 수정 전 1회와 최종 소스 관련 검사 1회의 기록이다. ms는 FindTimedMove를 둘러싼 입력 불변 검사까지 포함한 측정이며 AI 본체만의 응답 시간이나 엄격한 2초 보장이 아니다. 표본 수로 성능 향상·P95·강함을 주장하지 않는다. 반복 실행의 완료 깊이는 달라질 수 있으며 중간 ON 첫 실행의 busy는 TacticalDefense/0, 전체 검사에서는 Iterative/3으로 같은 방어를 골랐다.

| 합성 입력 | 수정 전 수 / 출처 / 완료 깊이 / 중단 | ms | 최종 수 / 출처 / 완료 깊이 / 중단 | ms |
| --- | --- | ---: | --- | ---: |
| real | (4,7) / Iterative / 3 / TargetTime | 1941.823 | (4,7) / Iterative / 3 / MaximumTime | 2139.427 |
| busy | (4,4) / Iterative / 2 / MaximumTime | 2031.687 | (4,7) / TacticalDefense / 0 / MaximumTime | 2031.374 |
| horizon | (4,4) / Iterative / 1 / DepthLimit | 574.120 | (4,7) / TacticalDefense / 0 / DepthLimit | 622.871 |
| fake | (4,7) / Iterative / 3 / MaximumTime | 2050.681 | (4,7) / Iterative / 3 / MaximumTime | 2031.086 |
| counter | (4,10) / VcfWin / 0 / VcfWin | 30.610 | (4,10) / VcfWin / 0 / VcfWin | 30.032 |
| opening | (5,5) / Iterative / 3 / MaximumTime | 2031.774 | (5,5) / Iterative / 3 / MaximumTime | 2032.181 |

원본은 Logs/WhiteThreeUnityBefore.xml·Logs/WhiteThreeUnityBeforeRetry.log 및 Logs/WhiteThreeFinalEditMode.xml·Logs/WhiteThreeFinalEditMode.log다. 첫 수정 후 비교 6건도 Logs/WhiteThreeUnityAfterFirst.xml에 보존했다. busy/horizon의 수정 전 실패는 의도한 재현 결과이며 수정 후 독립 참조의 흑 3 ply 강제승은 모두 제거됐다.

### 실제 수행한 검증

| 검사 | 실제 결과 | 원본 |
| --- | --- | --- |
| Unity 컴파일·Edit Mode 전체 | 172 통과, 실패·스킵 0. 기존 렌주·참조 탐색·TT 정책·증분 캐시·해시·복원·취소·VCF/VCT 및 두 기존 측정 테스트 포함 | Logs/WhiteThreeEditMode.xml·Logs/WhiteThreeEditMode.log |
| 깊이 3을 이름 있는 상수로 바꾼 최종 소스의 관련 Edit Mode 재검사 | 11 통과, 실패·스킵 0. 열린 삼 7국면과 취소·예외·방어 미확정 중단·확정 후 중단 4경로 | Logs/WhiteThreeFinalEditMode.xml·Logs/WhiteThreeFinalEditMode.log |
| 최종 Unity Play Mode 전체 | 15 통과, 실패·스킵 0. 기존 AI 턴·재시도·새 게임·씬 종료·지연 결과·종료 입력 차단과 새 TacticalDefense 실제 씬 적용 | Logs/WhiteThreePlayMode.xml·Logs/WhiteThreePlayMode.log |
| .NET 10 Release 보조 검사 | 중간 소스 165 통과(ThreeModeBenchmark 제외), 최종 기능 11 통과. Unity 결과와 구분 | Logs/WhiteThreeRegressionFirst.log·Logs/WhiteThreeFinalDotNet.log |
| 원본/검증 복사본·변경 범위 | 스크립트·asmdef·meta SHA-256 불일치 0, 신규 에셋 없음, git diff --check 통과 | Logs/WhiteThreeSourceHashes.json |

최초 .NET 테스트 작성 중 지원하지 않는 Is.AnyOf 문법으로 컴파일 실패했고 기존 NUnit 문법으로 수정했다. 최초 제한 환경 Unity 시작은 라이선스 초기화 실패로 검사하지 못했고 검증 복사본만 정상 권한에서 재실행했다. 최초 로그는 Logs/WhiteThreeUnityBefore.log, 실제 수정 전 재현은 BeforeRetry 로그와 Before XML이다. 새 검증 자료 폴더는 만들지 않았고 기존 Logs에 원본을 남겼다. Library/WhiteThreeUnity와 Library/WhiteThreeChecks는 실행에 필요한 생성 프로젝트다.

재현은 저장소 루트에서 소스를 Library/WhiteThreeUnity의 Assets·Packages·ProjectSettings에 동기화한 뒤 아래 Unity 명령을 순차 실행한다. 사용자 원본 에디터와 별개인 검증 복사본이다.

~~~powershell
$taskUnity = 'C:/Program Files/Unity/Hub/Editor/6000.3.23f1/Editor/Unity.exe'
& $taskUnity -batchmode -nographics -projectPath "$PWD/Library/WhiteThreeUnity" -runTests -testPlatform EditMode -assemblyNames EliteGomoku.EditModeTests -testResults "$PWD/Logs/WhiteThreeEditMode.xml" -logFile "$PWD/Logs/WhiteThreeEditMode.log"
& $taskUnity -batchmode -projectPath "$PWD/Library/WhiteThreeUnity" -runTests -testPlatform PlayMode -assemblyNames EliteGomoku.PlayModeTests -testResults "$PWD/Logs/WhiteThreePlayMode.xml" -logFile "$PWD/Logs/WhiteThreePlayMode.log"
git diff --check
~~~

이번 9단계 보완의 위 필수 회귀는 통과했다. **필수 검증을 통과한 뒤에만 10단계로 넘어갈 수 있으며**, 이번 요청에서는 10단계에 진입하지 않았다. 실제 기보 재현·수동 사람 대국·Release 플레이어·100문제 해결률·승률·P95 검증은 미실행이다. 커밋·푸시는 하지 않았다.


## 10단계 PVS·Killer·History — 성능 승인 미완료 (2026-12-05)

시작 HEAD는 작업서 기준과 같은 `4bb86342da3b3903943a5e0f3de517572f0518b1`이고 시작 작업 트리는 깨끗했다. 로컬 소스에 백 첫 수 H8→I8 패치가 없어 새로 적용하지 않았다. 기존 오프닝 회귀는 유지했다. 아래는 이번 실행이며 앞 절의 과거 검증과 구분한다. 기능 기록은 [선택적 PVS·Killer·History](Development_Records/AI_Usage_Log.md#선택적-pvskillerhistory-2026-12-05)를 따른다.

### 반영 범위와 기본 설정

- `GomokuAI.cs`: `FindBestMove`와 `FindTimedMove` 끝에 `usePvs=false`, `useKillerHistory=false` 추가. 첫 자식 전체 창, 이후 폭 1 창 시험, alpha 초과·beta 미만일 때 같은 착수 안에서 전체 창 재탐색. 폭 1 창과 경계 동점은 재탐색하지 않는다. 중단·취소·예외는 기존 복원과 완료 반복 정책으로 전파한다.
- `SearchHeuristics.cs`: 호출마다 독립인 ply별 두 Killer(-1), 색상별 225칸 History(0~32767), 좌표별 조용한 후보 분류와 카운터. 기존 전술 정렬 점수와 확정 후보를 사용하고 전술 및 승인된 TT·루트 힌트 슬롯을 고정한 채 나머지 조용한 슬롯만 안정 정렬한다. 정상 beta 컷오프 복원 뒤에만 depth 제곱을 기록하며 OFF에서는 휴리스틱 배열을 만들지 않는다. 한 시간 제한 호출의 반복 사이에는 유지하고 다음 호출에는 새 상태를 만든다.
- `GomokuSearchOptimizationTests.cs`: 독립 참조 및 반환 착수 가치, 실제 재탐색과 좁은 창, 결정적 중단·취소·예외·노드 한도, 복원·TT 미완료 저장 금지, 정렬과 상태 분리, 합성 열린 삼 회귀, 네 모드 측정 추가. 새 두 `.meta`는 Unity 6000.3.23f1 검증 복사본이 생성한 파일이다.
- 실제 대국 기본값은 두 옵션 OFF이며 전술 확장 ON이다. **확장 ON이면 요청 옵션과 무관하게 두 최적화를 적용하지 않고 `TacticalExtension` 사유를 남긴다.** PVS는 Alpha-Beta에서만, Killer·History는 Alpha-Beta+Tactical에서만 적용한다. Negamax와 None의 순서, 후보 32/16 및 선정 기준, 규칙·평가·9단계 짧은 패배 거부·TacticalDefense·VCF/VCT/확장 정책·TT 정책·2초 공유 예산은 유지했다. 시간 제한 경로의 TT는 계속 OFF다.
- Runtime·씬·UI·패키지·프로젝트 설정은 수정하지 않았다. 머신러닝·외부 엔진·11단계·커밋·푸시·PR은 진행하지 않았다.

### 검증 조건과 원본

AMD Ryzen 7 9800X3D 8C/16T, Windows 11 Pro 10.0.26300 x64, Unity 6000.3.23f1 Editor Mono의 동일 검증 복사본(`Library/WhiteThreeUnity`)에서 순차 실행했다. Release 플레이어 측정이 아니다. CPU·OS 원본은 `Logs/StageTenCpu.json`, `Logs/StageTenMachine.json`이다. 원본 사용자 에디터와 별개인 실행용 복사본이며 검증 자료 전용 폴더는 만들지 않았다.

정확성은 여섯 빈칸 반복 무늬의 시드 4107~4109, 흑·백, FullReference·Selective, 깊이 1~4, 네 모드, TT OFF/ON의 **384조합**에서 완료 점수와 독립 전체 창으로 다시 읽은 실제 반환 착수 가치를 비교한다. FullReference는 기존 독립 Minimax를 사용한다. None·Negamax, Selective TT 점수 컷오프 금지, 전체 캐시 재계산과 해시 복원도 별도로 검사한다. 조용한 중반에서 실제 PVS 재탐색 8회를 확인했다. A3는 Sleep 없이 재탐색 진입과 정렬 직후 구간 마감·토큰·예외를 주입하고, 시간 제한 경로의 노드 한도와 마지막 완료 반복도 검사한다. 이 주입을 실제 2초 초과 측정으로 해석하지 않는다.

새 A6는 busy/horizon/fake/counter/counterFour의 **합성 국면**을 네 모드로 검사하며 기존 독립 전수 재생을 재사용한다. 실제 사람 대국 기보를 재현한 검증이 아니다. 확장 ON의 기존 전체 회귀와 확장 OFF의 최적화 회귀를 구분한다.

이번 초기 .NET 작성 검사에서 재탐색이 없는 촘촘한 국면만으로 카운터를 기대해 실패했고 조용한 중반을 추가했다. 독립 참조 private 호출의 선택 인자 누락으로 발생한 테스트 오류도 수정했다. 기능 소스의 .NET 10 Release 보조 검사 24건은 통과했다(`Logs/StageTenDotNetFinal.log`). Unity 결과를 대신하지 않는다. 초기 Unity 측정은 중간 소스·동시 보조 검사 때문에 중단하고 비교에서 제외했다(`Logs/StageTenOptimization.log`). 첫 전체 Unity 실행은 196 통과·1 실패·스킵 0이며 실패는 200.055초 측정 메서드에 적용된 러너 기본 180초 제한이다(`Logs/StageTenEditMode.xml`, `Logs/StageTenEditMode.log`). 게임의 2초 한도는 변경하지 않고 측정 메서드에만 `[Timeout(600000)]`을 추가했다. 최종 표는 수정 후 단독 전체 실행만 사용한다.

### 최종 Unity 실행과 네 모드 비교

| 검사 | 이번 실제 결과 | 원본 |
| --- | --- | --- |
| Unity 컴파일·최종 Edit Mode 전체 | 197 통과, 실패·스킵 0. 기존 172건과 새 25건 포함 | Logs/StageTenFinalEditMode.xml·Logs/StageTenFinalEditMode.log |
| Unity 최종 Play Mode 전체 | 15 통과, 실패·스킵 0. 기본 OFF 게임 진행의 기존 턴·재시도·새 게임·씬 종료·지연 결과·TacticalDefense 적용 회귀 | Logs/StageTenPlayMode.xml·Logs/StageTenPlayMode.log |
| .NET 10 Release 보조 검사 | 기능 소스 24 통과. 이후 변경은 측정 메서드 Timeout 속성과 표시 문구뿐이며 최종 전체 Unity에서 확인 | Logs/StageTenDotNetFinal.log |
| 원본과 검증 복사본 | 변경 C#·meta 5파일 SHA-256 모두 일치. 신규 meta는 Unity 생성분 | Logs/StageTenSourceHashes.json |
| 정적 검사 | git diff --check 통과, 허용 소스 밖 변경 없음, UTF-8 BOM 없음, 기록 간 빈 줄 3개 확인 | 최종 git diff·status 및 파일 검사 |

### 같은 깊이의 정확성과 비용

벤치마크는 네 모드 각각 준비 1회(run=-1) 후 5회(run=0~4), 순서를 매회 한 칸씩 회전했다. 각 표본의 탐색 호출만 Stopwatch로 측정하고, 독립 반환 착수 재평가와 출력은 타이머 밖에서 수행했다. 고정 깊이는 모두 깊이 2, Selective·AlphaBeta·Tactical·TT OFF, VCF/VCT·전술 확장 없음이다. 모든 표본의 완료 점수와 반환 착수 실제 가치는 기준과 같았다. 일반 점수는 quiet 백=8, busy/horizon 백=-66, quiet 흑=0이다. 이 값은 고정 깊이 휴리스틱 값이며 필승 증명이 아니다.

0-based 좌표와 빈칸 조건은 다음과 같으며 225칸 원문과 차례는 XML의 INPUT에 있다. 난수는 사용하지 않는다.

- quiet: 흑 (7,7),(6,6),(9,8),(4,9), 백 (8,7),(8,6),(5,8),(10,9). 백 차례가 9단계 조용한 중반이며 같은 보드의 흑 차례를 추가 측정했다. 백 차례는 PVS 재탐색이 실제 발생하는 국면이기도 하다.
- busy/horizon: 흑 (5,7),(6,7),(7,7),(2,2),(3,3),(11,3),(12,4), 백 (9,9),(10,10),(5,3),(3,5),(10,2),(2,10), 백 차례. 두 조건의 보드는 동일하며 horizon의 일반 깊이 1 제한은 아래 시간 제한 비교에만 적용한다.
- 8단계 VcfWin인 middle은 사용하지 않았다. 이번 quiet 백은 모든 측정에서 VCF/VCT 조기 확정 착수로 끝나지 않고 Iterative에 진입함을 검사했다.

ms 및 노드는 중앙값 (최대값)이다. PVS 열은 시험/전체 창 재탐색 횟수다. 깊이 2에서는 Killer·History 사용 횟수가 모든 표본에서 0/0이었으며 작은 시간 차이를 학습된 정렬의 개선으로 해석하지 않는다.

| 조건 | 모드 | ms 중앙값 (최대) | 노드 중앙값 (최대) | PVS 시험/재탐색 | Killer/History 사용 |
| --- | --- | ---: | ---: | ---: | ---: |
| quiet 백 | 기존 | 247.876 (252.816) | 164 (164) | 0/0 | 0/0 |
| quiet 백 | PVS만 | 253.208 (276.509) | 238 (238) | 121/8 | 0/0 |
| quiet 백 | Killer·History만 | 247.625 (464.559) | 164 (164) | 0/0 | 0/0 |
| quiet 백 | 모두 ON | 251.304 (276.241) | 238 (238) | 121/8 | 0/0 |
| busy 백 | 기존 | 307.774 (331.068) | 209 (209) | 0/0 | 0/0 |
| busy 백 | PVS만 | 357.773 (392.364) | 322 (322) | 165/8 | 0/0 |
| busy 백 | Killer·History만 | 323.778 (436.051) | 209 (209) | 0/0 | 0/0 |
| busy 백 | 모두 ON | 350.426 (356.258) | 322 (322) | 165/8 | 0/0 |
| horizon 백 | 기존 | 329.189 (515.443) | 209 (209) | 0/0 | 0/0 |
| horizon 백 | PVS만 | 353.505 (371.606) | 322 (322) | 165/8 | 0/0 |
| horizon 백 | Killer·History만 | 318.739 (322.277) | 209 (209) | 0/0 | 0/0 |
| horizon 백 | 모두 ON | 353.688 (369.607) | 322 (322) | 165/8 | 0/0 |
| quiet 흑 | 기존 | 285.808 (298.694) | 157 (157) | 0/0 | 0/0 |
| quiet 흑 | PVS만 | 312.581 (322.266) | 184 (184) | 81/4 | 0/0 |
| quiet 흑 | Killer·History만 | 291.873 (316.937) | 157 (157) | 0/0 | 0/0 |
| quiet 흑 | 모두 ON | 308.931 (326.011) | 184 (184) | 81/4 | 0/0 |

PVS와 모두 ON은 고정 깊이 노드가 증가했다(quiet 백 164→238, busy/horizon 209→322, quiet 흑 157→184). Killer·History만은 같은 노드 수였고 busy·quiet 흑에서 중앙 시간이 증가했으며 일부 조건의 감소도 일관되지 않았다. 따라서 같은 깊이를 끝내는 비용 개선은 승인하지 않았다.

### 같은 2초에서 실제 완료 깊이

모든 모드는 VCF·VCT ON, 전술 확장 OFF, Selective·AlphaBeta·Tactical·TT OFF, target=1800ms / maximum=2000ms / maxNodes=maxChecks=long.MaxValue이다. 최대 일반 깊이는 16, horizon만 1이다. 확장을 끈 이 비교를 실제 기본 설정의 성능으로 표현하지 않는다. 노드는 위협·짧은 방어 확인까지 포함한 전체 누적 수다.

완료 깊이 열은 run 0~4의 실제 값 5개다. TacticalDefense의 깊이 0은 합법 방어가 준비됐지만 일반 반복 선택으로 교체되지 않았다는 뜻이며, 일반 안전 보장이나 VCT 전체 증명을 뜻하지 않는다. horizon의 DepthLimit은 2초를 모두 소비한 표본이 아니다. ms·노드는 중앙값 (최대값)이다.

| 조건 | 모드 | 완료 깊이 5회 | ms 중앙값 (최대) | 노드 중앙값 (최대) | 착수 출처 | 중단 원인 |
| --- | --- | --- | ---: | ---: | --- | --- |
| quiet 백 | 기존 | 3,3,3,3,3 | 1946.810 (1978.040) | 11820 (11868) | Iterative | TargetTime |
| quiet 백 | PVS만 | 3,2,2,2,3 | 2000.039 (2000.121) | 11556 (11884) | Iterative | MaximumTime,TargetTime |
| quiet 백 | Killer·History만 | 3,3,3,3,3 | 1953.033 (1995.962) | 11253 (11968) | Iterative | TargetTime |
| quiet 백 | 모두 ON | 3,2,3,3,3 | 1986.682 (2000.052) | 11831 (12086) | Iterative | MaximumTime,TargetTime |
| busy 백 | 기존 | 0,0,0,0,0 | 2000.076 (2002.281) | 10170 (10428) | TacticalDefense | MaximumTime |
| busy 백 | PVS만 | 0,0,0,0,0 | 2000.084 (2000.113) | 10254 (10369) | TacticalDefense | MaximumTime |
| busy 백 | Killer·History만 | 0,0,0,0,0 | 2000.051 (2000.092) | 10237 (10406) | TacticalDefense | MaximumTime |
| busy 백 | 모두 ON | 0,0,0,0,0 | 2000.048 (2000.162) | 10278 (10474) | TacticalDefense | MaximumTime |
| horizon 백 | 기존 | 0,0,0,0,0 | 584.581 (587.398) | 8539 (8678) | TacticalDefense | DepthLimit |
| horizon 백 | PVS만 | 0,0,0,0,0 | 587.148 (591.467) | 8614 (8739) | TacticalDefense | DepthLimit |
| horizon 백 | Killer·History만 | 0,0,0,0,0 | 584.163 (591.306) | 8616 (8678) | TacticalDefense | DepthLimit |
| horizon 백 | 모두 ON | 0,0,0,0,0 | 586.539 (587.812) | 8533 (8636) | TacticalDefense | DepthLimit |
| quiet 흑 | 기존 | 3,3,3,3,3 | 2000.093 (2000.113) | 11983 (12492) | Iterative | MaximumTime |
| quiet 흑 | PVS만 | 3,3,3,3,3 | 2000.062 (2000.136) | 11958 (12189) | Iterative | MaximumTime |
| quiet 흑 | Killer·History만 | 3,3,3,3,3 | 2000.053 (2000.062) | 12191 (12448) | Iterative | MaximumTime |
| quiet 흑 | 모두 ON | 3,3,3,3,3 | 2000.060 (2000.095) | 11811 (12177) | Iterative | MaximumTime |

최종 측정에서 quiet 백의 기존·Killer/History는 5회 모두 깊이 3이었지만 PVS는 2까지 낮아진 표본이 있었다. busy/horizon은 모두 준비된 TacticalDefense/0, quiet 흑은 모두 깊이 3이다. 완료 깊이 개선은 확인하지 못했다. 첫 전체 실행에서 busy의 OFF와 Killer/History 일부 표본은 깊이 3이었으나 최종 실행에서는 모두 0으로 바뀌었으므로 실행 간 변동도 숨기지 않는다. 초기 러너 제한 실패 실행은 최종 비교 표에 혼합하지 않았다.

시간 제한 표본의 PVS 시험·재탐색·Killer/History 사용·갱신 횟수와 요청/실제 적용 옵션, 실제 착수·점수·VCF/VCT 중단 사유는 Logs/StageTenSamples.json 및 최종 XML에 전수 기록했다. 최종 quiet 흑 모두 ON에서는 Killer 17~19회·History 18~20회의 사용도 관찰됐다. 이를 깊이 3의 완료 부분만의 사용량으로 해석하지 않는다. 일부 수치는 중단된 다음 반복을 포함한 호출 전체 카운터다. A6의 counter/counterFour는 VcfWin으로 조기 종료하며 별도 THREAT 출력에 기록했다.

### 실제 기본 설정 기준 지표

아래는 최적화 두 옵션 OFF와 VCF·VCT·전술 확장 ON의 별도 기준 각 1회다. 위 5회 비교와 모집단을 합치거나 확장 OFF의 깊이 차이를 최적화 효과로 해석하지 않는다.

| 조건 | ms | 노드 | 완료 깊이 | 출처 | 중단 |
| --- | ---: | ---: | ---: | --- | --- |
| quiet 백 | 2000.063 | 11815 | 2 | Iterative | MaximumTime |
| busy 백 | 2000.059 | 10562 | 0 | TacticalDefense | MaximumTime |
| horizon 백 | 597.512 | 8806 | 0 | TacticalDefense | DepthLimit |
| quiet 흑 | 2000.055 | 12373 | 3 | Iterative | MaximumTime |

### 재현과 판정

최종 원본은 Logs/StageTenFinalEditMode.xml·Logs/StageTenFinalEditMode.log, Logs/StageTenPlayMode.xml·Logs/StageTenPlayMode.log다. 준비 표본 포함 196행(고정 깊이 96·시간 제한 96·실제 설정 4)은 Logs/StageTenSamples.json에, 준비 제외 각 모드 5회 중앙값·최대값은 Logs/StageTenSummary.json에 보관했다. 추출 도구는 기존 Temp의 StageTenSummary.ps1이며 다음 명령으로 다시 생성할 수 있다.

~~~powershell
$taskUnity = 'C:/Program Files/Unity/Hub/Editor/6000.3.23f1/Editor/Unity.exe'
# 루트 Assets·Packages·ProjectSettings를 Library/WhiteThreeUnity에 먼저 동기화
# 두 Unity 프로세스는 앞 프로세스 종료 후 순차 실행
& $taskUnity -batchmode -nographics -projectPath "$PWD/Library/WhiteThreeUnity" -runTests -testPlatform EditMode -assemblyNames EliteGomoku.EditModeTests -testResults "$PWD/Logs/StageTenFinalEditMode.xml" -logFile "$PWD/Logs/StageTenFinalEditMode.log"
& $taskUnity -batchmode -projectPath "$PWD/Library/WhiteThreeUnity" -runTests -testPlatform PlayMode -assemblyNames EliteGomoku.PlayModeTests -testResults "$PWD/Logs/StageTenPlayMode.xml" -logFile "$PWD/Logs/StageTenPlayMode.log"
./Temp/StageTenSummary.ps1 -ResultPath Logs/StageTenFinalEditMode.xml
git diff --check
git status --short
~~~

정확성 및 자동 Unity Edit/Play Mode 필수 회귀는 위 범위에서 통과했다. **같은 깊이 비용 감소와 같은 2초 완료 깊이 향상을 확인하지 못했으므로 설계서 14장의 성능 승인 조건을 충족한 10단계 완료로 표시하지 않는다.** 구현 옵션은 기본 OFF로 유지한다. 11단계는 시작하지 않았다.

미실행: Release 플레이어 빌드·배포, 수동 입력·장치 대국, 사람·외부 엔진 상대 강함·승률, P95·엄격한 2초 실시간 보장. 이번 시간 상한은 기존 협력적 중단이며 실제 반환 시간에는 소폭 초과가 있다. 관리 할당량·NPS의 별도 최적화 실험도 수행하지 않았다. 백 첫 응수 H8→I8 패치는 시작 로컬 소스에 없으므로 해당 패치 전용 회귀는 적용 대상이 아니며 새로 구현하지 않았다. 남은 문제는 최적화의 실측 효과 부족이며 규칙·평가·후보·전술 정책 변경으로 이 결과를 덮지 않았다. 커밋·푸시·PR은 수행하지 않았다.

## 10단계 성능 재검증 (2026-12-05)

**판정: 10단계 성능 미승인.** 정확성은 유지됐으나 같은 깊이 비용 감소와 같은 2초 조건 완료 깊이 향상을 함께 재현한 모드는 없다. 실제 대국의 두 옵션 OFF·전술 확장 ON은 그대로이며 11단계는 시작하지 않았다.

### 기준 SHA와 변경 범위

- 시작 HEAD와 로컬 `origin/main`, `git ls-remote origin refs/heads/main`으로 확인한 원격 main은 모두 `dfaef8a46385df6d0e38d44c43000102f1570d18`이다. 직전 검토 `dfaef8a` 이후 탐색 코드·테스트 차이는 없었고 시작 작업 트리는 깨끗했다. 최초 제한 환경의 원격 DNS 오류 후 읽기 전용 재조회는 성공했다.
- 이번 수정은 기존 `Assets/Tests/EditMode/GomokuSearchOptimizationTests.cs`의 벤치마크와 이 문서의 검증 기록뿐이다. 게임 코드·기본 옵션·렌주 규칙·평가·후보·전술·씬·UI·프로젝트 설정·패키지는 수정하지 않았다. 커밋·푸시·PR도 하지 않았다.
- 기존 깊이 2·5회 결과는 앞 절의 과거 기록으로 보존하며 이번 표에 합산하지 않았다. 게임 기능 변경이 아니므로 AI 활용 기록은 추가하지 않았다. 기존 기능 설명은 [선택적 PVS·Killer·History](Development_Records/AI_Usage_Log.md#선택적-pvskillerhistory-2026-12-05)를 따른다.

### 재현 조건과 원본 선택

같은 AMD Ryzen 7 9800X3D 8C/16T, Windows NT 10.0.26300 x64, Unity 6000.3.23f1 (09d2ecc7fb28) Editor Mono와 기존 `Library/WhiteThreeUnity` 실행 복사본을 사용했다. Release 플레이어 수치가 아니다. 이번 작업의 Unity 검증은 순차 실행했고 측정과 병렬인 별도 보조 테스트를 실행하지 않았다. 환경은 `Logs/StageTenRecheckEnvironment.json`, 첫/최종 소스 대조는 `Logs/StageTenRecheckSourceHashes.json`·`Logs/StageTenRecheckFinalSourceHashes.json`이다. Assets·Packages는 원본과 바이트가 같고 ProjectSettings의 유일한 차이는 CRLF/LF 줄바꿈이며 정규화한 본문은 같다.

국면은 기존 입력 그대로이며 좌표는 0-based다. 전체 225칸과 차례는 각 XML의 INPUT에 있다. 난수는 사용하지 않는다.

- quiet: 흑 (7,7),(6,6),(9,8),(4,9), 백 (8,7),(8,6),(5,8),(10,9). 같은 보드의 백·흑 차례를 각각 측정했다.
- busy/horizon: 흑 (5,7),(6,7),(7,7),(2,2),(3,3),(11,3),(12,4), 백 (9,9),(10,10),(5,3),(3,5),(10,2),(2,10), 백 차례. 두 입력의 차이는 시간 제한 경로의 최대 일반 깊이뿐이다.

모든 네 모드 비교는 Selective·AlphaBeta·Tactical 정렬·TT OFF·전술 확장 OFF다. 고정 깊이는 VCF/VCT 없이 깊이 3으로 실행했다. 시간 제한 비교는 기존 VCF·VCT ON, target=1800ms / maximum=2000ms, maxDepth=16(horizon만 1), maxNodes=maxChecks=long.MaxValue를 유지했다. 고정 깊이는 시간 제한 호출이 아니므로 2000ms를 넘는 깊이 4 시간과 2초 응답 시간을 섞지 않는다.

각 국면·깊이·실행 종류에서 모드별 준비 1회(run=-1) 후 10회(run=0~9)를 측정했다. 준비 순서는 0,1,2,3이고 측정 순서는 1,2,3,0 → 2,3,0,1 → 3,0,1,2 → 0,1,2,3으로 한 칸씩 회전했다. 실제 대국 설정도 별도로 준비 1회·측정 10회다. Stopwatch는 탐색 호출만 감쌌으며 합법성 재검사·독립 착수 가치 재계산·로그 출력은 타이머 밖이다. 중앙값은 정렬한 10개의 가운데 두 값의 평균이며 준비 표본은 제외했다.

첫 전체 실행의 깊이 3에서 quiet 흑은 둘 다 ON에 사용량이 있었지만 Killer·History 단독 모드는 둘 다 0이었다. 합계가 아닌 각 활성 모드 중 사용량 0 여부를 검사하도록 추가 조건을 보강하고 quiet 흑을 깊이 3·4·시간 제한·실제 설정까지 통째로 다시 실행했다. 최종 표는 첫 XML의 fixture 0~2와 최종 흑 XML의 fixture 3만 사용한다. 첫 XML의 fixture 3 전체는 제외했다. 이는 탐색·게임 코드 변경이 아닌 추가 깊이 측정 조건 변경이며 첫/최종 테스트 소스 해시는 별도 원본에 남겼다. quiet 백은 두 활성 모드에서 이미 사용됐으므로 깊이 4 조건에 해당하지 않았다.

최종 집계 원본은 `Logs/StageTenRecheckEditMode.xml`·`.log`(전체 회귀 및 fixture 0~2), `Logs/StageTenRecheckBlackFinal.xml`·`.log`(최종 fixture 3), `Logs/StageTenRecheckPlayMode.xml`·`.log`다. 초기 흑 필터에서 괄호를 이스케이프하지 않아 선택 0건이었던 `StageTenRecheckBlackDepthFour.xml`은 실행 통과나 측정 표본으로 사용하지 않았다. 최종 흑 실행은 실제 1건을 선택해 통과했다.

### 고정 깊이 비교

각 행은 준비 제외 10회다. ms·노드는 중앙값 (최대값), 재탐색·Killer·History는 실행별 횟수다. `n×10`은 run 0~9 모두 같은 n이며 배열은 그 순서의 실제 값이다. Killer·History 사용은 정렬 가능한 후보에서 양수 우선순위를 읽은 횟수로, 갱신 횟수나 실제 좌표 이동 횟수가 아니다.

| 국면 | 깊이 | 모드 | ms 중앙값 (최대) | 노드 중앙값 (최대) | PVS 재탐색 | Killer 사용 | History 사용 |
| --- | ---: | --- | ---: | ---: | --- | --- | --- |
| quiet 백 | 3 | 전부 OFF | 1560.731 (1766.288) | 1321 (1321) | 0×10 | 0×10 | 0×10 |
| quiet 백 | 3 | PVS만 ON | 2000.965 (2190.157) | 1547 (1547) | 12×10 | 0×10 | 0×10 |
| quiet 백 | 3 | Killer·History만 ON | 1563.508 (1769.507) | 1321 (1321) | 0×10 | 67×10 | 67×10 |
| quiet 백 | 3 | 둘 다 ON | 1998.122 (2199.445) | 1547 (1547) | 12×10 | 104×10 | 104×10 |
| busy 백 | 3 | 전부 OFF | 1115.245 (1315.566) | 1228 (1228) | 0×10 | 0×10 | 0×10 |
| busy 백 | 3 | PVS만 ON | 1121.465 (1305.932) | 1231 (1231) | 5×10 | 0×10 | 0×10 |
| busy 백 | 3 | Killer·History만 ON | 1118.068 (1344.106) | 1228 (1228) | 0×10 | 0×10 | 0×10 |
| busy 백 | 3 | 둘 다 ON | 1116.495 (1148.526) | 1231 (1231) | 5×10 | 0×10 | 0×10 |
| horizon 백 | 3 | 전부 OFF | 1120.591 (1343.474) | 1228 (1228) | 0×10 | 0×10 | 0×10 |
| horizon 백 | 3 | PVS만 ON | 1124.702 (1314.140) | 1231 (1231) | 5×10 | 0×10 | 0×10 |
| horizon 백 | 3 | Killer·History만 ON | 1112.255 (1125.392) | 1228 (1228) | 0×10 | 0×10 | 0×10 |
| horizon 백 | 3 | 둘 다 ON | 1133.046 (1350.065) | 1231 (1231) | 5×10 | 0×10 | 0×10 |
| quiet 흑 | 3 | 전부 OFF | 975.926 (1176.396) | 1543 (1543) | 0×10 | 0×10 | 0×10 |
| quiet 흑 | 3 | PVS만 ON | 1224.857 (1277.951) | 1563 (1563) | 13×10 | 0×10 | 0×10 |
| quiet 흑 | 3 | Killer·History만 ON | 983.000 (1171.018) | 1543 (1543) | 0×10 | 0×10 | 0×10 |
| quiet 흑 | 3 | 둘 다 ON | 1233.852 (1277.570) | 1563 (1563) | 13×10 | 16×10 | 16×10 |
| quiet 흑 | 4 | 전부 OFF | 10557.740 (11227.521) | 5547 (5547) | 0×10 | 0×10 | 0×10 |
| quiet 흑 | 4 | PVS만 ON | 12014.906 (13160.790) | 7040 (7040) | 50×10 | 0×10 | 0×10 |
| quiet 흑 | 4 | Killer·History만 ON | 10177.832 (11235.521) | 5542 (5542) | 0×10 | 545×10 | 1268×10 |
| quiet 흑 | 4 | 둘 다 ON | 11997.671 (13085.612) | 7041 (7041) | 50×10 | 608×10 | 2220×10 |

quiet 흑 깊이 4의 Killer·History 단독은 매회 545/1268회 사용됐다. 중앙 시간은 3.60%, 노드는 5개(0.09%) 줄었지만 같은 run 번호의 시간 감소는 6/10회였고 최대 시간은 11227.521→11235.521ms로 소폭 늘었다. 따라서 전체 국면에서 일관된 비용 개선으로 확대 해석하지 않는다. busy/horizon 깊이 3은 단독·동시 활성 모두 실제 사용 0회라 이 국면에서 Killer·History 효과는 검증하지 못했다.

### 시간 제한 네 모드 비교

각 행은 준비 제외 10회다. I=Iterative, D=TacticalDefense, T=TargetTime, M=MaximumTime, L=DepthLimit이며 배열은 run 0~9 순서다. D의 깊이 0은 준비된 전술 방어를 반환했지만 일반 탐색의 완료 반복 결과로 교체하지 못했다는 뜻이며 일반 탐색 완료나 전체 안전 증명이 아니다. horizon은 최대 일반 깊이 1로 끝나므로 2초를 전부 사용한 표본이 아니다. 노드는 전술 탐색과 짧은 방어 확인까지 포함한 호출 전체 누적 수다.

| 국면 | 모드 | ms 중앙값 (최대) | 노드 중앙값 (최대) | 완료 깊이 | 착수 출처 | 중단 사유 |
| --- | --- | ---: | ---: | --- | --- | --- |
| quiet 백 | 전부 OFF | 2000.046 (2000.115) | 11428 (11625) | [3,2,3,2,3,2,2,2,3,2] | I×10 | [T,M,T,M,T,M,M,M,T,M] |
| quiet 백 | PVS만 ON | 2000.052 (2000.069) | 11386 (11752) | 2×10 | I×10 | M×10 |
| quiet 백 | Killer·History만 ON | 1994.392 (2000.073) | 11383.5 (11653) | [2,2,3,2,3,3,3,2,3,3] | I×10 | [M,M,T,M,T,T,T,M,T,T] |
| quiet 백 | 둘 다 ON | 2000.053 (2000.101) | 11553 (11586) | [2,2,2,2,2,3,2,2,2,2] | I×10 | [M,M,M,M,M,T,M,M,M,M] |
| busy 백 | 전부 OFF | 2000.057 (2001.909) | 9905 (10071) | 0×10 | D×10 | M×10 |
| busy 백 | PVS만 ON | 2000.071 (2000.124) | 9984 (10114) | 0×10 | D×10 | M×10 |
| busy 백 | Killer·History만 ON | 2000.057 (2000.088) | 9947 (10041) | 0×10 | D×10 | M×10 |
| busy 백 | 둘 다 ON | 2000.053 (2000.389) | 10101.5 (10145) | 0×10 | D×10 | M×10 |
| horizon 백 | 전부 OFF | 585.409 (596.751) | 8241.5 (8365) | 0×10 | D×10 | L×10 |
| horizon 백 | PVS만 ON | 588.967 (600.200) | 8236.5 (8400) | 0×10 | D×10 | L×10 |
| horizon 백 | Killer·History만 ON | 585.811 (594.180) | 8240 (8365) | 0×10 | D×10 | L×10 |
| horizon 백 | 둘 다 ON | 587.692 (602.327) | 8290.5 (8369) | 0×10 | D×10 | L×10 |
| quiet 흑 | 전부 OFF | 2000.057 (2000.117) | 12432 (12770) | 3×10 | I×10 | M×10 |
| quiet 흑 | PVS만 ON | 2000.063 (2000.115) | 12338 (12604) | 3×10 | I×10 | M×10 |
| quiet 흑 | Killer·History만 ON | 2000.064 (2000.128) | 12520.5 (12774) | 3×10 | I×10 | M×10 |
| quiet 흑 | 둘 다 ON | 2000.057 (2000.120) | 12240 (12609) | 3×10 | I×10 | M×10 |

다음 카운터는 반환한 완료 깊이만이 아니라 중단된 다음 반복을 포함한다. PVS 재탐색은 전체 창 재탐색 진입 시도 카운터이므로 중단된 재탐색도 포함할 수 있다.

| 국면 | 모드 | 실행별 PVS 재탐색 | 실행별 Killer 사용 | 실행별 History 사용 |
| --- | --- | --- | --- | --- |
| quiet 백 | 전부 OFF | 0×10 | 0×10 | 0×10 |
| quiet 백 | PVS만 ON | 9×10 | 0×10 | 0×10 |
| quiet 백 | Killer·History만 ON | 0×10 | 0×10 | 0×10 |
| quiet 백 | 둘 다 ON | 9×10 | 0×10 | 0×10 |
| busy 백 | 전부 OFF | 0×10 | 0×10 | 0×10 |
| busy 백 | PVS만 ON | 17×10 | 0×10 | 0×10 |
| busy 백 | Killer·History만 ON | 0×10 | 0×10 | 0×10 |
| busy 백 | 둘 다 ON | 17×10 | 0×10 | 0×10 |
| horizon 백 | 전부 OFF | 0×10 | 0×10 | 0×10 |
| horizon 백 | PVS만 ON | 4×10 | 0×10 | 0×10 |
| horizon 백 | Killer·History만 ON | 0×10 | 0×10 | 0×10 |
| horizon 백 | 둘 다 ON | 4×10 | 0×10 | 0×10 |
| quiet 흑 | 전부 OFF | 0×10 | 0×10 | 0×10 |
| quiet 흑 | PVS만 ON | [22,16,16,16,20,22,22,19,19,19] | 0×10 | 0×10 |
| quiet 흑 | Killer·History만 ON | 0×10 | 0×10 | 0×10 |
| quiet 흑 | 둘 다 ON | [19,20,19,19,22,21,21,16,18,18] | [19,19,19,19,19,19,19,18,19,19] | [20,20,20,20,20,20,20,19,20,20] |

### 실제 대국 설정의 별도 기준

두 옵션 OFF, 전술 확장 ON, VCF·VCT ON의 별도 모집단이다. 네 모드 A/B 표와 합산하지 않았고, 이 설정에서 최적화가 적용됐다고 해석하지 않는다. 모든 표본에서 PVS 재탐색·Killer·History 사용은 0이다. 준비 제외 각 10회다.

| 국면 | ms 중앙값 (최대) | 노드 중앙값 (최대) | 완료 깊이 | 출처 | 중단 |
| --- | ---: | ---: | --- | --- | --- |
| quiet 백 | 2000.052 (2000.450) | 11572.5 (11774) | 2×10 | I×10 | M×10 |
| busy 백 | 2000.053 (2000.128) | 10120 (10218) | 0×10 | D×10 | M×10 |
| horizon 백 | 596.270 (600.883) | 8299 (8492) | 0×10 | D×10 | L×10 |
| quiet 흑 | 2000.062 (2000.119) | 12438 (12771) | 3×10 | I×10 | M×10 |

### 독립 정확성 및 기존 회귀 결과

최종 집계 고정 깊이 220표본(준비 포함, 측정만 200표본) 모두 네 모드 완료 점수와 독립 재평가한 반환 착수 가치가 일치했다. 기존 `ScoreChosenMove`·`ReferenceScore`를 재사용해 같은 Selective 후보 정책을 독립 전수 재귀로 읽었으며 PVS·Killer·History·TT·좁은 창 컷오프를 사용하지 않았다. 동일 국면·깊이·반환 좌표의 참조값만 1회 계산해 재사용했고 각 실행의 점수·실제 값 비교는 모두 수행했다. 탐색 측정의 캐시는 공유하지 않았다. 좌표 일치를 강제하지 않아 실제 값이 같은 다른 수는 동점으로 허용한다. 이번에는 각 조건에서 반환 좌표도 같았다. 원본은 XML의 VALUE/VALIDATED 및 `Logs/StageTenRecheckValues.log`다.

| 국면 | 깊이 | 네 모드 완료 점수 | 독립 실제 값 | 반환 좌표 (0-based) | 불일치 |
| --- | ---: | ---: | ---: | --- | ---: |
| quiet 백 | 3 | 74 | 74 | (8,8) | 0 |
| busy 백 | 3 | -40 | -40 | (4,7) | 0 |
| horizon 백 | 3 | -40 | -40 | (4,7) | 0 |
| quiet 흑 | 3 | 66 | 66 | (8,8) | 0 |
| quiet 흑 | 4 | 18 | 18 | (8,8) | 0 |

기존 독립 FullReference/Selective 정답 회귀 384조합(시드 4107~4109·흑백·깊이 1~4·네 모드·TT OFF/ON)도 통과했다. 아래 전체 실행은 첫 측정 조건의 테스트 소스이며, 이후 변경은 벤치마크의 모드별 깊이 4 추가 조건뿐이다. 최종 테스트 소스는 흑 단독 추가 실행에서 다시 Unity 컴파일 및 실행했다. 게임 코드와 나머지 정확성·전술·Play Mode 테스트 소스는 두 실행 사이에 같았다.

| 검사 | 이번 실행 결과 | 원본 |
| --- | --- | --- |
| Unity Edit Mode 전체 | 200 통과, 실패·스킵 0 (기존 172 + 10단계 비벤치 회귀 24 + 벤치마크 4) | StageTenRecheckEditMode.xml·.log |
| 최종 소스 quiet 흑 벤치마크 | 1 통과, 실패·스킵 0 (깊이 3·4, 시간 제한, 실제 설정) | StageTenRecheckBlackFinal.xml·.log |
| Unity Play Mode 전체 | 15 통과, 실패·스킵 0 | StageTenRecheckPlayMode.xml·.log |
| 규칙·독립 참조 | GomokuRulesTests 29 통과 | StageTenRecheckEditMode.xml |
| 기본 탐색·평가·TT | GomokuAITests 28, PositionEvaluatorTests 35, ZobristAndTranspositionTableTests 23 통과 | 같은 XML |
| 기존 전술·시간 제어 | GomokuVcfTests 17, GomokuVctAndExtensionTests 29, GomokuIterativeSearchTests 10 통과 | 같은 XML |
| 최적화 정확성·복원 | GomokuSearchOptimizationTests 비벤치 24 통과. 독립 정답·창 경계·실제 재탐색·노드 제한·예산·취소·예외·해시·전체 캐시 복원·미완료 TT 저장 금지·후보 보호·상태 분리·합성 전술 회귀 포함 | 같은 XML |
| 정적 검사 | git diff --check, 허용 파일 범위·참조 경로·UTF-8 BOM 없음 확인 | 최종 diff·파일 검사 |

### 성능 판정과 남은 한계

- Killer·History 단독은 quiet 흑 깊이 4에서 부분 비용 개선이 있었지만 2초 완료 깊이는 네 모드 모두 10/10회 깊이 3으로 같았다. quiet 백에서는 깊이 3 완료가 OFF 4/10→단독 6/10회(중앙 깊이 2→3)로 늘었으나 고정 깊이 3의 노드는 동일하고 시간은 0.18% 증가했다. 해당 시간 제한 호출의 사용 카운터도 모두 0이므로 이를 정렬 효과의 재현으로 승인하지 않는다.
- PVS만/둘 다 ON은 quiet 백 깊이 3 중앙 시간 +28.21%/+28.02%, 노드 +17.11%이고 시간 제한 깊이 3 완료도 각각 0/10·1/10회로 OFF 4/10회보다 낮았다. quiet 흑 깊이 3·4에서도 비용이 증가했고 완료 깊이는 늘지 않았다. busy/horizon에서도 PVS는 노드 1228→1231로 증가했다.
- Killer·History 단독의 busy 고정 깊이 시간은 0.25% 증가했고 horizon은 0.74% 감소했으나 두 국면의 사용 카운터는 0이고 노드도 같았다. 개선된 일부 수치와 악화된 조건을 함께 남기며 일관된 성능 향상으로 주장하지 않는다.
- 정확성 불일치 0건이지만 두 성능 조건을 함께 충족하지 못했으므로 **10단계 성능 미승인**이다. 실제 대국 적용이나 게임 강함 향상을 보고하지 않는다. 실제 대국 기본값과 전술 확장 정책은 그대로이며 11단계는 시작하지 않았다.
- 이번 네 모드 시간 제한 측정의 최대 반환 시간은 2001.909ms(국면 busy 백, 모드 전부 OFF, run 7)다. 기존 협력적 중단의 소폭 초과를 숨기지 않으며 엄격한 실시간 2000ms 보장으로 해석하지 않는다.
- 미실행: quiet 백 깊이 4는 깊이 3에서 두 활성 모드 모두 실제 사용이 있어 추가 실행 조건에 해당하지 않았다. Release 플레이어·배포·수동 장치 대국·할당량·NPS·P95·강함/승률 평가는 이번 요청 범위 밖으로 실행하지 않았다. 과거 .NET 보조 검사는 이번에 반복하지 않았으며 이번 정확성 근거는 실제 Unity 실행이다. 요청된 자동 검증에서 도구 부재로 남은 항목은 없다.

### 집계와 재실행

준비 포함 최종 원시 표본은 `Logs/StageTenRecheckSamples.json` 440행(고정 깊이 220·시간 제한 176·실제 설정 44), 준비 제외는 400행이다. `Logs/StageTenRecheckSummary.json` 40행은 각 10표본의 중앙값·최대값과 실행별 깊이·출처·중단·카운터를 포함한다. 원시 JSON에는 각 실행의 시간·노드·착수·점수·요청/실제 옵션·VCF/VCT 사유·갱신 횟수도 있다. XML 원본·환경·소스 해시와 함께 기존 Logs 생성 경로에 남겼으며 별도 검증 보관 폴더는 만들지 않았다.

~~~powershell
$taskUnity = 'C:/Program Files/Unity/Hub/Editor/6000.3.23f1/Editor/Unity.exe'
# 기존 Library/WhiteThreeUnity의 Assets·Packages·ProjectSettings를 원본과 대조·동기화
function Invoke-StageTenUnity($taskMode, $taskResult, $taskLog, $taskFilter = '') {
    $taskArgs = @('-batchmode', '-projectPath', ('"' + "$PWD/Library/WhiteThreeUnity" + '"'),
        '-runTests', '-testPlatform', $taskMode, '-testResults', ('"' + "$PWD/Logs/$taskResult" + '"'),
        '-logFile', ('"' + "$PWD/Logs/$taskLog" + '"'))
    if ($taskMode -eq 'EditMode') { $taskArgs += '-nographics' }
    if ($taskFilter) { $taskArgs += @('-testFilter', ('"' + $taskFilter + '"')) }
    else { $taskArgs += @('-assemblyNames', "EliteGomoku.${taskMode}Tests") }
    Start-Process -FilePath $taskUnity -ArgumentList $taskArgs -WindowStyle Hidden -Wait
}
Invoke-StageTenUnity EditMode StageTenRecheckEditMode.xml StageTenRecheckEditMode.log
Invoke-StageTenUnity PlayMode StageTenRecheckPlayMode.xml StageTenRecheckPlayMode.log
# 최종 소스의 전체 Edit Mode에도 흑 깊이 4가 포함됨. 아래는 이번 흑 교체 집계 재현용
Invoke-StageTenUnity EditMode StageTenRecheckBlackFinal.xml StageTenRecheckBlackFinal.log 'FourModeBenchmark\(3\)'
./Temp/StageTenRecheckSummary.ps1 -ResultPath Logs/StageTenRecheckEditMode.xml -AdditionalResultPath Logs/StageTenRecheckBlackFinal.xml
git diff --check
git status --short
~~~


## AI 대국 시작 시 플레이어 돌 선택 (2026-12-05)

- AI 대국의 첫 착수 전 `흑 (선공)`과 `백 (후공)`을 표시한다. 흑이 기본값이다. 백을 누르면 기존 비동기 착수 경로에서 AI가 유일한 합법 첫 수 H8에 흑돌을 두고 플레이어에게 백 차례를 넘긴다. 새 대국은 모드를 유지하되 돌 선택을 초기화한다.
- 색상 변경은 착수 전으로 제한한다. 이전 게임 AI 결과는 기존 취소 및 게임 ID 검사로 폐기한다. 로컬 2인·렌주 규칙·중반 탐색은 유지한다.
- .NET 8 보조 하네스에서 실제 변경 소스와 Core를 컴파일하여 흑·백 선택, 중앙 선공 및 교대, 입력 차단, 새 대국 취소, 로컬 2인 등 12개 흐름 확인을 통과했다. Unity UI 대신 테스트용 대역을 사용했다.
- Unity Play Mode에 백 선택·AI H8 선공·흑백 교대·새 대국 초기화 및 지연된 흑 AI 결과 폐기 케이스를 추가했다. Windows Unity 6000.3.23f1의 검증 복사본에서 관련 Play Mode 테스트를 실행했다. 첫 실행에서 활성화한 버튼을 같은 프레임에 클릭한 검증이 실패해 다음 프레임에 클릭하도록 고쳤고, 재실행에서 돌 선택·흑 AI 선공·이전 요청 취소 3건을 통과했다. 원본 프로젝트 에디터를 닫거나 수동 플레이하지 않았다.

## AI 초반 인접 응수 (2026-12-05)

- 실제 AI 대국에서 백의 첫 수와 흑의 두 번째 수만 직전 상대 돌의 인접 8칸에 제한한다. 중앙 H8 선공은 그대로이며 응수는 오른쪽 우선으로 판 안의 합법수만 검사한다.
- 예산이 끝나기 전에 인접수를 확정하지 못하면 떨어진 기본수 대신 미확정 결과를 돌려 기존 재시도 흐름을 사용한다. 세 번째 돌 이후의 일반 탐색, 로컬 2인 모드, 룰과 후보 반경은 변경하지 않았다.
- 원본과 동일한 소스로 Windows Unity 6000.3.23f1 Play Mode 관련 4건 통과, 실패·스킵 0. 백 H8→I8 응수, 백 I8에 대한 AI 흑 J8 응수, 가장자리·예산 중단·일반 탐색 복귀, 새 대국 취소를 확인했다. 전체 스위트, 원본 화면의 수동 플레이 및 릴리스 빌드는 실행하지 않았다.

## 흑 AI의 증명된 패배 처리 (2026-12-05)

- 실제 AI 대국의 흑 차례에서만 기권을 사용한다. 흑이 먼저 이기는 수가 없고 백의 즉시 완성점 두 곳을 막을 수 없거나, 유일 차단 뒤 백의 짧은 강제승이 확인됐거나, 기존 전수 방어 검사로 모든 합법 응수가 패배로 증명된 경우에만 기권한다. 타임아웃·취소·증명 미완료는 패배로 간주하지 않는다.
- 게임은 현재 대국과 동일한 결과만 적용하며, 돌을 추가하지 않고 백 승리와 흑 AI 기권을 표시한다. 일반 렌주 승패·백 AI의 동작은 유지한다.
- 원본 소스와 같은 검증 복사본에서 Unity 6000.3.23f1 Play Mode 관련 5건 통과, 실패·스킵 0. 합성 사삼, 열린 사, 차단 가능, 흑 선승, 시간/취소, 기존 초반 응수 및 백 VCF 적용을 확인했다. 사용자의 실제 기보와 전체 스위트, 릴리스 빌드는 미실행이다.

## 수업 과제용 오목 대국 (2026-12-05)

- 씬: Assets/Scenes/CourseGomoku.unity. 코드는 Assets/CourseGomoku/Scripts의 별도 어셈블리에 있다. 씬은 수업용 UI와 대국 코드에만 연결되고 기존 AI 어셈블리를 참조하지 않는다.
- 수업용 AI는 225칸 배열을 선형 순회하여 합법수 여부를 검사한다. 내 즉시 승리를 우선하고 상대가 바로 이기는 점을 차단한다. 나머지는 가로·세로·대각선의 연속돌과 열린 끝을 가중합해 가장 높은 점수를 선택한다. 근거는 수업 저장소의 [턴제 적 AI 점수 비교](https://github.com/blocks2094/GameAlgorithm_2026_2_2B/blob/59daab4aaf0939f09ca28f1189d877f7bc970b43/Assets/TurnGame_ToDo/Scripts/EnemyDecisionAI.cs#L15-L48)와 [대상 선형 비교](https://github.com/blocks2094/GameAlgorithm_2026_2_2B/blob/59daab4aaf0939f09ca28f1189d877f7bc970b43/Assets/ToDo_07/Scripts/TargetSelector.cs)다.
- 렌주 금수와 승패는 별도로 유지한다. 정확한 삼삼에 필요한 재귀 판정은 게임 규칙에만 사용하며 AI는 상대의 연속 수를 재귀 탐색하지 않는다. Negamax, Alpha-Beta, VCF/VCT, 반복 심화, 탐색용 해시 및 LUT는 제출 씬의 코드에 없다. 초반 인접 응수와 흑/백 선택은 유지하고 강제승 추정 기권은 사용하지 않는다.
- Unity 6000.3.23f1 Play Mode 관련 4건 통과: 제출 씬 실제 포인터 입력과 흑·백 교대·새 대국, 즉시 승리, 유일 방어, 중앙 선공 및 삼삼·사사 판정. 검증한 파일과 원본에 반영한 파일의 해시 일치를 확인했다.
- 제출 시 새 씬을 열어 Play한다. 실행 파일이 필요하면 제출용 빌드 구성에 이 씬만 추가한다. 기존 SampleScene과 기본 Build Settings는 바꾸지 않았으며 Windows 플레이어 빌드 또는 기존 전체 회귀는 실행하지 않았다.
