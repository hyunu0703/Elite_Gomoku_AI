using System;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace EliteGomoku.Coursework
{
    /// <summary>
    /// 수업용 대국의 턴과 독립 착수 작업 및 화면 수명 관리
    /// </summary>
    [RequireComponent(typeof(CourseGomokuView))]
    public sealed class CourseGomokuGame : MonoBehaviour
    {
        // 사람과 AI 착수에 사용하는 협력적 작업 한도
        private const int MoveMilliseconds = 2000;
        private const int AiMove = -1;

        // 현재 대국과 작업의 단일 소유권
        private CourseGomokuBoard board;
        private CourseGomokuView view;
        private Stone playerColor = Stone.Black;
        private bool useAi = true;
        private int? retryIndex;
        private CancellationTokenSource pending;
        private bool IsAiTurn => useAi && board.Outcome == GameOutcome.Ongoing && board.SideToMove != playerColor;
        public CourseGomokuBoard Snapshot => board.Clone();
        public bool IsPending => pending != null;


        // 화면 참조와 입력 연결
        private void Awake()
        {
            // 씬 직렬화 참조 및 UI 콜백 선검증
            view = GetComponent<CourseGomokuView>();

            if (!view.Initialize())
            {
                enabled = false;
                return;
            }

            view.MoveRequested += RequestHumanMove;
            view.RestartRequested += NewGame;
            view.RetryRequested += Retry;
            view.ModeRequested += SelectMode;
            view.ColorRequested += SelectColor;
        }


        // 활성화 시 새 대국 또는 중단했던 차례 복구
        private void OnEnable()
        {
            // 진행 중이던 AI 차례만 다시 시작
            if (board == null)
            {
                NewGame();
                return;
            }

            Render(CurrentStatus());
            AdvanceAi();
        }


        // 화면 전환 또는 비활성화에 따른 이전 작업 무효화
        private void OnDisable()
        {
            // 실행 중인 작업 결과가 다른 화면에 반영되지 않도록 취소
            CancelWork();
        }


        // 이벤트 연결 해제
        private void OnDestroy()
        {
            // 화면 객체 수명에 맞춰 등록한 콜백 모두 해제
            view.MoveRequested -= RequestHumanMove;
            view.RestartRequested -= NewGame;
            view.RetryRequested -= Retry;
            view.ModeRequested -= SelectMode;
            view.ColorRequested -= SelectColor;
        }


        // 현재 모드로 새 대국 시작
        private void NewGame()
        {
            // 기존 작업과 재시도 요청 폐기
            CancelWork();
            board = new CourseGomokuBoard();
            retryIndex = null;
            playerColor = Stone.Black;
            Render(CurrentStatus());
        }


        // 착수 전 또는 종료 후 대국 모드 선택
        private void SelectMode(bool value)
        {
            // 진행 중인 대국의 종류 변경 금지
            if (!CanChangeSetup())
            {
                return;
            }

            useAi = value;
            NewGame();
        }


        // 빈 AI 대국에서 플레이어 돌 선택
        private void SelectColor(Stone color)
        {
            // 작업 또는 착수가 시작된 이후 선택 변경 금지
            if (!isActiveAndEnabled || !useAi || !CanChangeSetup() || retryIndex.HasValue || board.MoveCount != 0)
            {
                return;
            }

            playerColor = color;
            Render(CurrentStatus());
            AdvanceAi();
        }


        // 현재 대국의 모드 변경 가능 여부 확인
        private bool CanChangeSetup()
        {
            // 착수 없는 대국 또는 이미 끝난 대국만 변경 가능
            return pending == null && (board.MoveCount == 0 || board.Outcome != GameOutcome.Ongoing);
        }


        // 사람 차례의 실제 클릭을 독립 판정 요청으로 전달
        private void RequestHumanMove(int index)
        {
            // 중복 요청과 AI 차례의 사람 입력 차단
            if (isActiveAndEnabled && pending == null && !IsAiTurn && board.Outcome == GameOutcome.Ongoing)
            {
                StartMove(index);
            }
        }


        // 사용자 재시도를 같은 좌표 또는 새 AI 계산으로 전달
        private void Retry()
        {
            // 복구가 필요한 기존 요청만 재실행
            if (isActiveAndEnabled && pending == null && retryIndex is int index)
            {
                StartMove(index);
            }
        }


        // 실제 다음 차례가 AI일 때만 한 번 실행
        private void AdvanceAi()
        {
            // 판정 미완료 뒤 명시적 재시도 대기
            if (IsAiTurn && pending == null && !retryIndex.HasValue)
            {
                StartMove(AiMove);
            }
        }


        // 실제 보드 복사본에서 한 번 착수하고 최신 작업만 반영
        private async void StartMove(int index)
        {
            // 화면과 원본 보드를 작업 스레드에서 직접 수정하지 않도록 분리
            var source = new CancellationTokenSource();
            var snapshot = board.Clone();
            pending = source;
            retryIndex = null;
            Render(index == AiMove ? "AI가 한 수씩 점수를 비교 중…" : "착수 판정 중…");

            try
            {
                MoveVerdict result = await Task.Run(() => ProcessMove(snapshot, index, source.Token));

                if (!IsCurrent(source))
                {
                    return;
                }

                pending = null;

                if (result == MoveVerdict.Legal || result == MoveVerdict.Win)
                {
                    board = snapshot;
                    Render(CurrentStatus());
                    AdvanceAi();
                }
                else if (result == MoveVerdict.Unknown || index == AiMove)
                {
                    retryIndex = index;
                    Render("착수를 확정하지 못했어요. 재시도 또는 새 대국을 선택하세요.");
                }
                else
                {
                    Render(InvalidStatus(result));
                }
            }
            catch (Exception error)
            {
                // 취소되거나 교체된 작업은 화면 상태 변경 금지
                if (IsCurrent(source))
                {
                    pending = null;
                    retryIndex = index;
                    Debug.LogException(error, this);
                    Render("착수 오류 · 재시도 또는 새 대국을 선택하세요.");
                }
            }
            finally
            {
                source.Dispose();
            }
        }


        // 작업 복사본에서 수업 AI 선택과 착수 판정 실행
        private static MoveVerdict ProcessMove(CourseGomokuBoard snapshot, int index, CancellationToken token)
        {
            // AI 후보와 실제 착수에 동일한 시간 한도 사용
            var budget = new RuleBudget(MoveMilliseconds, token);

            try
            {
                int move = index == AiMove ? CourseGomokuAI.ChooseMove(snapshot, budget) : index;
                return snapshot.TryPlay(move, budget);
            }
            catch (RuleInterruptedException)
            {
                return MoveVerdict.Unknown;
            }
        }


        // 현재 화면과 요청이 동일하고 취소되지 않았는지 확인
        private bool IsCurrent(CancellationTokenSource source)
        {
            // 늦게 완료된 작업의 원본 갈아끼우기 차단
            return this != null && isActiveAndEnabled && ReferenceEquals(pending, source) && !source.IsCancellationRequested;
        }


        // 현재 작업을 다음 대국과 분리하고 협력적으로 취소
        private void CancelWork()
        {
            // 토큰 해제는 실행 중인 작업의 마지막에 담당
            var old = pending;
            pending = null;
            old?.Cancel();
        }


        // 게임 상태를 읽기 전용으로 화면에 전달
        private void Render(string message)
        {
            // AI 턴에는 차례를 막고 판정 실패 시 재시도 표시
            view.Render(board, message, pending != null || IsAiTurn, retryIndex.HasValue);
            view.RenderMode(useAi, CanChangeSetup(), board.MoveCount == 0 && pending == null && !retryIndex.HasValue);
        }


        // 종료, 오프닝 및 일반 차례 표시
        private string CurrentStatus()
        {
            // 승리와 무승부를 별도의 최종 상태로 표시
            switch (board.Outcome)
            {
                case GameOutcome.BlackWin: return "흑 승리";
                case GameOutcome.WhiteWin: return "백 승리";
                case GameOutcome.Draw: return "무승부";
            }

            if (board.MoveCount == 0)
            {
                return useAi ? "흑 또는 백을 선택하세요 · 흑은 H8에 선공" : "흑 차례 · 중앙 H8";
            }

            string color = board.SideToMove == Stone.Black ? "흑" : "백";
            return IsAiTurn ? color + " AI 차례" : color + " 차례 · 교차점을 선택하세요";
        }


        // 착수 거부 원인의 화면 안내
        private static string InvalidStatus(MoveVerdict result)
        {
            // 금수 종류와 일반 잘못된 입력을 구분
            switch (result)
            {
                case MoveVerdict.ForbiddenOverline: return "흑 금수 · 장목";
                case MoveVerdict.ForbiddenDoubleFour: return "흑 금수 · 사사";
                case MoveVerdict.ForbiddenDoubleThree: return "흑 금수 · 삼삼";
                default: return "첫 돌은 중앙 H8, 이후에는 빈 교차점을 선택하세요.";
            }
        }
    }
}
