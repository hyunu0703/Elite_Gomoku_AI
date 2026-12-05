# 오목 개발 현황

- 기준일: 2026-12-05
- 개발 기준: 루트 `AGENTS.md`, 알고리즘 설계서 14장 구현 순서, C# 코딩 규칙 및 Unity 설계 규칙
- 현재 범위: 1단계 로컬 2인 대국, 2단계 패턴 참조 분류·평가, 3단계 후보 생성·기본 Negamax, 4단계 Alpha-Beta·탐색 정렬, 5단계 착수·복원 증분 캐시와 LUT, 6단계 Zobrist 해시와 TT, 7단계 반복 심화·시간 제한·취소와 AI 턴 연결, 8단계 VCF 공격·방어, 9단계 VCT 공격·방어와 전술 확장 (이번 판단 보완 필수 회귀 통과)
- AI 착수 탐색: 기존 고정 깊이 API 보존, TT OFF 반복 심화와 VCF·VCT 공격·방어 및 제한 전술 확장, 사람 흑·AI 백 화면 연결 구현. 강함 측정은 미수행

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
| `Assets/Scripts/Runtime/GomokuGame.cs` | 실제 보드·모드 소유, 사람 판정과 백 AI 작업, 게임·작업·턴·버전·모드 문맥 확인, 확정 보드 적용과 복구·재시도·취소 |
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
