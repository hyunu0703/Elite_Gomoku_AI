using System;
using System.Linq;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 독립 전수 참조 VCF와 실제 예산 및 복원 통합 회귀
    /// </summary>
    public sealed class GomokuVcfTests
    {
        // 모든 좌표는 0-based이며 미기재 칸은 빈 칸인 합성 국면
        internal static GomokuBoard MultiFour(Stone side = Stone.White)
        {
            // 백 3,7의 막힌 사 이후 3,4의 열린 사로 최소 5 ply 필요
            return GomokuAITests.Position("0,7", "1,7 2,7 4,7 3,5 3,6", side);
        }


        // 흑백의 즉시 승리와 열린 사 및 깊이 경계의 독립 참조 재생
        [TestCase(Stone.Black, 1)]
        [TestCase(Stone.White, 1)]
        [TestCase(Stone.Black, 3)]
        [TestCase(Stone.White, 3)]
        public void V1ImmediateAndOpenFour(Stone attacker, int depth)
        {
            string stones = depth == 1 ? "3,7 4,7 5,7 6,7" : "5,7 6,7 7,7";
            GomokuBoard board = GomokuAITests.Position(attacker == Stone.Black ? stones : "",
                attacker == Stone.White ? stones : "", attacker);
            CompareReference(board, attacker, depth, ThreatStatus.ProvenWin);
            CompareReference(board, attacker, 0, ThreatStatus.NotProven);
        }


        // 단축 증명 없이 5 ply 연속 사와 반환 첫 수의 모든 합법 응수 확인
        [Test]
        public void V1MultiFourRequiresFivePly()
        {
            CompareReference(MultiFour(), Stone.White, 3, ThreatStatus.NotProven);
            CompareReference(MultiFour(), Stone.White, 5, ThreatStatus.ProvenWin);
        }


        // 즉시 승리 반격과 금수 공격 및 합법 완성점 부재 확인
        [Test]
        public void V2CounterAndForbiddenShapes()
        {
            // 백 열린 사 공격보다 흑의 3,3~6,3 즉시 승리가 우선
            CompareReference(GomokuAITests.Position("3,3 4,3 5,3 6,3", "5,7 6,7 7,7", Stone.White),
                Stone.White, 3, ThreatStatus.NotProven);
            // 흑 장목 사이의 빈 점은 합법 완성점으로 인정 불가
            CompareReference(GomokuAITests.Position("3,7 4,7 5,7 6,7 8,7", "2,7 9,7", Stone.Black),
                Stone.Black, 1, ThreatStatus.NotProven);
            CompareReference(GomokuAITests.Position("2,7 9,7", "3,7 4,7 5,7 6,7 8,7", Stone.White),
                Stone.White, 1, ThreatStatus.ProvenWin);
            // 열린 삼만 있고 한 수 뒤 합법 승리점이 없는 깊이 1
            CompareReference(GomokuAITests.Position("6,7 8,7 7,6 7,8", "", Stone.Black),
                Stone.Black, 1, ThreatStatus.NotProven);
            // 가로 정확히 5 우선으로 교차 방향 장목도 기존 승리 유지
            CompareReference(GomokuAITests.Position("3,7 4,7 5,7 6,7 7,3 7,4 7,5 7,6 7,8", "", Stone.Black),
                Stone.Black, 1, ThreatStatus.ProvenWin);
        }


        // 사 반격과 유일 금수 차단점을 독립 전수 참조로 확인
        [Test]
        public void V2FourCounterAndForbiddenOnlyBlock()
        {
            // 백 3,7의 사에 흑 5,7 차단 겸 열린 사 반격으로 증명 실패
            CompareReference(GomokuAITests.Position("0,7 5,4 5,5 5,6", "1,7 2,7 4,7 3,5 3,6", Stone.White),
                Stone.White, 5, ThreatStatus.NotProven);
            // 흑 5,7의 유일 차단은 세로 장목이며 다른 합법 응수도 모두 재생
            CompareReference(GomokuAITests.Position("0,7 5,1 5,3 5,4 5,5 5,6 5,8", "1,7 2,7 4,7", Stone.White),
                Stone.White, 3, ThreatStatus.ProvenWin);
        }


        // 실제 차례에서 상대의 모든 VCF가 재증명되지 않은 방어수와 공개 출처 확인
        [Test]
        public void V3ActualDefenseAndTimedSource()
        {
            // 흑 1,7~4,7의 유일 즉시 완성점 5,7을 백이 막는 합성 국면
            var board = GomokuAITests.Position("1,7 2,7 3,7 4,7", "0,7", Stone.White);
            long nodes = 0;
            int move = -1;
            GomokuAITests.AssertUnchanged(board, () => move = ThreatSearch.FindDefense(board, Stone.Black,
                new RuleBudget(), default, ref nodes, long.MaxValue));
            Assert.That(move, Is.EqualTo(7 * 15 + 5));
            var after = board.Clone();
            Assert.That(after.TryPlay(move), Is.EqualTo(MoveVerdict.Legal));
            CompareReference(after, Stone.Black, 5, ThreatStatus.NotProven);
            var result = new GomokuAI().FindTimedMove(board, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.VcfDefense));
            Assert.That(result.Move, Is.EqualTo(move));
            Assert.That(result.NextBoard.SideToMove, Is.EqualTo(Stone.Black));
        }


        // 가상 상대 위협 확인과 실제 착수 후 전체 VCF 재검사의 구분
        [Test]
        public void V3DefenseRejectsOtherWinningLinesAndAbort()
        {
            // 백에게 독립적인 두 열린 사 준비가 있어 첫 경로만 막는 흑 수는 방어 불가
            var board = GomokuAITests.Position("", "5,4 6,4 7,4 5,10 6,10 7,10", Stone.Black);
            long nodes = 0;
            var budget = new RuleBudget();
            Assert.That(ThreatSearch.FindWin(GomokuBoard.FromPosition(board.CopyCells(), Stone.White), Stone.White,
                3, budget, default, ref nodes).Status, Is.EqualTo(ThreatStatus.ProvenWin));
            // 첫 경로의 시작점을 막아도 다른 경로가 존재하는 독립 참조 확인
            var after = board.Clone();
            Assert.That(after.TryPlay(4 * 15 + 4), Is.EqualTo(MoveVerdict.Legal));
            CompareReference(after, Stone.White, 3, ThreatStatus.ProvenWin);
            // 서로 다른 두 경로를 각각 막는 수가 전체 방어로 선택되지 않는 전수 검사
            long defenseNodes = 0;
            Assert.That(ThreatSearch.FindDefense(board, Stone.White, new RuleBudget(), default,
                ref defenseNodes, long.MaxValue), Is.EqualTo(-1));
            // 방어 후보 검증 시작에서 중단하면 첫 합법수를 방어로 반환 금지
            GomokuAITests.AssertUnchanged(board, () =>
            {
                long count = 0;
                Assert.Throws<RuleInterruptedException>(() => ThreatSearch.FindDefense(board, Stone.White,
                    new RuleBudget(), default, ref count, long.MaxValue, (stage, work) =>
                    {
                        if (stage == "DefenseCandidate")
                        {
                            throw new RuleInterruptedException();
                        }
                    }));
            });
        }


        // OR와 AND의 노드 및 작업 한도와 취소 및 예외에서 보드 복원
        [TestCase("Attack")]
        [TestCase("Defend")]
        public void V4AbortAndExceptionRestoreAllState(string point)
        {
            var board = GomokuAITests.Position("", "5,7 6,7 7,7", Stone.White);

            foreach (string kind in new[] { "Node", "Work", "Cancel", "Exception" })
            {
                var source = new CancellationTokenSource();
                GomokuAITests.AssertUnchanged(board, () =>
                {
                    long nodes = 0;
                    var budget = new RuleBudget();
                    Action<string, GomokuBoard> inject = (stage, work) =>
                    {
                        if (stage != point)
                        {
                            return;
                        }

                        if (kind == "Cancel")
                        {
                            source.Cancel();
                        }
                        else if (kind == "Work")
                        {
                            throw new RuleInterruptedException();
                        }
                        else if (kind == "Exception")
                        {
                            throw new InvalidOperationException("VCF injected fault");
                        }
                    };

                    if (kind == "Exception")
                    {
                        Assert.Throws<InvalidOperationException>(() => ThreatSearch.FindWin(board, Stone.White, 3,
                            budget, source.Token, ref nodes, checkpoint: inject));
                    }
                    else
                    {
                        var result = ThreatSearch.FindWin(board, Stone.White, 3, budget, source.Token,
                            ref nodes, kind == "Node" ? (point == "Attack" ? 1 : 2) : long.MaxValue, inject);
                        Assert.That(result.Status, Is.EqualTo(ThreatStatus.Aborted));
                        Assert.That(result.Move, Is.EqualTo(-1));
                    }
                });
                source.Dispose();
            }
        }


        // OR와 AND의 실제 RuleBudget 작업 한도 경계 확인
        [TestCase("Attack")]
        [TestCase("Defend")]
        public void V4ActualWorkBudgetBoundary(string point)
        {
            var board = GomokuAITests.Position("", "5,7 6,7 7,7", Stone.White);
            long checks = 0;
            long nodes = 0;
            var probe = new RuleBudget();
            ThreatSearch.FindWin(board, Stone.White, 3, probe, default, ref nodes, checkpoint: (stage, work) =>
            {
                if (stage == point && checks == 0)
                {
                    checks = probe.Checks;
                    throw new RuleInterruptedException();
                }
            });
            Assert.That(checks, Is.GreaterThan(0));
            GomokuAITests.AssertUnchanged(board, () =>
            {
                long count = 0;
                var result = ThreatSearch.FindWin(board, Stone.White, 3,
                    new RuleBudget(maxChecks: checks), default, ref count);
                Assert.That(result.Status, Is.EqualTo(ThreatStatus.Aborted));
            });
        }


        // 공격 증명 부재와 방어 불가 및 방어 검사 중단에서 일반 결과 유지
        [Test]
        public void V5NoProofNoDefenseAndPreparedAbort()
        {
            var noProof = GomokuAITests.Position("7,7", "", Stone.White);
            var result = new GomokuAI().FindTimedMove(noProof, maxDepth: 1, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.Iterative));
            // 두 열린 사 준비를 동시에 막을 수 없는 흑 차례에서 패배를 선언하지 않는 확인
            var lost = GomokuAITests.Position("", "5,4 6,4 7,4 5,10 6,10 7,10", Stone.Black);
            var ai = new GomokuAI();
            result = ai.FindTimedMove(lost, maxDepth: 1, useVct: false, useTacticalExtension: false);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(result.Source, Is.Not.EqualTo(TimedMoveSource.VcfDefense));
            // 자기 증명 완료 후 결과 준비 중단은 기본수 조합만 보존
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                if (stage == "VcfPrepared")
                {
                    throw new RuleInterruptedException();
                }
            };
            result = ai.FindTimedMove(GomokuAITests.Position("0,0", "3,7 4,7 5,7 6,7", Stone.White), maxDepth: 1, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.Iterative));
            // 전체 작업 한도 소진 시 남은 구간과 무관하게 기본수 보존
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                if (stage == "VcfStart")
                {
                    throw new InvalidOperationException("VCF boundary fault");
                }
            };
            result = ai.FindTimedMove(noProof, useVct: false, useTacticalExtension: false);
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Error));
            Assert.That(result.NextBoard, Is.Null);
            Assert.That(result.Error, Does.Contain("VCF boundary fault"));
        }


        // 실제 시간 예산의 자기 증명과 노드 한도 및 취소 우선 계약
        [Test]
        public void V5TimedIntegrationAndDeadlineRemoval()
        {
            var board = GomokuAITests.Position("0,0", "3,7 4,7 5,7 6,7", Stone.White);
            var ai = new GomokuAI();
            var result = ai.FindTimedMove(board, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.VcfWin));
            Assert.That(result.CompletedDepth, Is.Zero);
            Assert.That(result.Score, Is.Zero);
            var replay = board.Clone();
            Assert.That(replay.TryPlay(result.Move), Is.EqualTo(result.Verdict));
            CollectionAssert.AreEqual(replay.CopyCells(), result.NextBoard.CopyCells());
            Assert.That(result.NextBoard.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
            // 노드 한도 소진은 기본수를 보존하고 필승 출처로 승격 금지
            result = ai.FindTimedMove(GomokuAITests.Position("0,0", "5,7 6,7 7,7", Stone.White), maxNodes: 1, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.Fallback));
            Assert.That(result.Nodes, Is.EqualTo(1));
            using (var source = new CancellationTokenSource())
            {
                ai.TimedCheckpoint = (stage, depth, budget) =>
                {
                    if (stage == "VcfPrepared")
                    {
                        source.Cancel();
                    }
                };
                result = ai.FindTimedMove(board, source.Token, useVct: false, useTacticalExtension: false);
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Cancelled));
                Assert.That(result.NextBoard, Is.Null);
                Assert.That(result.Source, Is.EqualTo(TimedMoveSource.None));
            }

            // 같은 시계의 하위 마감을 결정적으로 종료시킨 뒤 일반 탐색 재개
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                if (stage == "VcfStart")
                {
                    budget.SetSectionDeadline(0);
                }
            };
            result = ai.FindTimedMove(board, maxDepth: 1, useVct: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.Iterative));
            Assert.That(result.CompletedDepth, Is.EqualTo(1));
            Assert.That(ai.VcfStopReason, Does.StartWith("Aborted"));
        }


        // 전체 작업 한도와 VCF 준비 완료 직후 취소 및 방어 시작 취소의 공개 결과
        [Test]
        public void V5SharedCheckLimitAndDefenseCancellation()
        {
            var board = GomokuAITests.Position("0,0", "3,7 4,7 5,7 6,7", Stone.White);
            long checks = 0;
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (stage, depth, budget) =>
            {
                if (stage == "VcfPrepared")
                {
                    checks = budget.Checks;
                }
            };
            Assert.That(ai.FindTimedMove(board, useVct: false, useTacticalExtension: false).Source, Is.EqualTo(TimedMoveSource.VcfWin));
            Assert.That(checks, Is.GreaterThan(0));
            var limited = new GomokuAI().FindTimedMove(board, maxChecks: checks, useVct: false, useTacticalExtension: false);
            Assert.That(limited.Source, Is.EqualTo(TimedMoveSource.Fallback));
            Assert.That(limited.NextBoard, Is.Not.Null);
            using (var source = new CancellationTokenSource())
            {
                ai.TimedCheckpoint = (stage, depth, budget) =>
                {
                    if (stage == "VcfDefense")
                    {
                        source.Cancel();
                    }
                };
                var defense = GomokuAITests.Position("1,7 2,7 3,7 4,7", "0,7", Stone.White);
                var result = ai.FindTimedMove(defense, source.Token, useVct: false, useTacticalExtension: false);
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Cancelled));
                Assert.That(result.Move, Is.EqualTo(-1));
                Assert.That(result.NextBoard, Is.Null);
                Assert.That(result.Source, Is.EqualTo(TimedMoveSource.None));
            }
        }


        // 동일 Editor 런타임에서 준비 1회 후 OFF/ON 교대 5회 측정
        [Test]
        public void StageEightVcfMeasurements()
        {
            var middle = new GomokuBoard();

            foreach (int move in new[] { 112, 113, 97, 127, 98, 126, 81, 141, 95, 129, 65 })
            {
                Assert.That(middle.TryPlay(move), Is.EqualTo(MoveVerdict.Legal));
            }

            var defense = GomokuAITests.Position("1,7 2,7 3,7 4,7", "0,7", Stone.White);
            var positions = new[] { middle, MultiFour(), defense };
            var names = new[] { "middle", "multi5", "defense" };

            for (int fixture = 0; fixture < positions.Length; fixture++)
            {
                for (int sample = 0; sample <= 5; sample++)
                {
                    foreach (bool useVcf in new[] { false, true })
                    {
                        var ai = new GomokuAI();
                        long before = GC.GetAllocatedBytesForCurrentThread();
#if UNITY_EDITOR
                        // Mono의 바이트 API 대신 현재 스레드 GC.Alloc 발생 횟수 수집
                        using var allocationRecorder = Unity.Profiling.ProfilerRecorder.StartNew(
                            Unity.Profiling.ProfilerCategory.Internal, "GC.Alloc", 1,
                            Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame |
                            Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
#endif
                        var watch = System.Diagnostics.Stopwatch.StartNew();
                        var result = ai.FindTimedMove(positions[fixture], useVcf: useVcf, useVct: false, useTacticalExtension: false);
                        double ms = watch.Elapsed.TotalMilliseconds;
                        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
                        long allocationCount = -1;
#if UNITY_EDITOR
                        allocationRecorder.Stop();
                        Assert.That(allocationRecorder.Valid, Is.True);
                        allocationCount = allocationRecorder.Count == 0 ? 0 : allocationRecorder.GetSample(0).Count;
                        Assert.That(allocationCount, Is.GreaterThan(0), "GC.Alloc recorder did not collect engine allocations");
                        // GC.Alloc의 Value는 시간 단위일 수 있으므로 바이트로 오기하지 않는 센티널
                        allocated = -1;
#endif
                        Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                        TestContext.WriteLine("VCFBENCH fixture=" + names[fixture] + " sample=" + sample + " on=" + useVcf +
                            " ms=" + ms.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) +
                            " vcfMs=" + ai.VcfMilliseconds + " vcfNodes=" + ai.VcfNodes + " nodes=" + result.Nodes +
                            " status=" + result.Status + " source=" + result.Source + " depth=" + result.CompletedDepth +
                            " stop=" + ai.TimedStopReason + " vcfStop=" + ai.VcfStopReason + " allocBytes=" + allocated + " allocCount=" + allocationCount +
                            " side=" + positions[fixture].SideToMove + " cells=" + string.Concat(positions[fixture].CopyCells().Select(cell => cell.ToString())));
                    }
                }
            }
        }


        // 최적화 보드와 독립 참조 탐색의 결과 및 반환 첫 수 전수 재생 비교
        private static void CompareReference(GomokuBoard board, Stone attacker, int depth, ThreatStatus expected)
        {
            long nodes = 0;
            ThreatResult result = default;
            GomokuAITests.AssertUnchanged(board, () => result = ThreatSearch.FindWin(board, attacker, depth,
                new RuleBudget(), default, ref nodes));
            Assert.That(result.Status, Is.EqualTo(expected));
            byte[] cells = board.CopyCells();
            bool reference = ReferenceVcf(cells, board.SideToMove, attacker, depth);
            Assert.That(reference, Is.EqualTo(expected == ThreatStatus.ProvenWin));

            if (result.Status == ThreatStatus.ProvenWin)
            {
                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, result.Move, attacker);
                Assert.That(verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win, Is.True);
                cells[result.Move] = (byte)attacker;
                Assert.That(verdict == MoveVerdict.Win || ReferenceVcf(cells, Other(attacker), attacker, depth - 1), Is.True,
                    "Returned first move failed exhaustive independent replay");
            }
        }


        // キャッシュも実装側 VCFも使わない配列と独立規則の全合法手参照
        private static bool ReferenceVcf(byte[] cells, Stone side, Stone attacker, int depth)
        {
            // 실제 승리는 착수 직후 처리하고 진행 국면 깊이 0은 증명 실패
            if (depth == 0 || Array.IndexOf(cells, (byte)0) < 0)
            {
                return false;
            }

            bool attack = side == attacker;
            bool hasLegal = false;
            // 即時勝利を全空点の独立判定で先に確認
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0 && ReferenceRenjuRules.Classify(cells, i, side) == MoveVerdict.Win)
                {
                    return attack;
                }
            }

            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] != 0)
                {
                    continue;
                }

                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, i, side);

                if (verdict != MoveVerdict.Legal)
                {
                    continue;
                }

                hasLegal = true;
                cells[i] = (byte)side;
                bool child;
                try
                {
                    // 다음 흑 합법수 소진 시 기존 백 승리 계약의 독립 판정
                    if (Array.IndexOf(cells, (byte)0) < 0)
                    {
                        child = false;
                    }
                    else if (Other(side) == Stone.Black && !HasReferenceLegal(cells))
                    {
                        child = attacker == Stone.White;
                    }
                    else if (attack && !HasReferenceWin(cells, attacker))
                    {
                        continue;
                    }
                    else
                    {
                        child = ReferenceVcf(cells, Other(side), attacker, depth - 1);
                    }
                }
                finally
                {
                    cells[i] = 0;
                }

                if (child == attack)
                {
                    return attack;
                }
            }

            return !attack && hasLegal;
        }


        // 차례를 제외한 공격자 합법 완성점의 독립 전수 검사
        private static bool HasReferenceWin(byte[] cells, Stone attacker)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0 && ReferenceRenjuRules.Classify(cells, i, attacker) == MoveVerdict.Win)
                {
                    return true;
                }
            }

            return false;
        }


        // 기존 합법수 소진 종료 계약의 독립 판정
        private static bool HasReferenceLegal(byte[] cells)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0)
                {
                    MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, i, Stone.Black);

                    if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                    {
                        return true;
                    }
                }
            }

            return false;
        }


        // 참조 탐색의 교대 차례 반환
        private static Stone Other(Stone side)
        {
            return side == Stone.Black ? Stone.White : Stone.Black;
        }
    }
}
