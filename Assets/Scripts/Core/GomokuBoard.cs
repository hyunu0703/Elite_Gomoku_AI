using System;
using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("EliteGomoku.EditModeTests")]

namespace EliteGomoku
{
    public enum Stone : byte { Empty, Black, White }
    public enum GameOutcome { Ongoing, BlackWin, WhiteWin, Draw }
    public enum MoveVerdict { Invalid, Legal, Win, ForbiddenOverline, ForbiddenDoubleFour, ForbiddenDoubleThree, Unknown }

    /// <summary>
    /// 순수 보드 상태와 검증된 착수 및 복원과 증분 캐시 소유
    /// </summary>
    public sealed class GomokuBoard
    {
        // 고정 보드 좌표
        public const int Size = 15;
        public const int CellCount = Size * Size;
        public const int Center = 7 * Size + 7;

        // 결정적 돌 키와 백 차례 및 렌주 중앙 첫 수 문맥
        private static readonly ulong[] StoneKeys = new ulong[CellCount * 2];
        private static readonly ulong WhiteTurnKey;
        private static readonly ulong RuleOpeningKey;
        internal ulong ZobristKey { get; private set; }

        // 돌 배치와 착수 이력
        private readonly byte[] cells = new byte[CellCount];
        private readonly UndoState[] history = new UndoState[CellCount];
        private int historyCount;

        // 거리 2 참조 횟수와 swap-back 활성 집합
        private const int NeighborRadius = 2;
        private const int UpdateRadius = 5;
        private readonly byte[] neighbors = new byte[CellCount];
        private readonly int[] candidates = new int[CellCount];
        private readonly int[] candidateSlots = new int[CellCount];
        private int candidateCount;

        // 색상별 기하학적 패턴과 잠재력 및 즉시 승리 집합
        private readonly GeometricPattern[] patterns = new GeometricPattern[CellCount * 2 * 4];
        private readonly byte[] potentials = new byte[CellCount * 2];
        private readonly byte[] contributions = new byte[CellCount * 2];
        private readonly byte[] winningDirections = new byte[CellCount * 2];
        private readonly int[] totals = new int[2];
        private readonly int[] wins = new int[CellCount * 2];
        private readonly int[] winSlots = new int[CellCount * 2];
        private readonly int[] winCounts = new int[2];
        internal int BlackPotential => totals[0];
        internal int WhitePotential => totals[1];

        // 게임 진행 상태의 읽기 전용 조회
        public Stone SideToMove { get; private set; } = Stone.Black;
        public GameOutcome Outcome { get; private set; }
        public int MoveCount { get; private set; }
        public int LastMove { get; private set; } = -1;
        public long Version { get; private set; }
        public Stone this[int index] => (Stone)cells[index];

        // 고정 순서의 SplitMix64 키 생성
        static GomokuBoard()
        {
            // 칸별 흑 백 이후 차례와 문맥 순서 유지
            ulong state = 0x9E3779B97F4A7C15UL;

            for (int index = 0; index < StoneKeys.Length; index++)
            {
                StoneKeys[index] = NextKey(ref state);
            }

            WhiteTurnKey = NextKey(ref state);
            RuleOpeningKey = NextKey(ref state);
        }


        // 명세의 unchecked 64비트 결정적 생성
        private static ulong NextKey(ref ulong state)
        {
            // 런타임 오버플로 설정과 무관한 모듈러 산술
            unchecked
            {
                state += 0x9E3779B97F4A7C15UL;
                ulong value = state;
                value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9UL;
                value = (value ^ (value >> 27)) * 0x94D049BB133111EBUL;
                return value ^ (value >> 31);
            }
        }


        // 테스트 비교용 실제 돌과 차례의 전체 해시 재계산
        internal ulong RecomputeZobristKey()
        {
            // 증분 키와 다른 파생 캐시를 읽지 않는 독립 계산
            ulong key = RuleOpeningKey ^ (SideToMove == Stone.White ? WhiteTurnKey : 0UL);

            for (int index = 0; index < CellCount; index++)
            {
                if (cells[index] != 0)
                {
                    key ^= StoneKeys[index * 2 + cells[index] - 1];
                }
            }

            return key;
        }


        // 기본 빈 보드 생성
        public GomokuBoard() : this(true)
        {
            // 공개 생성은 항상 빈 보드 캐시까지 초기화
        }


        // 복제 및 합성 국면의 중복 초기화 방지
        private GomokuBoard(bool initialize)
        {
            // 모든 필드 설정 후 복사 또는 전체 재계산하는 내부 경로 구분
            if (initialize)
            {
                RebuildCaches();
                ZobristKey = RecomputeZobristKey();
            }
        }


