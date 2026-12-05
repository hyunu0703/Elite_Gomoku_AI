using System;

namespace EliteGomoku.Coursework
{
    /// <summary>
    /// 합법 후보 선형 순회와 한 수의 가중치 비교로 응수를 선택
    /// </summary>
    public static class CourseGomokuAI
    {
        // 네 방향과 초반 인접 응수의 오른쪽 우선 좌표
        private static readonly (int X, int Y)[] Axes = { (1, 0), (0, 1), (1, 1), (1, -1) };
        private static readonly (int X, int Y)[] Neighbors =
        {
            (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1)
        };

        // 직선 모양의 점수와 즉시 위협 차단 우선값
        private static readonly int[] OpenScores = { 0, 1, 12, 90, 700 };
        private const int ImmediateDefenseScore = 10000;


        // 당장 이길 수 있으면 승리하고 아니면 차단과 모양 점수 비교
        public static int ChooseMove(CourseGomokuBoard board, RuleBudget budget)
        {
            // 종료 상태와 중앙 선공을 일반 후보 점수와 분리
            budget.Check();

            if (board.Outcome != GameOutcome.Ongoing)
            {
                return -1;
            }

            if (board.MoveCount == 0)
            {
                return CourseGomokuBoard.Center;
            }

            if (board.MoveCount <= 2)
            {
                // 직전 상대 돌과 접한 첫 응수만 검사
                return FindAdjacentReply(board, budget);
            }

            Stone own = board.SideToMove;
            Stone enemy = own == Stone.Black ? Stone.White : Stone.Black;
            int best = -1;
            int bestScore = int.MinValue;

            for (int index = 0; index < CourseGomokuBoard.CellCount; index++)
            {
                budget.Check();

                if (board[index] != Stone.Empty)
                {
                    continue;
                }

                MoveVerdict verdict = RequireComplete(board.IsLegal(index, budget));

                if (verdict == MoveVerdict.Win)
                {
                    return index;
                }

                if (verdict != MoveVerdict.Legal)
                {
                    continue;
                }

                // 내 한 수와 상대의 같은 자리 위협만 비교
                int score = ScoreAt(board, index, own) + 2 * ScoreAt(board, index, enemy);

                if (IsImmediateWin(board, index, enemy))
                {
                    // 바로 이기는 자리를 막는 수를 일반 후보보다 우선
                    score += ImmediateDefenseScore;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    best = index;
                }
            }

            return best;
        }


        // 초반에 직전 돌에 붙는 가장 앞선 합법수 선택
        private static int FindAdjacentReply(CourseGomokuBoard board, RuleBudget budget)
        {
            // 가로와 세로를 별도 검사해 행 넘어감 방지
            int x = board.LastMove % CourseGomokuBoard.Size;
            int y = board.LastMove / CourseGomokuBoard.Size;

            foreach (var (dx, dy) in Neighbors)
            {
                if (!Inside(x + dx, y + dy))
                {
                    continue;
                }

                int index = (y + dy) * CourseGomokuBoard.Size + x + dx;
                MoveVerdict verdict = RequireComplete(board.IsLegal(index, budget));

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                {
                    return index;
                }
            }

            return -1;
        }


        // 착수 한 칸을 가정해 연속돌과 열린 양끝 점수 합산
        private static int ScoreAt(CourseGomokuBoard board, int index, Stone color)
        {
            // 빈 칸 자체를 연속 길이 1로 포함
            int score = 0;
            int x = index % CourseGomokuBoard.Size;
            int y = index / CourseGomokuBoard.Size;

            foreach (var (dx, dy) in Axes)
            {
                int length = 1 + Count(board, x, y, dx, dy, color, out bool head) +
                    Count(board, x, y, -dx, -dy, color, out bool tail);
                int value = OpenScores[Math.Min(length, OpenScores.Length - 1)];
                score += head && tail ? value : head || tail ? value / 2 : 0;
            }

            return score;
        }


        // 상대가 이 좌표를 두었을 때 바로 완성되는지 확인
        private static bool IsImmediateWin(CourseGomokuBoard board, int index, Stone color)
        {
            // 흑 정확한 오목과 백 오목 이상의 승리 우선 규칙 사용
            int x = index % CourseGomokuBoard.Size;
            int y = index / CourseGomokuBoard.Size;

            foreach (var (dx, dy) in Axes)
            {
                int length = 1 + Count(board, x, y, dx, dy, color, out _) +
                    Count(board, x, y, -dx, -dy, color, out _);

                if (length == 5 || (color == Stone.White && length > 5))
                {
                    return true;
                }
            }

            return false;
        }


        // 한 방향의 연속돌 길이와 끝이 빈 칸인지 반환
        private static int Count(CourseGomokuBoard board, int x, int y, int dx, int dy, Stone color, out bool open)
        {
            // 첫 이웃부터 경계 또는 다른 돌까지 선형 검사
            int count = 0;
            x += dx;
            y += dy;

            while (Inside(x, y) && board[y * CourseGomokuBoard.Size + x] == color)
            {
                count++;
                x += dx;
                y += dy;
            }

            open = Inside(x, y) && board[y * CourseGomokuBoard.Size + x] == Stone.Empty;
            return count;
        }


        // 행과 열의 실제 보드 범위 확인
        private static bool Inside(int x, int y)
        {
            // 좌표를 인덱스로 바꾸기 전 범위 확인
            return x >= 0 && y >= 0 && x < CourseGomokuBoard.Size && y < CourseGomokuBoard.Size;
        }


        // 판정 중단을 합법수 없음과 분리
        private static MoveVerdict RequireComplete(MoveVerdict verdict)
        {
            // 부분 판정 점수로 착수하지 않도록 작업 중단 전파
            if (verdict == MoveVerdict.Unknown)
            {
                throw new RuleInterruptedException();
            }

            return verdict;
        }
    }
}
