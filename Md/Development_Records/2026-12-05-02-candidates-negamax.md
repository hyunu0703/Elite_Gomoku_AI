# 2026-12-05-02 후보 생성과 기본 Negamax

- 날짜(KST): 2026-12-05
- 상태: 완료 (3단계 순수 C# 구현 및 Edit Mode 검증)
- 설계 단계와 기준: 설계서 7장, 8장 및 14장 3단계; 즉시 승리·방어와 얕은 탐색 정답
- 코드 식별: `df41b3f2d00bc5cef7030c5209b4f817fc591faf` 기준 미커밋 변경. 신규 `GomokuAI.cs`, `GomokuAITests.cs`와 Unity 생성 meta, 본 기록·색인·개발 현황·설계서의 현황 안내 한 문구
- 사용 도구/AI: Codex (GPT-6), PowerShell, .NET 10 하네스, Unity 6000.3.23f1 Test Runner

## 목표와 완료 조건

즉시 승리 우선, 합법 방어, 거리 2 후보와 전체 합법수 참조 모드, 고정 깊이 기본 Negamax 및 얕은 독립 Minimax 비교. 기존 규칙·평가 회귀와 중단 복원 검증. 화면 AI 연결, Alpha-Beta, TT, 반복 심화와 VCF/VCT는 이번 구현 범위 밖이며 후속 단계에서 진행한다.

## AI 활용: 질의 Q1

### 질문 원문

> 이제 설계서 3단계인 후보 생성과 기본 Negamax를 구현하고 검증해. 이번에 만든 기록 방식에 따라 개발 과정과 AI 활용 내용도 함께 남겨줘.

### AI 답변 요약

기존 GomokuBoard.TryPlay/Undo와 RenjuRules를 재사용하고 독립 스냅샷에서 탐색한다. 선택적 후보는 자신의 즉시 승리 → 상대 단일 승리점의 합법 차단 → 검증된 공격·반격 → 거리 2 일반 후보 순으로 결정한다. 전체 합법수 참조 모드로 제한의 영향을 분리한다. 가지치기 없는 Negamax를 독립 최대최소 탐색과 비교하며, 규칙 예산 중단은 정상 평가나 금수로 취급하지 않는다.

### 실제 반영 및 결정

| 제안 | 적용 / 수정 / 기각 | 실제 파일·함수 또는 문서 | 이유와 동작 |
| --- | --- | --- | --- |
| 순수 C# 탐색과 기존 상태 소유권 유지 | 적용 | [GomokuAI.cs](../../Assets/Scripts/Core/GomokuAI.cs) `FindBestMove`, `Search` | 호출별 스냅샷 한 번 복제, 자식은 기존 TryPlay/Undo 사용, finally 복원. Game과 UI 미변경 |
| 후보 API를 Board에 추가하는 권장 구조 | 수정 | 같은 파일 `CollectCandidates` | 후보는 보드 상태의 소유 책임과 분리된 탐색 정책이므로 AI에 배치. 규칙은 기존 RenjuRules만 사용 |
| 거리·후보 제한과 완전 참조 정책 분리 | 적용 | `CandidatePolicy`, `CollectCandidates` | Selective 일반 후보 루트 32/내부 16, Chebyshev 거리 2. 검증된 공격·반격(정렬 점수 1500 이상)은 상한·거리 제한 밖에서도 보존. FullReference는 전체 합법수와 중앙 첫 수 계약 유지 |
| 즉시 승리·방어 우선 | 적용 | `CollectCandidates`, `EvaluateLeaf` | 자신의 승리 우선, 유일한 상대 승리점의 합법 차단. 복수 승리점 또는 금수 차단이면 합법 응수를 탐색하고 자식 승리로 패배 확인. 깊이 경계에서도 현재 차례의 즉시 승리/합법수 없음 전수 확인 |
| 기본 Negamax와 안전한 미완료 구분 | 적용 | `SearchResult`, `Search` | 가지치기 없음, mate 거리 점수, 점수 동점 시 작은 인덱스. Completed/NoLegalMove/Terminal/Unresolved/Cancelled/Error 구분. 미완료 깊이의 착수·점수 폐기 |
| 참조 및 복원 검증 | 적용 | [GomokuAITests.cs](../../Assets/Tests/EditMode/GomokuAITests.cs) | 전체 배열 착수와 독립 문자열 규칙 참조기를 사용하는 Minimax 비교, 응수 전수 검사, 정책 교차 호출 및 중단 회귀 |

검색 결과의 Color/Version은 입력 스냅샷 문맥이다. 이 단계에서는 게임 ID·작업 ID를 연결하는 실제 AI 턴 적용 경로를 추가하지 않았다. 시간 제어 7단계의 반복 심화·fallback·UI 적용 검증을 완료했다는 뜻이 아니다. 현재 기본 깊이 경계는 한 수 승리 확인까지이며 연속 강제 수의 제한적 전술 확장은 9단계에 남아 있다.

### 검증 또는 수정

좌표는 모두 0-based이며 테스트의 문자열 원문은 위 테스트 파일에 보존한다. 새 문제는 프로젝트 합성 국면이고 외부 엔진 정답 문제로 표시하지 않는다. 기존 규칙 회귀는 ReferenceRenjuRules 독립 문자열 구현과 비교한다.

| 검사·문제 ID | 입력·기대 결과 | 실행 방법·환경 | 실제 결과 | 근거 |
| --- | --- | --- | --- | --- |
| 최초 금수 방어 fixture | 흑 `2,7 7,3 7,4 7,5 7,6 7,8`, 백 `3,7 4,7 5,7 6,7`, 흑 차례. 최초 패배 기대 | .NET 10 하네스 | 실패: 전수 검사에서 흑 `(7,2)` 즉시 승리 발견. 기대값 오류 | `ForbiddenBlockStillAllowsWinningCounterattack`에 원래 국면을 승리 회귀로 보존 |
| 수정 금수 방어 | 흑 `2,7 6,6 8,8 6,8 8,6`, 백 `3,7 4,7 5,7 6,7`, 흑 차례. `(7,7)` 삼삼 금수, 다른 승리·방어 없음 | 독립 참조기로 모든 합법 응수 후 상대 즉시 승리 재검사 | Unity 및 .NET 통과 | `ImmediateDefenseAgreesWithAllLegalResponses` |
| 후보 정책 | 중앙 첫 수 1개, 중앙 돌 이후 24개/내부 16개/완전 224개, 분산 돌 루트 32개, 모서리 8개, 전술·반격 보존 및 흑 금수 제외 | .NET 및 Unity Edit Mode | Unity 및 .NET 통과 | `OpeningDistanceLimitsAndReferenceAreDistinct`, `TacticalMovesAreNotTruncatedAndForbiddenMovesAreExcluded` |
| 즉시 승리·방어 | 양 색상 자신의 승리 우선, 유일한 합법 차단, 금수 차단점과 두 승리점의 강제 패배 | 독립 규칙 전수 응수 비교 | Unity 및 .NET 통과 | `OwnWinPrecedesDefense`, `ImmediateDefenseAgreesWithAllLegalResponses` |
| 얕은 참조 탐색 | `(x+2y)%4<2`이면 흑, 아니면 백인 무늬에서 인덱스 111/112/127/144만 비움. 흑 깊이1, 백 깊이2, 흑 깊이3 | 배열 기반 독립 Minimax와 FullReference Negamax 점수 비교. 같은 정적 평가 사용, 규칙·착수·부호 전파는 독립 | Unity 및 .NET 통과 | `FullNegamaxMatchesIndependentMinimax`; 선택적 호출 뒤 완전 모드 재조회도 비교 |
| 중단·취소와 상태 | RuleBudget maxChecks 0/30/500/1200, 0ms, 사전 취소. Unresolved/Cancelled, 착수 -1, 완료 깊이 0, 원본 불변. 자식 탐색 진입 후 중단 포함 | .NET 및 Unity Edit Mode | Unity 및 .NET 통과 | `InterruptedAndCancelledSearchesPreserveInput`; 돌·차례·종료·버전·마지막 수·돌 수·기존 Undo 이력 비교 |
| 종료·오입력 | 꽉 찬 보드 Terminal, 흑 장목만 가능한 빈 칸 NoLegalMove, 승리 후 후보 없음, 잘못된 깊이·버퍼 거부 | .NET 및 Unity Edit Mode | Unity 및 .NET 통과 | `TerminalNoLegalMoveAndInvalidArgumentsAreDistinct` |
| 기존 규칙·평가 | 1~2단계 승리·금수·독립 참조기·중단·착수/복원·평가 계약 회귀 | 이번 하네스에서 재실행 | 통과 52건 | `GomokuRulesTests`, `PositionEvaluatorTests` |
| Unity 설치 DLL 참조 컴파일 | 전체 Runtime/Core와 기존 씬·Play Mode 테스트 컴파일 | `dotnet build Temp/StageOneChecks/UnityCompile.csproj --no-restore` | 오류 0, 기존 Inspector 할당 필드 CS0649 경고 11건 | 로컬 `Logs/StageThreeUnityDllCompile.log`; 실제 Unity Test Runner 결과와 별개 |
| Unity 실행 준비 | 원래 프로젝트 batch 실행 | 샌드박스 실행 후 일반 사용자 환경 재시도 | 최초 WMI 초기화 오류. 일반 환경에서는 현재 열린 원본 Unity와 충돌하여 종료. 원본은 종료하지 않고 Temp의 별도 복사본으로 전환 | 로컬 `Logs/StageThreeUnity.log`는 이후 정상 복사본 실행 로그로 대체 |

실행 명령:

```powershell
# 기존 로컬 .NET 하네스에 GomokuAITests fixture 추가 후 실행 (하네스는 Temp, 소스 미포함)
dotnet run --project Temp/StageOneChecks/RulesChecks.csproj
# 원본 Assets/Packages/ProjectSettings를 Temp/StageThreeUnity에 복사한 후 실행
Unity.exe -batchmode -nographics -projectPath <repo>/Temp/StageThreeUnity -runTests -testPlatform EditMode -testResults <repo>/Logs/StageThreeUnityResults.xml -logFile <repo>/Logs/StageThreeUnity.log
```

하네스는 Unity 패키지의 NUnit DLL과 Core/EditMode 코드를 직접 컴파일하고, 씬 배치 검사 1건은 제외한다. 다른 PC에서 정식 재현은 Unity Test Runner의 전체 Edit Mode 실행을 사용한다. 임시 하네스만을 Unity 실행 근거로 쓰지 않는다. 해시·증분 후보·평가 캐시·TT는 이번에 도입하지 않았으므로 해당 캐시의 증분/정책 분리 검사는 해당 없음. 후보는 매번 전체 보드에서 재계산한다.

### 최종 실행과 보관 근거

- 실행 환경: Windows 11, Unity 6000.3.23f1 Editor/Mono Test Runner, .NET SDK 10.0.401 별도 하네스. 2026-12-05 KST 실행. 성능 벤치마크가 아닌 기능 회귀 검사
- Unity 최종 결과: 67/67 통과, 실패·스킵 0, Test Runner 종료 코드 0. 로컬 원본 `Logs/StageThreeUnityFinalResults.xml`, `Logs/StageThreeUnityFinal.log`. 최초 복사본 실행 66/66 통과 후 원래 오류 fixture의 반격 승리 회귀와 정책·중단 확인을 보강하여 최종 소스로 재실행
- .NET 최종 결과: 66/66 통과, 실패 0. 로컬 원본 `Logs/StageThreeChecks.log`. 기존 규칙·평가 52건, 신규 AI 14건
- [Unity 결과 사본](Evidence/2026-12-05-02/UnityEditModeResults.xml): XML의 절대 검증 프로젝트 경로를 `validation-project/`, 출력 내 사용자 데이터 경로를 `user-data/`로 치환. 테스트명·결과·수치 보존. SHA-256 `C56BE75C0FAC58532C13AE8AB0293F08F8FD5E42BAD514F68C2FD349AE477EEE`
- [.NET 결과 사본](Evidence/2026-12-05-02/DotNetChecks.txt): 최종 통과 출력 원문, 개인정보·절대 경로 없음 확인. SHA-256 `5694FBFDCB0B7BFB3C7E6ADEC2FA6E23D8024B48D6D580847E407B925E0786B3`
- `Assets/Scripts/Core/GomokuAI.cs` SHA-256 `3AC675E87E8F0825DF297B5F8AB6C9780FF840A6009C918CC85F665D35321CF7`
- `Assets/Tests/EditMode/GomokuAITests.cs` SHA-256 `8A405448E45D10D81AE65B27B12CFA175EAB84DA698A4D21F56310F3C598297A`
- 문서 정적 검사: 상대 링크 존재, 색인·개발 현황의 단계 및 검사 건수 일치, 이전의 Negamax 미구현 문구 수정, Git diff 공백 검사, 신규 C#/Markdown BOM 없음 확인
- 예외 경로: `Search`의 성공 착수 직후 try/finally와 `GomokuBoard.TryPlay`의 실패 복원을 정적 확인. 예외를 강제로 주입한 실행 검사는 미실행. 실제 실행은 규칙 예산 중단과 취소의 원본 불변을 검사
- Unity Play Mode, Windows Release 빌드, 실제 AI 대국, 강함·속도 측정: 미실행. 이번 변경은 순수 탐색과 Edit Mode 테스트이며 UI·씬·패키지·플랫폼·입력 설정 변경 없음

## 성능 실험

해당 없음. 이번 작업은 정확성 기준 구현이며 강함·성능 향상 미측정. 노드 수는 탐색 결과에 제공하되 속도·NPS 개선 근거로 쓰지 않는다. 노드별 후보 작업 배열과 기존 규칙·평가의 할당이 남아 있어 노드당 0B 목표를 달성했다고 주장하지 않는다.

## 남은 문제와 다음 작업

Unity 최종 67건(기존 53 + 신규 14), .NET 최종 66건(씬 배치 1건 제외) 모두 통과. 신규 meta 2개는 임시 프로젝트의 Unity가 생성한 파일을 그대로 반영했고 최종 검사 소스와 원본 소스의 SHA-256 일치 확인. 기록 색인과 개발 현황 갱신 완료. 화면 AI 턴 연결·실제 대국·Play Mode 신규 검사는 이번 범위에서 수행하지 않음. 다음 단계는 4단계 Alpha-Beta와 정렬이며 완전 참조 모드를 비교 기준으로 유지한다.

## 발표·제출에 사용할 설명

독립 보드 입력 → 같은 국면의 정확한 합법성 판정과 후보 정책 선택 → 후보별 착수/상대 관점 점수 부호 반전/복원 → 최선 착수 및 완료 상태 반환. 승리 점수와 작은 정적 잠재력의 점수 영역을 분리한다. 잘못 만든 패배 fixture를 독립 응수 검사에서 발견하고 반격 승리 회귀와 실제 금수 패배 문제로 나누어 수정한 근거도 함께 설명할 수 있다. 화면 AI와 Alpha-Beta 이후 알고리즘은 계획이다.
