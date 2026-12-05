using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 선택적 탐색 최적화의 독립 가치 보존과 복원 및 네 모드 비교
    /// </summary>
    public sealed class GomokuSearchOptimizationTests
    {
        // 고정 깊이 흑백 및 후보 정책과 TT 조합의 독립 정답 비교
        [TestCase(Stone.Black, CandidatePolicy.FullReference)]
        [TestCase(Stone.White, CandidatePolicy.FullReference)]
        [TestCase(Stone.Black, CandidatePolicy.Selective)]
        [TestCase(Stone.White, CandidatePolicy.Selective)]
        public void A1FourModesPreserveScoresAndActualMoveValue(Stone side, CandidatePolicy policy)
        {
            // 연속 다섯이 없는 여섯 빈칸 합성 국면과 독립 Minimax 재사용
            for (int seed = 0; seed < 3; seed++)
            {
                var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(seed + 7), side);

                for (int depth = 1; depth <= 4; depth++)
                {
                    int expected = GomokuAITests.ReferenceScore(board, depth, 0, policy);

                    for (int mode = 0; mode < 4; mode++)
                    {
                        foreach (bool tt in new[] { false, true })
                        {
                            var diagnostics = new SearchDiagnostics();
                            var result = new GomokuAI().FindBestMoveWithDiagnostics(board, depth, policy, tt,
                                diagnostics, usePvs: (mode & 1) != 0, useKillerHistory: (mode & 2) != 0);
                            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                            Assert.That(result.Score, Is.EqualTo(expected), $"seed={seed} depth={depth} mode={mode} tt={tt}");
                            Assert.That(GomokuAITests.ScoreChosenMove(board, result.Move, depth, policy), Is.EqualTo(expected));

                            if (policy == CandidatePolicy.Selective)
                            {
                                Assert.That(diagnostics.ScoreCutoffs, Is.Zero);
                            }
                        }
                    }
                }
            }
        }


        // 경계 동점과 창 내부 및 폭 1 창의 재탐색 조건 확인
        [Test]
        public void A2WindowsAndRealResearch()
        {
            foreach (int score in new[] { 9, 10, 20, 21 })
            {
                Assert.That(GomokuAI.NeedsPvsResearch(score, 10, 20), Is.False);
            }

            Assert.That(GomokuAI.NeedsPvsResearch(11, 10, 20), Is.True);
            Assert.That(GomokuAI.NeedsPvsResearch(11, 10, 11), Is.False);
            Assert.That(GomokuAI.NeedsPvsResearch(11, 11, 10), Is.False);
            long researches = 0;

            // 조용한 중반은 실제 값이 다른 형제들이 존재하는 재탐색 회귀
            var quiet = QuietPosition();
            var quietDiagnostics = new SearchDiagnostics();
            var quietResult = new GomokuAI().FindBestMoveWithDiagnostics(quiet, 3, CandidatePolicy.Selective,
                false, quietDiagnostics, usePvs: true);
            Assert.That(quietResult.Score, Is.EqualTo(new GomokuAI().FindBestMove(quiet, 3).Score));
            researches += quietDiagnostics.FullWindowResearches;

            for (int seed = 0; seed < 12; seed++)
            {
                var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(seed), Stone.White);
                int exact = new GomokuAI().FindBestMove(board, 3, CandidatePolicy.FullReference).Score;

                foreach (int[] window in new[] { new[] { exact, exact + 10 }, new[] { exact - 1, exact + 1 },
                    new[] { exact - 10, exact }, new[] { exact - 1, exact }, new[] { exact + 1, exact + 2 } })
                {
                    var diagnostics = new SearchDiagnostics { PvsApplied = true };
                    int baseline = WindowSearch(board, window[0], window[1], null);
                    int optimized = WindowSearch(board, window[0], window[1], diagnostics);
                    Assert.That(optimized <= window[0] ? exact <= window[0]
                        : optimized >= window[1] ? exact >= window[1] : optimized == exact, Is.True);
                    Assert.That(baseline <= window[0] ? optimized <= window[0]
                        : baseline >= window[1] ? optimized >= window[1] : optimized == baseline, Is.True);
                    researches += diagnostics.FullWindowResearches;
                }
            }

            Assert.That(researches, Is.GreaterThan(0));
            TestContext.WriteLine("PVS real full-window researches=" + researches);
        }


        // 실제 작업 보드의 정렬 직후와 재탐색 경계에서 중단 및 예외 주입
        [TestCase("Ordered", "budget")]
        [TestCase("Ordered", "cancel")]
        [TestCase("Ordered", "exception")]
        [TestCase("Research", "budget")]
        [TestCase("Research", "cancel")]
        [TestCase("Research", "exception")]
        [TestCase("Prepared", "budget")]
        [TestCase("Prepared", "cancel")]
        [TestCase("Prepared", "exception")]
        public void A3InterruptedOptimizationRestoresBothBoards(string point, string failure)
        {
            bool injected = false;

            for (int seed = 0; seed < 20 && !injected; seed++)
            {
                var source = seed == 0 ? QuietPosition()
                    : GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(seed), Stone.White);
                GomokuBoard working = null;
                using var cancel = new CancellationTokenSource();
                var ai = new GomokuAI();
                ai.OptimizationCheckpoint = (phase, board, budget) =>
                {
                    working = board;

                    if (phase != point || injected)
                    {
                        return;
                    }

                    injected = true;

                    if (failure == "budget")
                    {
                        budget.SetSectionDeadline(0);
                    }
                    else if (failure == "cancel")
                    {
                        cancel.Cancel();
                    }
                    else
                    {
                        throw new InvalidOperationException("Injected optimization exception");
                    }
                };
                SearchResult result = default;
                GomokuAITests.AssertUnchanged(source, () => result = ai.FindBestMove(source, seed == 0 ? 3 : 4,
                    seed == 0 ? CandidatePolicy.Selective : CandidatePolicy.FullReference, token: cancel.Token, useTranspositionTable: point != "Prepared",
                    usePvs: true, useKillerHistory: true));

                if (!injected)
                {
                    continue;
                }

                Assert.That(result.Status, Is.EqualTo(failure == "exception" ? SearchStatus.Error
                    : failure == "cancel" ? SearchStatus.Cancelled : SearchStatus.Unresolved));
                Assert.That(result.Move, Is.EqualTo(-1));
                Assert.That(result.Score, Is.Zero);
                Assert.That(result.CompletedDepth, Is.Zero);
                AssertBoardsEqual(source, working);
            }

            Assert.That(injected, Is.True);
        }


        // 전술 및 힌트 슬롯과 후보 집합 보존 및 Killer 색상과 포화 검사
        [Test]
        public void A4ProtectedSlotsAndCallLocalHeuristics()
        {
            var state = new SearchHeuristics();
            int[] moves = { 1, 2, 3, 4, 5, 6, 7 };
            int[] scores = { 999999, 0, 3000, 0, 0, 0, 0 };
            state.CaptureQuiet(0, moves, scores, moves.Length, 1500);
            state.Record(0, Stone.Black, 5, 4);
            state.Record(0, Stone.Black, 7, 4);
            state.Record(0, Stone.Black, 7, 4);
            state.Record(0, Stone.Black, 1, 4);
            Assert.That(state.Updates, Is.EqualTo(3));
            var killers = (int[,])typeof(SearchHeuristics).GetField("killers", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(state);
            Assert.That(killers[0, 0], Is.EqualTo(7));
            Assert.That(killers[0, 1], Is.EqualTo(5));
            state.Order(0, Stone.Black, moves, moves.Length, 4, 2);
            CollectionAssert.AreEqual(new[] { 1, 2, 3, 4, 7, 5, 6 }, moves);
            CollectionAssert.AreEquivalent(new[] { 1, 2, 3, 4, 5, 6, 7 }, moves);

            // 다른 ply Killer 미공유와 색상별 History 분리
            state.CaptureQuiet(1, new[] { 5, 6 }, new[] { 0, 0 }, 2, 1500);
            state.Record(1, Stone.Black, 6, 2);
            int[] white = { 6, 5 };
            state.CaptureQuiet(2, white, new[] { 0, 0 }, 2, 1500);
            state.Order(2, Stone.White, white, 2, -1, -1);
            CollectionAssert.AreEqual(new[] { 6, 5 }, white);
            state.Order(2, Stone.Black, white, 2, -1, -1);
            CollectionAssert.AreEqual(new[] { 5, 6 }, white);

            for (int i = 0; i < 20; i++)
            {
                state.Record(1, Stone.Black, 6, 64);
            }

            var history = (int[,])typeof(SearchHeuristics).GetField("history", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(state);
            Assert.That(history[0, 6], Is.EqualTo(32767));
            Assert.That(history[1, 6], Is.Zero);
            var fresh = new SearchHeuristics();
            fresh.CaptureQuiet(0, moves, new int[moves.Length], moves.Length, 1500);
            int[] original = (int[])moves.Clone();
            fresh.Order(0, Stone.Black, moves, moves.Length, -1, -1);
            CollectionAssert.AreEqual(original, moves);
        }


        // None 및 Negamax 순서와 전술 확장 사용 시 실제 비활성 경로 확인
        [Test]
        public void A4A5UnsupportedPathsAndDefaultsStayUnchanged()
        {
            var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);

            foreach (SearchAlgorithm algorithm in new[] { SearchAlgorithm.AlphaBeta, SearchAlgorithm.Negamax })
            {
                foreach (MoveOrdering ordering in new[] { MoveOrdering.None, MoveOrdering.Tactical })
                {
                    var ai = new GomokuAI();
                    var baseline = ai.FindBestMove(board, 4, CandidatePolicy.FullReference, algorithm: algorithm, ordering: ordering);
                    var optimized = ai.FindBestMove(board, 4, CandidatePolicy.FullReference, algorithm: algorithm,
                        ordering: ordering, usePvs: true, useKillerHistory: true);
                    Assert.That(optimized.Score, Is.EqualTo(baseline.Score));

                    if (algorithm == SearchAlgorithm.Negamax)
                    {
                        Assert.That(optimized.Move, Is.EqualTo(baseline.Move));
                        Assert.That(optimized.Nodes, Is.EqualTo(baseline.Nodes));
                        Assert.That(ai.OptimizationDiagnostics.PvsApplied, Is.False);
                    }

                    if (ordering == MoveOrdering.None || algorithm == SearchAlgorithm.Negamax)
                    {
                        Assert.That(ai.OptimizationDiagnostics.Heuristics, Is.Null);
                    }
                }
            }

            var timedAi = new GomokuAI();
            var off = timedAi.FindTimedMove(board, maxDepth: 2, useVcf: false, useVct: false);
            var on = timedAi.FindTimedMove(board, maxDepth: 2, useVcf: false, useVct: false, usePvs: true, useKillerHistory: true);
            Assert.That(on.Move, Is.EqualTo(off.Move));
            Assert.That(on.Score, Is.EqualTo(off.Score));
            Assert.That(on.Nodes, Is.EqualTo(off.Nodes));
            Assert.That(timedAi.OptimizationDiagnostics.PvsRequested, Is.True);
            Assert.That(timedAi.OptimizationDiagnostics.KillerHistoryRequested, Is.True);
            Assert.That(timedAi.OptimizationDiagnostics.PvsApplied, Is.False);
            Assert.That(timedAi.OptimizationDiagnostics.KillerHistoryApplied, Is.False);
            Assert.That(timedAi.OptimizationDiagnostics.SuppressionReason, Is.EqualTo("TacticalExtension"));
        }


        // 재탐색 미완료 노드의 TT 저장 금지와 작업 보드 복원 확인
        [Test]
        public void A3IncompleteResearchNeverStoresRoot()
        {
            var board = QuietPosition();
            var table = new TranspositionTable(1024);
            var buffers = new int[4][];
            var scores = new int[4][];

            for (int ply = 0; ply < 4; ply++)
            {
                buffers[ply] = new int[225];
                scores[ply] = new int[225];
            }

            bool interrupted = false;
            var diagnostics = new SearchDiagnostics
            {
                PvsApplied = true,
                Heuristics = new SearchHeuristics(),
                Checkpoint = (phase, working, budget) =>
                {
                    if (phase == "Research")
                    {
                        interrupted = true;
                        throw new RuleInterruptedException();
                    }
                }
            };
            object[] args = { board, 3, 0, -PositionEvaluator.Infinity, PositionEvaluator.Infinity,
                CandidatePolicy.Selective, SearchAlgorithm.AlphaBeta, MoveOrdering.Tactical, new RuleBudget(),
                CancellationToken.None, buffers, scores, table, 0L, -1, -1, long.MaxValue, null, diagnostics, false };
            GomokuAITests.AssertUnchanged(board, () =>
            {
                var exception = Assert.Throws<TargetInvocationException>(() => typeof(GomokuAI)
                    .GetMethod("SearchNodes", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args));
                Assert.That(exception.InnerException, Is.TypeOf<RuleInterruptedException>());
            });
            Assert.That(interrupted, Is.True);
            Assert.That(table.TryGet(board.ZobristKey, TranspositionTable.Context(CandidatePolicy.Selective, true,
                MoveOrdering.Tactical), out _), Is.False);
        }


        // 완료 반복 사이 상태 유지와 새 호출 초기화 및 중단 반복 폐기
        [TestCase("budget")]
        [TestCase("cancel")]
        [TestCase("exception")]
        [TestCase("nodes")]
        public void A3TimedSearchKeepsOnlyCompletedIteration(string failure)
        {
            var source = QuietPosition();
            var ai = new GomokuAI();
            using var cancel = new CancellationTokenSource();
            int completedMove = -1;
            SearchHeuristics state = null;
            GomokuBoard working = null;
            ai.TimedCheckpoint = (phase, depth, budget) =>
            {
                if (phase == "Completed" && depth == 1)
                {
                    state = ai.OptimizationDiagnostics.Heuristics;
                }
            };
            ai.OptimizationCheckpoint = (phase, board, budget) =>
            {
                working = board;

                if (state == null)
                {
                    return;
                }

                Assert.That(ai.OptimizationDiagnostics.Heuristics, Is.SameAs(state));

                if (failure == "budget")
                {
                    budget.SetSectionDeadline(0);
                }
                else if (failure == "cancel")
                {
                    cancel.Cancel();
                }
                else if (failure == "exception")
                {
                    throw new InvalidOperationException("Injected timed optimization exception");
                }
            };
            var baseline = new GomokuAI().FindBestMove(source, 1, usePvs: true, useKillerHistory: true);
            completedMove = baseline.Move;
            TimedSearchResult result = default;
            GomokuAITests.AssertUnchanged(source, () => result = ai.FindTimedMove(source, cancel.Token,
                maxDepth: 4, maxNodes: failure == "nodes" ? baseline.Nodes + 1 : long.MaxValue,
                useVcf: false, useVct: false, useTacticalExtension: false, usePvs: true, useKillerHistory: true));
            Assert.That(state, Is.Not.Null);

            if (failure == "cancel" || failure == "exception")
            {
                Assert.That(result.Status, Is.EqualTo(failure == "cancel" ? SearchStatus.Cancelled : SearchStatus.Error));
                Assert.That(result.Move, Is.EqualTo(-1));
                Assert.That(result.NextBoard, Is.Null);
            }
            else
            {
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                Assert.That(result.CompletedDepth, Is.EqualTo(1));
                Assert.That(result.Move, Is.EqualTo(completedMove));
            }

            AssertBoardsEqual(source, working);
            ai.OptimizationCheckpoint = null;
            ai.TimedCheckpoint = null;
            ai.FindTimedMove(source, maxDepth: 1, useVcf: false, useVct: false, useTacticalExtension: false,
                useKillerHistory: true);
            Assert.That(ai.OptimizationDiagnostics.Heuristics, Is.Not.SameAs(state));
            ai.FindBestMove(source, 1);
            Assert.That(ai.OptimizationDiagnostics.Heuristics, Is.Null);
            Assert.That(ai.OptimizationDiagnostics.PvsApplied, Is.False);
        }


        // 실제 후보의 전술 그룹과 승인 힌트 위치 및 후보 집합 보존
        [Test]
        public void A4RealCandidateSlotsStayProtected()
        {
            var board = QuietPosition();
            int[] moves = new int[225];
            int[] scores = new int[225];
            GomokuAI.CollectCandidates(board, moves, out int count);
            GomokuAI.OrderMoves(board, moves, count, scores, new RuleBudget());
            var state = new SearchHeuristics();
            state.CaptureQuiet(0, moves, scores, count, 1500);
            int tt = moves[count - 1];
            int root = moves[count - 2];
            state.Record(0, Stone.White, moves[count - 3], 4);
            var table = new TranspositionTable(16);
            table.ApplyHint(moves, count, tt);
            GomokuAI.ApplyRootHint(moves, count, root);
            int[] baseline = (int[])moves.Clone();
            state.Order(0, Stone.White, moves, count, tt, root);
            CollectionAssert.AreEquivalent(new ArraySegment<int>(baseline, 0, count), new ArraySegment<int>(moves, 0, count));

            for (int slot = 0; slot < count; slot++)
            {
                int move = baseline[slot];
                var attack = PositionEvaluator.ScoreMove(board, move, board.SideToMove, new RuleBudget());
                var defense = PositionEvaluator.ScoreMove(board, move, Stone.Black, new RuleBudget());

                if (move == tt || move == root || attack.Verdict == MoveVerdict.Win || defense.Verdict == MoveVerdict.Win ||
                    Math.Max(attack.OrderingScore, defense.OrderingScore) >= 1500)
                {
                    Assert.That(moves[slot], Is.EqualTo(move));
                }
            }
        }


        // 9단계 합성 열린 삼 방어와 빠른 백 반격의 네 모드 회귀
        [TestCase("busy")]
        [TestCase("horizon")]
        [TestCase("fake")]
        [TestCase("counter")]
        [TestCase("counterFour")]
        public void A6WhiteThreatRegressionWithOptimizations(string fixture)
        {
            bool busy = fixture == "busy" || fixture == "horizon";
            var board = GomokuAITests.Position(busy ? "5,7 6,7 7,7 2,2 3,3 11,3 12,4" : "5,7 6,7 7,7",
                fixture == "fake" ? "3,7 9,7" : fixture == "counter" ? "0,10 1,10 2,10 3,10"
                : fixture == "counterFour" ? "5,10 6,10 7,10" : "9,9 10,10 5,3 3,5 10,2 2,10", Stone.White);
            var reference = typeof(GomokuVctAndExtensionTests).GetMethod("Reference", BindingFlags.Static | BindingFlags.NonPublic);

            for (int mode = 0; mode < 4; mode++)
            {
                var ai = new GomokuAI();
                var result = ai.FindTimedMove(board, maxDepth: fixture == "horizon" ? 1 : 16,
                    useTacticalExtension: false, usePvs: (mode & 1) != 0, useKillerHistory: (mode & 2) != 0);
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));

                if (fixture == "counter")
                {
                    Assert.That(result.Verdict, Is.EqualTo(MoveVerdict.Win));
                }
                else if (fixture == "counterFour")
                {
                    Assert.That(result.Source, Is.EqualTo(TimedMoveSource.VcfWin));
                    Assert.That((bool)reference.Invoke(null, new object[] { result.NextBoard.CopyCells(), Stone.Black, Stone.White, 2, false }), Is.True);
                }
                else
                {
                    Assert.That((bool)reference.Invoke(null, new object[] { result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3, false }), Is.False);
                }

                TestContext.WriteLine($"THREAT synthetic={fixture} mode={mode} move={result.Move} depth={result.CompletedDepth} source={result.Source}");
            }
        }


        // 추가 가지치기가 없는 얕은 PVS의 중복 탐색 제거 확인
        [TestCase(1, Stone.Black)]
        [TestCase(2, Stone.Black)]
        [TestCase(1, Stone.White)]
        [TestCase(2, Stone.White)]
        public void A7ShallowPvsUsesSameNodesAsFullWindow(int depth, Stone side)
        {
            var source = GomokuBoard.FromPosition(QuietPosition().CopyCells(), side);
            var baseline = new GomokuAI().FindBestMove(source, depth);
            var ai = new GomokuAI();
            var result = ai.FindBestMove(source, depth, usePvs: true);
            Assert.That(result.Score, Is.EqualTo(baseline.Score));
            Assert.That(result.Move, Is.EqualTo(baseline.Move));
            Assert.That(result.Nodes, Is.EqualTo(baseline.Nodes));
            Assert.That(ai.OptimizationDiagnostics.NullWindowSearches, Is.Zero);
            Assert.That(ai.OptimizationDiagnostics.FullWindowResearches, Is.Zero);
            Assert.That(ai.OptimizationDiagnostics.ShallowPvsSkips, Is.GreaterThan(0));
        }


        // 즉시 재탐색 후보 재사용과 TT 경로 분리 및 실제 반환 가치 검사
        [TestCase(false)]
        [TestCase(true)]
        public void A7PreparedCandidatesStayWithinImmediateResearch(bool tt)
        {
            var source = QuietPosition();
            var ai = new GomokuAI();
            SearchResult result = default;
            GomokuAITests.AssertUnchanged(source, () => result = ai.FindBestMove(source, 3,
                useTranspositionTable: tt, usePvs: true, useKillerHistory: true));
            var d = ai.OptimizationDiagnostics;
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(d.FullWindowResearches, Is.GreaterThan(0));
            Assert.That(d.PreparedNodeReuses, Is.EqualTo(tt ? 0 : d.FullWindowResearches));
            Assert.That(GomokuAITests.ScoreChosenMove(source, result.Move, 3, CandidatePolicy.Selective), Is.EqualTo(result.Score));
        }


        // 재사용 문맥이 다르면 같은 ply의 버퍼라도 다시 후보 생성
        [TestCase("key")]
        [TestCase("depth")]
        [TestCase("count")]
        public void A7PreparedCandidateContextMismatchRegenerates(string mismatch)
        {
            var source = QuietPosition();
            var ai = new GomokuAI();
            ai.OptimizationCheckpoint = (phase, board, budget) =>
            {
                if (phase != "Research")
                {
                    return;
                }

                int ply = board.MoveCount - source.MoveCount;
                var d = ai.OptimizationDiagnostics;

                if (mismatch == "key")
                {
                    d.PreparedKeys[ply] ^= 1;
                }
                else if (mismatch == "depth")
                {
                    d.PreparedDepths[ply]++;
                }
                else
                {
                    d.PreparedCounts[ply] = 0;
                }
            };
            SearchResult result = default;
            GomokuAITests.AssertUnchanged(source, () => result = ai.FindBestMove(source, 3, usePvs: true));
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(ai.OptimizationDiagnostics.FullWindowResearches, Is.GreaterThan(0));
            Assert.That(ai.OptimizationDiagnostics.PreparedNodeReuses, Is.Zero);
            Assert.That(GomokuAITests.ScoreChosenMove(source, result.Move, 3, CandidatePolicy.Selective), Is.EqualTo(result.Score));
        }


        // 형제 후보 교체와 ply 독립 및 세대 넘침에서 이전 분류 잔존 방지
        [Test]
        public void A7QuietGenerationClearsStaleCandidatesAndWraps()
        {
            var state = new SearchHeuristics();
            state.Record(0, Stone.Black, 5, 2);
            Assert.That(state.Updates, Is.Zero);
            state.CaptureQuiet(0, new[] { 5 }, new[] { 0 }, 1, 1500);
            state.CaptureQuiet(1, new[] { 6 }, new[] { 0 }, 1, 1500);
            state.CaptureQuiet(0, new[] { 7 }, new[] { 0 }, 1, 1500);
            state.Record(0, Stone.Black, 5, 2);
            Assert.That(state.Updates, Is.Zero);
            state.Record(1, Stone.Black, 6, 2);
            Assert.That(state.Updates, Is.EqualTo(1));
            var generations = (uint[])typeof(SearchHeuristics).GetField("generations", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(state);
            var quiet = (uint[,])typeof(SearchHeuristics).GetField("quiet", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(state);
            generations[0] = uint.MaxValue;
            quiet[0, 5] = 1;
            state.CaptureQuiet(0, new[] { 7 }, new[] { 0 }, 1, 1500);
            state.Record(0, Stone.Black, 5, 2);
            Assert.That(state.Updates, Is.EqualTo(1));
            state.Record(0, Stone.Black, 7, 2);
            Assert.That(state.Updates, Is.EqualTo(2));
            state.CaptureQuiet(0, new[] { 7 }, new[] { 1500 }, 1, 1500);
            state.Record(0, Stone.Black, 7, 2);
            Assert.That(state.Updates, Is.EqualTo(2));
        }


        // 기존 입력별 준비 1회와 회전 순서 10회 및 독립 가치 재검증
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        [Timeout(1800000)]
        public void FourModeBenchmark(int fixture)
        {
            const int MeasuredRuns = 10;
            var positions = new[]
            {
                QuietPosition(),
                GomokuAITests.Position("5,7 6,7 7,7 2,2 3,3 11,3 12,4", "9,9 10,10 5,3 3,5 10,2 2,10", Stone.White),
                GomokuAITests.Position("5,7 6,7 7,7 2,2 3,3 11,3 12,4", "9,9 10,10 5,3 3,5 10,2 2,10", Stone.White),
                GomokuAITests.Position("7,7 6,6 9,8 4,9", "8,7 8,6 5,8 10,9", Stone.Black)
            };
            var board = positions[fixture];
            TestContext.WriteLine($"STAGE10 runtime={Environment.Version} OS={Environment.OSVersion} target=1800 max=2000 TT=off selective tactical random=none warmup=1 measured=10 rotation=one build=UnityEditorMono-see-command");
            TestContext.WriteLine($"INPUT fixture={fixture} side={board.SideToMove} cells={string.Join(",", board.CopyCells())}");
            long uses = MeasureFixedModes(board, fixture, 3, MeasuredRuns);

            // 활성 모드 중 두 정렬 사용이 모두 없는 모드가 있으면 동일 quiet 깊이 4 비교
            if ((fixture == 0 || fixture == 3) && uses == 0)
            {
                long deeperUses = MeasureFixedModes(board, fixture, 4, MeasuredRuns);
                TestContext.WriteLine($"HEURISTIC fixture={fixture} depth3minimumModeUses={uses} depth4minimumModeUses={deeperUses} verified={deeperUses > 0}");
            }

            for (int run = -1; run < MeasuredRuns; run++)
            {
                for (int offset = 0; offset < 4; offset++)
                {
                    int mode = (offset + run + 1) % 4;
                    var ai = new GomokuAI();
                    var watch = Stopwatch.StartNew();
                    var timed = ai.FindTimedMove(board, targetMilliseconds: 1800, maxMilliseconds: 2000,
                        maxDepth: fixture == 2 ? 1 : 16, useTacticalExtension: false,
                        usePvs: (mode & 1) != 0, useKillerHistory: (mode & 2) != 0);
                    watch.Stop();
                    Assert.That(timed.Status, Is.EqualTo(SearchStatus.Completed));
                    Assert.That(board.IsLegal(timed.Move), Is.EqualTo(MoveVerdict.Legal).Or.EqualTo(MoveVerdict.Win));
                    PrintSample("TIMED", fixture, run, mode, watch.Elapsed.TotalMilliseconds, timed.Nodes,
                        timed.CompletedDepth, timed.Move, timed.Source.ToString(), ai.TimedStopReason, ai, timed.Score);

                    if (fixture == 0)
                    {
                        Assert.That(timed.Source, Is.Not.EqualTo(TimedMoveSource.VcfWin).And.Not.EqualTo(TimedMoveSource.VctWin)
                            .And.Not.EqualTo(TimedMoveSource.VcfDefense).And.Not.EqualTo(TimedMoveSource.VctDefense));
                    }
                }
            }

            // 실제 대국 설정의 준비 1회와 측정 10회를 별도 모집단으로 기록
            for (int run = -1; run < MeasuredRuns; run++)
            {
                var actualAi = new GomokuAI();
                var actualWatch = Stopwatch.StartNew();
                var actual = actualAi.FindTimedMove(board, targetMilliseconds: 1800, maxMilliseconds: 2000,
                    maxDepth: fixture == 2 ? 1 : 16, useTacticalExtension: true, usePvs: false, useKillerHistory: false);
                actualWatch.Stop();
                Assert.That(actual.Status, Is.EqualTo(SearchStatus.Completed));
                Assert.That(board.IsLegal(actual.Move), Is.EqualTo(MoveVerdict.Legal).Or.EqualTo(MoveVerdict.Win));
                PrintSample("ACTUAL", fixture, run, 0, actualWatch.Elapsed.TotalMilliseconds, actual.Nodes,
                    actual.CompletedDepth, actual.Move, actual.Source.ToString(), actualAi.TimedStopReason, actualAi, actual.Score);
            }
        }


        // 탐색 호출만 측정한 뒤 모든 표본을 독립 전체 창 값과 비교
        private static long MeasureFixedModes(GomokuBoard board, int fixture, int depth, int measuredRuns)
        {
            var results = new SearchResult[(measuredRuns + 1) * 4];
            var uses = new long[4];
            int sample = 0;

            for (int run = -1; run < measuredRuns; run++)
            {
                for (int offset = 0; offset < 4; offset++)
                {
                    int mode = (offset + run + 1) % 4;
                    var ai = new GomokuAI();
                    var watch = Stopwatch.StartNew();
                    var result = ai.FindBestMove(board, depth, useTranspositionTable: false,
                        usePvs: (mode & 1) != 0, useKillerHistory: (mode & 2) != 0);
                    watch.Stop();
                    Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                    results[sample++] = result;
                    uses[mode] += (ai.OptimizationDiagnostics.Heuristics?.KillerUses ?? 0)
                        + (ai.OptimizationDiagnostics.Heuristics?.HistoryUses ?? 0);
                    PrintSample("FIXED", fixture, run, mode, watch.Elapsed.TotalMilliseconds, result.Nodes,
                        result.CompletedDepth, result.Move, "Fixed", "DepthLimit", ai, result.Score);
                }
            }

            // 동일 보드·깊이·좌표 참조값만 재사용하며 측정 탐색에는 캐시 미사용
            var values = new System.Collections.Generic.Dictionary<int, int>();
            int expected = results[0].Score;

            foreach (var result in results)
            {
                if (!values.TryGetValue(result.Move, out int actualValue))
                {
                    actualValue = GomokuAITests.ScoreChosenMove(board, result.Move, depth, CandidatePolicy.Selective);
                    values.Add(result.Move, actualValue);
                    TestContext.WriteLine($"VALUE fixture={fixture} depth={depth} move={result.Move} actual={actualValue} expected={expected} oracle=independent-exhaustive-full-window");
                }

                Assert.That(result.Score, Is.EqualTo(expected), $"fixture={fixture} depth={depth} score");
                Assert.That(actualValue, Is.EqualTo(expected), $"fixture={fixture} depth={depth} move={result.Move} actual");
            }

            TestContext.WriteLine($"VALIDATED fixture={fixture} depth={depth} samples={results.Length} uniqueMoves={values.Count} score={expected} mismatches=0");
            return Math.Min(uses[2], uses[3]);
        }


        // 파싱 가능한 표본과 요청 및 실제 적용 옵션 출력
        private static void PrintSample(string kind, int fixture, int run, int mode, double ms, long nodes,
            int depth, int move, string source, string stop, GomokuAI ai, int score)
        {
            var d = ai.OptimizationDiagnostics;
            TestContext.WriteLine($"OPT kind={kind} fixture={fixture} run={run} mode={mode} ms={ms:F3} nodes={nodes} depth={depth} move={move} score={score} source={source} stop={stop} requested={d.PvsRequested}/{d.KillerHistoryRequested} applied={d.PvsApplied}/{d.KillerHistoryApplied} reason={d.SuppressionReason ?? "None"} probes={d.NullWindowSearches} researches={d.FullWindowResearches} killer={d.Heuristics?.KillerUses ?? 0} history={d.Heuristics?.HistoryUses ?? 0} updates={d.Heuristics?.Updates ?? 0} preparations={d.CandidatePreparations} preparedReuse={d.PreparedNodeReuses} shallowSkipped={d.ShallowPvsSkips} considered={d.Heuristics?.OrderedCandidates ?? 0} eligible={d.Heuristics?.QuietCandidates ?? 0} promotions={d.Heuristics?.Promotions ?? 0} vcf={ai.VcfStopReason} vct={ai.VctStopReason}");
        }


        // 기존 전체 창과 PVS의 동일 깊이 좁은 창 비교 진입
        private static int WindowSearch(GomokuBoard board, int alpha, int beta, SearchDiagnostics diagnostics)
        {
            var buffers = new int[4][];
            var scores = new int[4][];

            for (int ply = 0; ply < 4; ply++)
            {
                buffers[ply] = new int[225];
                scores[ply] = new int[225];
            }

            object[] args = { board, 3, 0, alpha, beta, CandidatePolicy.FullReference, SearchAlgorithm.AlphaBeta,
                MoveOrdering.Tactical, new RuleBudget(), CancellationToken.None, buffers, scores, null, 0L, -1,
                -1, long.MaxValue, null, diagnostics, false };
            int score = 0;
            GomokuAITests.AssertUnchanged(board, () => score = (int)typeof(GomokuAI)
                .GetMethod("SearchNodes", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, args));
            return score;
        }


        // 복원된 작업 보드의 원본 메타데이터와 전체 캐시 비교
        private static void AssertBoardsEqual(GomokuBoard source, GomokuBoard working)
        {
            Assert.That(working, Is.Not.Null);
            CollectionAssert.AreEqual(source.CopyCells(), working.CopyCells());
            Assert.That(working.SideToMove, Is.EqualTo(source.SideToMove));
            Assert.That(working.Outcome, Is.EqualTo(source.Outcome));
            Assert.That(working.Version, Is.EqualTo(source.Version));
            Assert.That(working.ZobristKey, Is.EqualTo(source.ZobristKey));
            Assert.That(working.ZobristKey, Is.EqualTo(working.RecomputeZobristKey()));
            PositionEvaluatorTests.AssertCaches(working);
        }


        // 9단계 조용한 중반 고정 좌표 재사용
        private static GomokuBoard QuietPosition()
        {
            return GomokuAITests.Position("7,7 6,6 9,8 4,9", "8,7 8,6 5,8 10,9", Stone.White);
        }
    }
}
