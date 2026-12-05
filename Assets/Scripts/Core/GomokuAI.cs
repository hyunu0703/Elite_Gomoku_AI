using System;
using System.Threading;

namespace EliteGomoku
{
    public enum CandidatePolicy { Selective, FullReference }
    public enum SearchAlgorithm { Negamax, AlphaBeta }
    public enum MoveOrdering { None, Tactical }
    public enum SearchStatus { Completed, NoLegalMove, Terminal, Unresolved, Cancelled, Error }

    /// <summary>
    /// 동일 입력 국면에 대한 고정 깊이 탐색 결과와 미완료 구분
    /// </summary>
    public readonly struct SearchResult
    {
        // 착수 검증 문맥과 완료 정보
        public SearchStatus Status { get; }
        public int Move { get; }
        public int Score { get; }
        public int CompletedDepth { get; }
        public long Nodes { get; }
        public Stone Color { get; }
        public long Version { get; }
        public string Error { get; }

        // 탐색 결과와 원본 스냅샷 문맥 저장
        internal SearchResult(SearchStatus status, int move, int score, int depth, long nodes, Stone color, long version, string error = null)
        {
            // 미완료 결과에는 착수와 점수 공개 금지
            Status = status;
            Move = move;
            Score = score;
            CompletedDepth = depth;
            Nodes = nodes;
            Color = color;
            Version = version;
            Error = error;
        }
    }

    /// <summary>
    /// 증분 기하학 캐시를 활용한 후보 생성과 고정 깊이 Negamax 및 Alpha-Beta
    /// </summary>
    public sealed class GomokuAI
    {
        // 선택적 일반 후보 정책과 재귀 안전 상한
        public const int RootLimit = 32;
        public const int InnerLimit = 16;
        public const int MaxDepth = 64;
        private const int TacticalThreshold = 1500;

