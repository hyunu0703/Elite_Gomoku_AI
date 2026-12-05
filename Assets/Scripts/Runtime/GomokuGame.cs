using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace EliteGomoku
{
    /// <summary>
    /// 실제 대국 상태와 독립 판정 작업 및 새 게임 수명 소유
    /// </summary>
    [RequireComponent(typeof(GomokuView))]
    public sealed class GomokuGame : MonoBehaviour
    {
        // 사람 착수 판정의 최대 협력적 시간 예산
        [SerializeField] private int ruleMilliseconds = 2000;

        // 실제 보드와 화면 연결
        private GomokuBoard board;
        private GomokuView view;

        // 지연 결과의 적용 문맥과 작업 수명
        private CancellationTokenSource cancellation;
        private long gameId;
        private long requestId;
        private int retryMove = -1;
        private bool isPending;
        private bool playAgainstAi;
        private Stone playerColor = Stone.Black;
        private bool aiRecovery;

        // 결정적 작업 수명 검증과 요청 지연 측정용 비직렬화 연결점
        private Func<GomokuBoard, CancellationToken, Task<TimedSearchResult>> aiWork = null;
        private Action<TimedSearchResult, double, double> aiMeasured = null;
        private Action<long> aiFinished = null;
        public bool PlayAgainstAi => playAgainstAi;
        public bool IsAiRecovery => aiRecovery;
        private bool IsAiTurn => playAgainstAi && board != null && board.Outcome == GameOutcome.Ongoing && board.SideToMove != playerColor;
        public GomokuBoard Snapshot => board.Clone();
        public bool IsPending => isPending;

        // 필수 화면 참조 확보
        private void Awake()
        {
            // 동일 객체의 명시적 구성 검사
            view = GetComponent<GomokuView>();

            if (view == null)
            {
                Debug.LogError("GomokuView reference is missing", this);
                enabled = false;
            }
        }


        // 활성 수명 동안 입력 이벤트 연결
        private void OnEnable()
        {
            // 해제 가능한 메서드 참조로 중복 구독 방지
            view.MoveRequested += TryPlayerMove;
            view.RestartRequested += StartGame;
            view.RetryRequested += RetryMove;
            view.ModeRequested += ChangeMode;
            view.ColorRequested += SelectPlayerColor;

            if (board != null)
            {
                Render(aiRecovery ? "AI가 착수를 확정하지 못했어요. 재시도하거나 새 대국을 시작하세요." : StatusText(), IsAiTurn, aiRecovery || retryMove >= 0);
                StartAiTurn();
            }
        }


        // 화면 구성 완료 후 첫 대국 시작
        private void Start()
        {
            // 다른 컴포넌트의 Awake 순서에 의존하지 않는 초기화
            if (!view.Initialize())
            {
                enabled = false;
                return;
            }

            StartGame();
        }


        // 작업 취소와 이벤트 해제
        private void OnDisable()
        {
            // 비활성 객체에 지연 작업의 UI 접근 차단
            CancelSearch();
            view.MoveRequested -= TryPlayerMove;
            view.RestartRequested -= StartGame;
            view.RetryRequested -= RetryMove;
            view.ModeRequested -= ChangeMode;
            view.ColorRequested -= SelectPlayerColor;
        }


        // 기존 판정 결과를 폐기하고 빈 대국 시작
        public void StartGame()
        {
            // 게임 ID 변경으로 이전 스냅샷의 적용 차단
            CancelSearch();
            gameId++;
            board = new GomokuBoard();
            retryMove = -1;
            aiRecovery = false;
            playerColor = Stone.Black;
            Render(OpeningText(), false, false);
        }


        // 현재 사람 차례의 착수를 독립 작업 공간에서 판정
        public async void TryPlayerMove(int index)
        {
            // 연속 입력과 종료 상태 및 잘못된 좌표의 조기 차단
            if (!isActiveAndEnabled || board == null || isPending || IsAiTurn || aiRecovery || board.Outcome != GameOutcome.Ongoing)
            {
                return;
            }

            if (index < 0 || index >= GomokuBoard.CellCount || board[index] != Stone.Empty)
            {
                Render("비어 있는 교차점을 선택하세요", false, retryMove >= 0);
                return;
            }

            // 작업별 독립 보드와 취소 토큰 및 문맥 보관
            var snapshot = board.Clone();
            var source = new CancellationTokenSource();
            cancellation = source;
            long expectedGame = gameId;
            long expectedRequest = ++requestId;
            long expectedVersion = board.Version;
            int expectedTurn = board.MoveCount;
            Stone expectedColor = board.SideToMove;
            int milliseconds = Mathf.Clamp(ruleMilliseconds, 1, 2000);
            isPending = true;
            Render("착수 판정 중…", true, false);

            try
            {
                // Unity API 없는 순수 규칙을 작업 스레드에서 실행
                MoveVerdict verdict = await Task.Run(() => snapshot.TryPlay(index, new RuleBudget(milliseconds, source.Token)));

                if (!CanApply(expectedGame, expectedRequest, expectedVersion, expectedTurn, expectedColor, index, source))
                {
                    return;
                }

                // 동일 국면의 확정 결과만 적용하며 메인 스레드 재판정 생략
                isPending = false;

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                {
                    board = snapshot;
                    retryMove = -1;
                    Render(StatusText(), IsAiTurn, false);
                    StartAiTurn();
                }
                else
                {
                    retryMove = verdict == MoveVerdict.Unknown ? index : -1;
                    Render(VerdictText(verdict), false, retryMove >= 0);
                }
            }
            catch (Exception exception)
            {
                // 현재 요청 오류만 기록하고 같은 위치 재시도 허용
                if (CanApply(expectedGame, expectedRequest, expectedVersion, expectedTurn, expectedColor, index, source))
                {
                    Debug.LogException(exception, this);
                    isPending = false;
                    retryMove = index;
                    Render("판정 오류 · 재시도 또는 다른 위치를 선택하세요", false, true);
                }
            }
            finally
            {
                // 작업 종료 후에만 작업 소유 토큰 해제
                if (ReferenceEquals(cancellation, source))
                {
                    cancellation = null;
                }

                source.Dispose();
            }
        }


        // 이전 결과의 적용 권한 제거와 협력적 취소
        public void CancelSearch()
        {
            // 작업 자원은 해당 작업의 finally에서 정리
            requestId++;
            cancellation?.Cancel();
            cancellation = null;
            isPending = false;
        }


        // 사용자가 요청한 동일 위치의 새 예산 재시도
        private void RetryMove()
        {
            // 자동 반복 없이 명시적 입력만 처리
            if (isPending)
            {
                return;
            }

            if (aiRecovery && IsAiTurn)
            {
                aiRecovery = false;
                StartAiTurn();
            }
            else if (retryMove >= 0)
            {
                TryPlayerMove(retryMove);
            }
        }


        // 작업 결과와 현재 대국의 전체 적용 문맥 비교
        private bool CanApply(long expectedGame, long expectedRequest, long expectedVersion, int expectedTurn,
            Stone expectedColor, int index, CancellationTokenSource source)
        {
            // 취소와 수명 및 좌표 소유권 확인
            return this != null && isActiveAndEnabled && !source.IsCancellationRequested &&
                ReferenceEquals(cancellation, source) && board != null && board.Outcome == GameOutcome.Ongoing &&
                index >= 0 && index < GomokuBoard.CellCount &&
                gameId == expectedGame && requestId == expectedRequest && board.Version == expectedVersion &&
                board.MoveCount == expectedTurn && board.SideToMove == expectedColor && board[index] == Stone.Empty;
        }


        // 시작 전 또는 종료 후에만 게임 모드 변경 및 같은 씬의 새 대국 시작
        private void ChangeMode(bool enabledAi)
        {
            // 판정과 탐색 중 또는 진행 중 첫 수 이후의 전환 차단
            if (isPending || (board != null && board.MoveCount > 0 && board.Outcome == GameOutcome.Ongoing))
            {
                return;
            }

            playAgainstAi = enabledAi;
            StartGame();
        }


        // 첫 착수 전 플레이어 색상 선택과 흑 AI 첫 차례 시작
        private void SelectPlayerColor(Stone color)
        {
            // 시작 후 색상 변경과 중복 AI 요청 차단
            if (!isActiveAndEnabled || !playAgainstAi || board == null || board.MoveCount != 0 ||
                board.Outcome != GameOutcome.Ongoing || isPending || aiRecovery ||
                (color != Stone.Black && color != Stone.White))
            {
                return;
            }

            // 플레이어 색의 반대편을 AI 차례로 사용
            playerColor = color;
            retryMove = -1;
            Render(OpeningText(), IsAiTurn, false);
            StartAiTurn();
        }


        // 모드와 입력 소유권을 화면에 전달
        private void Render(string message, bool locked, bool canRetry)
        {
            // 화면은 게임이 소유한 상태의 표시만 담당
            view.Render(board, message, locked, canRetry);
            bool canChooseColor = !isPending && !aiRecovery && board.MoveCount == 0 && board.Outcome == GameOutcome.Ongoing;
            view.RenderMode(playAgainstAi, !isPending && (board.MoveCount == 0 || board.Outcome != GameOutcome.Ongoing),
                canChooseColor);
        }


        // AI 차례의 독립 스냅샷과 작업 수명 시작
        private async void StartAiTurn()
        {
            // 중복 요청과 종료 및 복구 대기의 자동 재시도 차단
            if (!isActiveAndEnabled || !IsAiTurn || isPending || aiRecovery)
            {
                return;
            }

            var requestClock = System.Diagnostics.Stopwatch.StartNew();
            var snapshot = board.Clone();
            var source = new CancellationTokenSource();
            cancellation = source;
            CancellationToken token = source.Token;
            long expectedGame = gameId;
            long expectedRequest = ++requestId;
            long expectedVersion = board.Version;
            int expectedTurn = board.MoveCount;
            Stone expectedColor = board.SideToMove;
            bool expectedMode = playAgainstAi;
            var work = aiWork;
            isPending = true;
            Render("AI가 생각 중…", true, false);

            try
            {
                // 작업 스레드에는 독립 보드와 토큰 및 미리 캡처한 연결점만 전달
                double workerMilliseconds = 0;
                TimedSearchResult result = await Task.Run(async () =>
                {
                    var workerClock = System.Diagnostics.Stopwatch.StartNew();
                    TimedSearchResult value = work == null
                        ? FindAiMove(snapshot, token)
                        : await work(snapshot, token);
                    workerMilliseconds = workerClock.Elapsed.TotalMilliseconds;
                    return value;
                });

                // 오래된 결과는 메시지와 입력 상태까지 전부 폐기
                if (!IsCurrentAi(expectedGame, expectedRequest, expectedVersion, expectedTurn, expectedColor, expectedMode, source))
                {
                    return;
                }

                bool valid = result.Status == SearchStatus.Completed && result.Move >= 0 && result.Move < GomokuBoard.CellCount &&
                    CanApply(expectedGame, expectedRequest, expectedVersion, expectedTurn, expectedColor, result.Move, source) &&
                    result.SourceVersion == expectedVersion && result.SourceColor == expectedColor &&
                    (result.Verdict == MoveVerdict.Legal || result.Verdict == MoveVerdict.Win) &&
                    result.NextBoard != null && result.NextBoard.MoveCount == expectedTurn + 1 &&
                    result.NextBoard.Version == expectedVersion + 1 && result.NextBoard.LastMove == result.Move &&
                    result.NextBoard[result.Move] == expectedColor && result.NextBoard.SideToMove == playerColor;
                bool resigned = result.Status == SearchStatus.ForcedLoss && expectedColor == Stone.Black &&
                    result.SourceVersion == expectedVersion && result.SourceColor == expectedColor &&
                    result.NextBoard != null && result.NextBoard.Outcome == GameOutcome.WhiteWin &&
                    result.NextBoard.Version == expectedVersion + 1 && result.NextBoard.MoveCount == expectedTurn &&
                    result.NextBoard.LastMove == board.LastMove;
                isPending = false;

                if (resigned)
                {
                    // 실제 돌을 더 놓지 않고 백 승리와 대국 종료 표시
                    board = result.NextBoard;
                    aiRecovery = false;
                    Render("백 승리 · 흑 AI 기권", true, false);
                }
                else if (valid)
                {
                    // 동일 문맥의 착수 후 보드를 재귀 판정 없이 한 번만 교체
                    board = result.NextBoard;
                    aiRecovery = false;
                    Render(StatusText(), false, false);
                }
                else
                {
                    if (result.Status != SearchStatus.Unresolved && result.Status != SearchStatus.Cancelled)
                    {
                        Debug.LogError("AI result rejected: " + result.Status + " " + result.Error, this);
                    }

                    EnterAiRecovery();
                }

                aiMeasured?.Invoke(result, workerMilliseconds, requestClock.Elapsed.TotalMilliseconds);
            }
            catch (Exception exception)
            {
                // 현재 작업의 예외만 진단하고 보드와 차례 유지
                if (IsCurrentAi(expectedGame, expectedRequest, expectedVersion, expectedTurn, expectedColor, expectedMode, source))
                {
                    Debug.LogException(exception, this);
                    isPending = false;
                    EnterAiRecovery();
                }
            }
            finally
            {
                // 예전 finally의 새 요청 상태 변경 차단 및 해당 작업의 CTS 해제
                if (ReferenceEquals(cancellation, source))
                {
                    cancellation = null;
                }

                source.Dispose();
                aiFinished?.Invoke(expectedRequest);
            }
        }


        // 유일한 중앙 첫 수와 이후의 일반 AI 탐색 분리
        private static TimedSearchResult FindAiMove(GomokuBoard snapshot, CancellationToken token)
        {
            // 빈 보드는 중앙만 합법이므로 기존 합법 기본수 준비로 종료
            var ai = new GomokuAI();
            return snapshot.MoveCount == 0
                ? ai.FindTimedMove(snapshot, token, targetMilliseconds: 0)
                : ai.FindTimedMove(snapshot, token, useAdjacentOpeningReply: true, allowBlackResignation: true);
        }


        // 결과 좌표와 무관한 활성 AI 요청 문맥 확인
        private bool IsCurrentAi(long expectedGame, long expectedRequest, long expectedVersion, int expectedTurn,
            Stone expectedColor, bool expectedMode, CancellationTokenSource source)
        {
            // 새 대국과 모드 및 활성 객체와 작업 소유권 전체 비교
            return this != null && isActiveAndEnabled && ReferenceEquals(cancellation, source) &&
                !source.IsCancellationRequested && expectedMode && playAgainstAi == expectedMode &&
                gameId == expectedGame && requestId == expectedRequest && board != null &&
                board.Outcome == GameOutcome.Ongoing && board.Version == expectedVersion &&
                board.MoveCount == expectedTurn && board.SideToMove == expectedColor && IsAiTurn;
        }


        // 확정 착수 부재의 명시적 사용자 복구 대기
        private void EnterAiRecovery()
        {
            // 자동 패배나 자동 재시도 없이 AI 차례 입력 잠금 유지
            aiRecovery = true;
            Render("AI가 착수를 확정하지 못했어요. 재시도하거나 새 대국을 시작하세요.", true, true);
        }


        // 새 대국에서 돌 선택과 중앙 착수 안내
        private string OpeningText()
        {
            // 로컬 2인 안내 유지와 AI 대국 선후공 구분
            if (!playAgainstAi)
            {
                return "흑 차례 · 중앙 H8에 첫 돌을 놓으세요";
            }

            return playerColor == Stone.Black
                ? "내 돌: 흑 · 중앙 H8에 첫 돌을 놓으세요"
                : "내 돌: 백 · AI가 중앙 H8에 첫 돌을 놓습니다";
        }


        // 현재 대국 결과의 화면 문구 생성
        private string StatusText()
        {
            // 보드의 단일 종료 상태를 화면으로 전달
            switch (board.Outcome)
            {
                case GameOutcome.BlackWin: return "흑 승리 · 새 대국으로 다시 시작하세요";
                case GameOutcome.WhiteWin: return "백 승리 · 새 대국으로 다시 시작하세요";
                case GameOutcome.Draw: return "무승부 · 모든 교차점이 채워졌습니다";
                default: return board.SideToMove == Stone.Black ? "흑 차례 · 교차점을 선택하세요" : "백 차례 · 교차점을 선택하세요";
            }
        }


        // 금수와 미완료 판정을 구분한 입력 안내
        private static string VerdictText(MoveVerdict verdict)
        {
            // Unknown을 금수 또는 패배로 표시하지 않는 복구 경로
            switch (verdict)
            {
                case MoveVerdict.ForbiddenOverline: return "흑 금수 · 장목 (6목 이상)";
                case MoveVerdict.ForbiddenDoubleFour: return "흑 금수 · 사사 (서로 다른 사 두 개)";
                case MoveVerdict.ForbiddenDoubleThree: return "흑 금수 · 삼삼 (진짜 삼 두 개)";
                case MoveVerdict.Unknown: return "판정 시간 초과 · 재시도 또는 다른 위치를 선택하세요";
                default: return "착수 불가 · 첫 돌은 중앙 H8, 이후에는 빈 교차점";
            }
        }
    }
}
