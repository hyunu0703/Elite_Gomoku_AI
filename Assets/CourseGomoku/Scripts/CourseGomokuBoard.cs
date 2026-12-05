using System;

namespace EliteGomoku.Coursework
{
    public enum Stone : byte { Empty, Black, White }
    public enum GameOutcome { Ongoing, BlackWin, WhiteWin, Draw }
    public enum MoveVerdict { Invalid, Legal, Win, ForbiddenOverline, ForbiddenDoubleFour, ForbiddenDoubleThree, Unknown }

    /// <summary>
    /// 배열로 관리하는 수업용 보드와 실제 대국 착수 상태
    /// </summary>
    public sealed class CourseGomokuBoard
    {
        // 고정 크기와 실제 착수 정보
        public const int Size = 15;
        public const int CellCount = Size * Size;
        public const int Center = CellCount / 2;
        private readonly byte[] cells = new byte[CellCount];
        public int MoveCount { get; private set; }
        public int LastMove { get; private set; } = -1;
        public Stone SideToMove { get; private set; } = Stone.Black;
        public GameOutcome Outcome { get; private set; }
        public Stone this[int index] => (Stone)cells[index];


        // 실제 대국과 작업 스레드의 상태 분리
        public CourseGomokuBoard Clone()
        {
            // 턴과 착수 이력이 포함된 독립 배열 반환
            var copy = new CourseGomokuBoard
            {
                MoveCount = MoveCount,
                LastMove = LastMove,
                SideToMove = SideToMove,
                Outcome = Outcome
            };
            Array.Copy(cells, copy.cells, CellCount);
            return copy;
        }


        // 규칙 판정이 직접 수정할 가상 배열 생성
        internal byte[] CopyCells()
        {
            // 실제 대국 배열 공개 금지
            return (byte[])cells.Clone();
        }


        // 범위와 오프닝 및 금수 검사를 포함한 착수 판정
        public MoveVerdict IsLegal(int index, RuleBudget budget)
        {
            // 오프닝과 종료 입력을 규칙 판정 이전에 차단
            if (Outcome != GameOutcome.Ongoing || index < 0 || index >= CellCount ||
                cells[index] != 0 || (MoveCount == 0 && index != Center))
            {
                return MoveVerdict.Invalid;
            }

            return CourseRenjuRules.ClassifyMove(this, index, SideToMove, budget);
        }


        // 확정 수와 승패를 한 번만 실제 상태에 반영
        public MoveVerdict TryPlay(int index, RuleBudget budget)
        {
            // 잘못된 입력과 판정 중단의 상태 변경 차단
            MoveVerdict verdict = IsLegal(index, budget);

            if (verdict != MoveVerdict.Legal && verdict != MoveVerdict.Win)
            {
                return verdict;
            }

            Stone played = SideToMove;
            Stone next = played == Stone.Black ? Stone.White : Stone.Black;
            GameOutcome outcome = verdict == MoveVerdict.Win
                ? (played == Stone.Black ? GameOutcome.BlackWin : GameOutcome.WhiteWin)
                : (MoveCount == CellCount - 1 ? GameOutcome.Draw : GameOutcome.Ongoing);

            // 백 착수 후 흑이 둘 자리가 없는 렌주 종료 검사
            cells[index] = (byte)played;

            if (outcome == GameOutcome.Ongoing && next == Stone.Black)
            {
                MoveVerdict hasResponse;

                try
                {
                    hasResponse = HasBlackResponse(budget);
                }
                catch (Exception)
                {
                    cells[index] = 0;
                    throw;
                }

                if (hasResponse == MoveVerdict.Unknown)
                {
                    cells[index] = 0;
                    return hasResponse;
                }

                if (hasResponse == MoveVerdict.Invalid)
                {
                    outcome = GameOutcome.WhiteWin;
                }
            }

            LastMove = index;
            MoveCount++;
            SideToMove = next;
            Outcome = outcome;
            return verdict;
        }


        // 흑의 다음 합법 착수 존재 여부를 선형 검사
        private MoveVerdict HasBlackResponse(RuleBudget budget)
        {
            // 합법수 한 곳을 확인하면 나머지 교차점 생략
            for (int index = 0; index < CellCount; index++)
            {
                if (cells[index] != 0)
                {
                    continue;
                }

                MoveVerdict verdict = CourseRenjuRules.ClassifyMove(this, index, Stone.Black, budget);

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win || verdict == MoveVerdict.Unknown)
                {
                    return verdict;
                }
            }

            return MoveVerdict.Invalid;
        }
    }
}
