using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

namespace EliteGomoku.Coursework
{
    /// <summary>
    /// 씬에 배치된 UI의 상태 갱신과 사용자 입력 전달
    /// </summary>
    public sealed class CourseGomokuView : MonoBehaviour
    {
        // Hierarchy에 저장된 대국판과 돌의 표시 참조
        [SerializeField] private CanvasGroup boardInput;
        [SerializeField] private Button[] intersections;
        [SerializeField] private Image[] stones;
        [SerializeField] private Image[] highlights;
        [SerializeField] private RectTransform lastMoveMarker;

        // Hierarchy에 저장된 대국 정보와 조작 버튼
        [SerializeField] private Text status;
        [SerializeField] private Text turn;
        [SerializeField] private Text moves;
        [SerializeField] private Text lastMove;
        [SerializeField] private Button retry;
        [SerializeField] private Button restart;
        [SerializeField] private Toggle playAgainstAiToggle;
        [SerializeField] private Button chooseBlack;
        [SerializeField] private Button chooseWhite;

        // Inspector에서 편집 가능한 돌의 표시 색상
        [SerializeField] private Color blackStone = new Color(0.09f, 0.11f, 0.12f);
        [SerializeField] private Color whiteStone = new Color(0.95f, 0.94f, 0.89f);
        [SerializeField] private Color blackHighlight = new Color(0.20f, 0.23f, 0.24f);
        [SerializeField] private Color whiteHighlight = new Color(1f, 1f, 0.98f);

        // 입력 구독의 중복 방지 및 해제용 참조
        private UnityAction[] moveActions;
        private bool isInitialized;
        public event Action<int> MoveRequested;
        public event Action RestartRequested;
        public event Action RetryRequested;
        public event Action<bool> ModeRequested;
        public event Action<Stone> ColorRequested;

        // 씬의 직렬화 참조 검증과 입력 콜백 연결
        public bool Initialize()
        {
            // 재활성화 및 중복 호출에서 구독 중복 방지
            if (isInitialized)
            {
                return true;
            }

            if (boardInput == null || lastMoveMarker == null || status == null || turn == null ||
                moves == null || lastMove == null || retry == null || restart == null || playAgainstAiToggle == null ||
                chooseBlack == null || chooseWhite == null ||
                intersections == null || intersections.Length != CourseGomokuBoard.CellCount ||
                stones == null || stones.Length != CourseGomokuBoard.CellCount ||
                highlights == null || highlights.Length != CourseGomokuBoard.CellCount)
            {
                Debug.LogError("CourseGomokuView scene references are missing or incomplete", this);
                return false;
            }

            for (int index = 0; index < CourseGomokuBoard.CellCount; index++)
            {
                if (intersections[index] == null || stones[index] == null || highlights[index] == null)
                {
                    Debug.LogError("CourseGomokuView intersection reference is missing: " + index, this);
                    return false;
                }
            }

            // 오브젝트 생성 없이 미리 배치된 버튼만 연결
            moveActions = new UnityAction[CourseGomokuBoard.CellCount];

            for (int index = 0; index < CourseGomokuBoard.CellCount; index++)
            {
                int moveIndex = index;
                moveActions[index] = () => MoveRequested?.Invoke(moveIndex);
                intersections[index].onClick.AddListener(moveActions[index]);
            }

            restart.onClick.AddListener(RequestRestart);
            retry.onClick.AddListener(RequestRetry);
            playAgainstAiToggle.onValueChanged.AddListener(RequestMode);
            chooseBlack.onClick.AddListener(RequestBlack);
            chooseWhite.onClick.AddListener(RequestWhite);
            isInitialized = true;
            return true;
        }


