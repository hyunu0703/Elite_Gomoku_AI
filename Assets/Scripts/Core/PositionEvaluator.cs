using System;
using System.Collections.Generic;

namespace EliteGomoku
{
    public enum GeometricPattern { Other, OpenTwo, ClosedThree, OpenThree, Four, OpenFour, Five }

    /// <summary>
    /// 동일 전체 국면에서 확인된 후보의 합법성과 전술 정렬 정보
    /// </summary>
    public readonly struct MoveInfo
    {
        // 미완료와 금수는 정렬 점수의 사용 대상에서 제외
        public MoveVerdict Verdict { get; }
        public int FourCount { get; }
        public int OpenThreeCount { get; }
        public int WinningPointCount { get; }
        public int OrderingScore { get; }

        // 확정 판정과 전술 자료의 불변 결과 생성
        internal MoveInfo(MoveVerdict verdict, int fours, int threes, int wins, int score)
        {
            // 판정 문맥 밖의 캐시 저장 없이 호출자에게 값 전달
            Verdict = verdict;
            FourCount = fours;
            OpenThreeCount = threes;
            WinningPointCount = wins;
            OrderingScore = score;
        }
    }

    /// <summary>
    /// 전체 재계산 기반의 기하학적 평가와 합법 후속 수 기반 후보 정렬
    /// </summary>
    public static class PositionEvaluator
    {
        // 정적 평가와 종료 및 탐색 점수 영역 분리
        public const int Mate = 10000000;
        public const int EvalMax = 1000000;
        public const int Infinity = 20000000;
        public const int MaxPointPotential = 30;
        private static readonly int[] DirectionX = { 1, 0, 1, 1 };
        private static readonly int[] DirectionY = { 0, 1, 1, -1 };

        // 미확인 모양을 낮은 잠재력으로만 전체 집계
        public static int Evaluate(GomokuBoard board, Stone perspective)
        {
            // 종료 점수는 후속 탐색의 종료 처리에 위임
            Validate(board, perspective);
            long total = 0;

            for (int index = 0; index < GomokuBoard.CellCount; index++)
            {
                Stone color = board[index];

                if (color == Stone.Empty)
                {
                    continue;
                }

                int potential = PointPotential(board, index, color);
                total += color == perspective ? potential : -potential;
            }

            return (int)Math.Max(-EvalMax, Math.Min(EvalMax, total));
        }


        // 한 교차점과 색상의 기하학적 기여를 0부터 30까지 제한
        public static int PointPotential(GomokuBoard board, int index, Stone color)
        {
            // 비어 있는 칸의 가상 모양도 합법성 보장 없이 잠재력만 반환
            Validate(board, color);

            if (index < 0 || index >= GomokuBoard.CellCount || (board[index] != Stone.Empty && board[index] != color))
            {
                return 0;
            }

            int total = 0;

            for (int direction = 0; direction < 4; direction++)
            {
                string line = ReadLine(board, index, color, direction);
                GeometricPattern pattern = ClassifyLine(line);
                total += pattern >= GeometricPattern.Four ? 30 : pattern >= GeometricPattern.ClosedThree ? 15 : pattern == GeometricPattern.OpenTwo ? 5 : 1;
            }

            return Math.Min(MaxPointPotential, total);
        }


