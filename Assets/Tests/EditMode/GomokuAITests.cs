using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 후보 정책과 전술 정답 및 독립 Minimax와 중단 복원 검증
    /// </summary>
    public sealed class GomokuAITests
    {
        // 중앙 첫 수와 거리 제한 및 루트 내부 정책 분리 확인
        [Test]
        public void OpeningDistanceLimitsAndReferenceAreDistinct()
        {
            // 빈 보드와 중앙 한 돌 및 모서리의 전체 재계산 기준
            var board = new GomokuBoard();
            int[] moves = Candidates(board, CandidatePolicy.Selective);
            CollectionAssert.AreEqual(new[] { GomokuBoard.Center }, moves);
            board.TryPlay(GomokuBoard.Center);
            Assert.That(Candidates(board, CandidatePolicy.Selective).Length, Is.EqualTo(24));
            var buffer = new int[225];
            GomokuAI.CollectCandidates(board, buffer, out int count, isRoot: false);
            Assert.That(count, Is.EqualTo(16));
            Assert.That(Candidates(board, CandidatePolicy.FullReference).Length, Is.EqualTo(224));
            Assert.That(Candidates(Position("1,1 7,7 13,13", "", Stone.White), CandidatePolicy.Selective).Length, Is.EqualTo(32));
            moves = Candidates(Position("0,0", "", Stone.White), CandidatePolicy.Selective);
            Assert.That(moves.Length, Is.EqualTo(8));

            foreach (int move in moves)
            {
                Assert.That(move % 15, Is.LessThanOrEqualTo(2));
                Assert.That(move / 15, Is.LessThanOrEqualTo(2));
            }
        }


        // 색상별 즉시 승리와 상대 위협보다 빠른 승리 선택 확인
        [TestCase(Stone.Black)]
        [TestCase(Stone.White)]
        public void OwnWinPrecedesDefense(Stone color)
        {
            // 양 색상 모두 열린 사를 보유한 독립 합성 국면
            GomokuBoard board = Position("3,7 4,7 5,7 6,7", "3,3 4,3 5,3 6,3", color);
            SearchResult result = new GomokuAI().FindBestMove(board, 1);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(result.Score, Is.EqualTo(PositionEvaluator.Mate - 1));
            Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), result.Move, color), Is.EqualTo(MoveVerdict.Win));
            AssertUnchanged(board, () => new GomokuAI().FindBestMove(board, 1));
        }


        // 유일 차단점과 금수 차단 및 열린 사의 두 승리점 검증
        [TestCase("2,7", "3,7 4,7 5,7 6,7", Stone.Black, 112, false)]
        [TestCase("3,7 4,7 5,7 6,7", "2,7", Stone.White, 112, false)]
        [TestCase("2,7 6,6 8,8 6,8 8,6", "3,7 4,7 5,7 6,7", Stone.Black, 112, true)]
        [TestCase("", "3,7 4,7 5,7 6,7", Stone.Black, -1, true)]
        public void ImmediateDefenseAgreesWithAllLegalResponses(string black, string white, Stone side, int block, bool isLost)
        {
            // 독립 참조기로 모든 응수 이후 상대 즉시 승리 재검사
            GomokuBoard board = Position(black, white, side);
            var defenses = new List<int>();
            Stone opponent = side == Stone.Black ? Stone.White : Stone.Black;

            for (int index = 0; index < 225; index++)
            {
                if (board[index] != Stone.Empty)
                {
                    continue;
                }

                byte[] cells = board.CopyCells();
                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, index, side);

                if (verdict != MoveVerdict.Legal && verdict != MoveVerdict.Win)
                {
                    continue;
                }

                cells[index] = (byte)side;

                if (verdict == MoveVerdict.Win || !HasWin(cells, opponent))
                {
                    defenses.Add(index);
                }
            }

            Assert.That(defenses.Count == 0, Is.EqualTo(isLost));
            SearchResult result = new GomokuAI().FindBestMove(board, 1);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));

            if (isLost)
            {
                Assert.That(result.Score, Is.EqualTo(-PositionEvaluator.Mate + 2));
                Assert.That(board.IsLegal(result.Move), Is.EqualTo(MoveVerdict.Legal));
            }
            else
            {
                CollectionAssert.AreEqual(new[] { block }, defenses);
                Assert.That(result.Move, Is.EqualTo(block));
                CollectionAssert.AreEqual(new[] { block }, Candidates(board, CandidatePolicy.Selective));
            }
        }


        // 금수 차단점이 있어도 별도 즉시 승리 반격을 패배로 오인하지 않는 회귀
        [Test]
        public void ForbiddenBlockStillAllowsWinningCounterattack()
        {
            // 첫 실행에서 잘못된 패배 기대값을 발견한 원래 합성 국면
            GomokuBoard board = Position("2,7 7,3 7,4 7,5 7,6 7,8", "3,7 4,7 5,7 6,7", Stone.Black);
            Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), 112, Stone.Black), Is.EqualTo(MoveVerdict.ForbiddenOverline));
            SearchResult result = new GomokuAI().FindBestMove(board, 1);
            Assert.That(result.Score, Is.EqualTo(PositionEvaluator.Mate - 1));
            Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), result.Move, Stone.Black), Is.EqualTo(MoveVerdict.Win));
        }


        // 선택적 상한 밖의 검증된 공격과 반격 보존 확인
        [Test]
        public void TacticalMovesAreNotTruncatedAndForbiddenMovesAreExcluded()
        {
            // 열린 삼 생성점과 상대 삼 방어점을 각각 수집
            GomokuBoard board = Position("6,7 8,7", "6,3 8,3", Stone.White);
            int[] candidates = Candidates(board, CandidatePolicy.Selective);
            CollectionAssert.Contains(candidates, 112);
            CollectionAssert.Contains(candidates, 52);
            board = Position("6,7 8,7 7,6 7,8", "", Stone.Black);
            CollectionAssert.DoesNotContain(Candidates(board, CandidatePolicy.Selective), 112);
            CollectionAssert.DoesNotContain(Candidates(board, CandidatePolicy.FullReference), 112);
        }


        // 가지치기 없는 독립 최대최소 탐색과 완전 Negamax 비교
        [TestCase(Stone.Black, 1)]
        [TestCase(Stone.White, 2)]
        [TestCase(Stone.Black, 3)]
        public void FullNegamaxMatchesIndependentMinimax(Stone side, int depth)
        {
            // 연속 다섯 개가 없는 반복 무늬에서 네 빈 칸만 남긴 국면
            byte[] cells = DensePosition();
            GomokuBoard board = GomokuBoard.FromPosition(cells, side);
            int expected = Minimax(cells, side, side, depth, 0);
            SearchResult result = new GomokuAI().FindBestMove(board, depth, CandidatePolicy.FullReference,
                algorithm: SearchAlgorithm.Negamax, ordering: MoveOrdering.None);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(result.Score, Is.EqualTo(expected));
            Assert.That(result.CompletedDepth, Is.EqualTo(depth));
            Assert.That(result.Nodes, Is.GreaterThan(1));
            new GomokuAI().FindBestMove(board, depth, CandidatePolicy.Selective);
            Assert.That(new GomokuAI().FindBestMove(board, depth, CandidatePolicy.FullReference).Score, Is.EqualTo(expected));
            AssertUnchanged(board, () => new GomokuAI().FindBestMove(board, depth, CandidatePolicy.FullReference));
        }


        // 고정 문제군에서 가지치기와 정렬의 모든 조합을 독립 정답과 비교
        [TestCase(CandidatePolicy.FullReference, Stone.Black)]
        [TestCase(CandidatePolicy.FullReference, Stone.White)]
        [TestCase(CandidatePolicy.Selective, Stone.Black)]
        [TestCase(CandidatePolicy.Selective, Stone.White)]
        public void AlphaBetaAndOrderingMatchUnprunedScores(CandidatePolicy policy, Stone side)
        {
            // 시드별 여섯 빈 칸과 깊이 1부터 3까지의 동일 후보 정책 비교
            for (int seed = 0; seed < 4; seed++)
            {
                GomokuBoard board = GomokuBoard.FromPosition(SeededDensePosition(seed), side);

                for (int depth = 1; depth <= 3; depth++)
                {
                    int expected = ReferenceScore(board, depth, 0, policy);

                    foreach (SearchAlgorithm algorithm in new[] { SearchAlgorithm.Negamax, SearchAlgorithm.AlphaBeta })
                    {
                        foreach (MoveOrdering ordering in new[] { MoveOrdering.None, MoveOrdering.Tactical })
                        {
                            SearchResult result = new GomokuAI().FindBestMove(board, depth, policy, algorithm: algorithm, ordering: ordering);
                            string context = $"{seed}/{side}/{depth}/{policy}/{algorithm}/{ordering}";
                            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed), context);
                            Assert.That(result.Score, Is.EqualTo(expected), context);
                            Assert.That(ScoreChosenMove(board, result.Move, depth, policy), Is.EqualTo(expected), context + " actual move");
                        }
                    }
                }
            }
        }


        // 비균일 승패 값의 전술 국면에서 전체 탐색과 반환 착수 비교
        [TestCase(Stone.Black)]
        [TestCase(Stone.White)]
        public void AlphaBetaMatchesTacticalFullTrees(Stone side)
        {
            // 양쪽 승리점이 있는 국면과 단일 방어 국면의 비균일 값 비교
            foreach (bool hasBlackWin in new[] { true, false })
            {
                byte[] cells = DensePosition();

                for (int x = 2; x <= 5; x++)
                {
                    cells[7 * 15 + x] = (byte)Stone.Black;
                    cells[3 * 15 + x] = (byte)Stone.White;
                }

                cells[7 * 15] = (byte)Stone.White;
                cells[7 * 15 + 6] = (byte)Stone.White;
                cells[3 * 15] = (byte)Stone.Black;
                cells[3 * 15 + 6] = (byte)Stone.Black;
                cells[106] = hasBlackWin ? (byte)0 : (byte)Stone.White;
                cells[46] = 0;
                GomokuBoard board = GomokuBoard.FromPosition(cells, side);
                int expected = ReferenceScore(board, 3, 0, CandidatePolicy.FullReference);
                var distinctValues = new HashSet<int>();

                foreach (int move in Candidates(board, CandidatePolicy.FullReference))
                {
                    distinctValues.Add(ScoreChosenMove(board, move, 3, CandidatePolicy.FullReference));
                }

                Assert.That(distinctValues.Count, Is.GreaterThan(1));

                foreach (SearchAlgorithm algorithm in new[] { SearchAlgorithm.Negamax, SearchAlgorithm.AlphaBeta })
                {
                    foreach (MoveOrdering ordering in new[] { MoveOrdering.None, MoveOrdering.Tactical })
                    {
                        SearchResult result = new GomokuAI().FindBestMove(board, 3, CandidatePolicy.FullReference,
                            algorithm: algorithm, ordering: ordering);
                        Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                        Assert.That(result.Score, Is.EqualTo(expected));
                        Assert.That(ScoreChosenMove(board, result.Move, 3, CandidatePolicy.FullReference), Is.EqualTo(expected));
                    }
                }
            }
        }


        // 하위 탐색의 예상하지 못한 예외에서도 실제 작업 보드 복원 확인
        [Test]
        public void ChildSearchExceptionRestoresWorkingBoard()
        {
            // 테스트 전용 리플렉션으로 자식 정렬 버퍼 누락 오류 주입
            GomokuBoard board = GomokuBoard.FromPosition(SeededDensePosition(7), Stone.White);
            var moves = new[] { new int[225], new int[225], new int[225] };
            var scores = new[] { new int[225], null, new int[225] };
            MethodInfo search = typeof(GomokuAI).GetMethod("Search", BindingFlags.Static | BindingFlags.NonPublic);
            object[] arguments = { board, 2, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                CandidatePolicy.FullReference, SearchAlgorithm.AlphaBeta, MoveOrdering.Tactical,
                new RuleBudget(), CancellationToken.None, moves, scores, new TranspositionTable(16), 0L, -1 };
            AssertUnchanged(board, () =>
            {
                TargetInvocationException exception = Assert.Throws<TargetInvocationException>(() => search.Invoke(null, arguments));
                Assert.That(exception.InnerException, Is.TypeOf<NullReferenceException>());
            });
        }


        // 정렬 전후 후보 집합과 동점 인덱스 및 입력 순서 독립성 확인
        [TestCase(CandidatePolicy.FullReference, true)]
        [TestCase(CandidatePolicy.FullReference, false)]
        [TestCase(CandidatePolicy.Selective, true)]
        [TestCase(CandidatePolicy.Selective, false)]
        public void OrderingOnlyPermutesAlreadySelectedMoves(CandidatePolicy policy, bool isRoot)
        {
            // 일반 후보 상한이 작동하는 국면과 양쪽 즉시 승리 국면 검사
            foreach (GomokuBoard board in new[]
            {
                Position("1,1 7,7 13,13", "", Stone.White),
                Position("3,7 4,7 5,7 6,7", "3,3 4,3 5,3 6,3", Stone.Black)
            })
            {
                var moves = new int[225];
                GomokuAI.CollectCandidates(board, moves, out int count, policy, isRoot);
                Array.Resize(ref moves, count);
                int[] original = (int[])moves.Clone();
                var scores = new int[count];
                GomokuAI.OrderMoves(board, moves, count, scores, new RuleBudget());
                CollectionAssert.AreEquivalent(original, moves);

                for (int i = 1; i < count; i++)
                {
                    Assert.That(scores[i], Is.LessThanOrEqualTo(scores[i - 1]));

                    if (scores[i] == scores[i - 1])
                    {
                        Assert.That(moves[i], Is.GreaterThan(moves[i - 1]));
                    }
                }

                Array.Reverse(original);
                GomokuAI.OrderMoves(board, original, count, scores, new RuleBudget());
                CollectionAssert.AreEqual(moves, original);

                if (board.SideToMove == Stone.Black)
                {
                    Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), moves[0], Stone.Black), Is.EqualTo(MoveVerdict.Win));
                }
            }
        }


        // 모든 노드를 방문하는 참조보다 실제 컷오프가 발생하는지 확인
        [Test]
        public void AlphaBetaPrunesAndPreservesDeepBestMove()
        {
            // 여섯 빈 칸 깊이 4에서 두 색상의 점수와 반환 착수 검사
            bool hasPruning = false;

            foreach (Stone side in new[] { Stone.Black, Stone.White })
            {
                GomokuBoard board = GomokuBoard.FromPosition(SeededDensePosition(7), side);
                int expected = ReferenceScore(board, 4, 0, CandidatePolicy.FullReference);
                SearchResult reference = new GomokuAI().FindBestMove(board, 4, CandidatePolicy.FullReference,
                    algorithm: SearchAlgorithm.Negamax, ordering: MoveOrdering.Tactical);
                SearchResult result = new GomokuAI().FindBestMove(board, 4, CandidatePolicy.FullReference);
                Assert.That(reference.Score, Is.EqualTo(expected));
                Assert.That(result.Score, Is.EqualTo(expected));
                Assert.That(ScoreChosenMove(board, result.Move, 4, CandidatePolicy.FullReference), Is.EqualTo(expected));
                Assert.That(result.Nodes, Is.LessThanOrEqualTo(reference.Nodes));
                hasPruning |= result.Nodes < reference.Nodes;
                AssertUnchanged(board, () => new GomokuAI().FindBestMove(board, 4, CandidatePolicy.FullReference));
            }

            Assert.That(hasPruning, Is.True);
        }


        // 정렬 중단과 자식 탐색 중단의 부분 결과 폐기 및 재실행 확인
        [TestCase(MoveOrdering.None)]
        [TestCase(MoveOrdering.Tactical)]
        public void AlphaBetaAbortNeverPublishesPartialScores(MoveOrdering ordering)
        {
            GomokuBoard board = GomokuBoard.FromPosition(SeededDensePosition(7), Stone.White);
            bool interruptedBelowRoot = false;

            foreach (long checks in new long[] { 0, 300, 1500, 5000 })
            {
                AssertUnchanged(board, () =>
                {
                    SearchResult result = new GomokuAI().FindBestMove(board, 4, CandidatePolicy.FullReference,
                        new RuleBudget(maxChecks: checks), algorithm: SearchAlgorithm.AlphaBeta, ordering: ordering);
                    Assert.That(result.Status, Is.EqualTo(SearchStatus.Unresolved));
                    Assert.That(result.Move, Is.EqualTo(-1));
                    Assert.That(result.Score, Is.Zero);
                    Assert.That(result.CompletedDepth, Is.Zero);
                    interruptedBelowRoot |= result.Nodes > 1;
                });
            }

            Assert.That(interruptedBelowRoot, Is.True);
            Assert.That(new GomokuAI().FindBestMove(board, 2, CandidatePolicy.FullReference, ordering: ordering).Score,
                Is.EqualTo(ReferenceScore(board, 2, 0, CandidatePolicy.FullReference)));
            Assert.Throws<ArgumentException>(() => new GomokuAI().FindBestMove(board, 1, algorithm: (SearchAlgorithm)99));
            Assert.Throws<ArgumentException>(() => new GomokuAI().FindBestMove(board, 1, ordering: (MoveOrdering)99));
        }


        // 시간 및 규칙 작업 한도 중단과 취소의 부분 결과 폐기 확인
        [Test]
        public void InterruptedAndCancelledSearchesPreserveInput()
        {
            // 탐색 진입 전과 후보 처리 및 자식 탐색 도중 중단 지점 순회
            GomokuBoard board = GomokuBoard.FromPosition(DensePosition(), Stone.White);

            bool interruptedBelowRoot = false;

            foreach (long checks in new long[] { 0, 30, 500, 1200 })
            {
                AssertUnchanged(board, () =>
                {
                    SearchResult result = new GomokuAI().FindBestMove(board, 4, CandidatePolicy.FullReference, new RuleBudget(maxChecks: checks));
                    Assert.That(result.Status, Is.EqualTo(SearchStatus.Unresolved));
                    Assert.That(result.Move, Is.EqualTo(-1));
                    Assert.That(result.CompletedDepth, Is.Zero);
                    interruptedBelowRoot |= result.Nodes > 1;
                });
            }

            Assert.That(interruptedBelowRoot, Is.True);
            Assert.That(new GomokuAI().FindBestMove(board, 1, budget: new RuleBudget(milliseconds: 0)).Status, Is.EqualTo(SearchStatus.Unresolved));
            var cancellation = new CancellationTokenSource();
            cancellation.Cancel();
            Assert.That(new GomokuAI().FindBestMove(board, 1, token: cancellation.Token).Status, Is.EqualTo(SearchStatus.Cancelled));
            var buffer = new int[225];
            Assert.That(GomokuAI.CollectCandidates(board, buffer, out int count, budget: new RuleBudget(maxChecks: 0)), Is.EqualTo(MoveVerdict.Unknown));
            Assert.That(count, Is.Zero);
        }


        // 꽉 찬 보드 및 빈 칸은 있으나 흑 합법수가 없는 상태 구분
        [Test]
        public void TerminalNoLegalMoveAndInvalidArgumentsAreDistinct()
        {
            // 꽉 찬 합성 입력과 장목만 가능한 흑 국면
            byte[] cells = new byte[225];
            Array.Fill(cells, (byte)Stone.Black);
            Assert.That(new GomokuAI().FindBestMove(GomokuBoard.FromPosition(cells, Stone.White), 1).Status, Is.EqualTo(SearchStatus.Terminal));
            cells[112] = 0;
            GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
            SearchResult result = new GomokuAI().FindBestMove(board, 1);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.NoLegalMove));
            Assert.That(result.Score, Is.EqualTo(-PositionEvaluator.Mate));
            Assert.That(Candidates(board, CandidatePolicy.FullReference), Is.Empty);
            Assert.Throws<ArgumentException>(() => new GomokuAI().FindBestMove(board, 0));
            Assert.Throws<ArgumentException>(() => GomokuAI.CollectCandidates(board, new int[1], out int count));
            board = Position("3,7 4,7 5,7 6,7", "", Stone.Black);
            board.TryPlay(112);
            Assert.That(new GomokuAI().FindBestMove(board, 1).Status, Is.EqualTo(SearchStatus.Terminal));
            Assert.That(Candidates(board, CandidatePolicy.Selective), Is.Empty);
        }


        // 반복 무늬에서 고정 시드로 여섯 빈 칸을 선택한 합성 국면 생성
        internal static byte[] SeededDensePosition(int seed)
        {
            var cells = new byte[225];

            for (int index = 0; index < 225; index++)
            {
                cells[index] = (byte)((index % 15 + 2 * (index / 15)) % 4 < 2 ? Stone.Black : Stone.White);
            }

            var random = new Random(4100 + seed);
            int remaining = 6;

            while (remaining > 0)
            {
                int gap = random.Next(225);

                if (cells[gap] != 0)
                {
                    cells[gap] = 0;
                    remaining--;
                }
            }

            return cells;
        }


        // 반환 착수의 값을 좁은 창 없이 다시 구해 경계 동점 오류 검출
        internal static int ScoreChosenMove(GomokuBoard original, int move, int depth, CandidatePolicy policy)
        {
            GomokuBoard board = original.Clone();
            MoveVerdict verdict = board.TryPlay(move);
            Assert.That(verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win, Is.True);
            return -ReferenceScore(board, depth - 1, 1, policy);
        }


        // 완전 모드는 독립 Minimax 및 선택적 모드는 같은 후보의 완전 재귀 사용
        internal static int ReferenceScore(GomokuBoard board, int depth, int ply, CandidatePolicy policy)
        {
            if (board.Outcome == GameOutcome.Draw || (board.Outcome == GameOutcome.Ongoing && board.MoveCount == 225))
            {
                // 승리로 끝난 마지막 칸과 꽉 찬 무승부 구분
                return 0;
            }

            if (board.Outcome != GameOutcome.Ongoing)
            {
                bool isWinner = (board.Outcome == GameOutcome.BlackWin) == (board.SideToMove == Stone.Black);
                return isWinner ? PositionEvaluator.Mate - ply : -PositionEvaluator.Mate + ply;
            }

            if (policy == CandidatePolicy.FullReference || depth == 0)
            {
                return Minimax(board.CopyCells(), board.SideToMove, board.SideToMove, depth, ply);
            }

            var moves = new int[225];
            GomokuAI.CollectCandidates(board, moves, out int count, policy, ply == 0);
            int best = -PositionEvaluator.Mate + ply;

            for (int i = 0; i < count; i++)
            {
                board.TryPlay(moves[i]);

                try
                {
                    int score = -ReferenceScore(board, depth - 1, ply + 1, policy);
                    best = i == 0 ? score : Math.Max(best, score);
                }
                finally
                {
                    board.Undo();
                }
            }

            return best;
        }


        // 독립 규칙 참조기로 현재 차례의 승리점 전수 검사
        private static bool HasWin(byte[] cells, Stone side)
        {
            for (int index = 0; index < 225; index++)
            {
                if (cells[index] == 0 && ReferenceRenjuRules.Classify(cells, index, side) == MoveVerdict.Win)
                {
                    return true;
                }
            }

            return false;
        }


        // 원시 배열 착수와 독립 규칙을 사용하는 루트 관점 최대최소 참조
        private static int Minimax(byte[] cells, Stone side, Stone root, int depth, int ply)
        {
            // 합법수 없음과 깊이 경계의 한 수 승리를 생산 코드와 독립 계산
            var moves = new List<int>();
            bool hasWin = false;

            for (int index = 0; index < 225; index++)
            {
                if (cells[index] != 0)
                {
                    continue;
                }

                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, index, side);

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                {
                    moves.Add(index);
                    hasWin |= verdict == MoveVerdict.Win;
                }
            }

            if (moves.Count == 0)
            {
                bool isFull = Array.IndexOf(cells, (byte)0) < 0;
                return isFull ? 0 : (side == root ? -1 : 1) * (PositionEvaluator.Mate - ply);
            }

            if (depth == 0)
            {
                return hasWin ? (side == root ? 1 : -1) * (PositionEvaluator.Mate - ply - 1)
                    : PositionEvaluator.EvaluateFull(GomokuBoard.FromPosition(cells, side), root);
            }

            int best = side == root ? -PositionEvaluator.Infinity : PositionEvaluator.Infinity;

            foreach (int move in moves)
            {
                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, move, side);
                cells[move] = (byte)side;
                int score;

                try
                {
                    score = verdict == MoveVerdict.Win ? (side == root ? 1 : -1) * (PositionEvaluator.Mate - ply - 1)
                        : Minimax(cells, side == Stone.Black ? Stone.White : Stone.Black, root, depth - 1, ply + 1);
                }
                finally
                {
                    cells[move] = 0;
                }

                best = side == root ? Math.Max(best, score) : Math.Min(best, score);
            }

            return best;
        }


        // 고정 반복 무늬와 빈 칸 좌표로 참조 문제 생성
        private static byte[] DensePosition()
        {
            var cells = new byte[225];

            for (int index = 0; index < 225; index++)
            {
                cells[index] = (byte)((index % 15 + 2 * (index / 15)) % 4 < 2 ? Stone.Black : Stone.White);
            }

            foreach (int gap in new[] { 111, 112, 127, 144 })
            {
                cells[gap] = 0;
            }

            return cells;
        }


        // 정책별 후보 버퍼의 확정 부분만 복사
        private static int[] Candidates(GomokuBoard board, CandidatePolicy policy)
        {
            var buffer = new int[225];
            MoveVerdict result = GomokuAI.CollectCandidates(board, buffer, out int count, policy);
            Assert.That(result, Is.Not.EqualTo(MoveVerdict.Unknown));
            Array.Resize(ref buffer, count);
            return buffer;
        }


        // 좌표 원문에서 색상과 차례를 가진 합성 국면 구성
        internal static GomokuBoard Position(string black, string white, Stone side)
        {
            var cells = new byte[225];
            string[] groups = { black, white };

            for (int color = 0; color < groups.Length; color++)
            {
                foreach (string point in groups[color].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] xy = point.Split(',');
                    cells[int.Parse(xy[1]) * 15 + int.Parse(xy[0])] = (byte)(color + 1);
                }
            }

            return GomokuBoard.FromPosition(cells, side);
        }


        // 호출 전후 돌과 모든 진행 메타데이터 및 기존 Undo 이력 비교
        internal static void AssertUnchanged(GomokuBoard board, Action action)
        {
            GomokuBoard before = board.Clone();
            action();
            PositionEvaluatorTests.AssertCaches(board);
            Assert.That(board.ZobristKey, Is.EqualTo(before.ZobristKey));
            Assert.That(board.ZobristKey, Is.EqualTo(board.RecomputeZobristKey()));
            CollectionAssert.AreEqual(before.CopyCells(), board.CopyCells());
            Assert.That(board.SideToMove, Is.EqualTo(before.SideToMove));
            Assert.That(board.Outcome, Is.EqualTo(before.Outcome));
            Assert.That(board.Version, Is.EqualTo(before.Version));
            Assert.That(board.LastMove, Is.EqualTo(before.LastMove));
            Assert.That(board.MoveCount, Is.EqualTo(before.MoveCount));
            GomokuBoard after = board.Clone();
            Assert.That(after.Undo(), Is.EqualTo(before.Undo()));
            CollectionAssert.AreEqual(before.CopyCells(), after.CopyCells());
            PositionEvaluatorTests.AssertCaches(after);
            Assert.That(after.ZobristKey, Is.EqualTo(before.ZobristKey));
            Assert.That(after.ZobristKey, Is.EqualTo(after.RecomputeZobristKey()));
        }
    }
}
