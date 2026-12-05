using System;
using System.Collections.Generic;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 증분 해시와 TT 경계 및 실제 전이 탐색의 참조 비교
    /// </summary>
    public sealed class ZobristAndTranspositionTableTests
    {
        // 생성 순서의 고정 값과 착수 복제 및 전체 Undo 검증
        [Test]
        public void H1OpeningCloneTurnAndOrderHaveDeterministicKeys()
        {
            // 명세의 SplitMix64 순서에서 독립 계산한 고정 키
            var board = new GomokuBoard();
            Assert.That(board.ZobristKey, Is.EqualTo(0xCB11D3D322378C3FUL));
            AssertHashAndCaches(board);
            Play(board, 112);
            Assert.That(board.ZobristKey, Is.EqualTo(0x46B8B2AC09AB5E09UL));
            Play(board, 113);
            Assert.That(board.ZobristKey, Is.EqualTo(0x3DBF240236618D5EUL));
            GomokuBoard copy = board.Clone();
            Assert.That(copy.ZobristKey, Is.EqualTo(board.ZobristKey));
            Assert.That(copy.Undo(), Is.True);
            AssertHashAndCaches(copy);
            Assert.That(board.MoveCount, Is.EqualTo(2));
            Assert.That(GomokuBoard.FromPosition(board.CopyCells(), Stone.White).ZobristKey, Is.Not.EqualTo(board.ZobristKey));

            // 중앙 이후 같은 색 돌의 순서만 바꾼 두 합법 진행
            var first = new GomokuBoard();
            var second = new GomokuBoard();

            foreach (int move in new[] { 112, 0, 114, 2, 116 })
            {
                Play(first, move);
            }

            foreach (int move in new[] { 112, 2, 116, 0, 114 })
            {
                Play(second, move);
            }

            CollectionAssert.AreEqual(first.CopyCells(), second.CopyCells());
            Assert.That(first.SideToMove, Is.EqualTo(second.SideToMove));
            Assert.That(first.LastMove, Is.Not.EqualTo(second.LastMove));
            Assert.That(first.ZobristKey, Is.EqualTo(second.ZobristKey));

            while (first.Undo())
            {
                AssertHashAndCaches(first);
            }

            Assert.That(first.ZobristKey, Is.EqualTo(new GomokuBoard().ZobristKey));
        }


        // 각 단계의 전체 캐시와 독립 참조 및 역순 상태 복원 비교
        [TestCase(601)]
        [TestCase(602)]
        [TestCase(603)]
        public void H2RandomLegalGamesAndCloneIsolation(int seed)
        {
            var random = new Random(seed);
            var board = new GomokuBoard();
            var history = new List<GomokuBoard> { board.Clone() };
            AssertHashAndCaches(board);

            for (int ply = 0; ply < 60 && board.Outcome == GameOutcome.Ongoing; ply++)
            {
                var legal = new List<int>();

                for (int index = 0; index < 225; index++)
                {
                    MoveVerdict verdict = board.IsLegal(index);

                    if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                    {
                        legal.Add(index);
                    }
                }

                if (legal.Count == 0)
                {
                    break;
                }

                // 서로 다른 두 착수로 원본과 복제의 키 독립성 검사
                GomokuBoard copy = board.Clone();
                ulong originalKey = board.ZobristKey;
                Play(copy, legal[0]);
                Assert.That(board.ZobristKey, Is.EqualTo(originalKey));
                ulong copyKey = copy.ZobristKey;
                int move = legal.Count > 1 ? legal[1 + random.Next(legal.Count - 1)] : legal[0];
                Play(board, move);
                Assert.That(copy.ZobristKey, Is.EqualTo(copyKey));
                Assert.That(copy.Undo(), Is.True);
                AssertSameState(history[history.Count - 1], copy);
                history.Add(board.Clone());
            }

            for (int ply = history.Count - 2; ply >= 0; ply--)
            {
                Assert.That(board.Undo(), Is.True);
                AssertSameState(history[ply], board);
            }

            Assert.That(board.Undo(), Is.False);
        }


        // 거부와 가상 질의 및 백 착수 후 합법성 중단의 해시 불변 검사
        [Test]
        public void H3RejectedAndUnknownMovesRestoreHash()
        {
            var board = new GomokuBoard();
            Play(board, 112);

            foreach (int move in new[] { -1, 225, 112 })
            {
                GomokuAITests.AssertUnchanged(board, () => Assert.That(board.TryPlay(move), Is.EqualTo(MoveVerdict.Invalid)));
            }

            var budget = new RuleBudget();
            GomokuBoard probe = board.Clone();
            Play(probe, 113, budget);

            // 초기 규칙 판정 이후의 다음 흑 합법수 확인 중단까지 모두 순회
            for (long limit = 0; limit < budget.Checks; limit++)
            {
                GomokuAITests.AssertUnchanged(board, () => Assert.That(board.TryPlay(113,
                    new RuleBudget(maxChecks: limit)), Is.EqualTo(MoveVerdict.Unknown)));
            }

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                GomokuAITests.AssertUnchanged(board, () => Assert.That(board.TryPlay(113,
                    new RuleBudget(token: cancellation.Token)), Is.EqualTo(MoveVerdict.Unknown)));
            }

            GomokuBoard forbidden = GomokuAITests.Position("6,7 8,7 7,6 7,8", "", Stone.Black);
            GomokuAITests.AssertUnchanged(forbidden, () =>
            {
                Assert.That(forbidden.TryPlay(112), Is.EqualTo(MoveVerdict.ForbiddenDoubleThree));
                RenjuRules.ClassifyMove(forbidden, 112, Stone.White);
                PositionEvaluator.ScoreMove(forbidden, 112, Stone.Black);
            });
            GomokuBoard ended = GomokuAITests.Position("3,7 4,7 5,7 6,7", "", Stone.Black);
            Assert.That(ended.TryPlay(112), Is.EqualTo(MoveVerdict.Win));
            GomokuAITests.AssertUnchanged(ended, () => Assert.That(ended.TryPlay(0), Is.EqualTo(MoveVerdict.Invalid)));
        }


        // 작은 테이블의 충돌과 깊이 및 Exact 교체 우선순위 검사
        [Test]
        public void T1SlotIdentityReplacementAndEveryContextField()
        {
            var table = new TranspositionTable(2);
            Assert.That(table.MemoryBytes, Is.EqualTo(64));
            ulong context = TranspositionTable.Context(CandidatePolicy.FullReference, false, MoveOrdering.Tactical);
            Assert.That(table.TryGet(0, context, out _), Is.False);
            table.Store(0, context, 3, 12, 7, BoundType.Exact, 0);
            Assert.That(table.TryGet(0, context, out TranspositionTable.Entry entry), Is.True);
            Assert.That(entry.BestMove, Is.EqualTo(7));
            Assert.That(table.TryGet(2, context, out _), Is.False);
            table.Store(2, context, 2, 99, 8, BoundType.Exact, 0);
            Assert.That(table.TryGet(0, context, out _), Is.True);
            table.Store(2, context, 3, 99, 8, BoundType.Lower, 0);
            Assert.That(table.TryGet(0, context, out _), Is.True);
            table.Store(2, context, 3, 99, 8, BoundType.Exact, 0);
            Assert.That(table.TryGet(0, context, out _), Is.False);
            Assert.That(table.TryGet(2, context, out entry), Is.True);
            table.Store(0, context, 4, -12, 9, BoundType.Upper, 0);
            Assert.That(table.TryGet(0, context, out entry), Is.True);
            table.Store(0, context, 4, -11, 10, BoundType.Lower, 0);
            Assert.That(table.TryGet(0, context, out entry), Is.True);
            Assert.That(entry.Score, Is.EqualTo(-11));

            // 규칙 오프닝 평가 후보 버전 정책 루트 정렬 거리 상한 확장 예산 각각 불일치
            foreach (int bit in new[] { 0, 8, 16, 24, 25, 26, 27, 29, 37, 41 })
            {
                Assert.That(table.TryGet(0, context ^ (1UL << bit), out _), Is.False, "context bit " + bit);
            }

            Assert.That(table.TryScore(entry, 3, 0, -100, -20, out _), Is.False);
            Assert.That(table.TryScore(entry, 5, 0, -100, -20, out _), Is.False);
            table.Store(1, context, 4, PositionEvaluator.Infinity, 0, BoundType.Exact, 0);
            Assert.That(table.TryGet(1, context, out _), Is.False);
            table.Store(1, context, 4, -PositionEvaluator.Infinity, 0, BoundType.Exact, 0);
            Assert.That(table.TryGet(1, context, out _), Is.False);
            Assert.Throws<ArgumentException>(() => new TranspositionTable(3));
        }


        // 경계 포함 컷오프와 창을 충족하지 않는 경계의 미사용 검사
        [TestCase((int)BoundType.Exact, 0, true)]
        [TestCase((int)BoundType.Lower, 20, true)]
        [TestCase((int)BoundType.Lower, 21, true)]
        [TestCase((int)BoundType.Lower, 19, false)]
        [TestCase((int)BoundType.Upper, -20, true)]
        [TestCase((int)BoundType.Upper, -21, true)]
        [TestCase((int)BoundType.Upper, -19, false)]
        public void T2BoundsUseOnlyProvenCutoffs(int bound, int score, bool expected)
        {
            var table = new TranspositionTable(2);
            table.Store(0, 1, 3, score, 7, (BoundType)bound, 0);
            Assert.That(table.TryGet(0, 1, out TranspositionTable.Entry entry), Is.True);
            Assert.That(table.TryScore(entry, 3, 0, -20, 20, out int actual), Is.EqualTo(expected));
            Assert.That(actual, Is.EqualTo(score));
        }


        // 다른 루트 거리의 양음 메이트와 일반 점수 및 센티널 구분
        [Test]
        public void T2MateDistanceAndOrdinaryValues()
        {
            int mate = PositionEvaluator.Mate;

            foreach (int sign in new[] { -1, 1 })
            {
                int stored = TranspositionTable.ToStoredScore(sign * (mate - 7), 3);
                Assert.That(stored, Is.EqualTo(sign * (mate - 4)));
                Assert.That(TranspositionTable.FromStoredScore(stored, 5), Is.EqualTo(sign * (mate - 9)));
                int horizon = sign * (mate - GomokuAI.MaxDepth - 1);
                Assert.That(TranspositionTable.FromStoredScore(TranspositionTable.ToStoredScore(horizon, 64), 64), Is.EqualTo(horizon));
                Assert.That(TranspositionTable.FromStoredScore(TranspositionTable.ToStoredScore(sign * mate, 3), 5),
                    Is.EqualTo(sign * (mate - 2)));
            }

            foreach (int value in new[] { 0, 1234, -1234, mate - 66, -mate + 66, PositionEvaluator.Infinity, -PositionEvaluator.Infinity })
            {
                Assert.That(TranspositionTable.ToStoredScore(value, 4), Is.EqualTo(value));
                Assert.That(TranspositionTable.FromStoredScore(value, 4), Is.EqualTo(value));
            }
        }


        // 실제 확정 후보 배열에서 Selective 힌트와 None 및 부적합 수 검사
        [TestCase(MoveOrdering.None)]
        [TestCase(MoveOrdering.Tactical)]
        public void T3HintsOnlyPermuteConfirmedCandidates(MoveOrdering ordering)
        {
            GomokuBoard board = GomokuAITests.Position("7,7", "", Stone.White);
            var expected = new int[225];
            GomokuAI.CollectCandidates(board, expected, out int count);

            if (ordering == MoveOrdering.Tactical)
            {
                GomokuAI.OrderMoves(board, expected, count, new int[225], new RuleBudget());
            }

            int hint = expected[count - 1];
            var table = new TranspositionTable(16);
            ulong context = TranspositionTable.Context(CandidatePolicy.Selective, true, ordering);
            table.Store(board.ZobristKey, context, 9, PositionEvaluator.Mate, hint, BoundType.Exact, 0);
            int[][] moves = Buffers(2);
            InvokeSearch(board, 1, CandidatePolicy.Selective, ordering, table, moves);
            Assert.That(table.ScoreCutoffs, Is.Zero);
            CollectionAssert.AreEquivalent(new ArraySegment<int>(expected, 0, count), new ArraySegment<int>(moves[0], 0, count));

            if (ordering == MoveOrdering.Tactical)
            {
                Array.Copy(expected, 0, expected, 1, count - 1);
                expected[0] = hint;
                Assert.That(table.Hints, Is.EqualTo(1));
            }

            CollectionAssert.AreEqual(new ArraySegment<int>(expected, 0, count), new ArraySegment<int>(moves[0], 0, count));

            // 후보 밖 수와 다른 문맥의 수 및 금수 차단점은 힌트에서 제외
            foreach (bool mismatch in new[] { false, true })
            {
                table = new TranspositionTable(16);
                table.Store(board.ZobristKey, mismatch ? context ^ (1UL << 8) : context, 1, 999,
                    mismatch ? hint : 0, BoundType.Exact, 0);
                InvokeSearch(board, 1, CandidatePolicy.Selective, ordering, table, Buffers(2));
                Assert.That(table.Hints, Is.Zero);
                Assert.That(table.ScoreCutoffs, Is.Zero);
            }

            board = GomokuAITests.Position("6,7 8,7 7,6 7,8", "", Stone.Black);
            Assert.That(board.IsLegal(112), Is.EqualTo(MoveVerdict.ForbiddenDoubleThree));
            table = new TranspositionTable(16);
            table.Store(board.ZobristKey, context, 1, 999, 112, BoundType.Exact, 0);
            InvokeSearch(board, 1, CandidatePolicy.Selective, ordering, table, Buffers(2));
            Assert.That(table.Hints, Is.Zero);
        }


        // 흑백 정책 정렬별 TT on off와 독립 참조 점수 및 반환 착수 가치 비교
        [TestCase(Stone.Black, CandidatePolicy.FullReference)]
        [TestCase(Stone.White, CandidatePolicy.FullReference)]
        [TestCase(Stone.Black, CandidatePolicy.Selective)]
        [TestCase(Stone.White, CandidatePolicy.Selective)]
        public void T4ScoresAndActualMovesAgreeWithIndependentReference(Stone side, CandidatePolicy policy)
        {
            for (int seed = 0; seed < 4; seed++)
            {
                GomokuBoard board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(seed), side);

                for (int depth = 1; depth <= 3; depth++)
                {
                    CompareSearches(board, depth, policy);
                }
            }

            // 실제 전이가 발생하는 깊이에서도 양색과 선택 정책의 참조 값 비교
            CompareSearches(GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), side), 5, policy);

            // 즉시 승리 단일 방어 및 금수 방어점을 대신하는 승리 반격
            foreach (GomokuBoard board in new[]
            {
                GomokuAITests.Position("3,7 4,7 5,7 6,7", "3,3 4,3 5,3 6,3", side),
                side == Stone.Black ? GomokuAITests.Position("2,7", "3,7 4,7 5,7 6,7", side)
                    : GomokuAITests.Position("3,7 4,7 5,7 6,7", "2,7", side),
                GomokuAITests.Position("2,7 7,3 7,4 7,5 7,6 7,8", "3,7 4,7 5,7 6,7", side)
            })
            {
                CompareSearches(board, 1, policy);
            }
        }


        // 깊이 5 실제 탐색의 동일 국면과 동일 깊이 점수 재사용 검사
        [Test]
        public void T5RealDepthFiveTranspositionsHaveScoreCutoffs()
        {
            // 시작 돌은 전체 225칸의 (x+2y)%4<2 흑 아니면 백에서 37 73 103 115 147 199 제거
            // 백 차례 깊이 5 완전 참조의 실제 적중과 컷오프 확인
            GomokuBoard board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);
            var gaps = new List<int>();

            for (int index = 0; index < 225; index++)
            {
                if (board[index] == Stone.Empty)
                {
                    gaps.Add(index);
                }
            }

            CollectionAssert.AreEqual(new[] { 37, 73, 103, 115, 147, 199 }, gaps);
            GomokuBoard first = board.Clone();
            GomokuBoard second = board.Clone();

            foreach (int move in new[] { 37, 73, 103, 115 })
            {
                Play(first, move);
                Assert.That(first.Outcome, Is.EqualTo(GameOutcome.Ongoing));
            }

            foreach (int move in new[] { 103, 73, 37, 115 })
            {
                Play(second, move);
                Assert.That(second.Outcome, Is.EqualTo(GameOutcome.Ongoing));
            }

            AssertSameState(first, second);
            var diagnostics = new SearchDiagnostics();
            SearchResult off = new GomokuAI().FindBestMove(board, 5, CandidatePolicy.FullReference);
            SearchResult on = new GomokuAI().FindBestMoveWithDiagnostics(board, 5, CandidatePolicy.FullReference, true, diagnostics);
            Assert.That(on.Status, Is.EqualTo(off.Status));
            Assert.That(on.Score, Is.EqualTo(off.Score));
            Assert.That(on.CompletedDepth, Is.EqualTo(5));
            Assert.That(diagnostics.Hits, Is.GreaterThan(0));
            Assert.That(diagnostics.ScoreCutoffs, Is.GreaterThan(0));
            Assert.That(GomokuAITests.ScoreChosenMove(board, on.Move, 5, CandidatePolicy.FullReference), Is.EqualTo(off.Score));
            Assert.That(on.Score, Is.EqualTo(GomokuAITests.ReferenceScore(board, 5, 0, CandidatePolicy.FullReference)));
            TestContext.WriteLine($"T5 nodes off={off.Nodes} on={on.Nodes} probes={diagnostics.Probes} hits={diagnostics.Hits} cutoffs={diagnostics.ScoreCutoffs}");
        }


        // 중단 노드 저장 금지와 새 호출의 테이블 분리 검사
        [Test]
        public void T6InterruptedCancelledErrorAndFreshCalls()
        {
            GomokuBoard board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);
            var ai = new GomokuAI();

            foreach (long checks in new long[] { 0, 300, 1500, 5000, 20000 })
            {
                GomokuAITests.AssertUnchanged(board, () =>
                {
                    SearchResult result = ai.FindBestMove(board, 5, CandidatePolicy.FullReference,
                        new RuleBudget(maxChecks: checks), useTranspositionTable: true);
                    AssertIncomplete(result, SearchStatus.Unresolved);
                });
            }

            AssertIncomplete(ai.FindBestMove(board, 5, budget: new RuleBudget(milliseconds: 0), useTranspositionTable: true), SearchStatus.Unresolved);

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                AssertIncomplete(ai.FindBestMove(board, 5, token: cancellation.Token, useTranspositionTable: true), SearchStatus.Cancelled);
            }

            // 예산 확인의 예외 주입으로 공개 Error 결과 계약 검사
            var brokenBudget = new RuleBudget();
            typeof(RuleBudget).GetField("clock", BindingFlags.Instance | BindingFlags.NonPublic).SetValue(brokenBudget, null);
            GomokuAITests.AssertUnchanged(board, () => AssertIncomplete(ai.FindBestMove(board, 5,
                budget: brokenBudget, useTranspositionTable: true), SearchStatus.Error));

            // 자식 예외와 작업 한도 중단 이후 부모 항목 저장 금지 및 작업 보드 복원
            var table = new TranspositionTable(1024);
            int[][] scores = Buffers(3);
            scores[1] = null;
            GomokuAITests.AssertUnchanged(board, () =>
            {
                TargetInvocationException error = Assert.Throws<TargetInvocationException>(() =>
                    InvokeSearch(board, 2, CandidatePolicy.FullReference, MoveOrdering.Tactical, table, Buffers(3), scores));
                Assert.That(error.InnerException, Is.TypeOf<NullReferenceException>());
            });
            Assert.That(table.Stores, Is.Zero);
            Assert.That(table.TryGet(board.ZobristKey, TranspositionTable.Context(CandidatePolicy.FullReference, true, MoveOrdering.Tactical), out _), Is.False);
            table = new TranspositionTable(1024);
            GomokuAITests.AssertUnchanged(board, () => Assert.Throws<TargetInvocationException>(() =>
                InvokeSearch(board, 5, CandidatePolicy.FullReference, MoveOrdering.Tactical, table, Buffers(6), budget: new RuleBudget(maxChecks: 20000))));
            Assert.That(table.TryGet(board.ZobristKey, TranspositionTable.Context(CandidatePolicy.FullReference, true, MoveOrdering.Tactical), out _), Is.False);

            var first = new SearchDiagnostics();
            var second = new SearchDiagnostics();
            SearchResult a = ai.FindBestMoveWithDiagnostics(board, 5, CandidatePolicy.FullReference, true, first);
            SearchResult b = ai.FindBestMoveWithDiagnostics(board, 5, CandidatePolicy.FullReference, true, second);
            Assert.That(b.Score, Is.EqualTo(a.Score));
            Assert.That(b.Nodes, Is.EqualTo(a.Nodes));
            Assert.That(second.Probes, Is.EqualTo(first.Probes));
            Assert.That(second.Hits, Is.EqualTo(first.Hits));
            Assert.That(second.Stores, Is.EqualTo(first.Stores));
            var disabled = new SearchDiagnostics();
            ai.FindBestMoveWithDiagnostics(board, 2, CandidatePolicy.FullReference, false, disabled);
            Assert.That(disabled.TableBytes, Is.Zero);
            ai.FindBestMoveWithDiagnostics(board, 2, CandidatePolicy.FullReference, true, disabled, algorithm: SearchAlgorithm.Negamax);
            Assert.That(disabled.Probes, Is.Zero);
            Assert.That(disabled.TableBytes, Is.Zero);
        }


        // 종료와 합법수 없음은 TT 조회 및 저장 없이 기존 결과 유지
        [Test]
        public void T6TerminalAndNoLegalMovesDoNotUseEntries()
        {
            var cells = new byte[225];
            Array.Fill(cells, (byte)Stone.Black);

            foreach (bool hasGap in new[] { false, true })
            {
                cells[112] = hasGap ? (byte)0 : (byte)Stone.Black;
                GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
                var diagnostics = new SearchDiagnostics();
                SearchResult off = new GomokuAI().FindBestMove(board, 2);
                SearchResult on = new GomokuAI().FindBestMoveWithDiagnostics(board, 2, CandidatePolicy.Selective, true, diagnostics);
                Assert.That(on.Status, Is.EqualTo(hasGap ? SearchStatus.NoLegalMove : SearchStatus.Terminal));
                Assert.That(on.Score, Is.EqualTo(off.Score));
                Assert.That(on.Move, Is.EqualTo(-1));
                Assert.That(diagnostics.Probes, Is.Zero);
                Assert.That(diagnostics.Stores, Is.Zero);
                AssertHashAndCaches(board);
            }
        }


        // 중단 상태의 공개 결과 필드 검사
        private static void AssertIncomplete(SearchResult result, SearchStatus status)
        {
            // 부분 착수 점수 완료 깊이 공개 금지
            Assert.That(result.Status, Is.EqualTo(status));
            Assert.That(result.Move, Is.EqualTo(-1));
            Assert.That(result.Score, Is.Zero);
            Assert.That(result.CompletedDepth, Is.Zero);
        }


        // 같은 고정 정책의 off on 결과를 독립 재탐색으로 확인
        private static void CompareSearches(GomokuBoard board, int depth, CandidatePolicy policy)
        {
            int expected = GomokuAITests.ReferenceScore(board, depth, 0, policy);

            foreach (MoveOrdering ordering in new[] { MoveOrdering.None, MoveOrdering.Tactical })
            {
                foreach (bool enabled in new[] { false, true })
                {
                    var diagnostics = new SearchDiagnostics();
                    SearchResult result = new GomokuAI().FindBestMoveWithDiagnostics(board, depth, policy, enabled, diagnostics, ordering: ordering);
                    Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                    Assert.That(result.Score, Is.EqualTo(expected));
                    Assert.That(GomokuAITests.ScoreChosenMove(board, result.Move, depth, policy), Is.EqualTo(expected));

                    if (policy == CandidatePolicy.Selective)
                    {
                        Assert.That(diagnostics.ScoreCutoffs, Is.Zero);
                    }
                }
            }
        }


        // 테스트 전용 작업 보드에 테이블과 예외 및 중단 주입
        private static int InvokeSearch(GomokuBoard board, int depth, CandidatePolicy policy, MoveOrdering ordering,
            TranspositionTable table, int[][] moves, int[][] scores = null, RuleBudget budget = null)
        {
            // 기존 비공개 재귀를 반사 호출하여 공개 API에 테스트 옵션 추가 방지
            MethodInfo search = typeof(GomokuAI).GetMethod("Search", BindingFlags.Static | BindingFlags.NonPublic);
            object[] arguments = { board, depth, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                policy, SearchAlgorithm.AlphaBeta, ordering, budget ?? new RuleBudget(), CancellationToken.None,
                moves, scores ?? Buffers(depth + 1), table, 0L, -1 };
            return (int)search.Invoke(null, arguments);
        }


        // 깊이별 고정 후보 버퍼 생성
        private static int[][] Buffers(int count)
        {
            var buffers = new int[count][];

            for (int index = 0; index < count; index++)
            {
                buffers[index] = new int[225];
            }

            return buffers;
        }


        // 착수 직후 해시와 캐시 전체 참조 비교
        private static void Play(GomokuBoard board, int move, RuleBudget budget = null)
        {
            MoveVerdict verdict = board.TryPlay(move, budget);
            Assert.That(verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win, Is.True, "move " + move);
            AssertHashAndCaches(board);
        }


        // 해시와 모든 기존 증분 캐시의 독립 참조 비교
        private static void AssertHashAndCaches(GomokuBoard board)
        {
            Assert.That(board.ZobristKey, Is.EqualTo(board.RecomputeZobristKey()));
            PositionEvaluatorTests.AssertCaches(board);
        }


        // 돌과 차례 및 복원 메타데이터 전체 비교
        private static void AssertSameState(GomokuBoard expected, GomokuBoard actual)
        {
            CollectionAssert.AreEqual(expected.CopyCells(), actual.CopyCells());
            Assert.That(actual.SideToMove, Is.EqualTo(expected.SideToMove));
            Assert.That(actual.Outcome, Is.EqualTo(expected.Outcome));
            Assert.That(actual.MoveCount, Is.EqualTo(expected.MoveCount));
            Assert.That(actual.LastMove, Is.EqualTo(expected.LastMove));
            Assert.That(actual.Version, Is.EqualTo(expected.Version));
            Assert.That(actual.ZobristKey, Is.EqualTo(expected.ZobristKey));
            AssertHashAndCaches(actual);
        }
    }
}
