using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 단일 예산 반복 심화와 확정 조합 및 취소 우선 계약 검증
    /// </summary>
    public sealed class GomokuIterativeSearchTests
    {
        // 흑백 고정 국면에서 같은 정책의 고정 깊이와 반환 착수 가치 비교
        [TestCase(Stone.Black)]
        [TestCase(Stone.White)]
        public void E1DepthsMatchFixedSearchAndPreserveSource(Stone side)
        {
            // 밀집 국면과 즉시 승리 및 유일 방어 국면의 깊이별 비교
            var positions = new[]
            {
                GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), side),
                GomokuAITests.Position("3,7 4,7 5,7 6,7", "3,3 4,3 5,3 6,3", side),
                side == Stone.Black ? GomokuAITests.Position("2,7", "3,7 4,7 5,7 6,7", side)
                    : GomokuAITests.Position("3,7 4,7 5,7 6,7", "2,7", side)
            };

            foreach (GomokuBoard board in positions)
            {
                for (int depth = 1; depth <= 3; depth++)
                {
                    GomokuAITests.AssertUnchanged(board, () =>
                    {
                        SearchResult expected = new GomokuAI().FindBestMove(board, depth);
                        TimedSearchResult actual = new GomokuAI().FindTimedMove(board, targetMilliseconds: 2000, maxDepth: depth, useVcf: false, useVct: false, useTacticalExtension: false);
                        Assert.That(actual.Status, Is.EqualTo(SearchStatus.Completed));
                        Assert.That(actual.CompletedDepth, Is.EqualTo(depth));
                        Assert.That(actual.Score, Is.EqualTo(expected.Score));
                        Assert.That(GomokuAITests.ScoreChosenMove(board, actual.Move, depth, CandidatePolicy.Selective), Is.EqualTo(expected.Score));
                        AssertPrepared(board, actual);
                    });
                }
            }
        }


        // 속도와 Sleep에 의존하지 않는 작업 및 누적 노드 한도 경계 확인
        [Test]
        public void E2DeterministicLimitsDiscardUnconfirmedIterations()
        {
            var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);
            var counts = new Dictionary<string, long>();
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                counts[stage + depth] = budget.Checks;

                if (stage == "Completed" && depth == 1)
                {
                    throw new RuleInterruptedException();
                }
            };
            TimedSearchResult complete = ai.FindTimedMove(board, maxDepth: 3, useVcf: false, useVct: false, useTacticalExtension: false);
            Assert.That(complete.CompletedDepth, Is.EqualTo(1));
            AssertNoMove(ai.FindTimedMove(board, maxChecks: 1, useVcf: false, useVct: false, useTacticalExtension: false), SearchStatus.Unresolved);

            // 기본수 확정 이후와 검색 완료 이후 및 결과 보드 준비 이후의 중단
            foreach (string stage in new[] { "Fallback0", "Searched1", "Prepared1" })
            {
                long checks = counts[stage];
                TimedSearchResult stopped = new GomokuAI().FindTimedMove(board, maxDepth: 3, maxChecks: checks, useVcf: false, useVct: false, useTacticalExtension: false);
                Assert.That(stopped.Status, Is.EqualTo(SearchStatus.Completed));
                Assert.That(stopped.CompletedDepth, Is.Zero, stage);
                Assert.That(stopped.Score, Is.Zero);
                AssertPrepared(board, stopped);
                TestContext.WriteLine(stage + " maxChecks=" + checks);
            }

            // 완료 깊이 1의 전체 노드 수에서 다음 반복 진입 금지
            TimedSearchResult limited = new GomokuAI().FindTimedMove(board, maxDepth: 3, maxNodes: complete.Nodes, useVcf: false, useVct: false, useTacticalExtension: false);
            Assert.That(limited.CompletedDepth, Is.EqualTo(1));
            Assert.That(limited.Nodes, Is.EqualTo(complete.Nodes));
            Assert.That(limited.Move, Is.EqualTo(complete.Move));
            Assert.That(limited.Score, Is.EqualTo(complete.Score));
            TimedSearchResult partial = new GomokuAI().FindTimedMove(board, maxDepth: 3, maxNodes: complete.Nodes + 1, useVcf: false, useVct: false, useTacticalExtension: false);
            Assert.That(partial.CompletedDepth, Is.EqualTo(1));
            Assert.That(partial.Nodes, Is.EqualTo(complete.Nodes + 1));
            TestContext.WriteLine("depth1 cumulative nodes=" + complete.Nodes);
            Assert.That(new GomokuAI().FindTimedMove(board, targetMilliseconds: 0, useVcf: false, useVct: false, useTacticalExtension: false).CompletedDepth, Is.Zero);
        }


        // 취소와 한도 경합 및 예외의 착수 폐기와 원본 복원 확인
        [TestCase("Before")]
        [TestCase("Fallback")]
        [TestCase("Completed")]
        [TestCase("Race")]
        public void E3CancellationAlwaysWins(string point)
        {
            var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);

            using (var source = new CancellationTokenSource())
            {
                var ai = new GomokuAI();

                if (point == "Before")
                {
                    source.Cancel();
                }

                long checkLimit = long.MaxValue;

                if (point == "Race")
                {
                    var probe = new GomokuAI();
                    probe.TimedCheckpoint = (stage, depth, budget) =>
                    {
                        if (stage == "Completed" && depth == 1)
                        {
                            checkLimit = budget.Checks;
                            throw new RuleInterruptedException();
                        }
                    };
                    probe.FindTimedMove(board, maxDepth: 3, useVcf: false, useVct: false, useTacticalExtension: false);
                }

                ai.TimedCheckpoint = (stage, depth, budget) =>
                {
                    if (stage == point || (point == "Race" && stage == "Completed"))
                    {
                        source.Cancel();
                    }
                };
                GomokuAITests.AssertUnchanged(board, () => AssertNoMove(ai.FindTimedMove(board, source.Token, maxDepth: 3, maxChecks: checkLimit, useVcf: false, useVct: false, useTacticalExtension: false), SearchStatus.Cancelled));
            }
        }


        // 종료와 전수 합법수 없음 및 미완료와 예외의 구분
        [Test]
        public void E3TerminalNoLegalErrorAndArguments()
        {
            var cells = new byte[225];
            Array.Fill(cells, (byte)Stone.Black);
            AssertNoMove(new GomokuAI().FindTimedMove(GomokuBoard.FromPosition(cells, Stone.Black), targetMilliseconds: 0, maxMilliseconds: 0, useVct: false, useTacticalExtension: false), SearchStatus.Terminal);
            cells[112] = 0;
            GomokuBoard forbidden = GomokuBoard.FromPosition(cells, Stone.Black);
            AssertNoMove(new GomokuAI().FindTimedMove(forbidden, useVct: false, useTacticalExtension: false), SearchStatus.NoLegalMove);
            AssertNoMove(new GomokuAI().FindTimedMove(forbidden, maxChecks: 1, useVct: false, useTacticalExtension: false), SearchStatus.Unresolved);
            var won = GomokuAITests.Position("3,7 4,7 5,7 6,7", "", Stone.Black);
            Assert.That(won.TryPlay(112), Is.EqualTo(MoveVerdict.Win));
            AssertNoMove(new GomokuAI().FindTimedMove(won, useVct: false, useTacticalExtension: false), SearchStatus.Terminal);
            var board = new GomokuBoard();
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (stage, depth, budget) => throw new InvalidOperationException("injected stage seven error");
            GomokuAITests.AssertUnchanged(board, () =>
            {
                TimedSearchResult result = ai.FindTimedMove(board, useVct: false, useTacticalExtension: false);
                AssertNoMove(result, SearchStatus.Error);
                StringAssert.Contains("injected stage seven error", result.Error);
            });
            AssertNoMove(new GomokuAI().FindTimedMove(board, targetMilliseconds: 0, maxMilliseconds: 0, useVct: false, useTacticalExtension: false), SearchStatus.Unresolved);
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(null, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, targetMilliseconds: -1, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, targetMilliseconds: 2, maxMilliseconds: 1, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, maxMilliseconds: 2001, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, maxDepth: 0, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, maxDepth: 65, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, maxNodes: 0, useVct: false, useTacticalExtension: false));
            Assert.Throws<ArgumentException>(() => ai.FindTimedMove(board, maxChecks: 0, useVct: false, useTacticalExtension: false));
        }


        // 완료 깊이가 생겨도 뒤의 예외는 이전 착수를 반환하지 않는지 확인
        [Test]
        public void E3ErrorAfterCompletionDiscardsPreparedMove()
        {
            var board = GomokuBoard.FromPosition(GomokuAITests.SeededDensePosition(7), Stone.White);
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                if (stage == "Completed")
                {
                    throw new InvalidOperationException("completed depth error");
                }
            };
            GomokuAITests.AssertUnchanged(board, () => AssertNoMove(ai.FindTimedMove(board, useVct: false, useTacticalExtension: false), SearchStatus.Error));
        }


        // 실제 후보 집합과 상한 및 힌트 외 상대 순서 보존
        [Test]
        public void E4RootHintOnlyReordersExistingCandidates()
        {
            GomokuBoard board = GomokuAITests.Position("1,1 7,7 13,13", "", Stone.White);
            var moves = new int[225];
            GomokuAI.CollectCandidates(board, moves, out int count);
            Assert.That(count, Is.EqualTo(GomokuAI.RootLimit));
            GomokuAI.OrderMoves(board, moves, count, new int[225], new RuleBudget());
            var expected = (int[])moves.Clone();
            int hint = moves[count - 1];
            GomokuAI.ApplyRootHint(moves, count, hint);
            Assert.That(moves[0], Is.EqualTo(hint));

            for (int i = 1; i < count; i++)
            {
                Assert.That(moves[i], Is.EqualTo(expected[i - 1]));
            }

            expected = (int[])moves.Clone();
            GomokuAI.ApplyRootHint(moves, count, -1);
            GomokuAI.ApplyRootHint(moves, count, 224);
            CollectionAssert.AreEqual(expected, moves);
        }


        // 확정 착수 후 스냅샷과 원본 문맥 및 전체 재계산 키 비교
        private static void AssertPrepared(GomokuBoard source, TimedSearchResult result)
        {
            Assert.That(result.SourceVersion, Is.EqualTo(source.Version));
            Assert.That(result.SourceColor, Is.EqualTo(source.SideToMove));
            Assert.That(result.Verdict, Is.EqualTo(MoveVerdict.Legal).Or.EqualTo(MoveVerdict.Win));
            GomokuBoard next = source.Clone();
            Assert.That(next.TryPlay(result.Move), Is.EqualTo(result.Verdict));
            CollectionAssert.AreEqual(next.CopyCells(), result.NextBoard.CopyCells());
            Assert.That(result.NextBoard.Version, Is.EqualTo(source.Version + 1));
            Assert.That(result.NextBoard.SideToMove, Is.EqualTo(next.SideToMove));
            Assert.That(result.NextBoard.Outcome, Is.EqualTo(next.Outcome));
            Assert.That(result.NextBoard.ZobristKey, Is.EqualTo(result.NextBoard.RecomputeZobristKey()));
        }


        // 착수 없는 상태의 센티널 확인
        private static void AssertNoMove(TimedSearchResult result, SearchStatus status)
        {
            Assert.That(result.Status, Is.EqualTo(status));
            Assert.That(result.Move, Is.EqualTo(-1));
            Assert.That(result.CompletedDepth, Is.Zero);
            Assert.That(result.Score, Is.Zero);
            Assert.That(result.NextBoard, Is.Null);
        }
    }
}
