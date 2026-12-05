using System;
using System.Diagnostics;
using System.Threading;

namespace EliteGomoku
{
    /// <summary>
    /// 턴 전체 한도를 공유하고 불완전한 잎 결과를 폐기하는 전술 휴리스틱
    /// </summary>
    internal sealed class TacticalExtension
    {
        // 호출 전체의 확장 노드와 감지 및 복원 포함 시간
        internal const int MaxChildren = 128;
        internal const int MaxMilliseconds = 100;
        internal long Children { get; private set; }
        internal long Ticks { get; private set; }
        internal double Milliseconds => Ticks * 1000.0 / Stopwatch.Frequency;
        internal string StopReason { get; private set; } = "Unused";
        internal Action<string, GomokuBoard, RuleBudget> Checkpoint;

        // 이미 확보한 잎 평가와 동일 예산 위에서 한 번의 확장 시도
        internal int Evaluate(GomokuBoard board, int ply, int baseline, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes)
        {
            Check(budget, token, nodes, maxNodes);
            long remainingTicks = Stopwatch.Frequency * MaxMilliseconds / 1000 - Ticks;
            long duration = remainingTicks * 1000 / Stopwatch.Frequency;

            if (Children >= MaxChildren || duration <= 0 || ply >= GomokuAI.MaxDepth)
            {
                StopReason = "ExtensionLimit";
                return baseline;
            }

            long started = budget.ElapsedTicks;
            long previous = budget.SetSectionDeadline(budget.ElapsedMilliseconds + duration);
            // 기존 하위 마감보다 길게 연장하지 않는 중첩 구간
            budget.SetSectionDeadline(Math.Min(previous, budget.ElapsedMilliseconds + duration));
            bool localExpired = false;
            int value = baseline;

            try
            {
                Checkpoint?.Invoke("Start", board, budget);
                value = Visit(board, ply, Math.Min(2, Math.Min(GomokuAI.MaxDepth - ply,
                    GomokuBoard.CellCount - board.MoveCount)), baseline, budget, token, ref nodes, maxNodes);
                Check(budget, token, nodes, maxNodes, false);
                StopReason = "Completed";
            }
            catch (ExtensionLimitException)
            {
                StopReason = "ExtensionNodeLimit";
                localExpired = true;
            }
            catch (RuleInterruptedException)
            {
                // 알려진 전용 시간 만료만 복귀하고 Unknown 및 전체 한도는 전파
                if (!budget.SectionInterrupted || budget.GloballyInterrupted || token.IsCancellationRequested || nodes >= maxNodes)
                {
                    StopReason = "GlobalOrUnknown";
                    throw;
                }

                localExpired = true;
                StopReason = "ExtensionTime";
            }
            finally
            {
                budget.SetSectionDeadline(previous);
                Ticks += budget.ElapsedTicks - started;
            }

            // Undo와 마감 복원 이후 취소 및 전체 작업 한도 재확인
            if (budget.GloballyInterrupted || token.IsCancellationRequested || nodes >= maxNodes)
            {
                throw new RuleInterruptedException();
            }

            return localExpired ? baseline : Clamp(value);
        }


        // 전수 필수 방어와 제한 공격 후보의 Negamax 휴리스틱
        private int Visit(GomokuBoard board, int ply, int remaining, int baseline, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes)
        {
            Check(budget, token, nodes, maxNodes, false);

            if (remaining == 0 || board.Outcome != GameOutcome.Ongoing || Math.Abs(baseline) > PositionEvaluator.EvalMax)
            {
                return Clamp(baseline);
            }

            Stone side = board.SideToMove;
            Stone opponent = side == Stone.Black ? Stone.White : Stone.Black;
            bool defense = ThreatSearch.HasLegalWin(board, opponent, budget, token);
            int best = defense ? -PositionEvaluator.EvalMax : Clamp(baseline);
            bool hasChild = false;

            for (int index = 0; index < GomokuBoard.CellCount; index++)
            {
                Check(budget, token, nodes, maxNodes, false);

                if (board[index] != Stone.Empty)
                {
                    continue;
                }

                if (!defense)
                {
                    MoveInfo info = PositionEvaluator.ScoreMove(board, index, side, budget);
                    RequireComplete(info.Verdict);

                    if (info.Verdict != MoveVerdict.Legal || (info.FourCount == 0 && info.OpenThreeCount == 0))
                    {
                        continue;
                    }
                }

                // 전용 노드 한도는 자식의 실제 착수 전에 검사
                if (Children >= MaxChildren)
                {
                    throw new ExtensionLimitException();
                }

                Check(budget, token, nodes, maxNodes);
                MoveVerdict verdict = board.TryPlay(index, budget);
                RequireComplete(verdict);

                if (verdict != MoveVerdict.Legal && verdict != MoveVerdict.Win)
                {
                    continue;
                }

                int score;

                try
                {
                    Children++;
                    nodes++;
                    hasChild = true;
                    Checkpoint?.Invoke(defense ? "DefenseChild" : "AttackChild", board, budget);
                    Check(budget, token, nodes, maxNodes, false);

                    if (board.Outcome != GameOutcome.Ongoing)
                    {
                        score = -Clamp(GomokuAI.TerminalScore(board, ply + 1));
                    }
                    else if (defense && ThreatSearch.HasLegalWin(board, opponent, budget, token))
                    {
                        score = -PositionEvaluator.EvalMax;
                    }
                    else
                    {
                        int childBaseline = GomokuAI.EvaluateLeaf(board, ply + 1, budget);
                        score = -Visit(board, ply + 1, remaining - 1, childBaseline, budget, token, ref nodes, maxNodes);
                    }
                }
                finally
                {
                    board.Undo();
                }

                best = Math.Max(best, score);

                // 제한 공격 휴리스틱의 절대 상한에서만 추가 비교 생략
                if (!defense && best == PositionEvaluator.EvalMax)
                {
                    return best;
                }
            }

            // 전수 검사가 끝난 뒤에만 방어 휴리스틱 공개
            return hasChild ? Clamp(best) : Clamp(baseline);
        }


        // 휴리스틱 영역 밖의 mate 값 제거
        private static int Clamp(int value)
        {
            return Math.Max(-PositionEvaluator.EvalMax, Math.Min(PositionEvaluator.EvalMax, value));
        }


        // 규칙 Unknown의 독립 전파
        private static void RequireComplete(MoveVerdict verdict)
        {
            if (verdict == MoveVerdict.Unknown)
            {
                throw new RuleInterruptedException();
            }
        }


        // 동일 작업량을 사용하는 전체 예산 확인
        private static void Check(RuleBudget budget, CancellationToken token, long nodes, long maxNodes, bool entering = true)
        {
            if (token.IsCancellationRequested || nodes > maxNodes || (entering && nodes >= maxNodes))
            {
                throw new RuleInterruptedException();
            }

            budget.Check();
        }


        /// <summary>
        /// 확장 자식 노드 전용 소진 신호
        /// </summary>
        private sealed class ExtensionLimitException : Exception { }
    }
}