        // 중앙 X를 포함하는 기하학적 문자열의 저속 참조 분류
        public static GeometricPattern ClassifyLine(string line)
        {
            // 문자열은 기하학적 후보만 표현하며 금수와 진짜 삼 판정에는 미사용
            if (line == null || line.Length % 2 != 1 || line[line.Length / 2] != 'X')
            {
                throw new ArgumentException("An odd line with central X is required", nameof(line));
            }

            foreach (char cell in line)
            {
                if (cell != 'X' && cell != '.' && cell != '#')
                {
                    throw new ArgumentException("Only X, dot and boundary are supported", nameof(line));
                }
            }

            int center = line.Length / 2;
            GeometricPattern best = GeometricPattern.Other;

            for (int start = 0; start + 5 <= line.Length; start++)
            {
                if (start > center || start + 5 <= center)
                {
                    continue;
                }

                string window = line.Substring(start, 5);

                if (window.Contains("#"))
                {
                    continue;
                }

                int count = 0;

                foreach (char cell in window)
                {
                    count += cell == 'X' ? 1 : 0;
                }

                GeometricPattern current = count == 5 ? GeometricPattern.Five : count == 4 ? GeometricPattern.Four : count == 3 ? GeometricPattern.ClosedThree : count == 2 ? GeometricPattern.OpenTwo : GeometricPattern.Other;
                best = (GeometricPattern)Math.Max((int)best, (int)current);
            }

            // 양끝 열린 연속 네 칸 후보로 끊어진 삼과 열린 사도 분류
            for (int start = 1; start + 4 < line.Length; start++)
            {
                if (center < start || center >= start + 4 || line[start - 1] != '.' || line[start + 4] != '.')
                {
                    continue;
                }

                string window = line.Substring(start, 4);
                int count = window.Replace(".", "").Length;

                if (!window.Contains("#") && count >= 3)
                {
                    best = (GeometricPattern)Math.Max((int)best, (int)(count == 4 ? GeometricPattern.OpenFour : GeometricPattern.OpenThree));
                }
            }

            return best;
        }


        // 합법 후보의 후속 완성점과 열린 사 연장을 확인한 정렬 정보 생성
        public static MoveInfo ScoreMove(GomokuBoard board, int index, Stone color, RuleBudget budget = null)
        {
            // 실제 게임의 오프닝과 종료는 외부 착수 API에서 별도 확인
            Validate(board, color);
            budget = budget ?? new RuleBudget();
            MoveVerdict verdict = RenjuRules.ClassifyMove(board, index, color, budget);

            if (verdict != MoveVerdict.Legal)
            {
                return new MoveInfo(verdict, 0, 0, 0, verdict == MoveVerdict.Win ? Mate : 0);
            }

            byte[] cells = board.CopyCells();
            cells[index] = (byte)color;
            GomokuBoard position = GomokuBoard.FromPosition(cells, color);

            try
            {
                // 위협 식별자는 방향과 실제 돌 집합으로 중복 제거
                var fours = new Dictionary<string, HashSet<int>>();
                var threes = new HashSet<string>();
                var wins = new HashSet<int>();

                for (int direction = 0; direction < 4; direction++)
                {
                    CollectFours(position, index, color, direction, budget, fours);
                    CollectThrees(position, index, color, direction, budget, threes);
                }

                bool hasOpenFour = false;

                foreach (HashSet<int> ends in fours.Values)
                {
                    wins.UnionWith(ends);
                    hasOpenFour |= ends.Count >= 2;
                }

                int score = hasOpenFour || fours.Count >= 2 ? 100000 : fours.Count > 0 && threes.Count > 0 ? 30000 : fours.Count > 0 ? 12000 : threes.Count >= 2 ? 8000 : threes.Count > 0 ? 1500 : PointPotential(board, index, color);
                return new MoveInfo(verdict, fours.Count, threes.Count, wins.Count, score);
            }
            catch (RuleInterruptedException)
            {
                // 후속 판정 미완료 시 부분 전술 점수를 공개하지 않는 중단 전파
                return new MoveInfo(MoveVerdict.Unknown, 0, 0, 0, 0);
            }
        }


        // 중앙 돌을 포함하는 사와 합법 승리 완성점 수집
        private static void CollectFours(GomokuBoard board, int anchor, Stone color, int direction, RuleBudget budget, Dictionary<string, HashSet<int>> fours)
        {
            // 원본 변경 없이 길이 다섯 구간의 후보만 열거
            for (int start = -4; start <= 0; start++)
            {
                budget.Check();
                int gap;
                string key = Window(board, anchor, direction, start, 5, color, 4, out gap);

                if (key == null || !CompletesLine(board, gap, color, direction) || Query(board, gap, color, budget) != MoveVerdict.Win)
                {
                    continue;
                }

                if (!fours.TryGetValue(key, out HashSet<int> ends))
                {
                    ends = new HashSet<int>();
                    fours.Add(key, ends);
                }

                ends.Add(gap);
            }
        }


