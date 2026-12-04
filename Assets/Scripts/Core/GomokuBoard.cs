using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("EliteGomoku.EditModeTests")]

namespace EliteGomoku
{
    public enum Stone : byte { Empty, Black, White }
    public enum GameOutcome { Ongoing, BlackWin, WhiteWin, Draw }
    public enum MoveVerdict { Invalid, Legal, Win, ForbiddenOverline, ForbiddenDoubleFour, ForbiddenDoubleThree, Unknown }

    /// <summary>
    /// 순수 보드 상태와 검증된 착수 및 복원 소유
    /// </summary>
    public sealed class GomokuBoard
    {
        // 고정 보드 좌표
        public const int Size = 15;
        public const int CellCount = Size * Size;
        public const int Center = 7 * Size + 7;

        // 돌 배치와 착수 이력
        private readonly byte[] cells = new byte[CellCount];
        private readonly UndoState[] history = new UndoState[CellCount];
        private int historyCount;

        // 게임 진행 상태의 읽기 전용 조회
        public Stone SideToMove { get; private set; } = Stone.Black;
        public GameOutcome Outcome { get; private set; }
        public int MoveCount { get; private set; }
        public int LastMove { get; private set; } = -1;
        public long Version { get; private set; }
        public Stone this[int index] => (Stone)cells[index];

        // 기본 빈 보드 생성
        public GomokuBoard()
        {
            // 필드 초기값으로 중앙 첫 수 대기
        }


        // 독립 스냅샷 생성
        public GomokuBoard Clone()
        {
            // 원본과 배열 및 복원 이력 분리
            var copy = new GomokuBoard
            {
                SideToMove = SideToMove,
                Outcome = Outcome,
                MoveCount = MoveCount,
                LastMove = LastMove,
                Version = Version,
                historyCount = historyCount
            };
            Array.Copy(cells, copy.cells, CellCount);
            Array.Copy(history, copy.history, historyCount);
            return copy;
        }


        // 외부 착수의 입력 조건과 금수 판정
        public MoveVerdict IsLegal(int index, RuleBudget budget = null)
        {
            // 종료 및 오프닝 제약을 재귀 규칙과 분리
            if (Outcome != GameOutcome.Ongoing || index < 0 || index >= CellCount ||
                cells[index] != 0 || (MoveCount == 0 && index != Center))
            {
                return MoveVerdict.Invalid;
            }

            return RenjuRules.ClassifyMove(this, index, SideToMove, budget);
        }


        // 합법 착수와 다음 차례의 전수 합법수 확인
        public MoveVerdict TryPlay(int index, RuleBudget budget = null)
        {
            // 중단과 거부는 상태 불변으로 반환
            budget = budget ?? new RuleBudget();
            MoveVerdict verdict = IsLegal(index, budget);

            if (verdict != MoveVerdict.Legal && verdict != MoveVerdict.Win)
            {
                return verdict;
            }

            var previous = new UndoState(index, SideToMove, Outcome, LastMove, MoveCount, Version);
            bool isCommitted = false;

            try
            {
                // 독립 규칙 판정 완료 후 진행 상태 변경
                Stone played = SideToMove;
                cells[index] = (byte)played;
                MoveCount++;
                LastMove = index;
                SideToMove = played == Stone.Black ? Stone.White : Stone.Black;

                if (verdict == MoveVerdict.Win)
                {
                    Outcome = played == Stone.Black ? GameOutcome.BlackWin : GameOutcome.WhiteWin;
                }
                else if (MoveCount == CellCount)
                {
                    Outcome = GameOutcome.Draw;
                }
                else if (SideToMove == Stone.Black)
                {
                    // 전체 빈 칸 중 합법수 존재 증명과 미완료 구분
                    MoveVerdict availability = FindLegalMove(budget);

                    if (availability == MoveVerdict.Unknown)
                    {
                        return MoveVerdict.Unknown;
                    }

                    if (availability == MoveVerdict.Invalid)
                    {
                        Outcome = GameOutcome.WhiteWin;
                    }
                }

                history[historyCount++] = previous;
                Version++;
                isCommitted = true;
                return verdict;
            }
            finally
            {
                // 중단 및 예외 시 돌과 차례 및 종료 상태 복원
                if (!isCommitted)
                {
                    Restore(previous);
                }
            }
        }


        // 마지막 착수 이전의 상태 복원
        public bool Undo()
        {
            // 복원 기록 없는 국면 보호
            if (historyCount == 0)
            {
                return false;
            }

            Restore(history[--historyCount]);
            return true;
        }


        // 규칙 작업 공간에 돌 배치 복사
        internal byte[] CopyCells()
        {
            // 외부의 원본 배열 변경 차단
            return (byte[])cells.Clone();
        }


        // 합성 회귀 국면의 내부 생성
        internal static GomokuBoard FromPosition(byte[] position, Stone side)
        {
            // 테스트 데이터의 크기와 색상 검증
            if (position == null || position.Length != CellCount || (side != Stone.Black && side != Stone.White))
            {
                throw new ArgumentException("Invalid position");
            }

            var board = new GomokuBoard { SideToMove = side };

            for (int i = 0; i < CellCount; i++)
            {
                if (position[i] > (byte)Stone.White)
                {
                    throw new ArgumentException("Invalid stone");
                }

                board.cells[i] = position[i];
                board.MoveCount += position[i] == 0 ? 0 : 1;
            }

            return board;
        }


        // 흑의 합법수 존재 여부를 전체 빈 칸에서 확인
        private MoveVerdict FindLegalMove(RuleBudget budget)
        {
            // Unknown 후보를 합법수 없음으로 오인하지 않도록 추적
            bool hasUnknown = false;

            for (int i = 0; i < CellCount; i++)
            {
                if (cells[i] != 0)
                {
                    continue;
                }

                MoveVerdict result = RenjuRules.ClassifyMove(this, i, SideToMove, budget);

                if (result == MoveVerdict.Legal || result == MoveVerdict.Win)
                {
                    return result;
                }

                hasUnknown |= result == MoveVerdict.Unknown;

                if (hasUnknown)
                {
                    return MoveVerdict.Unknown;
                }
            }

            return MoveVerdict.Invalid;
        }


        // 착수 전 기록의 보드와 진행 상태 적용
        private void Restore(UndoState state)
        {
            // 상태 변경 API의 단일 복원 경로
            cells[state.Index] = 0;
            SideToMove = state.Side;
            Outcome = state.Outcome;
            LastMove = state.LastMove;
            MoveCount = state.MoveCount;
            Version = state.Version;
        }


        /// <summary>
        /// 한 번의 착수 이전 상태 보관
        /// </summary>
        private readonly struct UndoState
        {
            // 착수 및 진행 상태 복원 자료
            public readonly int Index;
            public readonly Stone Side;
            public readonly GameOutcome Outcome;
            public readonly int LastMove;
            public readonly int MoveCount;
            public readonly long Version;

            // 복원 대상 상태 저장
            public UndoState(int index, Stone side, GameOutcome outcome, int lastMove, int moveCount, long version)
            {
                // 원시 값만 복사하여 이력 독립성 유지
                Index = index;
                Side = side;
                Outcome = outcome;
                LastMove = lastMove;
                MoveCount = moveCount;
                Version = version;
            }
        }
    }
}