        // 호출자 버퍼에 정책별 합법 후보 작성 및 Unknown 전파
        public static MoveVerdict CollectCandidates(GomokuBoard board, int[] buffer, out int count,
            CandidatePolicy policy = CandidatePolicy.Selective, bool isRoot = true, RuleBudget budget = null)
        {
            // 외부 입력과 버퍼 용량 검증
            if (board == null || buffer == null || buffer.Length < GomokuBoard.CellCount || !Enum.IsDefined(typeof(CandidatePolicy), policy))
            {
                throw new ArgumentException("A board, policy and 225-cell buffer are required");
            }

            count = 0;
            budget = budget ?? new RuleBudget();

            if (board.Outcome != GameOutcome.Ongoing)
            {
                return MoveVerdict.Invalid;
            }

            try
            {
                // 완전 참조 모드에서는 거리와 전술 및 개수 제한 해제
                var legal = new int[GomokuBoard.CellCount];
                int legalCount = 0;
                var wins = new bool[GomokuBoard.CellCount];
                int winCount = 0;
                int threatCount = 0;
                int block = -1;
                Stone opponent = board.SideToMove == Stone.Black ? Stone.White : Stone.Black;

                for (int index = 0; index < GomokuBoard.CellCount; index++)
                {
                    budget.Check();
                    MoveVerdict own = board.IsLegal(index, budget);
                    RequireComplete(own);

                    if (own == MoveVerdict.Legal || own == MoveVerdict.Win)
                    {
                        legal[legalCount++] = index;
                        wins[index] = own == MoveVerdict.Win;
                        winCount += wins[index] ? 1 : 0;
                    }

                    // 즉시 승리 집합으로 불필요한 상대 판정을 생략하고 실제 위협은 규칙으로 재확인
                    if (policy == CandidatePolicy.Selective && board.MoveCount > 0 && board.IsImmediateWin(index, opponent))
                    {
                        MoveVerdict other = RenjuRules.ClassifyMove(board, index, opponent, budget);
                        RequireComplete(other);

                        if (other == MoveVerdict.Win)
                        {
                            threatCount++;
                            block = index;
                        }
                    }
                }

                if (policy == CandidatePolicy.FullReference)
                {
                    Array.Copy(legal, buffer, legalCount);
                    count = legalCount;
                    return count == 0 ? MoveVerdict.Invalid : MoveVerdict.Legal;
                }

                // 자신의 승리를 방어보다 우선하고 단일 승리점의 합법 차단 확보
                if (winCount > 0)
                {
                    for (int i = 0; i < legalCount; i++)
                    {
                        if (wins[legal[i]])
                        {
                            buffer[count++] = legal[i];
                        }
                    }

                    return MoveVerdict.Win;
                }

                if (threatCount == 1 && Array.IndexOf(legal, block, 0, legalCount) >= 0)
                {
                    buffer[count++] = block;
                    return MoveVerdict.Legal;
                }

                // 중요한 공격과 반격은 거리 및 일반 후보 상한 밖에서도 보존
                var ordinary = new int[GomokuBoard.CellCount];
                var scores = new int[GomokuBoard.CellCount];
                int ordinaryCount = 0;

                for (int i = 0; i < legalCount; i++)
                {
                    int index = legal[i];
                    MoveInfo attack = PositionEvaluator.ScoreMove(board, index, board.SideToMove, budget);
                    MoveInfo counter = PositionEvaluator.ScoreMove(board, index, opponent, budget);
                    RequireComplete(attack.Verdict);
                    RequireComplete(counter.Verdict);
                    int score = Math.Max(attack.OrderingScore, counter.OrderingScore);

                    if (score >= TacticalThreshold)
                    {
                        buffer[count++] = index;
                    }
                    else if (board.MoveCount == 0 || board.IsActiveCandidate(index))
                    {
                        // 고정 점수와 인덱스를 기준으로 일반 후보만 삽입 정렬
                        int slot = ordinaryCount++;

                        while (slot > 0 && scores[slot - 1] < score)
                        {
                            ordinary[slot] = ordinary[slot - 1];
                            scores[slot] = scores[slot - 1];
                            slot--;
                        }

                        ordinary[slot] = index;
                        scores[slot] = score;
                    }
                }

                int limit = Math.Min(ordinaryCount, isRoot ? RootLimit : InnerLimit);
                Array.Copy(ordinary, 0, buffer, count, limit);
                count += limit;

                if (count == 0)
                {
                    // 지역 후보 부재를 패배로 오인하지 않도록 전수 결과 사용
                    Array.Copy(legal, buffer, legalCount);
                    count = legalCount;
                }

                return count == 0 ? MoveVerdict.Invalid : MoveVerdict.Legal;
            }
            catch (RuleInterruptedException)
            {
                // 부분 후보 폐기와 확정 합법수 없음 구분
                count = 0;
                return MoveVerdict.Unknown;
            }
        }


        // 실제 게임과 분리한 스냅샷의 고정 깊이 최선 착수 반환
        public SearchResult FindBestMove(GomokuBoard snapshot, int depth, CandidatePolicy policy = CandidatePolicy.Selective,
            RuleBudget budget = null, CancellationToken token = default,
            SearchAlgorithm algorithm = SearchAlgorithm.AlphaBeta, MoveOrdering ordering = MoveOrdering.Tactical,
            bool useTranspositionTable = false)
        {
            // 기존 호출은 기본 비활성 경로 유지
            return FindBestMoveCore(snapshot, depth, policy, budget, token, algorithm, ordering, useTranspositionTable, null);
        }


        // 테스트와 측정 전용 호출 진단 수집
        internal SearchResult FindBestMoveWithDiagnostics(GomokuBoard snapshot, int depth, CandidatePolicy policy,
            bool useTranspositionTable, SearchDiagnostics diagnostics, RuleBudget budget = null,
            CancellationToken token = default, SearchAlgorithm algorithm = SearchAlgorithm.AlphaBeta,
            MoveOrdering ordering = MoveOrdering.Tactical)
        {
            // 테이블 자체를 외부에 남기지 않고 숫자 진단만 전달
            return FindBestMoveCore(snapshot, depth, policy, budget, token, algorithm, ordering, useTranspositionTable, diagnostics);
        }