        // 실제 게임 상태를 배치된 UI 컴포넌트에 반영
        public void Render(CourseGomokuBoard board, string message, bool isPending, bool canRetry)
        {
            // 씬 연결 완료 이전의 표시 요청 제외
            if (!isInitialized)
            {
                return;
            }

            status.text = message;
            turn.text = board.Outcome == GameOutcome.Ongoing ? (board.SideToMove == Stone.Black ? "흑의 차례" : "백의 차례") : "대국 종료";
            moves.text = board.MoveCount.ToString("D2");
            lastMove.text = board.LastMove < 0 ? "—" : Coordinate(board.LastMove);
            retry.gameObject.SetActive(canRetry);
            boardInput.interactable = !isPending && board.Outcome == GameOutcome.Ongoing;

            // 돌 배치는 씬의 고정 위치를 사용하고 색상과 활성 상태만 변경
            for (int index = 0; index < CourseGomokuBoard.CellCount; index++)
            {
                Stone color = board[index];
                stones[index].gameObject.SetActive(color != Stone.Empty);
                stones[index].color = color == Stone.Black ? blackStone : whiteStone;
                highlights[index].color = color == Stone.Black ? blackHighlight : whiteHighlight;
                ColorBlock colors = intersections[index].colors;
                colors.highlightedColor = board.SideToMove == Stone.Black ? new Color(0.09f, 0.11f, 0.12f, 0.22f) : new Color(1f, 1f, 0.98f, 0.5f);
                intersections[index].colors = colors;
            }

            // 마지막 수 표식도 미리 배치된 오브젝트의 위치만 변경
            lastMoveMarker.gameObject.SetActive(board.LastMove >= 0);

            if (board.LastMove >= 0)
            {
                RectTransform stoneRect = stones[board.LastMove].rectTransform;
                lastMoveMarker.position = stoneRect.TransformPoint(stoneRect.rect.center);
            }
        }


        // 씬 종료 시 입력 구독 정리
        private void OnDestroy()
        {
            // 참조 검증 실패 또는 초기화 이전에는 해제 대상 없음
            if (!isInitialized)
            {
                return;
            }

            for (int index = 0; index < intersections.Length; index++)
            {
                if (intersections[index] != null)
                {
                    intersections[index].onClick.RemoveListener(moveActions[index]);
                }
            }

            if (restart != null)
            {
                restart.onClick.RemoveListener(RequestRestart);
            }

            if (playAgainstAiToggle != null)
            {
                playAgainstAiToggle.onValueChanged.RemoveListener(RequestMode);
            }

            if (retry != null)
            {
                retry.onClick.RemoveListener(RequestRetry);
            }

            if (chooseBlack != null)
            {
                chooseBlack.onClick.RemoveListener(RequestBlack);
            }

            if (chooseWhite != null)
            {
                chooseWhite.onClick.RemoveListener(RequestWhite);
            }
        }


        // 게임 소유 모드와 전환 가능 상태 표시
        public void RenderMode(bool enabledAi, bool canChange, bool canChooseColor)
        {
            // 표시 반영으로 전환 이벤트의 재진입 방지
            if (!isInitialized)
            {
                return;
            }

            playAgainstAiToggle.SetIsOnWithoutNotify(enabledAi);
            playAgainstAiToggle.interactable = canChange;
            bool showColorChoice = enabledAi && canChooseColor;
            chooseBlack.gameObject.SetActive(showColorChoice);
            chooseWhite.gameObject.SetActive(showColorChoice);
        }


        // 토글 입력을 게임 상태 소유자에게 전달
        private void RequestMode(bool enabledAi)
        {
            // 모드 전환 판단은 게임 객체에 위임
            ModeRequested?.Invoke(enabledAi);
        }


        // 흑 선공 선택 요청 전달
        private void RequestBlack()
        {
            // 착수 전 색상 변경은 게임 객체에 위임
            ColorRequested?.Invoke(Stone.Black);
        }


        // 백 후공 선택 요청 전달
        private void RequestWhite()
        {
            // AI 첫 턴 시작은 게임 객체에 위임
            ColorRequested?.Invoke(Stone.White);
        }


        // 새 대국 버튼 요청 전달
        private void RequestRestart()
        {
            // 대국 수명 관리를 게임 객체에 위임
            RestartRequested?.Invoke();
        }


        // 판정 재시도 버튼 요청 전달
        private void RequestRetry()
        {
            // 새로운 판정 예산 요청 전달
            RetryRequested?.Invoke();
        }


        // 내부 좌표를 보드 표기로 변환
        private static string Coordinate(int index)
        {
            // A부터 O 및 아래쪽 1부터 15 사용
            return $"{(char)('A' + index % CourseGomokuBoard.Size)}{index / CourseGomokuBoard.Size + 1}";
        }
    }
}