        // 독립 스냅샷 생성
        public GomokuBoard Clone()
        {
            // 원본과 배열 및 복원 이력 분리
            var copy = new GomokuBoard(false)
            {
                SideToMove = SideToMove,
                Outcome = Outcome,
                MoveCount = MoveCount,
                LastMove = LastMove,
                Version = Version,
                ZobristKey = ZobristKey,
                historyCount = historyCount
            };
            Array.Copy(cells, copy.cells, CellCount);
            Array.Copy(history, copy.history, historyCount);
            Array.Copy(neighbors, copy.neighbors, neighbors.Length);
            Array.Copy(candidates, copy.candidates, candidates.Length);
            Array.Copy(candidateSlots, copy.candidateSlots, candidateSlots.Length);
            Array.Copy(patterns, copy.patterns, patterns.Length);
            Array.Copy(potentials, copy.potentials, potentials.Length);
            Array.Copy(contributions, copy.contributions, contributions.Length);
            Array.Copy(winningDirections, copy.winningDirections, winningDirections.Length);
            Array.Copy(totals, copy.totals, totals.Length);
            Array.Copy(wins, copy.wins, wins.Length);
            Array.Copy(winSlots, copy.winSlots, winSlots.Length);
            Array.Copy(winCounts, copy.winCounts, winCounts.Length);
            copy.candidateCount = candidateCount;
            return copy;
        }


        // 흑 기권을 추가 착수 없이 복사본에 기록
        internal GomokuBoard CreateBlackResignation()
        {
            // 실제 흑 차례와 진행 상태 외에는 기권 금지
            if (SideToMove != Stone.Black || Outcome != GameOutcome.Ongoing)
            {
                throw new InvalidOperationException("Black can only resign on its active turn");
            }

            var result = Clone();
            result.Outcome = GameOutcome.WhiteWin;
            result.Version++;
            return result;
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
                ZobristKey ^= StoneKeys[index * 2 + (int)played - 1] ^ WhiteTurnKey;
                MoveCount++;
                LastMove = index;
                SideToMove = played == Stone.Black ? Stone.White : Stone.Black;
                UpdateNeighbors(index, 1);
                UpdateLines(index);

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

            var board = new GomokuBoard(false) { SideToMove = side };

            for (int i = 0; i < CellCount; i++)
            {
                if (position[i] > (byte)Stone.White)
                {
                    throw new ArgumentException("Invalid stone");
                }

                board.cells[i] = position[i];
                board.MoveCount += position[i] == 0 ? 0 : 1;
            }

            board.RebuildCaches();
            board.ZobristKey = board.RecomputeZobristKey();
            return board;
        }


        // 거리 2 일반 후보 포함 여부 조회
        internal bool IsActiveCandidate(int index)
        {
            // 오프닝과 합법성은 호출자의 별도 정책으로 유지
            return candidateSlots[index] >= 0;
        }


        // 호출자 버퍼에 거리 2 후보 집합 작성
        internal int CollectActiveCandidates(int[] buffer)
        {
            // swap-back 순서는 탐색 동점 정책에 사용하지 않는 내부 집합
            Array.Copy(candidates, buffer, candidateCount);
            return candidateCount;
        }


        // 색상별 즉시 승리 집합을 호출자 버퍼에 작성
        internal int CollectImmediateWins(Stone color, int[] buffer)
        {
            // 실제 첫 수와 종료 제약은 게임 API에서 별도 적용
            int side = (int)color - 1;
            Array.Copy(wins, side * CellCount, buffer, 0, winCounts[side]);
            return winCounts[side];
        }


        // 동일 전체 보드의 즉시 승리 집합 포함 여부 조회
        internal bool IsImmediateWin(int index, Stone color)
        {
            // 최종 금수 상태와 분리한 승리 우선 정보만 제공
            return winSlots[((int)color - 1) * CellCount + index] >= 0;
        }


        // 교차점과 색상별 잠재력 캐시 조회
        internal int GetPotential(int index, Stone color)
        {
            // 점유 제약까지 반영된 읽기 전용 파생 값 전달
            return potentials[((int)color - 1) * CellCount + index];
        }


        // 교차점과 색상 및 방향별 기하학적 캐시 조회
        internal GeometricPattern GetPattern(int index, Stone color, int direction)
        {
            // 상대 점유 칸은 Other로 유지
            return patterns[(((int)color - 1) * CellCount + index) * 4 + direction];
        }


