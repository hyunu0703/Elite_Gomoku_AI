using System;
using System.Threading;

namespace EliteGomoku
{
    internal enum ThreatStatus { ProvenWin, NotProven, Aborted }

    /// <summary>
    /// 점수나 승리 거리를 추정하지 않는 위협 증명 결과
    /// </summary>
    internal readonly struct ThreatResult
    {
        // 완료된 증명에서만 공개하는 첫 수
        internal ThreatStatus Status { get; }
        internal int Move { get; }

        // 중단과 증명 부재의 착수 센티널 유지
        internal ThreatResult(ThreatStatus status, int move = -1)
        {
            Status = status;
            Move = status == ThreatStatus.ProvenWin ? move : -1;
        }
    }

    /// <summary>
    /// 독립 작업 보드에서 모든 합법 응수를 확인하는 VCF와 VCT 공격 및 방어
    /// </summary>
    internal static class ThreatSearch
    {
        // 공격과 방어 각각 한 수를 사용하는 증명 상한
        internal const int MaxPly = 24;
        internal const int MaxVctPly = 12;

        // 동일 예산과 누적 노드 안에서 공격자 고정 증명 실행
        internal static ThreatResult FindWin(GomokuBoard board, Stone attacker, int depth, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes = long.MaxValue,
            Action<string, GomokuBoard> checkpoint = null)
        {
            return FindThreat(board, attacker, depth, false, budget, token, ref nodes, maxNodes, checkpoint);
        }


        // 열린 삼까지 허용하는 독립 VCT 진입점
        internal static ThreatResult FindVctWin(GomokuBoard board, Stone attacker, int depth, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes = long.MaxValue,
            Action<string, GomokuBoard> checkpoint = null)
        {
            return FindThreat(board, attacker, depth, true, budget, token, ref nodes, maxNodes, checkpoint);
        }


        // 모드별 깊이와 공통 실제 착수 증명 흐름
        private static ThreatResult FindThreat(GomokuBoard board, Stone attacker, int depth, bool vct, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes, Action<string, GomokuBoard> checkpoint)
        {
            // 잘못된 내부 호출과 지원하지 않는 깊이 거부
            if (board == null || budget == null || depth < 0 || depth > (vct ? MaxVctPly : MaxPly) ||
                (attacker != Stone.Black && attacker != Stone.White))
            {
                throw new ArgumentException("A board, attacker, budget and a depth within the selected threat mode are required");
            }

            try
            {
                ThreatResult result = Visit(board, attacker, Math.Min(depth, GomokuBoard.CellCount - board.MoveCount),
                    budget, token, ref nodes, maxNodes, checkpoint, vct);
                // 마지막 Undo까지 마친 결과도 동일 마감과 취소를 확인한 뒤 공개
                Check(budget, token);
                return result;
            }
            catch (RuleInterruptedException)
            {
                // 미완료 경로의 착수 폐기
                return new ThreatResult(ThreatStatus.Aborted);
            }
        }


        // 실제 내 착수 뒤 상대 전체 VCF 재검사로 첫 방어 후보 확인
        internal static int FindDefense(GomokuBoard board, Stone opponent, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes, Action<string, GomokuBoard> checkpoint = null, bool vct = false)
        {
            // 가상 패스 보드를 실제 방어 국면으로 사용하지 않는 원래 차례 검사
            if (board.SideToMove == opponent)
            {
                throw new ArgumentException("Defense requires the actual defending turn");
            }

            for (int index = 0; index < GomokuBoard.CellCount; index++)
            {
                Check(budget, token);

                if (nodes >= maxNodes)
                {
                    throw new RuleInterruptedException();
                }

                MoveVerdict verdict = board.TryPlay(index, budget);
                RequireComplete(verdict);

                if (!IsPlayed(verdict))
                {
                    continue;
                }

                try
                {
                    checkpoint?.Invoke("DefenseCandidate", board);
                    Check(budget, token);

                    if (board.Outcome != GameOutcome.Ongoing)
                    {
                        nodes++;

                        if (board.Outcome == GameOutcome.Draw || IsWinner(board, board.SideToMove == Stone.Black ? Stone.White : Stone.Black))
                        {
                            return index;
                        }

                        continue;
                    }

                    ThreatResult reply = FindWin(board, opponent, MaxPly, budget, token, ref nodes, maxNodes, checkpoint);

                    if (reply.Status == ThreatStatus.Aborted)
                    {
                        throw new RuleInterruptedException();
                    }

                    if (reply.Status == ThreatStatus.NotProven)
                    {
                        if (vct)
                        {
                            reply = FindVctWin(board, opponent, MaxVctPly, budget, token, ref nodes, maxNodes, checkpoint);

                            if (reply.Status == ThreatStatus.Aborted)
                            {
                                throw new RuleInterruptedException();
                            }

                            if (reply.Status == ThreatStatus.ProvenWin)
                            {
                                continue;
                            }
                        }

                        return index;
                    }
                }
                finally
                {
                    // 방어 성공과 중단 및 예외의 전체 상태 복원
                    board.Undo();
                }
            }

            return -1;
        }


