using System;
using System.Threading;

namespace EliteGomoku
{
    public enum CandidatePolicy { Selective, FullReference }
    public enum SearchAlgorithm { Negamax, AlphaBeta }
    public enum MoveOrdering { None, Tactical }
    public enum TimedMoveSource { None, Fallback, Iterative, VcfWin, VcfDefense, VctWin, VctDefense, TacticalDefense, OpeningReply }
    public enum SearchStatus { Completed, NoLegalMove, Terminal, Unresolved, Cancelled, Error, ForcedLoss }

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
    /// 작업 스레드에서 확정한 반복 심화 착수와 적용 문맥
    /// </summary>
    public readonly struct TimedSearchResult
    {
        // 확정된 착수와 출발 국면 및 작업 결과
        public SearchStatus Status { get; }
        public int Move { get; }
        public int Score { get; }
        public int CompletedDepth { get; }
        public long Nodes { get; }
        public long SourceVersion { get; }
        public Stone SourceColor { get; }
        public MoveVerdict Verdict { get; }
        public GomokuBoard NextBoard { get; }
        public TimedMoveSource Source { get; }
        public string Error { get; }

        // 미확정 결과의 착수 제거와 확정 조합 보관
        internal TimedSearchResult(SearchStatus status, GomokuBoard source, long nodes, int move = -1,
            int score = 0, int depth = 0, MoveVerdict verdict = MoveVerdict.Invalid,
            GomokuBoard nextBoard = null, string error = null, TimedMoveSource sourceKind = TimedMoveSource.None)
        {
            // 착수 없는 상태의 일관된 센티널 유지
            Status = status;
            SourceVersion = source.Version;
            SourceColor = source.SideToMove;
            Nodes = nodes;
            Move = status == SearchStatus.Completed ? move : -1;
            Score = status == SearchStatus.Completed && depth > 0 ? score : 0;
            CompletedDepth = status == SearchStatus.Completed ? depth : 0;
            Verdict = status == SearchStatus.Completed ? verdict : MoveVerdict.Invalid;
            NextBoard = status == SearchStatus.Completed || status == SearchStatus.ForcedLoss ? nextBoard : null;
            Source = status == SearchStatus.Completed ? sourceKind : TimedMoveSource.None;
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
        private const int ShortThreatPly = 3;

        // 행 경계를 넘지 않는 인접 응수 오프셋
        private static readonly (int X, int Y)[] OpeningOffsets =
        {
            (1, 0), (1, -1), (0, -1), (-1, -1), (-1, 0), (-1, 1), (0, 1), (1, 1)
        };

        // 결정적 중단 순서 검증용 호출별 비직렬화 연결점
        internal Action<string, int, RuleBudget> TimedCheckpoint;
        internal Action<string, GomokuBoard, RuleBudget> OptimizationCheckpoint;
        internal SearchDiagnostics OptimizationDiagnostics { get; private set; }
        internal string TimedStopReason { get; private set; }
        internal long GeneralMilliseconds { get; private set; }
        internal long VctMilliseconds { get; private set; }
        internal long VctNodes { get; private set; }
        internal string VctStopReason { get; private set; }
        internal TacticalExtension Extension { get; private set; }
        internal long ShortThreatNodes { get; private set; }
        internal string ShortThreatStopReason { get; private set; }
        internal long VcfMilliseconds { get; private set; }
        internal long VcfNodes { get; private set; }
        internal string VcfStopReason { get; private set; }

        // 단일 절대 예산으로 기본수와 마지막 완료 반복의 착수 후 보드 반환
        public TimedSearchResult FindTimedMove(GomokuBoard snapshot, CancellationToken token = default,
            int targetMilliseconds = 1800, int maxMilliseconds = 2000, int maxDepth = 16,
            long maxNodes = long.MaxValue, long maxChecks = long.MaxValue, bool useVcf = true, bool useVct = true, bool useTacticalExtension = true,
            bool usePvs = false, bool useKillerHistory = false, bool useAdjacentOpeningReply = false,
            bool allowBlackResignation = false)
        {
            // 잘못된 인자는 작업 시작 전에 거부
            if (snapshot == null || targetMilliseconds < 0 || targetMilliseconds > maxMilliseconds ||
                maxMilliseconds > 2000 || maxDepth < 1 || maxDepth > MaxDepth || maxNodes < 1 || maxChecks < 1)
            {
                throw new ArgumentException("A board and valid timed search limits are required");
            }

            var budget = new RuleBudget(maxMilliseconds, token, maxChecks);
            var optimization = CreateOptimization(usePvs, useKillerHistory, SearchAlgorithm.AlphaBeta,
                MoveOrdering.Tactical, useTacticalExtension);
            OptimizationDiagnostics = optimization;
            TimedStopReason = "DepthLimit";
            GeneralMilliseconds = 0;
            ShortThreatNodes = 0;
            ShortThreatStopReason = "Skipped";
            VctMilliseconds = 0;
            VctNodes = 0;
            VctStopReason = "Skipped";
            Extension = useTacticalExtension ? new TacticalExtension() : null;
            VcfMilliseconds = 0;
            VcfNodes = 0;
            VcfStopReason = "Skipped";
            long nodes = 0;
            int move = -1;
            int score = 0;
            int completedDepth = 0;
            MoveVerdict verdict = MoveVerdict.Invalid;
            GomokuBoard next = null;
            SearchStatus status = SearchStatus.Unresolved;
            string error = null;
            TimedMoveSource sourceKind = TimedMoveSource.Fallback;

            try
            {
                // 취소 우선 및 원래 보드의 종료 상태 보존
                if (token.IsCancellationRequested)
                {
                    throw new RuleInterruptedException();
                }

                if (snapshot.Outcome != GameOutcome.Ongoing || snapshot.MoveCount == GomokuBoard.CellCount)
                {
                    return new TimedSearchResult(token.IsCancellationRequested ? SearchStatus.Cancelled : SearchStatus.Terminal, snapshot, nodes);
                }

                Check(budget, token);

                if (useAdjacentOpeningReply && IsOpeningReply(snapshot))
                {
                    // 초반에는 인접 합법수 외의 기본수와 탐색 수 반환 차단
                    return FindOpeningReply(snapshot, budget, token);
                }

                var board = snapshot.Clone();
                bool canResign = allowBlackResignation && board.SideToMove == Stone.Black;

                if (canResign && TryProveImmediateBlackLossWithinSection(board, budget, token, targetMilliseconds, ref nodes, maxNodes))
                {
                    return FinishBlackResignation(snapshot, budget, token, nodes);
                }

                int limit = Math.Min(maxDepth, GomokuBoard.CellCount - board.MoveCount);
                var buffers = new int[limit + 1][];
                var scores = new int[limit + 1][];

                for (int ply = 0; ply <= limit; ply++)
                {
                    Check(budget, token);
                    buffers[ply] = new int[GomokuBoard.CellCount];
                    scores[ply] = new int[GomokuBoard.CellCount];
                }

                // 빈 보드의 중앙 또는 인덱스 순서로 완전히 검증된 기본수 확보
                int first = board.MoveCount == 0 ? GomokuBoard.Center : 0;
                int end = board.MoveCount == 0 ? first + 1 : GomokuBoard.CellCount;

                for (int index = first; index < end; index++)
                {
                    Check(budget, token);

                    if (board[index] != Stone.Empty)
                    {
                        continue;
                    }

                    MoveVerdict candidate = board.TryPlay(index, budget);
                    RequireComplete(candidate);

                    if (candidate != MoveVerdict.Legal && candidate != MoveVerdict.Win)
                    {
                        continue;
                    }

                    try
                    {
                        GomokuBoard prepared = board.Clone();
                        Check(budget, token);
                        move = index;
                        verdict = candidate;
                        next = prepared;
                    }
                    finally
                    {
                        // 기본수 준비 중 중단도 탐색 보드 복원
                        board.Undo();
                    }

                    break;
                }

                Check(budget, token);

                if (next == null)
                {
                    return new TimedSearchResult(token.IsCancellationRequested ? SearchStatus.Cancelled : SearchStatus.NoLegalMove, snapshot, nodes);
                }

                TimedCheckpoint?.Invoke("Fallback", 0, budget);

                // 기본수 이후 동일 예산의 한 구간에서 공격과 실제 방어 및 결과 준비
                if ((useVcf || useVct) && budget.ElapsedMilliseconds < targetMilliseconds && nodes < maxNodes)
                {
                    long entered = budget.ElapsedMilliseconds;
                    long deadline = Math.Min(maxMilliseconds, entered + maxMilliseconds / 4);

                    for (int mode = 0; mode < 2; mode++)
                    {
                        bool vct = mode == 1;
                        Check(budget, token);

                        if ((vct ? !useVct : !useVcf) || sourceKind != TimedMoveSource.Fallback ||
                            budget.ElapsedMilliseconds >= deadline || budget.ElapsedMilliseconds >= targetMilliseconds || nodes >= maxNodes)
                        {
                            continue;
                        }

                        long sectionEnd = !vct && useVct ? Math.Min(deadline, entered + maxMilliseconds * 15 / 100) : deadline;
                        long sectionEntered = budget.ElapsedMilliseconds;
                        if (sectionEnd > sectionEntered)
                        {
                            long previous = budget.SetSectionDeadline(sectionEnd);
                            long startedNodes = nodes;
                            string reason = "Skipped";

                            try
                            {
                                string prefix = vct ? "Vct" : "Vcf";
                                TimedCheckpoint?.Invoke(prefix + "Start", 0, budget);
                                ThreatResult attack = vct
                                    ? ThreatSearch.FindVctWin(board, board.SideToMove, ThreatSearch.MaxVctPly, budget, token, ref nodes, maxNodes)
                                    : ThreatSearch.FindWin(board, board.SideToMove, ThreatSearch.MaxPly, budget, token, ref nodes, maxNodes);
                                int candidate = attack.Move;
                                TimedMoveSource candidateSource = vct ? TimedMoveSource.VctWin : TimedMoveSource.VcfWin;
                                reason = attack.Status.ToString();

                                if (attack.Status == ThreatStatus.NotProven && board.MoveCount > 0)
                                {
                                    Check(budget, token);
                                    Stone opponent = board.SideToMove == Stone.Black ? Stone.White : Stone.Black;
                                    var hypothetical = GomokuBoard.FromPosition(board.CopyCells(), opponent);
                                    Check(budget, token);
                                    ThreatResult threat = vct
                                        ? ThreatSearch.FindVctWin(hypothetical, opponent, ThreatSearch.MaxVctPly, budget, token, ref nodes, maxNodes)
                                        : ThreatSearch.FindWin(hypothetical, opponent, ThreatSearch.MaxPly, budget, token, ref nodes, maxNodes);
                                    reason = "Opponent" + threat.Status;

                                    if (threat.Status == ThreatStatus.ProvenWin)
                                    {
                                        TimedCheckpoint?.Invoke(prefix + "Defense", 0, budget);
                                        candidate = ThreatSearch.FindDefense(board, opponent, budget, token, ref nodes, maxNodes, vct: vct);
                                        candidateSource = vct ? TimedMoveSource.VctDefense : TimedMoveSource.VcfDefense;
                                        reason = candidate < 0 ? "NoDefenseConfirmed" : "DefenseConfirmed";

                                        if (canResign && candidate < 0)
                                        {
                                            // 전수 방어 확인이 정상 완료된 경우에만 기권
                                            return FinishBlackResignation(snapshot, budget, token, nodes);
                                        }
                                    }
                                }

                                if (candidate >= 0)
                                {
                                    // 증명 첫 수도 같은 구간 예산에서 착수 후 스냅샷까지 준비
                                    var prepared = snapshot.Clone();
                                    Check(budget, token);
                                    MoveVerdict candidateVerdict = prepared.TryPlay(candidate, budget);
                                    RequireComplete(candidateVerdict);

                                    if (candidateVerdict != MoveVerdict.Legal && candidateVerdict != MoveVerdict.Win)
                                    {
                                        throw new InvalidOperationException("VCF returned an invalid move");
                                    }

                                    TimedCheckpoint?.Invoke(prefix + "Prepared", 0, budget);
                                    Check(budget, token);
                                    move = candidate;
                                    verdict = candidateVerdict;
                                    next = prepared;
                                    sourceKind = candidateSource;
                                    reason = candidateSource.ToString();
                                    TimedStopReason = reason;
                                }
                            }
                            catch (RuleInterruptedException)
                            {
                                // 하위 마감 종료만으로 기존 확정 기본수를 폐기하지 않는 복귀
                                reason = "Aborted";
                            }
                            finally
                            {
                                bool sectionInterrupted = budget.SectionInterrupted;
                                budget.SetSectionDeadline(previous);

                                if (reason.EndsWith("Aborted", StringComparison.Ordinal))
                                {
                                    reason += token.IsCancellationRequested ? ":Cancelled"
                                        : budget.Checks > maxChecks ? ":CheckLimit"
                                        : nodes >= maxNodes ? ":NodeLimit"
                                        : budget.ElapsedMilliseconds >= maxMilliseconds ? ":MaximumTime"
                                        : sectionInterrupted ? ":SectionTime" : ":Interrupted";
                                }
                                if (vct)
                                {
                                    VctMilliseconds = budget.ElapsedMilliseconds - sectionEntered;
                                    VctNodes = nodes - startedNodes;
                                    VctStopReason = reason;
                                }
                                else
                                {
                                    VcfMilliseconds = budget.ElapsedMilliseconds - sectionEntered;
                                    VcfNodes = nodes - startedNodes;
                                    VcfStopReason = reason;
                                }
                            }
                            // 하위 마감만 회복하고 전체 중단과 미분류 중단은 전파
                            if (vct && reason.EndsWith(":Interrupted", StringComparison.Ordinal))
                            {
                                throw new RuleInterruptedException();
                            }
                            Check(budget, token);
                        }
                    }
                }

                // 확장 한도와 무관하게 기본수의 짧은 상대 강제승 확인
                if (useVct && sourceKind == TimedMoveSource.Fallback && next.Outcome == GameOutcome.Ongoing &&
                    nodes < maxNodes && budget.ElapsedMilliseconds < targetMilliseconds &&
                    HasShortForcedLoss(next, budget, token, ref nodes, maxNodes))
                {
                    // 이미 확인된 패배 기본수는 미완료 방어로 복귀 금지
                    GomokuBoard losingFallback = next;
                    next = null;
                    TimedCheckpoint?.Invoke("ShortDefenseStart", 0, budget);
                    Check(budget, token);
                    var defenses = new int[GomokuBoard.CellCount];
                    var defenseScores = new int[GomokuBoard.CellCount];
                    RequireComplete(CollectCandidates(board, defenses, out int defenseCount, CandidatePolicy.FullReference, true, budget));
                    OrderMoves(board, defenses, defenseCount, defenseScores, budget);

                    for (int i = 0; i < defenseCount; i++)
                    {
                        Check(budget, token);
                        var prepared = snapshot.Clone();
                        MoveVerdict defenseVerdict = prepared.TryPlay(defenses[i], budget);
                        RequireComplete(defenseVerdict);

                        if (HasShortForcedLoss(prepared, budget, token, ref nodes, maxNodes))
                        {
                            continue;
                        }

                        // 상한 내 증명 부재만 확인한 실제 착수 보드 보존
                        next = prepared;
                        move = defenses[i];
                        verdict = defenseVerdict;
                        sourceKind = TimedMoveSource.TacticalDefense;
                        ShortThreatStopReason = "DefensePrepared";
                        TimedCheckpoint?.Invoke("ShortDefensePrepared", 0, budget);
                        Check(budget, token);
                        break;
                    }

                    if (next == null)
                    {
                        if (canResign)
                        {
                            // 모든 합법수에 대한 짧은 강제 패배 확인 완료
                            return FinishBlackResignation(snapshot, budget, token, nodes);
                        }

                        // 기권을 사용하지 않는 모드의 기존 기본수 유지
                        next = losingFallback;
                        ShortThreatStopReason = "NoDefense";
                    }
                }

                long generalStarted = budget.ElapsedMilliseconds;
                try
                {
                    // 버퍼와 예산 및 노드 수를 모든 깊이에서 공유
                    for (int depth = 1; depth <= limit && sourceKind != TimedMoveSource.VcfWin &&
                        sourceKind != TimedMoveSource.VcfDefense && sourceKind != TimedMoveSource.VctWin &&
                        sourceKind != TimedMoveSource.VctDefense; depth++)
                    {
                        Check(budget, token);

                        if (budget.ElapsedMilliseconds >= targetMilliseconds || nodes >= maxNodes)
                        {
                            TimedStopReason = nodes >= maxNodes ? "NodeLimit" : "TargetTime";
                            break;
                        }

                        int value = SearchNodes(board, depth, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                            CandidatePolicy.Selective, SearchAlgorithm.AlphaBeta, MoveOrdering.Tactical,
                            budget, token, buffers, scores, null, ref nodes, out int candidate, completedDepth > 0 ? move : -1, maxNodes, Extension, optimization);
                        TimedCheckpoint?.Invoke("Searched", depth, budget);
                        Check(budget, token);
                        GomokuBoard prepared = next;
                        MoveVerdict candidateVerdict = verdict;

                        if (candidate != move)
                        {
                            // 검색 완료만으로 교체하지 않고 동일 예산의 착수 후 보드까지 확정
                            prepared = snapshot.Clone();
                            Check(budget, token);
                            candidateVerdict = prepared.TryPlay(candidate, budget);
                            RequireComplete(candidateVerdict);

                            if (candidateVerdict != MoveVerdict.Legal && candidateVerdict != MoveVerdict.Win)
                            {
                                throw new InvalidOperationException("Completed root returned an invalid move");
                            }
                        }

                        // 완료 깊이가 얕거나 확장이 소진된 선택의 짧은 강제 패배 재확인
                        if (useVct && HasShortForcedLoss(prepared, budget, token, ref nodes, maxNodes))
                        {
                            ShortThreatStopReason = "RejectedIterative";
                            continue;
                        }

                        TimedCheckpoint?.Invoke("Prepared", depth, budget);
                        Check(budget, token);
                        move = candidate;
                        score = value;
                        completedDepth = depth;
                        sourceKind = TimedMoveSource.Iterative;
                        verdict = candidateVerdict;
                        next = prepared;
                        TimedCheckpoint?.Invoke("Completed", depth, budget);
                    }

                }
                finally
                {
                    GeneralMilliseconds = budget.ElapsedMilliseconds - generalStarted;
                }

                Check(budget, token);
                status = SearchStatus.Completed;
            }
            catch (RuleInterruptedException)
            {
                // 중단된 반복 폐기 후 이미 확정된 조합만 선택
                TimedStopReason = budget.Checks > maxChecks ? "CheckLimit"
                    : budget.ElapsedMilliseconds >= maxMilliseconds ? "MaximumTime"
                    : nodes >= maxNodes ? "NodeLimit" : "Interrupted";
                status = next == null ? SearchStatus.Unresolved : SearchStatus.Completed;
            }
            catch (Exception exception)
            {
                // 예외 시 기본수까지 폐기하고 원인 보존
                TimedStopReason = "Error";
                status = SearchStatus.Error;
                error = exception.ToString();
            }

            // 작업 한도와 경합하는 취소가 확정 착수보다 우선
            if (token.IsCancellationRequested)
            {
                TimedStopReason = "Cancelled";
                status = SearchStatus.Cancelled;
            }

            return new TimedSearchResult(status, snapshot, nodes, move, score, completedDepth, verdict, next, error, sourceKind);
        }


        // 빠른 흑 패배 검사에만 적용하는 부분 마감
        private static bool TryProveImmediateBlackLossWithinSection(GomokuBoard board, RuleBudget budget, CancellationToken token,
            int targetMilliseconds, ref long nodes, long maxNodes)
        {
            // 기존 전체 예산 안의 일부만 사용하고 이후 탐색의 마감 복원
            const int OpeningLossProofMilliseconds = 240;
            long deadline = Math.Min(targetMilliseconds, budget.ElapsedMilliseconds + OpeningLossProofMilliseconds);

            if (budget.ElapsedMilliseconds >= deadline || nodes >= maxNodes)
            {
                return false;
            }

            long previous = budget.SetSectionDeadline(deadline);

            try
            {
                return TryProveImmediateBlackLoss(board, budget, token, ref nodes, maxNodes);
            }
            catch (RuleInterruptedException) when (budget.SectionInterrupted && !budget.GloballyInterrupted)
            {
                return false;
            }
            finally
            {
                budget.SetSectionDeadline(previous);
            }
        }


        // 백의 즉시 승리점과 유일 방어 뒤 짧은 강제승 확인
        private static bool TryProveImmediateBlackLoss(GomokuBoard board, RuleBudget budget, CancellationToken token,
            ref long nodes, long maxNodes)
        {
            // 즉시 위협이 없는 국면과 흑이 먼저 이기는 국면에는 기권 금지
            var points = new int[GomokuBoard.CellCount];
            int whiteWins = board.CollectImmediateWins(Stone.White, points);

            if (whiteWins == 0)
            {
                return false;
            }

            int block = points[0];
            int blackWins = board.CollectImmediateWins(Stone.Black, points);

            for (int i = 0; i < blackWins; i++)
            {
                Check(budget, token);
                MoveVerdict own = board.IsLegal(points[i], budget);
                RequireComplete(own);

                if (own == MoveVerdict.Win)
                {
                    return false;
                }
            }

            // 백의 서로 다른 완성점 두 곳은 흑 한 수로 동시에 막을 수 없음
            if (whiteWins > 1)
            {
                return true;
            }

            // 유일 차단점에 실제 착수하고 짧은 VCF로 남은 백 위협 확인
            MoveVerdict defense = board.TryPlay(block, budget);
            RequireComplete(defense);

            if (defense != MoveVerdict.Legal && defense != MoveVerdict.Win)
            {
                return true;
            }

            try
            {
                // 공통 예산 중단이나 증명 부재는 패배로 취급하지 않음
                return board.Outcome == GameOutcome.Ongoing &&
                    ThreatSearch.FindWin(board, Stone.White, ShortThreatPly, budget, token, ref nodes, maxNodes).Status == ThreatStatus.ProvenWin;
            }
            finally
            {
                board.Undo();
            }
        }


        // 증명된 패배와 단순 시간 초과를 서로 다른 결과로 전달
        private TimedSearchResult FinishBlackResignation(GomokuBoard snapshot, RuleBudget budget, CancellationToken token, long nodes)
        {
            // 종료 스냅샷 준비 후 동일 예산과 취소 조건 확인
            var result = snapshot.CreateBlackResignation();
            Check(budget, token);
            TimedStopReason = "ForcedLoss";
            return new TimedSearchResult(SearchStatus.ForcedLoss, snapshot, nodes, nextBoard: result);
        }


        // 백 첫 수 또는 흑 두 번째 수의 실제 오프닝 확인
        private static bool IsOpeningReply(GomokuBoard board)
        {
            // 중앙 선공과 직전 상대 착수가 확인된 국면만 적용
            return board[GomokuBoard.Center] == Stone.Black && board.LastMove >= 0 &&
                ((board.MoveCount == 1 && board.SideToMove == Stone.White && board.LastMove == GomokuBoard.Center) ||
                (board.MoveCount == 2 && board.SideToMove == Stone.Black && board[board.LastMove] == Stone.White));
        }


        // 직전 상대 착수에 인접한 합법 응수 확정
        private TimedSearchResult FindOpeningReply(GomokuBoard snapshot, RuleBudget budget, CancellationToken token)
        {
            // 독립 보드에서 오른쪽부터 시계 방향으로 8칸만 검사
            var board = snapshot.Clone();
            int x = snapshot.LastMove % GomokuBoard.Size;
            int y = snapshot.LastMove / GomokuBoard.Size;

            foreach (var (dx, dy) in OpeningOffsets)
            {
                Check(budget, token);
                int column = x + dx;
                int row = y + dy;

                if (column < 0 || column >= GomokuBoard.Size || row < 0 || row >= GomokuBoard.Size)
                {
                    continue;
                }

                int index = row * GomokuBoard.Size + column;
                MoveVerdict verdict = board.TryPlay(index, budget);
                RequireComplete(verdict);

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                {
                    // 예산과 취소 확인 뒤 실제 착수 스냅샷 반환
                    Check(budget, token);
                    TimedStopReason = "OpeningReply";
                    return new TimedSearchResult(SearchStatus.Completed, snapshot, 0, index, verdict: verdict,
                        nextBoard: board, sourceKind: TimedMoveSource.OpeningReply);
                }
            }

            // 인접 응수 부재를 전역 합법수 없음과 구분
            TimedStopReason = "NoOpeningReply";
            return new TimedSearchResult(SearchStatus.Unresolved, snapshot, 0);
        }


        // 호출별 요청과 적용 옵션 및 독립 상태 준비
        private SearchDiagnostics CreateOptimization(bool pvs, bool killerHistory, SearchAlgorithm algorithm,
            MoveOrdering ordering, bool extension)
        {
            var diagnostics = new SearchDiagnostics();
            ConfigureOptimization(diagnostics, pvs, killerHistory, algorithm, ordering, extension);
            return diagnostics;
        }


        // 지원 경로와 전술 확장 공유 한도에 따른 옵션 제한
        private void ConfigureOptimization(SearchDiagnostics diagnostics, bool pvs, bool killerHistory,
            SearchAlgorithm algorithm, MoveOrdering ordering, bool extension)
        {
            // OFF 경로에서 휴리스틱 배열 할당 생략
            diagnostics.PvsRequested = pvs;
            diagnostics.KillerHistoryRequested = killerHistory;
            diagnostics.PvsApplied = pvs && algorithm == SearchAlgorithm.AlphaBeta && !extension;
            diagnostics.KillerHistoryApplied = killerHistory && algorithm == SearchAlgorithm.AlphaBeta &&
                ordering == MoveOrdering.Tactical && !extension;
            diagnostics.SuppressionReason = extension ? "TacticalExtension" : algorithm != SearchAlgorithm.AlphaBeta
                ? "Negamax" : ordering != MoveOrdering.Tactical && killerHistory ? "MoveOrdering.None" : null;
            diagnostics.NullWindowSearches = 0;
            diagnostics.FullWindowResearches = 0;
            diagnostics.ShallowPvsSkips = 0;
            diagnostics.CandidatePreparations = 0;
            diagnostics.PreparedNodeReuses = 0;
            diagnostics.PreparedCounts = diagnostics.PvsApplied ? new int[MaxDepth + 1] : null;
            diagnostics.PreparedKeys = diagnostics.PvsApplied ? new ulong[MaxDepth + 1] : null;
            diagnostics.PreparedDepths = diagnostics.PvsApplied ? new int[MaxDepth + 1] : null;
            diagnostics.Heuristics = diagnostics.KillerHistoryApplied ? new SearchHeuristics() : null;
            diagnostics.Checkpoint = OptimizationCheckpoint;
        }


        // 폭 1 창과 경계 동점을 제외한 전체 창 재탐색 조건
        internal static bool NeedsPvsResearch(int score, int alpha, int beta)
        {
            return (long)beta - alpha > 1 && alpha < score && score < beta;
        }


        // 현재 루트의 확정 후보 안에서만 이전 완료 착수를 맨 앞으로 이동
        internal static void ApplyRootHint(int[] moves, int count, int hint)
        {
            // 집합과 다른 후보의 상대 순서 보존
            int slot = Array.IndexOf(moves, hint, 0, count);

            if (slot <= 0)
            {
                return;
            }

            Array.Copy(moves, 0, moves, 1, slot);
            moves[0] = hint;
        }


        // 실제 다음 차례에서 모든 합법 응수를 확인하는 최대 3 ply VCF 증명
        private bool HasShortForcedLoss(GomokuBoard prepared, RuleBudget budget, CancellationToken token,
            ref long nodes, long maxNodes)
        {
            // 종료 결과는 기존 승패 처리에 위임
            if (prepared.Outcome != GameOutcome.Ongoing)
            {
                return false;
            }

            long startedNodes = nodes;
            ThreatResult reply;

            try
            {
                TimedCheckpoint?.Invoke("ShortThreat", 0, budget);
                reply = ThreatSearch.FindWin(prepared, prepared.SideToMove, ShortThreatPly, budget, token, ref nodes, maxNodes);
                Check(budget, token);
            }
            finally
            {
                ShortThreatNodes += nodes - startedNodes;
            }

            if (reply.Status == ThreatStatus.Aborted)
            {
                ShortThreatStopReason = "Aborted";
                throw new RuleInterruptedException();
            }

            ShortThreatStopReason = reply.Status.ToString();
            return reply.Status == ThreatStatus.ProvenWin;
        }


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
            bool useTranspositionTable = false, bool usePvs = false, bool useKillerHistory = false)
        {
            // 기존 호출은 기본 비활성 경로 유지
            return FindBestMoveCore(snapshot, depth, policy, budget, token, algorithm, ordering, useTranspositionTable,
                CreateOptimization(usePvs, useKillerHistory, algorithm, ordering, false));
        }


        // 테스트와 측정 전용 호출 진단 수집
        internal SearchResult FindBestMoveWithDiagnostics(GomokuBoard snapshot, int depth, CandidatePolicy policy,
            bool useTranspositionTable, SearchDiagnostics diagnostics, RuleBudget budget = null,
            CancellationToken token = default, SearchAlgorithm algorithm = SearchAlgorithm.AlphaBeta,
            MoveOrdering ordering = MoveOrdering.Tactical, bool usePvs = false, bool useKillerHistory = false)
        {
            // 테이블 자체를 외부에 남기지 않고 숫자 진단만 전달
            ConfigureOptimization(diagnostics, usePvs, useKillerHistory, algorithm, ordering, false);
            return FindBestMoveCore(snapshot, depth, policy, budget, token, algorithm, ordering, useTranspositionTable, diagnostics);
        }


        // 공개 호출과 내부 진단이 공유하는 독립 탐색 수명
        private SearchResult FindBestMoveCore(GomokuBoard snapshot, int depth, CandidatePolicy policy,
            RuleBudget budget, CancellationToken token, SearchAlgorithm algorithm, MoveOrdering ordering,
            bool useTranspositionTable, SearchDiagnostics diagnostics)
        {
            // 잘못된 설정은 호출 경계에서 명시적으로 거부
            if (snapshot == null || depth < 1 || depth > MaxDepth || !Enum.IsDefined(typeof(CandidatePolicy), policy) ||
                !Enum.IsDefined(typeof(SearchAlgorithm), algorithm) || !Enum.IsDefined(typeof(MoveOrdering), ordering))
            {
                throw new ArgumentException("A board, valid search settings and depth from 1 to 64 are required");
            }

            OptimizationDiagnostics = diagnostics;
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

                int score = SearchNodes(board, depth, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                    policy, algorithm, ordering, budget, token, buffers, orderingScores, table, ref nodes, out move, optimization: diagnostics);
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


        // 기존 고정 깊이 호출과 복원 회귀의 탐색 진입 계약 유지
        private static int Search(GomokuBoard board, int depth, int ply, int alpha, int beta, CandidatePolicy policy,
            SearchAlgorithm algorithm, MoveOrdering ordering, RuleBudget budget, CancellationToken token,
            int[][] buffers, int[][] orderingScores, TranspositionTable table, ref long nodes, out int bestMove)
        {
            // 고정 깊이는 반복 힌트와 누적 한도 없이 기존 경로 사용
            return SearchNodes(board, depth, ply, alpha, beta, policy, algorithm, ordering, budget, token,
                buffers, orderingScores, table, ref nodes, out bestMove);
        }


        // 동일 후보의 Negamax와 창 반전 및 복원 후 컷오프를 사용하는 Alpha-Beta
        private static int SearchNodes(GomokuBoard board, int depth, int ply, int alpha, int beta, CandidatePolicy policy,
            SearchAlgorithm algorithm, MoveOrdering ordering, RuleBudget budget, CancellationToken token,
            int[][] buffers, int[][] orderingScores, TranspositionTable table, ref long nodes, out int bestMove, int rootHint = -1, long maxNodes = long.MaxValue, TacticalExtension extension = null, SearchDiagnostics optimization = null, bool isResearch = false)
        {
            // 취소와 규칙 예산을 종료 및 고비용 처리보다 먼저 확인
            bestMove = -1;
            if (isResearch)
            {
                // 재탐색 진입의 결정적 중단 및 복원 검증 연결점
                optimization?.Checkpoint?.Invoke("Research", board, budget);
            }

            Check(budget, token);
            if (nodes >= maxNodes)
            {
                throw new RuleInterruptedException();
            }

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
                int baseline = EvaluateLeaf(board, ply, budget);
                return extension == null || Math.Abs(baseline) > PositionEvaluator.EvalMax ? baseline
                    : extension.Evaluate(board, ply, baseline, budget, token, ref nodes, maxNodes);
            }

            // 같은 착수 안에서 방금 완료한 시험 노드만 후보 준비 재사용
            bool reusePrepared = isResearch && table == null && optimization?.PreparedCounts != null &&
                optimization.PreparedCounts[ply] > 0 && optimization.PreparedKeys[ply] == board.ZobristKey &&
                optimization.PreparedDepths[ply] == depth;
            int count;

            if (reusePrepared)
            {
                count = optimization.PreparedCounts[ply];
                optimization.PreparedNodeReuses++;
                optimization.Checkpoint?.Invoke("Prepared", board, budget);
                Check(budget, token);
            }
            else
            {
                MoveVerdict generation = CollectCandidates(board, buffers[ply], out count, policy, ply == 0, budget);
                RequireComplete(generation);

                if (optimization != null)
                {
                    optimization.CandidatePreparations++;
                }
            }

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
            if (!reusePrepared && ordering == MoveOrdering.Tactical && (count > 1 || optimization?.Heuristics != null))
            {
                OrderMoves(board, buffers[ply], count, orderingScores[ply], budget);
            }

            // 정렬 점수를 좌표에 고정하여 이후 힌트 이동과 분리
            SearchHeuristics heuristics = optimization?.Heuristics;

            if (heuristics != null && !reusePrepared)
            {
                heuristics.CaptureQuiet(ply, buffers[ply], orderingScores[ply], count, TacticalThreshold);
            }

            if (hasEntry && ordering == MoveOrdering.Tactical)
            {
                table.ApplyHint(buffers[ply], count, entry.BestMove);
            }

            if (ply == 0 && rootHint >= 0)
            {
                ApplyRootHint(buffers[ply], count, rootHint);
            }

            if (heuristics != null)
            {
                // 승인된 힌트 위치와 전술 슬롯을 고정한 조용한 후보 정렬
                heuristics.Order(ply, board.SideToMove, buffers[ply], count,
                    hasEntry ? entry.BestMove : -1, ply == 0 ? rootHint : -1);
                optimization.Checkpoint?.Invoke("Ordered", board, budget);
                Check(budget, token);
            }

            // 하위 호출은 더 깊은 ply 버퍼만 사용하므로 즉시 재탐색까지 후보 행 유지
            if (optimization?.PreparedCounts != null)
            {
                optimization.PreparedCounts[ply] = count;
                optimization.PreparedKeys[ply] = board.ZobristKey;
                optimization.PreparedDepths[ply] = depth;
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
                    int alphaBefore = alpha;
                    // 깊이 1~2는 추가 가지치기가 없어 전체 창으로 잎 및 자식 재계산 방지
                    bool canProbe = optimization != null && optimization.PvsApplied && i > 0 && (long)beta - alphaBefore > 1;
                    bool probe = canProbe && depth > 2;

                    if (canProbe && !probe)
                    {
                        optimization.ShallowPvsSkips++;
                    }

                    if (probe)
                    {
                        // 부모 단위 폭 1 창의 부호 반전 시험
                        optimization.NullWindowSearches++;
                        score = -SearchNodes(board, depth - 1, ply + 1, -alphaBefore - 1, -alphaBefore,
                            policy, algorithm, ordering, budget, token, buffers, orderingScores, table,
                            ref nodes, out _, -1, maxNodes, extension, optimization);

                        if (NeedsPvsResearch(score, alphaBefore, beta))
                        {
                            // 동일 착수 안에서 전체 예산 확인 후에만 전체 창 재탐색
                            optimization.FullWindowResearches++;
                            Check(budget, token);
                            score = -SearchNodes(board, depth - 1, ply + 1, -beta, -alphaBefore,
                                policy, algorithm, ordering, budget, token, buffers, orderingScores, table,
                                ref nodes, out _, -1, maxNodes, extension, optimization, true);
                        }
                    }
                    else
                    {
                        score = -SearchNodes(board, depth - 1, ply + 1, childAlpha, childBeta, policy, algorithm, ordering,
                            budget, token, buffers, orderingScores, table, ref nodes, out _, -1, maxNodes, extension, optimization);
                    }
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
                        // 정상 완료와 복원 이후 조용한 컷오프 한 번만 기록
                        if (heuristics != null)
                        {
                            Check(budget, token);
                            heuristics.Record(ply, board.SideToMove, move, depth);
                        }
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
        internal static int EvaluateLeaf(GomokuBoard board, int ply, RuleBudget budget)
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
        internal static int TerminalScore(GomokuBoard board, int ply)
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

        // 호출별 최적화 적용 여부와 시험 및 재탐색 횟수
        internal bool PvsRequested;
        internal bool KillerHistoryRequested;
        internal bool PvsApplied;
        internal bool KillerHistoryApplied;
        internal string SuppressionReason;
        internal long NullWindowSearches;
        internal long FullWindowResearches;
        internal long ShallowPvsSkips;
        internal long CandidatePreparations;
        internal long PreparedNodeReuses;

        // 즉시 전체 창 재탐색의 후보 버퍼 문맥이며 점수 캐시는 보관하지 않는 상태
        internal int[] PreparedCounts;
        internal ulong[] PreparedKeys;
        internal int[] PreparedDepths;
        internal SearchHeuristics Heuristics;
        internal Action<string, GomokuBoard, RuleBudget> Checkpoint;
    }
}