        // 공개 호출과 내부 진단이 공유하는 독립 탐색 수명
        private static SearchResult FindBestMoveCore(GomokuBoard snapshot, int depth, CandidatePolicy policy,
            RuleBudget budget, CancellationToken token, SearchAlgorithm algorithm, MoveOrdering ordering,
            bool useTranspositionTable, SearchDiagnostics diagnostics)
        {
            // 잘못된 설정은 호출 경계에서 명시적으로 거부
            if (snapshot == null || depth < 1 || depth > MaxDepth || !Enum.IsDefined(typeof(CandidatePolicy), policy) ||
                !Enum.IsDefined(typeof(SearchAlgorithm), algorithm) || !Enum.IsDefined(typeof(MoveOrdering), ordering))
            {
                throw new ArgumentException("A board, valid search settings and depth from 1 to 64 are required");
            }

            GomokuBoard board = snapshot.Clone();
            budget = budget ?? new RuleBudget(token: token);
            long nodes = 0;
            int move = -1;
            TranspositionTable table = null;

            try
            {
                // 호출별 독립 재귀 버퍼와 예산 사용
                if (useTranspositionTable && algorithm == SearchAlgorithm.AlphaBeta)
                {
                    Check(budget, token);
                    table = new TranspositionTable();
                }

                var buffers = new int[depth + 1][];
                var orderingScores = new int[depth + 1][];

                for (int ply = 0; ply < buffers.Length; ply++)
                {
                    buffers[ply] = new int[GomokuBoard.CellCount];
                    orderingScores[ply] = new int[GomokuBoard.CellCount];
                }

                int score = Search(board, depth, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                    policy, algorithm, ordering, budget, token, buffers, orderingScores, table, ref nodes, out move);
                SearchStatus status = board.Outcome != GameOutcome.Ongoing || board.MoveCount == GomokuBoard.CellCount
                    ? SearchStatus.Terminal : move < 0 ? SearchStatus.NoLegalMove : SearchStatus.Completed;
                return new SearchResult(status, move, score, depth, nodes, snapshot.SideToMove, snapshot.Version);
            }
            catch (RuleInterruptedException)
            {
                // 중단된 깊이의 부분 최선 수를 확정 결과로 반환하지 않는 정책
                return new SearchResult(token.IsCancellationRequested ? SearchStatus.Cancelled : SearchStatus.Unresolved,
                    -1, 0, 0, nodes, snapshot.SideToMove, snapshot.Version);
            }
            catch (Exception exception)
            {
                // 복구 경계에 원인 보존 및 실제 보드 적용 금지
                return new SearchResult(SearchStatus.Error, -1, 0, 0, nodes, snapshot.SideToMove, snapshot.Version, exception.ToString());
            }
            finally
            {
                // 성공과 실패 모두 호출 전용 테이블을 버리고 카운터만 복사
                if (diagnostics != null)
                {
                    diagnostics.Probes = table?.Probes ?? 0;
                    diagnostics.Hits = table?.Hits ?? 0;
                    diagnostics.ScoreCutoffs = table?.ScoreCutoffs ?? 0;
                    diagnostics.Hints = table?.Hints ?? 0;
                    diagnostics.Stores = table?.Stores ?? 0;
                    diagnostics.TableBytes = table?.MemoryBytes ?? 0;
                }
            }
        }


