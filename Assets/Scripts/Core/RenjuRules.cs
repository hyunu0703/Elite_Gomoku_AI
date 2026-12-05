using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace EliteGomoku
{
    /// <summary>
    /// 판정 전체의 시간 및 취소와 재현 가능한 작업 한도 공유
    /// </summary>
    public sealed class RuleBudget
    {
        // 판정 중단 조건과 사용량
        private readonly Stopwatch clock = Stopwatch.StartNew();
        private readonly int milliseconds;
        private readonly long maxChecks;
        private readonly CancellationToken token;
        private long sectionDeadline = long.MaxValue;
        public long Checks { get; private set; }
        public long ElapsedMilliseconds => clock.ElapsedMilliseconds;
        internal long ElapsedTicks => clock.ElapsedTicks;
        internal bool SectionInterrupted { get; private set; }
        internal bool GloballyInterrupted => token.IsCancellationRequested || clock.ElapsedMilliseconds >= milliseconds || Checks > maxChecks;

        // 하나의 절대 예산 생성
        public RuleBudget(int milliseconds = int.MaxValue, CancellationToken token = default, long maxChecks = long.MaxValue)
        {
            // 중단 한도의 명시적 설정
            this.milliseconds = milliseconds;
            this.token = token;
            this.maxChecks = maxChecks;
        }


        // 같은 시계의 구간 한도 설정 및 이전 한도 반환
        internal long SetSectionDeadline(long deadline)
        {
            // 호출 경계의 finally에서 복원할 이전 값 보관
            long previous = sectionDeadline;
            sectionDeadline = deadline;
            return previous;
        }


        // 고비용 루프와 재귀 진입의 협력적 중단
        internal void Check()
        {
            // 미완료를 확정 합법 또는 금수와 분리
            Checks++;

            SectionInterrupted = false;

            if (token.IsCancellationRequested || clock.ElapsedMilliseconds >= milliseconds || Checks > maxChecks)
            {
                throw new RuleInterruptedException();
            }

            if (clock.ElapsedMilliseconds >= sectionDeadline)
            {
                SectionInterrupted = true;
                throw new RuleInterruptedException();
            }
        }
    }

    /// <summary>
    /// 규칙 판정 내부의 중단 전파
    /// </summary>
    internal sealed class RuleInterruptedException : Exception { }

    /// <summary>
    /// 독립 가상 보드에서 승리와 사사 및 재귀 삼삼 판정
    /// </summary>
    public sealed class RenjuRules
    {
        // 네 방향과 판정 작업의 독립 자료
        private static readonly int[] DirectionX = { 1, 0, 1, 1 };
        private static readonly int[] DirectionY = { 0, 1, 1, -1 };
        private readonly byte[] cells;
        private readonly RuleBudget budget;

        // 외부 보드와 분리한 가상 작업 공간 구성
        private RenjuRules(GomokuBoard board, RuleBudget budget)
        {
            // 실제 턴과 원본 상태의 변경 방지
            cells = board.CopyCells();
            this.budget = budget;
        }


        // 색상별 착수의 정확한 규칙 결과 반환
        public static MoveVerdict ClassifyMove(GomokuBoard board, int index, Stone color, RuleBudget budget = null)
        {
            // 규칙 쿼리는 실제 게임의 오프닝과 차례 제약을 제외
            if (board == null || index < 0 || index >= GomokuBoard.CellCount ||
                board[index] != Stone.Empty || (color != Stone.Black && color != Stone.White))
            {
                return MoveVerdict.Invalid;
            }

            var rules = new RenjuRules(board, budget ?? new RuleBudget());

            try
            {
                return rules.Classify(index, color);
            }
            catch (RuleInterruptedException)
            {
                // finally 복원 이후 미완료 반환 및 캐시 미사용
                return MoveVerdict.Unknown;
            }
        }


        // 가상 착수 후 승리 우선순위와 금수 순서 적용
        private MoveVerdict Classify(int index, Stone color)
        {
            // 재귀마다 동일 예산 확인
            budget.Check();
            cells[index] = (byte)color;

            try
            {
                bool hasOverline = false;

                for (int direction = 0; direction < 4; direction++)
                {
                    int length = RunLength(index, direction, color);

                    if (length == 5 || (color == Stone.White && length > 5))
                    {
                        return MoveVerdict.Win;
                    }

                    hasOverline |= length > 5;
                }

                if (color == Stone.White)
                {
                    return MoveVerdict.Legal;
                }

                if (hasOverline)
                {
                    return MoveVerdict.ForbiddenOverline;
                }

                if (CountFours(index) >= 2)
                {
                    return MoveVerdict.ForbiddenDoubleFour;
                }

                return CountRealThrees(index) >= 2 ? MoveVerdict.ForbiddenDoubleThree : MoveVerdict.Legal;
            }
            finally
            {
                // 예외 및 모든 조기 반환에서 가상 돌 제거
                cells[index] = 0;
            }
        }


        // 방향과 네 돌 집합으로 중복 없는 사 집계
        private int CountFours(int index)
        {
            // 열린 사의 양 끝 완성점을 동일 식별자로 병합
            var keys = new HashSet<ulong>();

            for (int direction = 0; direction < 4; direction++)
            {
                for (int start = -4; start <= 0; start++)
                {
                    budget.Check();
                    int empty = -1;
                    int blackCount = 0;
                    ulong key = (ulong)direction;

                    for (int step = 0; step < 5; step++)
                    {
                        int point = Offset(index, direction, start + step);

                        if (point < 0 || cells[point] == (byte)Stone.White)
                        {
                            blackCount = -1;
                            break;
                        }

                        if (cells[point] == (byte)Stone.Black)
                        {
                            key = (key << 8) | (uint)point;
                            blackCount++;
                        }
                        else
                        {
                            empty = point;
                        }
                    }

                    if (blackCount == 4 && empty >= 0 && MakesExactFive(empty, direction))
                    {
                        keys.Add(key);

                        if (keys.Count >= 2)
                        {
                            return keys.Count;
                        }
                    }
                }
            }

            return keys.Count;
        }


        // 합법 열린 사 연장으로 증명된 서로 다른 삼 집계
        private int CountRealThrees(int index)
        {
            // 현재 가상 착수점이 포함된 연속 네 칸 후보만 열거
            var keys = new HashSet<ulong>();

            for (int direction = 0; direction < 4; direction++)
            {
                for (int start = -3; start <= 0; start++)
                {
                    budget.Check();
                    int left = Offset(index, direction, start - 1);
                    int right = Offset(index, direction, start + 4);

                    if (left < 0 || right < 0 || cells[left] != 0 || cells[right] != 0)
                    {
                        continue;
                    }

                    int empty = -1;
                    int blackCount = 0;
                    ulong key = (ulong)direction;

                    for (int step = 0; step < 4; step++)
                    {
                        int point = Offset(index, direction, start + step);

                        if (cells[point] == (byte)Stone.Black)
                        {
                            key = (key << 8) | (uint)point;
                            blackCount++;
                        }
                        else if (cells[point] == 0)
                        {
                            empty = point;
                        }
                    }

                    if (blackCount != 3 || empty < 0 || keys.Contains(key))
                    {
                        continue;
                    }

                    // 양 끝 정확한 오목 가능성과 재귀 연장의 합법성 확인
                    bool hasTwoEnds;
                    cells[empty] = (byte)Stone.Black;

                    try
                    {
                        hasTwoEnds = MakesExactFive(left, direction) && MakesExactFive(right, direction);
                    }
                    finally
                    {
                        cells[empty] = 0;
                    }

                    if (hasTwoEnds && Classify(empty, Stone.Black) == MoveVerdict.Legal)
                    {
                        keys.Add(key);

                        if (keys.Count >= 2)
                        {
                            return keys.Count;
                        }
                    }
                }
            }

            return keys.Count;
        }


        // 특정 방향의 완성 수가 정확한 오목인지 확인
        private bool MakesExactFive(int index, int direction)
        {
            // 임시 완성 돌을 모든 반환 경로에서 제거
            cells[index] = (byte)Stone.Black;

            try
            {
                return RunLength(index, direction, Stone.Black) == 5;
            }
            finally
            {
                cells[index] = 0;
            }
        }


        // 한 방향의 양쪽 최대 연속 길이 계산
        private int RunLength(int index, int direction, Stone color)
        {
            // 실제 판정과 보드의 즉시 승리 캐시에 동일한 길이 원천 사용
            return RunLength(cells, index, direction, color);
        }


        // 중앙 가상 돌의 방향별 즉시 승리 여부 조회
        internal static bool IsWinningDirection(byte[] position, int index, int direction, Stone color)
        {
            // 금수 전체 판정 없이 승리 우선 계약의 연속 길이만 분류
            int length = RunLength(position, index, direction, color);
            return color == Stone.Black ? length == 5 : length >= 5;
        }


        // 규칙 작업 공간과 보드 캐시가 공유하는 연속 길이 계산
        private static int RunLength(byte[] position, int index, int direction, Stone color)
        {
            // 행 경계 래핑 없이 같은 색만 합산
            int length = 1;

            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int step = 1; step < GomokuBoard.Size; step++)
                {
                    int point = Offset(index, direction, sign * step);

                    if (point < 0 || position[point] != (byte)color)
                    {
                        break;
                    }

                    length++;
                }
            }

            return length;
        }


        // 좌표 경계를 보존하는 방향별 이동
        private static int Offset(int index, int direction, int distance)
        {
            // 일차원 인덱스를 좌표로 분리한 뒤 경계 검사
            int x = index % GomokuBoard.Size + DirectionX[direction] * distance;
            int y = index / GomokuBoard.Size + DirectionY[direction] * distance;
            return x < 0 || y < 0 || x >= GomokuBoard.Size || y >= GomokuBoard.Size ? -1 : y * GomokuBoard.Size + x;
        }
    }
}