        // OR 공격과 AND 방어의 실제 교대 착수 증명
        private static ThreatResult Visit(GomokuBoard board, Stone attacker, int depth, RuleBudget budget,
            CancellationToken token, ref long nodes, long maxNodes, Action<string, GomokuBoard> checkpoint, bool vct)
        {
            // 모든 가상 확인 및 재검사에서 같은 누적 노드와 토큰 사용
            Check(budget, token);

            if (nodes >= maxNodes)
            {
                throw new RuleInterruptedException();
            }

            nodes++;
            bool isAttack = board.SideToMove == attacker;
            checkpoint?.Invoke(isAttack ? "Attack" : "Defend", board);
            Check(budget, token);

            if (board.Outcome != GameOutcome.Ongoing || board.MoveCount == GomokuBoard.CellCount)
            {
                return new ThreatResult(IsWinner(board, attacker) ? ThreatStatus.ProvenWin : ThreatStatus.NotProven);
            }

            if (depth == 0)
            {
                return new ThreatResult(ThreatStatus.NotProven);
            }

            bool hasReply = false;
            var checkedWins = new bool[GomokuBoard.CellCount];

            // 기존 즉시 승리 집합을 순서에만 사용하고 실제 착수로 재확인
            for (int pass = 0; pass < 2; pass++)
            {
                for (int index = 0; index < GomokuBoard.CellCount; index++)
                {
                    Check(budget, token);

                    if (board[index] != Stone.Empty || (pass == 0 && !board.IsImmediateWin(index, board.SideToMove)) ||
                        (pass == 1 && checkedWins[index]))
                    {
                        continue;
                    }

                    checkedWins[index] = true;
                    // 후보 분류는 착수 전 동일 국면에서 확인하고 필승 근거로 사용하지 않는 필요조건
                    bool realThree = false;

                    if (vct && isAttack && pass == 1)
                    {
                        MoveInfo info = PositionEvaluator.ScoreMove(board, index, attacker, budget);
                        RequireComplete(info.Verdict);
                        realThree = info.Verdict == MoveVerdict.Legal && info.OpenThreeCount > 0;
                    }

                    MoveVerdict verdict = board.TryPlay(index, budget);
                    RequireComplete(verdict);

                    if (!IsPlayed(verdict))
                    {
                        continue;
                    }

                    ThreatResult child;

                    try
                    {
                        hasReply = true;

                        // 실제 종료를 깊이와 사 생성 필요조건보다 먼저 처리
                        if (board.Outcome != GameOutcome.Ongoing)
                        {
                            child = new ThreatResult(IsWinner(board, attacker) ? ThreatStatus.ProvenWin : ThreatStatus.NotProven);
                        }
                        else if (isAttack && !realThree && !HasLegalWin(board, attacker, budget, token))
                        {
                            continue;
                        }
                        else
                        {
                            child = Visit(board, attacker, depth - 1, budget, token, ref nodes, maxNodes, checkpoint, vct);
                        }
                    }
                    finally
                    {
                        // 자식 전체를 보호하여 성공과 중단 및 예외에서도 복원
                        board.Undo();
                    }

                    if (isAttack && child.Status == ThreatStatus.ProvenWin)
                    {
                        return new ThreatResult(ThreatStatus.ProvenWin, index);
                    }

                    if (!isAttack && child.Status != ThreatStatus.ProvenWin)
                    {
                        return new ThreatResult(ThreatStatus.NotProven);
                    }
                }
            }

            // 빈 응수 목록으로 새 승패 규칙을 생성하지 않는 실제 종료 상태 우선
            return new ThreatResult(!isAttack && hasReply ? ThreatStatus.ProvenWin : ThreatStatus.NotProven);
        }


        // 차례만 무시하고 금수와 장목을 유지한 공격자 완성점 확인
        internal static bool HasLegalWin(GomokuBoard board, Stone attacker, RuleBudget budget, CancellationToken token)
        {
            for (int index = 0; index < GomokuBoard.CellCount; index++)
            {
                Check(budget, token);

                if (!board.IsImmediateWin(index, attacker))
                {
                    continue;
                }

                MoveVerdict verdict = RenjuRules.ClassifyMove(board, index, attacker, budget);
                RequireComplete(verdict);

                if (verdict == MoveVerdict.Win)
                {
                    return true;
                }
            }

            return false;
        }


        // 실제 기록된 공격자 승리 확인
        private static bool IsWinner(GomokuBoard board, Stone color)
        {
            return board.Outcome == (color == Stone.Black ? GameOutcome.BlackWin : GameOutcome.WhiteWin);
        }


        // TryPlay의 확정 착수 여부 확인
        private static bool IsPlayed(MoveVerdict verdict)
        {
            return verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win;
        }


        // 규칙 미완료를 금수나 증명 실패로 변환하지 않는 전파
        private static void RequireComplete(MoveVerdict verdict)
        {
            if (verdict == MoveVerdict.Unknown)
            {
                throw new RuleInterruptedException();
            }
        }


        // 공유 예산과 명시 취소의 협력적 확인
        private static void Check(RuleBudget budget, CancellationToken token)
        {
            if (token.IsCancellationRequested)
            {
                throw new RuleInterruptedException();
            }

            budget.Check();
        }
    }
}