        // 합법적인 열린 사 연장이 있는 삼만 수집
        private static void CollectThrees(GomokuBoard board, int anchor, Stone color, int direction, RuleBudget budget, HashSet<string> threes)
        {
            // 연장 착수와 양끝 승리 모두 동일 전체 예산에서 확인
            for (int start = -3; start <= 0; start++)
            {
                budget.Check();
                int left = Offset(anchor, direction, start - 1);
                int right = Offset(anchor, direction, start + 4);
                int gap;
                string key = Window(board, anchor, direction, start, 4, color, 3, out gap);

                if (key == null || threes.Contains(key) || left < 0 || right < 0 || board[left] != Stone.Empty || board[right] != Stone.Empty || Query(board, gap, color, budget) != MoveVerdict.Legal)
                {
                    continue;
                }

                byte[] cells = board.CopyCells();
                cells[gap] = (byte)color;
                GomokuBoard extension = GomokuBoard.FromPosition(cells, color);

                if (CompletesLine(extension, left, color, direction) && CompletesLine(extension, right, color, direction) &&
                    Query(extension, left, color, budget) == MoveVerdict.Win && Query(extension, right, color, budget) == MoveVerdict.Win)
                {
                    threes.Add(key);
                }
            }
        }


        // 구간의 돌 집합과 유일한 빈 칸 확인
        private static string Window(GomokuBoard board, int anchor, int direction, int start, int length, Stone color, int required, out int gap)
        {
            // 경계와 상대 돌을 제외한 방향별 돌 집합 생성
            gap = -1;
            var stones = new List<int>();

            for (int step = 0; step < length; step++)
            {
                int point = Offset(anchor, direction, start + step);

                if (point < 0 || (board[point] != Stone.Empty && board[point] != color))
                {
                    return null;
                }

                if (board[point] == color)
                {
                    stones.Add(point);
                }
                else
                {
                    gap = point;
                }
            }

            stones.Sort();
            return stones.Count == required && gap >= 0 ? direction + ":" + string.Join(",", stones) : null;
        }


        // 방향별 승리 길이만 확인하고 최종 합법성은 규칙 객체에 위임
        private static bool CompletesLine(GomokuBoard board, int point, Stone color, int direction)
        {
            // 실제 보드를 수정하지 않는 양쪽 연속 돌 집계
            int count = 1;

            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int distance = 1; distance < GomokuBoard.Size; distance++)
                {
                    int next = Offset(point, direction, distance * sign);

                    if (next < 0 || board[next] != color)
                    {
                        break;
                    }

                    count++;
                }
            }

            return color == Stone.Black ? count == 5 : count >= 5;
        }


        // 미완료 규칙 결과를 전체 후보 판정으로 전파
        private static MoveVerdict Query(GomokuBoard board, int point, Stone color, RuleBudget budget)
        {
            // 일부만 확인된 후보의 높은 전술 점수 차단
            MoveVerdict verdict = RenjuRules.ClassifyMove(board, point, color, budget);

            if (verdict == MoveVerdict.Unknown)
            {
                throw new RuleInterruptedException();
            }

            return verdict;
        }


        // 중앙을 포함하는 전체 대칭 구간의 참조 문자열 생성
        private static string ReadLine(GomokuBoard board, int anchor, Stone color, int direction)
        {
            // 보드 끝을 명시적인 경계 문자로 변환
            var line = new char[GomokuBoard.Size * 2 - 1];

            for (int distance = -14; distance <= 14; distance++)
            {
                int point = Offset(anchor, direction, distance);
                line[distance + 14] = distance == 0 ? 'X' : point < 0 || (board[point] != Stone.Empty && board[point] != color) ? '#' : board[point] == color ? 'X' : '.';
            }

            return new string(line);
        }


        // 행 래핑 없는 방향 좌표 변환
        private static int Offset(int index, int direction, int distance)
        {
            // 고정 크기 보드의 양 축 경계 확인
            int x = index % GomokuBoard.Size + DirectionX[direction] * distance;
            int y = index / GomokuBoard.Size + DirectionY[direction] * distance;
            return x < 0 || y < 0 || x >= GomokuBoard.Size || y >= GomokuBoard.Size ? -1 : y * GomokuBoard.Size + x;
        }


        // 공개 평가 API의 입력 검증
        private static void Validate(GomokuBoard board, Stone color)
        {
            // 잘못된 색상과 누락된 보드의 명시적 거부
            if (board == null || (color != Stone.Black && color != Stone.White))
            {
                throw new ArgumentException("A board and a stone color are required");
            }
        }
    }
}
