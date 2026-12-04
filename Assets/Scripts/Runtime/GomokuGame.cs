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

            if (board != null)
            {
                view.Render(board, StatusText(), false, retryMove >= 0);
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
        }


        // 기존 판정 결과를 폐기하고 빈 대국 시작
        public void StartGame()
        {
            // 게임 ID 변경으로 이전 스냅샷의 적용 차단
            CancelSearch();
            gameId++;
            board = new GomokuBoard();
            retryMove = -1;
            view.Render(board, "흑 차례 · 중앙 H8에 첫 돌을 놓으세요", false, false);
        }


        // 현재 사람 차례의 착수를 독립 작업 공간에서 판정
        public async void TryPlayerMove(int index)
        {
            // 연속 입력과 종료 상태 및 잘못된 좌표의 조기 차단
            if (!isActiveAndEnabled || board == null || isPending || board.Outcome != GameOutcome.Ongoing)
            {
                return;
            }

            if (index < 0 || index >= GomokuBoard.CellCount || board[index] != Stone.Empty)
            {
                view.Render(board, "비어 있는 교차점을 선택하세요", false, retryMove >= 0);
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
            view.Render(board, "착수 판정 중…", true, false);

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
                    view.Render(board, StatusText(), false, false);
                }
                else
                {
                    retryMove = verdict == MoveVerdict.Unknown ? index : -1;
                    view.Render(board, VerdictText(verdict), false, retryMove >= 0);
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
                    view.Render(board, "판정 오류 · 재시도 또는 다른 위치를 선택하세요", false, true);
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
            if (retryMove >= 0)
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
                gameId == expectedGame && requestId == expectedRequest && board.Version == expectedVersion &&
                board.MoveCount == expectedTurn && board.SideToMove == expectedColor && board[index] == Stone.Empty;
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