        // 초기 국면의 파생 자료 전체 구성
        private void RebuildCaches()
        {
            // 초기화 전용 경로에서만 전체 빈도와 집계 재생성
            Array.Clear(neighbors, 0, neighbors.Length);
            Array.Clear(contributions, 0, contributions.Length);
            Array.Clear(totals, 0, totals.Length);
            Array.Clear(winCounts, 0, winCounts.Length);
            candidateCount = 0;

            for (int index = 0; index < winSlots.Length; index++)
            {
                winSlots[index] = -1;
            }

            for (int index = 0; index < CellCount; index++)
            {
                candidateSlots[index] = -1;
            }

            for (int index = 0; index < CellCount; index++)
            {
                if (cells[index] != 0)
                {
                    UpdateNeighbors(index, 1);
                }
            }

            for (int index = 0; index < CellCount; index++)
            {
                UpdatePoint(index);
            }
        }


        // 착수점 주변의 돌 참조 횟수와 활성 집합 변경
        private void UpdateNeighbors(int anchor, int delta)
        {
            // 중앙을 포함한 Chebyshev 거리 2의 점유 전환 반영
            int x = anchor % Size;
            int y = anchor / Size;

            for (int row = Math.Max(0, y - NeighborRadius); row <= Math.Min(Size - 1, y + NeighborRadius); row++)
            {
                for (int column = Math.Max(0, x - NeighborRadius); column <= Math.Min(Size - 1, x + NeighborRadius); column++)
                {
                    int point = row * Size + column;
                    neighbors[point] = (byte)(neighbors[point] + delta);
                    SetMembership(candidates, candidateSlots, 0, point, cells[point] == 0 && neighbors[point] > 0, ref candidateCount);
                }
            }
        }


        // 변경된 돌에 의존하는 네 직선의 캐시 갱신
        private void UpdateLines(int anchor)
        {
            // LUT 반경 4와 흑 정확한 오목의 여섯째 돌까지 포함하는 반경 5
            UpdatePoint(anchor);

            for (int direction = 0; direction < 4; direction++)
            {
                for (int distance = -UpdateRadius; distance <= UpdateRadius; distance++)
                {
                    int point = PositionEvaluator.Offset(anchor, direction, distance);

                    if (distance != 0 && point >= 0)
                    {
                        UpdatePoint(point, direction);
                    }
                }
            }
        }


        // 교차점 양색 패턴과 잠재력 및 승리 집합 동시 갱신
        private void UpdatePoint(int index, int changedDirection = -1)
        {
            // 이전 실제 기여를 제거한 뒤 변경 후 점유 상태로 다시 합산
            for (int side = 0; side < 2; side++)
            {
                Stone color = (Stone)(side + 1);
                int slot = side * CellCount + index;
                int total = 0;
                bool canEvaluate = cells[index] == 0 || cells[index] == (byte)color;
                totals[side] -= contributions[slot];

                for (int direction = 0; direction < 4; direction++)
                {
                    // 착수점과 교차하지 않는 방향의 기존 결과 재사용
                    if (changedDirection < 0 || changedDirection == direction)
                    {
                        patterns[slot * 4 + direction] = canEvaluate ? PositionEvaluator.ClassifyDirection(this, index, color, direction) : GeometricPattern.Other;
                        bool isWinning = cells[index] == 0 && RenjuRules.IsWinningDirection(cells, index, direction, color);
                        int bit = 1 << direction;
                        winningDirections[slot] = (byte)(isWinning ? winningDirections[slot] | bit : winningDirections[slot] & ~bit);
                    }

                    GeometricPattern pattern = patterns[slot * 4 + direction];
                    total += pattern >= GeometricPattern.Four ? 30 : pattern >= GeometricPattern.ClosedThree ? 15 : pattern == GeometricPattern.OpenTwo ? 5 : 1;
                }

                potentials[slot] = canEvaluate ? (byte)Math.Min(PositionEvaluator.MaxPointPotential, total) : (byte)0;
                contributions[slot] = cells[index] == (byte)color ? potentials[slot] : (byte)0;
                totals[side] += contributions[slot];
                SetMembership(wins, winSlots, side * CellCount, index, winningDirections[slot] != 0, ref winCounts[side]);
            }
        }


        // 역인덱스로 고정 배열 집합의 추가 및 swap-back 삭제
        private static void SetMembership(int[] items, int[] slots, int offset, int point, bool isPresent, ref int count)
        {
            // 집합의 순서 대신 포함 관계만 보장
            int slot = slots[offset + point];

            if (isPresent && slot < 0)
            {
                slots[offset + point] = count;
                items[offset + count++] = point;
            }
            else if (!isPresent && slot >= 0)
            {
                int last = items[offset + --count];
                items[offset + slot] = last;
                slots[offset + last] = slot;
                slots[offset + point] = -1;
            }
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
            ZobristKey ^= StoneKeys[state.Index * 2 + (int)state.Side - 1] ^ WhiteTurnKey;
            cells[state.Index] = 0;
            UpdateNeighbors(state.Index, -1);
            UpdateLines(state.Index);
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