        // 동일 후보의 Negamax와 창 반전 및 복원 후 컷오프를 사용하는 Alpha-Beta
        private static int Search(GomokuBoard board, int depth, int ply, int alpha, int beta, CandidatePolicy policy,
            SearchAlgorithm algorithm, MoveOrdering ordering, RuleBudget budget, CancellationToken token,
            int[][] buffers, int[][] orderingScores, TranspositionTable table, ref long nodes, out int bestMove)
        {
            // 취소와 규칙 예산을 종료 및 고비용 처리보다 먼저 확인
            bestMove = -1;
            Check(budget, token);
            nodes++;
            int alphaOriginal = alpha;
            int betaOriginal = beta;

            if (board.Outcome != GameOutcome.Ongoing || board.MoveCount == GomokuBoard.CellCount)
            {
                return TerminalScore(board, ply);
            }

            if (depth == 0)
            {
                // 수평선에서도 즉시 승리와 합법수 부재를 정적 평가보다 우선
                return EvaluateLeaf(board, ply, budget);
            }

            MoveVerdict generation = CollectCandidates(board, buffers[ply], out int count, policy, ply == 0, budget);
            RequireComplete(generation);

            if (count == 0)
            {
                return -PositionEvaluator.Mate + ply;
            }

            // 종료와 말단 및 후보 없음은 조회와 저장에서 제외
            ulong context = TranspositionTable.Context(policy, ply == 0, ordering);
            TranspositionTable.Entry entry = default;
            bool hasEntry = table != null && table.TryGet(board.ZobristKey, context, out entry);

            if (hasEntry && ply > 0 && policy == CandidatePolicy.FullReference && algorithm == SearchAlgorithm.AlphaBeta &&
                table.TryScore(entry, depth, ply, alpha, beta, out int cachedScore))
            {
                return cachedScore;
            }

            // 후보 선택 완료 후 순서만 변경하여 가지치기 전후 탐색 정책 유지
            if (ordering == MoveOrdering.Tactical && count > 1)
            {
                OrderMoves(board, buffers[ply], count, orderingScores[ply], budget);
            }

            if (hasEntry && ordering == MoveOrdering.Tactical)
            {
                table.ApplyHint(buffers[ply], count, entry.BestMove);
            }

            int best = -PositionEvaluator.Infinity;

            for (int i = 0; i < count; i++)
            {
                Check(budget, token);
                int move = buffers[ply][i];
                MoveVerdict verdict = board.TryPlay(move, budget);
                RequireComplete(verdict);

                if (verdict != MoveVerdict.Legal && verdict != MoveVerdict.Win)
                {
                    throw new InvalidOperationException("Generated move is no longer legal");
                }

                int score;

                try
                {
                    int childAlpha = algorithm == SearchAlgorithm.AlphaBeta ? -beta : -PositionEvaluator.Infinity;
                    int childBeta = algorithm == SearchAlgorithm.AlphaBeta ? -alpha : PositionEvaluator.Infinity;
                    score = -Search(board, depth - 1, ply + 1, childAlpha, childBeta, policy, algorithm, ordering,
                        budget, token, buffers, orderingScores, table, ref nodes, out _);
                }
                finally
                {
                    // 하위 탐색 중단과 예외를 포함한 착수 전 상태 복원
                    board.Undo();
                }

                // fail-low 경계 동점을 정확한 동점으로 취급하지 않는 최초 최선 수 유지
                if (score > best)
                {
                    best = score;
                    bestMove = move;
                }

                if (algorithm == SearchAlgorithm.AlphaBeta)
                {
                    // 자식의 finally 복원 완료 후에만 탐색 창 갱신과 형제 생략
                    alpha = Math.Max(alpha, score);

                    if (alpha >= beta)
                    {
                        break;
                    }
                }
            }

            // 모든 필요한 자식 완료 또는 정상 컷오프 이후에만 저장
            if (table != null)
            {
                Check(budget, token);
                BoundType bound = best <= alphaOriginal ? BoundType.Upper : best >= betaOriginal ? BoundType.Lower : BoundType.Exact;
                table.Store(board.ZobristKey, context, depth, best, bestMove, bound, ply);
            }

            return best;
        }


