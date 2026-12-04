using System;
using System.Collections.Generic;

namespace EliteGomoku
{
    public enum GeometricPattern : byte { Other, OpenTwo, ClosedThree, OpenThree, Four, OpenFour, Five }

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
    /// 기하학적 LUT와 증분 평가 및 합법 후속 수 기반 후보 정렬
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
        private static readonly GeometricPattern[] Patterns = BuildPatterns();

        // 보드 소유의 증분 집계 점수 조회
        public static int Evaluate(GomokuBoard board, Stone perspective)
        {
            // 전체 재계산과 동일한 색상 관점 및 점수 상한 적용
            Validate(board, perspective);
            int total = board.BlackPotential - board.WhitePotential;
            return Math.Max(-EvalMax, Math.Min(EvalMax, perspective == Stone.Black ? total : -total));
        }


        // 최적화와 독립적으로 유지하는 전체 재계산 참조 평가
        internal static int EvaluateFull(GomokuBoard board, Stone perspective)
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

                int potential = PointPotentialFull(board, index, color);
                total += color == perspective ? potential : -potential;
            }

            return (int)Math.Max(-EvalMax, Math.Min(EvalMax, total));
        }


        // 한 교차점과 색상의 캐시된 기하학적 기여 조회
        public static int PointPotential(GomokuBoard board, int index, Stone color)
        {
            // 범위 밖과 상대 점유 칸의 기존 반환 계약 유지
            Validate(board, color);
            return index < 0 || index >= GomokuBoard.CellCount ? 0 : board.GetPotential(index, color);
        }


        // LUT를 사용하지 않는 교차점 잠재력 참조 계산
        internal static int PointPotentialFull(GomokuBoard board, int index, Stone color)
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


        // 주변 여덟 칸의 2비트 키를 기하학적 패턴으로 변환
        internal static GeometricPattern LookupPattern(int key)
        {
            // 0 빈 칸과 1 자기 돌 및 2 상대 돌과 3 경계의 고정 키
            return Patterns[key];
        }


        // 보드의 중앙 가상 돌 주변 네 칸씩 인코딩
        internal static GeometricPattern ClassifyDirection(GomokuBoard board, int anchor, Stone color, int direction)
        {
            // 중앙 점유 여부는 보드 캐시에서 처리
            int key = 0;
            int shift = 0;

            for (int distance = -4; distance <= 4; distance++)
            {
                if (distance == 0)
                {
                    continue;
                }

                int point = Offset(anchor, direction, distance);
                int value = point < 0 ? 3 : board[point] == Stone.Empty ? 0 : board[point] == color ? 1 : 2;
                key |= value << shift;
                shift += 2;
            }

            return Patterns[key];
        }


        // 문자열 할당 없는 LUT 초기화와 중앙 포함 구간 집계
        private static GeometricPattern[] BuildPatterns()
        {
            // 상대 돌과 경계는 같은 차단 의미로 처리
            var patterns = new GeometricPattern[65536];
            var line = new int[9];
            line[4] = 1;

            for (int key = 0; key < patterns.Length; key++)
            {
                int bits = key;

                for (int point = 0; point < 9; point++)
                {
                    if (point == 4)
                    {
                        continue;
                    }

                    line[point] = bits & 3;
                    bits >>= 2;
                }

                GeometricPattern best = GeometricPattern.Other;

                for (int start = 0; start <= 4; start++)
                {
                    int stones = 0;
                    bool isBlocked = false;

                    for (int point = start; point < start + 5; point++)
                    {
                        stones += line[point] == 1 ? 1 : 0;
                        isBlocked |= line[point] >= 2;
                    }

                    if (!isBlocked)
                    {
                        GeometricPattern pattern = stones == 5 ? GeometricPattern.Five : stones == 4 ? GeometricPattern.Four
                            : stones == 3 ? GeometricPattern.ClosedThree : stones == 2 ? GeometricPattern.OpenTwo : GeometricPattern.Other;
                        best = (GeometricPattern)Math.Max((int)best, (int)pattern);
                    }
                }

                for (int start = 1; start <= 4; start++)
                {
                    if (line[start - 1] != 0 || line[start + 4] != 0)
                    {
                        continue;
                    }

                    int stones = 0;
                    bool isBlocked = false;

                    for (int point = start; point < start + 4; point++)
                    {
                        stones += line[point] == 1 ? 1 : 0;
                        isBlocked |= line[point] >= 2;
                    }

                    if (!isBlocked && stones >= 3)
                    {
                        best = (GeometricPattern)Math.Max((int)best, (int)(stones == 4 ? GeometricPattern.OpenFour : GeometricPattern.OpenThree));
                    }
                }

                patterns[key] = best;
            }

            return patterns;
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
            // LUT의 필요조건으로만 전술 후보를 거르고 확정 판정은 규칙에 위임
            return AnalyzeMove(board, index, color, budget, true);
        }


        // 기하학적 캐시 필터를 사용하지 않는 전술 참조 계산
        internal static MoveInfo ScoreMoveFull(GomokuBoard board, int index, Stone color, RuleBudget budget = null)
        {
            // 최적화 전의 전체 후속 수 열거 경로 유지
            return AnalyzeMove(board, index, color, budget, false);
        }


        // 동일 규칙 쿼리로 후보의 후속 위협과 정렬 점수 분석
        private static MoveInfo AnalyzeMove(GomokuBoard board, int index, Stone color, RuleBudget budget, bool useCache)
        {
            // 실제 게임의 오프닝과 종료는 외부 착수 API에서 별도 확인
            Validate(board, color);
            budget = budget ?? new RuleBudget();
            MoveVerdict verdict = RenjuRules.ClassifyMove(board, index, color, budget);

            if (verdict != MoveVerdict.Legal)
            {
                return new MoveInfo(verdict, 0, 0, 0, verdict == MoveVerdict.Win ? Mate : 0);
            }

            // 삼과 사의 기하학적 필요조건이 없는 후보의 후속 전술 열거 생략
            bool mayHaveThreat = false;

            for (int direction = 0; direction < 4; direction++)
            {
                mayHaveThreat |= board.GetPattern(index, color, direction) >= GeometricPattern.ClosedThree;
            }

            if (useCache && !mayHaveThreat)
            {
                return new MoveInfo(verdict, 0, 0, 0, PointPotential(board, index, color));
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

                int potential = useCache ? PointPotential(board, index, color) : PointPotentialFull(board, index, color);
                int score = hasOpenFour || fours.Count >= 2 ? 100000 : fours.Count > 0 && threes.Count > 0 ? 30000 : fours.Count > 0 ? 12000 : threes.Count >= 2 ? 8000 : threes.Count > 0 ? 1500 : potential;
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
        internal static string ReadLine(GomokuBoard board, int anchor, Stone color, int direction)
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
        internal static int Offset(int index, int direction, int distance)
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