        // 확정된 후보 집합을 합법 즉시 승리와 방어 및 전술 점수 순으로 정렬
        internal static void OrderMoves(GomokuBoard board, int[] moves, int count, int[] scores, RuleBudget budget)
        {
            // 후보 집합 추가와 삭제 없이 동일 국면의 정렬 점수만 계산
            Stone opponent = board.SideToMove == Stone.Black ? Stone.White : Stone.Black;

            for (int i = 0; i < count; i++)
            {
                budget.Check();
                int move = moves[i];
                MoveInfo attack = PositionEvaluator.ScoreMove(board, move, board.SideToMove, budget);
                RequireComplete(attack.Verdict);
                MoveInfo defense = PositionEvaluator.ScoreMove(board, move, opponent, budget);
                RequireComplete(defense.Verdict);
                int score = attack.Verdict == MoveVerdict.Win ? PositionEvaluator.Infinity
                    : defense.Verdict == MoveVerdict.Win ? PositionEvaluator.Mate
                    : Math.Max(attack.OrderingScore, defense.OrderingScore);

                // 작은 고정 후보 배열의 점수 내림차순 및 인덱스 오름차순 삽입
                int slot = i;

                while (slot > 0 && (scores[slot - 1] < score || (scores[slot - 1] == score && moves[slot - 1] > move)))
                {
                    moves[slot] = moves[slot - 1];
                    scores[slot] = scores[slot - 1];
                    slot--;
                }

                moves[slot] = move;
                scores[slot] = score;
            }
        }


        // 깊이 경계의 전수 합법성 및 한 수 승리 확인
        private static int EvaluateLeaf(GomokuBoard board, int ply, RuleBudget budget)
        {
            // 첫 합법수 이후에도 즉시 승리 누락 방지를 위해 전체 검사
            bool hasLegal = false;

            for (int index = 0; index < GomokuBoard.CellCount; index++)
            {
                budget.Check();
                MoveVerdict verdict = board.IsLegal(index, budget);
                RequireComplete(verdict);

                if (verdict == MoveVerdict.Win)
                {
                    return PositionEvaluator.Mate - ply - 1;
                }

                hasLegal |= verdict == MoveVerdict.Legal;
            }

            return hasLegal ? PositionEvaluator.Evaluate(board, board.SideToMove) : -PositionEvaluator.Mate + ply;
        }


        // 종료 국면을 현재 차례 관점과 루트 거리로 변환
        private static int TerminalScore(GomokuBoard board, int ply)
        {
            // 꽉 찬 합성 국면도 승리 상태를 우선 처리
            if (board.Outcome == GameOutcome.Draw || board.Outcome == GameOutcome.Ongoing)
            {
                return 0;
            }

            bool isWinner = (board.Outcome == GameOutcome.BlackWin) == (board.SideToMove == Stone.Black);
            return isWinner ? PositionEvaluator.Mate - ply : -PositionEvaluator.Mate + ply;
        }


        // Unknown을 정상 점수나 금수로 변환하지 않고 루트까지 전파
        private static void RequireComplete(MoveVerdict verdict)
        {
            if (verdict == MoveVerdict.Unknown)
            {
                throw new RuleInterruptedException();
            }
        }


        // 명시 취소와 공유 규칙 예산 확인
        private static void Check(RuleBudget budget, CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                throw new RuleInterruptedException();
            }

            budget.Check();
        }
    }

    /// <summary>
    /// 테이블 수명을 연장하지 않는 호출별 내부 측정 카운터
    /// </summary>
    internal sealed class SearchDiagnostics
    {
        // 탐색이 끝날 때 복사하는 숫자 진단
        internal long Probes;
        internal long Hits;
        internal long ScoreCutoffs;
        internal long Hints;
        internal long Stores;
        internal long TableBytes;
    }
}
