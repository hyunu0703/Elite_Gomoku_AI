using System;
using System.Diagnostics;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 직접 방향 열거 참조와 공유 예산 및 전술 휴리스틱 회귀
    /// </summary>
    public sealed class GomokuVctAndExtensionTests
    {
        // 참조기의 방향과 독립 재생 작업량
        private static readonly int[] Dx = { 1, 0, 1, 1 };
        private static readonly int[] Dy = { 0, 1, 1, -1 };
        private static long referenceReplies;

        // 준비된 수비 이후 각 반환 경계의 중단과 취소 및 예외 회귀
        [TestCase("ShortDefensePrepared", "budget")]
        [TestCase("ShortDefensePrepared", "cancel")]
        [TestCase("ShortDefensePrepared", "exception")]
        [TestCase("Searched", "budget")]
        [TestCase("Searched", "cancel")]
        [TestCase("Searched", "exception")]
        public void StageElevenPreparedDefenseBoundaries(string boundary, string failure)
        {
            // 기존 합성 열린 삼과 결정적 전술 구간 종료로 준비된 방어 반환 경계 검사
            var board = GomokuAITests.Position("5,7 6,7 7,7", "10,10 11,10", Stone.White);
            using var cancel = new CancellationTokenSource();
            var ai = new GomokuAI();
            bool reached = false;
            ai.TimedCheckpoint = (phase, depth, budget) =>
            {
                if (phase == "VcfStart" || phase == "VctStart")
                {
                    budget.SetSectionDeadline(0);
                }

                if (phase != boundary)
                {
                    return;
                }

                reached = true;

                if (failure == "cancel")
                {
                    cancel.Cancel();
                }
                else if (failure == "exception")
                {
                    throw new InvalidOperationException("Stage eleven prepared defense boundary");
                }
                else
                {
                    budget.SetSectionDeadline(0);
                }
            };

            // 입력과 증분 캐시 복원 및 독립 전수 응수의 짧은 패배 부재 확인
            TimedSearchResult result = default;
            GomokuAITests.AssertUnchanged(board, () => result = ai.FindTimedMove(board, cancel.Token));
            Assert.That(reached, Is.True, boundary);

            if (failure == "budget")
            {
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                Assert.That(result.Source, Is.EqualTo(TimedMoveSource.TacticalDefense));
                Assert.That(result.Move, Is.EqualTo(109).Or.EqualTo(113));
                Assert.That(result.NextBoard.LastMove, Is.EqualTo(result.Move));
                Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), result.Move, Stone.White), Is.EqualTo(MoveVerdict.Legal));
                Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False);
                PositionEvaluatorTests.AssertCaches(result.NextBoard);
            }
            else
            {
                Assert.That(result.Status, Is.EqualTo(failure == "cancel" ? SearchStatus.Cancelled : SearchStatus.Error));
                Assert.That(result.Move, Is.EqualTo(-1));
                Assert.That(result.NextBoard, Is.Null);
            }

            TestContext.WriteLine($"STAGE11 boundary={boundary} failure={failure} reached={reached} status={result.Status} move={result.Move} source={result.Source}");
        }


        // 실제 대국 기본 옵션의 기준선 1회 준비와 동일 입력 10회 측정
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        [TestCase(3)]
        public void StageElevenBaselineTiming(int fixture)
        {
            // quiet 흑백과 busy 및 real 백의 고정 입력과 horizon 제한의 분리
            var positions = new[]
            {
                GomokuAITests.Position("7,7 6,6 9,8 4,9", "8,7 8,6 5,8 10,9", Stone.White),
                GomokuAITests.Position("7,7 6,6 9,8 4,9", "8,7 8,6 5,8 10,9", Stone.Black),
                GomokuAITests.Position("5,7 6,7 7,7 2,2 3,3 11,3 12,4", "9,9 10,10 5,3 3,5 10,2 2,10", Stone.White),
                GomokuAITests.Position("5,7 6,7 7,7", "10,10 11,10", Stone.White)
            };
            var board = positions[fixture];
            TestContext.WriteLine($"STAGE11_INPUT fixture={fixture} side={board.SideToMove} cells={string.Join(",", board.CopyCells())} target=1800 max=2000 depth=16 VCF=on VCT=on extension=on PVS=off KH=off TT=off");

            for (int run = -1; run < 10; run++)
            {
                // 스냅샷 준비와 독립 정답 확인을 검색 타이머에서 제외
                var snapshot = board.Clone();
                var ai = new GomokuAI();
                var watch = Stopwatch.StartNew();
                var result = ai.FindTimedMove(snapshot);
                watch.Stop();
                Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), result.Move, board.SideToMove), Is.EqualTo(MoveVerdict.Legal).Or.EqualTo(MoveVerdict.Win));
                CollectionAssert.AreEqual(board.CopyCells(), snapshot.CopyCells());

                if (fixture >= 2)
                {
                    Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False);
                }

                TestContext.WriteLine($"STAGE11_SAMPLE fixture={fixture} run={run} ms={watch.Elapsed.TotalMilliseconds:F6} nodes={result.Nodes} nps={result.Nodes / watch.Elapsed.TotalSeconds:F3} depth={result.CompletedDepth} move={result.Move} source={result.Source} stop={ai.TimedStopReason} short={ai.ShortThreatStopReason}");
            }
        }

        // 백 착수 직전 합성 열린 삼의 실제 선택과 독립 강제승 재생
        [TestCase("real")]
        [TestCase("busy")]
        [TestCase("horizon")]
        [TestCase("fake")]
        [TestCase("counter")]
        [TestCase("counterFour")]
        [TestCase("opening")]
        public void WhiteTurnThreeRegression(string fixture)
        {
            // 실전 기보가 없는 합성 국면과 기본 1800/2000ms 예산
            var board = fixture == "opening"
                ? GomokuAITests.Position("7,7", "", Stone.White)
                : GomokuAITests.Position((fixture == "busy" || fixture == "horizon") ? "5,7 6,7 7,7 2,2 3,3 11,3 12,4" : "5,7 6,7 7,7", fixture == "fake" ? "3,7 9,7"
                    : fixture == "counter" ? "0,10 1,10 2,10 3,10" : fixture == "counterFour" ? "5,10 6,10 7,10" : (fixture == "busy" || fixture == "horizon") ? "9,9 10,10 5,3 3,5 10,2 2,10" : "10,10 11,10", Stone.White);
            var candidates = new int[225];
            Assert.That(GomokuAI.CollectCandidates(board, candidates, out int count), Is.Not.EqualTo(MoveVerdict.Unknown));
            var ai = new GomokuAI();
            var watch = Stopwatch.StartNew();
            TimedSearchResult result = default;
            GomokuAITests.AssertUnchanged(board, () => result = ai.FindTimedMove(board, maxDepth: fixture == "horizon" ? 1 : 16));
            watch.Stop();
            TestContext.WriteLine($"WHITE fixture={fixture} cells={string.Join(",", board.CopyCells())} ms={watch.Elapsed.TotalMilliseconds:F3} move={result.Move} source={result.Source} depth={result.CompletedDepth} status={result.Status} stop={ai.TimedStopReason} vcf={ai.VcfStopReason} vct={ai.VctStopReason} short={ai.ShortThreatStopReason}/{ai.ShortThreatNodes} ext={ai.Extension.StopReason}/{ai.Extension.Children}/{ai.Extension.Milliseconds:F3} candidates={string.Join(",", new ArraySegment<int>(candidates, 0, count))}");
            Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(ReferenceRenjuRules.Classify(board.CopyCells(), result.Move, Stone.White), Is.EqualTo(MoveVerdict.Legal).Or.EqualTo(MoveVerdict.Win));

            if (fixture == "real" || (fixture == "busy" || fixture == "horizon"))
            {
                Assert.That(RealThree(board.CopyCells(), 112, Stone.Black), Is.True);
                Assert.That(Array.IndexOf(candidates, 109, 0, count), Is.GreaterThanOrEqualTo(0));
                Assert.That(Array.IndexOf(candidates, 113, 0, count), Is.GreaterThanOrEqualTo(0));
                Assert.That(Reference(board.CopyCells(), Stone.White, Stone.White, 3), Is.False, "No faster white threat win");
                var defense = board.Clone();
                Assert.That(defense.TryPlay(109), Is.EqualTo(MoveVerdict.Legal));
                Assert.That(Reference(defense.CopyCells(), Stone.Black, Stone.Black, 3), Is.False, "Legal defense exists");
                Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False,
                    "White must not allow the independently confirmed black open-four win");
            }
            else if (fixture == "fake")
            {
                Assert.That(RealThree(board.CopyCells(), 112, Stone.Black), Is.False);
                Assert.That(result.Source, Is.Not.EqualTo(TimedMoveSource.TacticalDefense));
                Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False);
            }
            else if (fixture == "counter")
            {
                Assert.That(result.Verdict, Is.EqualTo(MoveVerdict.Win), "Immediate counterattack before direct defense");
            }
            else if (fixture == "counterFour")
            {
                Assert.That(result.Source, Is.EqualTo(TimedMoveSource.VcfWin));
                Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.White, 2), Is.True,
                    "White open four wins before black can complete the slower threat");
                Assert.That(result.Move, Is.Not.EqualTo(109).And.Not.EqualTo(113));
            }
            else
            {
                Assert.That(RenjuRules.ClassifyMove(board, 110, Stone.White), Is.EqualTo(MoveVerdict.Legal),
                    "One empty cell between stones is legal for white first move");
                var fallbackAi = new GomokuAI();
                fallbackAi.TimedCheckpoint = (phase, depth, budget) => { if (phase == "Fallback") budget.SetSectionDeadline(0); };
                var fallback = fallbackAi.FindTimedMove(board);
                Assert.That(fallback.Source, Is.EqualTo(TimedMoveSource.Fallback));
                Assert.That(fallback.Move, Is.Zero);
                Assert.That(fallback.CompletedDepth, Is.Zero);
                TestContext.WriteLine($"OPENING interrupted move={fallback.Move} source={fallback.Source} depth={fallback.CompletedDepth} stop={fallbackAi.TimedStopReason}");
            }
        }


        // 새 확인 경로의 취소와 미완료 및 준비 후 전체 한도 회귀
        [TestCase("cancel")]
        [TestCase("exception")]
        [TestCase("unprepared")]
        [TestCase("limit")]
        public void ShortThreatInterruptionPreservesSource(string point)
        {
            // 합성 열린 삼과 실제 방어 준비, VCF/VCT 구간은 결정적으로 종료
            var board = GomokuAITests.Position("5,7 6,7 7,7", "10,10 11,10", Stone.White);
            using var cancel = new CancellationTokenSource();
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (phase, depth, budget) =>
            {
                if (phase == "VcfStart" || phase == "VctStart")
                {
                    budget.SetSectionDeadline(0);
                }

                if (phase == "ShortThreat" && point == "cancel")
                {
                    cancel.Cancel();
                }

                if (phase == "ShortThreat" && point == "exception")
                {
                    throw new InvalidOperationException("Injected short proof failure");
                }

                if (phase == "ShortDefenseStart" && point == "unprepared")
                {
                    budget.SetSectionDeadline(0);
                }

                if (phase == "ShortDefensePrepared" && point == "limit")
                {
                    budget.SetSectionDeadline(0);
                }
            };
            GomokuAITests.AssertUnchanged(board, () =>
            {
                var result = ai.FindTimedMove(board, cancel.Token);
                Assert.That(result.Status, Is.EqualTo(point == "cancel" ? SearchStatus.Cancelled
                    : point == "exception" ? SearchStatus.Error : point == "unprepared" ? SearchStatus.Unresolved : SearchStatus.Completed));

                if (point == "limit")
                {
                    Assert.That(result.Source, Is.EqualTo(TimedMoveSource.TacticalDefense));
                    Assert.That(result.CompletedDepth, Is.Zero);
                    Assert.That(Reference(result.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False);
                }
                else
                {
                    Assert.That(result.Move, Is.EqualTo(-1));
                    Assert.That(result.NextBoard, Is.Null);
                }
            });
        }


        // 백의 교차 열린 삼은 합법이며 흑의 같은 교차 삼은 금수
        [TestCase(Stone.White)]
        [TestCase(Stone.Black)]
        public void C1CrossThreeRequiresRealLegalThreat(Stone attacker)
        {
            // 0-based 공격자 (5,7),(6,7),(7,5),(7,6), 상대 (0,0), 공격자 차례
            // 백은 (7,7)의 두 삼 이후 모든 응수에 열린 사 가능, 흑은 삼삼 금수
            var board = GomokuAITests.Position(attacker == Stone.Black ? "5,7 6,7 7,5 7,6" : "0,0",
                attacker == Stone.White ? "5,7 6,7 7,5 7,6" : "0,0", attacker);
            long nodes = 0;
            var vcf = ThreatSearch.FindWin(board, attacker, 5, new RuleBudget(), default, ref nodes);
            Assert.That(vcf.Status, Is.EqualTo(ThreatStatus.NotProven));
            Compare(board, attacker, 0);
            Compare(board, attacker, 1);
            // 깊이 5의 전수 참조 재생은 백 교차 삼에서 수행
            if (attacker == Stone.White)
            {
                // 무승리 배경과 빈 사각형으로 전수 재생 크기 고정
                var dense = DenseThree();
                nodes = 0;
                Assert.That(ThreatSearch.FindWin(dense, attacker, 24, new RuleBudget(), default, ref nodes).Status,
                    Is.EqualTo(ThreatStatus.NotProven));
                Compare(dense, attacker, 5, ThreatStatus.ProvenWin);
            }
            else
            {
                var dense = DenseBlackThree();
                nodes = 0;
                Assert.That(ThreatSearch.FindWin(dense, attacker, 24, new RuleBudget(), default, ref nodes).Status,
                    Is.EqualTo(ThreatStatus.NotProven));
                Compare(dense, attacker, 1, ThreatStatus.NotProven);
                Compare(dense, attacker, 9, ThreatStatus.ProvenWin);
            }
        }


        // 끊어진 삼과 교차 삼의 복합 위협을 첫 수 이후 모든 합법 응수에서 증명
        [Test]
        public void C1BrokenThreeProofReplaysEveryDefense()
        {
            // DenseThree 배경과 빈 사각형, 백 (1,3),(4,3),(2,1),(2,2), 백 차례/공격자
            // (2,3) 이후 가로의 빈 (3,3) 합법 연장이 필요한 끊어진 삼, 5 ply 증명 기대
            byte[] cells = DenseThree().CopyCells();
            foreach (int i in new[] { 46, 47, 18, 33 })
            {
                cells[i] = 0;
            }

            foreach (int i in new[] { 46, 49, 17, 32 })
            {
                cells[i] = 2;
            }

            var board = GomokuBoard.FromPosition(cells, Stone.White);
            long nodes = 0;
            Assert.That(ThreatSearch.FindWin(board, Stone.White, 24, new RuleBudget(), default, ref nodes).Status,
                Is.EqualTo(ThreatStatus.NotProven));
            Compare(board, Stone.White, 3, ThreatStatus.NotProven);
            Compare(board, Stone.White, 5, ThreatStatus.ProvenWin);
        }


        // 즉시 승리와 장목 및 반격 회귀를 독립 참조와 비교
        [TestCase("3,7 4,7 5,7 6,7", "0,0", Stone.Black, 1)]
        [TestCase("0,0", "3,7 4,7 5,7 6,7", Stone.White, 1)]
        [TestCase("2,7 9,7", "3,7 4,7 5,7 6,7 8,7", Stone.White, 1)]
        [TestCase("3,7 4,7 5,7 6,7 8,7", "2,7 9,7", Stone.Black, 1)]
        [TestCase("6,7 8,7 7,6 7,8", "4,7 10,7", Stone.Black, 1)]
        [TestCase("0,7 5,4 5,5 5,6", "1,7 2,7 4,7 3,5 3,6", Stone.White, 3)]
        public void C2IndependentRuleAndCounterattackReplay(string black, string white, Stone side, int depth)
        {
            // 각 TestCase의 0-based 입력, 차례=공격자, 상한 내 참조 일치가 기대 결과
            Compare(GomokuAITests.Position(black, white, side), side, depth);
        }


        // 끊어진 열린 삼과 흑 가짜 삼을 방향별 독립 열거로 확인
        [Test]
        public void C2BrokenThreeAndFakeThreeUseRealExtensions()
        {
            // 백 (5,7),(8,7)에 (6,7) 추가: (7,7)의 합법 연장과 양끝 (4,7),(9,7)
            var broken = GomokuAITests.Position("0,0", "5,7 8,7", Stone.White);
            byte[] cells = broken.CopyCells();
            cells[111] = (byte)Stone.White;
            Assert.That(RealThree(cells, 111, Stone.White), Is.True);
            Assert.That(PositionEvaluator.ScoreMove(broken, 111, Stone.White).OpenThreeCount, Is.GreaterThan(0));
            Compare(broken, Stone.White, 3, ThreatStatus.NotProven);
            // 흑 (6,7),(8,7), 백 (4,7),(10,7): 연장이 열린 사로 발전 불가
            var fake = GomokuAITests.Position("6,7 8,7", "4,7 10,7", Stone.Black);
            cells = fake.CopyCells();
            cells[112] = (byte)Stone.Black;
            Assert.That(RealThree(cells, 112, Stone.Black), Is.False);
            Assert.That(PositionEvaluator.ScoreMove(fake, 112, Stone.Black).OpenThreeCount, Is.Zero);
        }


        // 원래 방어 착수 뒤 두 증명기의 완료 결과가 모두 필요한 회귀
        [Test]
        public void C3DefenseRechecksVcfAndVct()
        {
            // 흑 (1,7)~(4,7), 백 (0,7), 백 차례, 유일 직접 차단 (5,7)
            var board = GomokuAITests.Position("1,7 2,7 3,7 4,7", "0,7", Stone.White);
            var ai = new GomokuAI();
            var result = ai.FindTimedMove(board, useVcf: false, useTacticalExtension: false);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.VctDefense));
            Assert.That(result.Move, Is.EqualTo(7 * 15 + 5));
            long nodes = 0;
            Assert.That(ThreatSearch.FindWin(result.NextBoard, Stone.Black, 24, new RuleBudget(), default, ref nodes).Status,
                Is.EqualTo(ThreatStatus.NotProven));
            Assert.That(ThreatSearch.FindVctWin(result.NextBoard, Stone.Black, 12, new RuleBudget(), default, ref nodes).Status,
                Is.EqualTo(ThreatStatus.NotProven));
            GomokuAITests.AssertUnchanged(board, () =>
            {
                long used = 0;
                Assert.Throws<RuleInterruptedException>(() => ThreatSearch.FindDefense(board, Stone.Black,
                    new RuleBudget(maxChecks: 100), default, ref used, long.MaxValue, vct: true));
            });
        }


        // 첫 차단 이후의 다른 경로와 5 ply VCF를 VCT 방어로 오인하지 않는 검사
        [Test]
        public void C3OtherLineAndDeeperVcfRejectIncompleteDefense()
        {
            // 백의 두 열린 사 준비: 흑 (4,4)로 한 경로만 막아도 다른 VCF 존재
            var multiple = GomokuAITests.Position("", "5,4 6,4 7,4 5,10 6,10 7,10", Stone.Black);
            var after = multiple.Clone();
            Assert.That(after.TryPlay(4 * 15 + 4), Is.EqualTo(MoveVerdict.Legal));
            Compare(after, Stone.White, 3, ThreatStatus.ProvenWin);
            long nodes = 0;
            GomokuAITests.AssertUnchanged(multiple, () => Assert.That(ThreatSearch.FindDefense(multiple, Stone.White,
                new RuleBudget(30000), default, ref nodes, long.MaxValue, vct: true), Is.EqualTo(-1)));

            // 흑 (0,7), 백 (1,7),(2,7),(4,7),(3,5),(3,6), 흑 차례
            // 첫 후보 (0,0) 뒤에는 3 ply 밖의 5 ply VCF가 남는 독립 재생
            var deep = GomokuVcfTests.MultiFour(Stone.Black);
            after = deep.Clone();
            Assert.That(after.TryPlay(0), Is.EqualTo(MoveVerdict.Legal));
            Compare(after, Stone.White, 3, ThreatStatus.NotProven);
            Assert.That(Reference(after.CopyCells(), Stone.White, Stone.White, 5, true), Is.True,
                "The first candidate leaves the independently replayed five-ply VCF");
            nodes = 0;
            Assert.That(ThreatSearch.FindWin(after, Stone.White, 24, new RuleBudget(30000), default, ref nodes).Status,
                Is.EqualTo(ThreatStatus.ProvenWin));
            int candidates = 0;
            nodes = 0;
            GomokuAITests.AssertUnchanged(deep, () => Assert.Throws<RuleInterruptedException>(() =>
                ThreatSearch.FindDefense(deep, Stone.White, new RuleBudget(30000), default, ref nodes, long.MaxValue,
                    (phase, current) =>
                    {
                        if (phase == "DefenseCandidate" && ++candidates == 2)
                        {
                            throw new RuleInterruptedException();
                        }
                    }, vct: true)));
            Assert.That(candidates, Is.EqualTo(2), "The first unblocked deep VCF must not be accepted as defense");
        }


        // 중단과 예외 및 성공 경로의 전체 상태 복원
        [Test]
        public void C4AbortAndExceptionRestoreAllState()
        {
            var board = GomokuAITests.Position("0,0", "5,7 6,7 7,7", Stone.White);
            GomokuAITests.AssertUnchanged(board, () =>
            {
                long nodes = 0;
                Assert.That(ThreatSearch.FindVctWin(board, Stone.White, 5, new RuleBudget(maxChecks: 50), default,
                    ref nodes).Status, Is.EqualTo(ThreatStatus.Aborted));
                nodes = 0;
                Assert.That(ThreatSearch.FindVctWin(board, Stone.White, 5, new RuleBudget(), default,
                    ref nodes, 1).Status, Is.EqualTo(ThreatStatus.Aborted));
                nodes = 0;
                Assert.Throws<InvalidOperationException>(() => ThreatSearch.FindVctWin(board, Stone.White, 5,
                    new RuleBudget(), default, ref nodes, checkpoint: (phase, current) =>
                    {
                        if (phase == "Defend")
                        {
                            throw new InvalidOperationException("Injected");
                        }

                    }));
            });
        }


        // 공유 시계 하위 마감만 끝낸 뒤 VCT와 일반 검색 진입 확인
        [Test]
        public void C4SectionDeadlineAndCancellationUseSameBudget()
        {
            var board = GomokuAITests.Position("7,7", "", Stone.White);
            RuleBudget shared = null;
            bool vct = false;
            var ai = new GomokuAI();
            ai.TimedCheckpoint = (phase, depth, budget) =>
            {
                if (shared == null)
                {
                    shared = budget;
                }

                Assert.That(budget, Is.SameAs(shared));

                if (phase == "VcfStart" || phase == "VctStart")
                {
                    budget.SetSectionDeadline(0);
                }

                vct |= phase == "VctStart";
            };
            var result = ai.FindTimedMove(board, maxDepth: 1, useTacticalExtension: false);
            Assert.That(vct, Is.True);
            Assert.That(result.Source, Is.EqualTo(TimedMoveSource.Iterative));
            using (var cancel = new CancellationTokenSource())
            {
                ai.TimedCheckpoint = (phase, depth, budget) => { if (phase == "VctStart") cancel.Cancel(); };
                Assert.That(ai.FindTimedMove(board, cancel.Token, useVcf: false).Status, Is.EqualTo(SearchStatus.Cancelled));
            }
        }


        // 조용한 잎과 실제 공격 및 전용 한도와 전체 한도의 구분
        [Test]
        public void X1X2QuietAttackAndRestoration()
        {
            var quiet = GomokuAITests.Position("7,7", "", Stone.White);
            var extension = new TacticalExtension();
            long nodes = 0;
            int baseline = GomokuAI.EvaluateLeaf(quiet, 1, new RuleBudget());
            Assert.That(extension.Evaluate(quiet, 1, baseline, new RuleBudget(), default, ref nodes, long.MaxValue), Is.EqualTo(baseline));
            Assert.That(extension.Children, Is.Zero);
            var attack = GomokuAITests.Position("0,0", "5,7 6,7 7,7", Stone.White);
            extension = new TacticalExtension();
            int maxPly = 0;
            int originalCount = attack.MoveCount;
            extension.Checkpoint = (phase, current, budget) => maxPly = Math.Max(maxPly, current.MoveCount - originalCount);
            GomokuAITests.AssertUnchanged(attack, () =>
            {
                int value = extension.Evaluate(attack, 62, 0, new RuleBudget(), default, ref nodes, long.MaxValue);
                Assert.That(Math.Abs(value), Is.LessThanOrEqualTo(PositionEvaluator.EvalMax));
            });
            Assert.That(extension.Children, Is.GreaterThan(0).And.LessThanOrEqualTo(128));
            Assert.That(maxPly, Is.LessThanOrEqualTo(2));
            extension = new TacticalExtension();
            extension.Checkpoint = (phase, current, budget) => budget.SetSectionDeadline(0);
            Assert.That(extension.Evaluate(attack, 1, 123, new RuleBudget(), default, ref nodes, long.MaxValue), Is.EqualTo(123));
            extension = new TacticalExtension();
            extension.Checkpoint = (phase, current, budget) => { if (phase == "AttackChild") throw new InvalidOperationException("Injected"); };
            GomokuAITests.AssertUnchanged(attack, () => Assert.Throws<InvalidOperationException>(() =>
                extension.Evaluate(attack, 1, 123, new RuleBudget(), default, ref nodes, long.MaxValue)));
            Assert.Throws<RuleInterruptedException>(() => extension.Evaluate(attack, 1, 123, new RuleBudget(maxChecks: 1), default, ref nodes, long.MaxValue));
        }


        // 노드와 취소 및 미분류 Unknown의 전체 중단 전파와 구간 복원
        [Test]
        public void X2GlobalLimitsNeverPublishPartialExtensionScores()
        {
            var board = GomokuAITests.Position("0,0", "5,7 6,7 7,7", Stone.White);
            long nodes = 0;
            var budget = new RuleBudget();
            var extension = new TacticalExtension();
            GomokuAITests.AssertUnchanged(board, () => Assert.Throws<RuleInterruptedException>(() =>
                extension.Evaluate(board, 1, 17, budget, default, ref nodes, 1)));
            Assert.That(nodes, Is.EqualTo(1));
            Assert.That(budget.SetSectionDeadline(long.MaxValue), Is.EqualTo(long.MaxValue));

            using (var cancel = new CancellationTokenSource())
            {
                extension = new TacticalExtension();
                extension.Checkpoint = (phase, current, shared) =>
                {
                    if (phase == "AttackChild")
                    {
                        cancel.Cancel();
                    }
                };
                nodes = 0;
                GomokuAITests.AssertUnchanged(board, () => Assert.Throws<RuleInterruptedException>(() =>
                    extension.Evaluate(board, 1, 17, new RuleBudget(token: cancel.Token), cancel.Token, ref nodes, long.MaxValue)));
            }

            extension = new TacticalExtension();
            extension.Checkpoint = (phase, current, shared) =>
            {
                if (phase == "AttackChild")
                {
                    throw new RuleInterruptedException();
                }
            };
            nodes = 0;
            GomokuAITests.AssertUnchanged(board, () => Assert.Throws<RuleInterruptedException>(() =>
                extension.Evaluate(board, 1, 17, new RuleBudget(), default, ref nodes, long.MaxValue)));

            // 마감 시각과 우연히 겹친 미분류 중단을 전용 시간 소진으로 오인하지 않는 확인
            extension = new TacticalExtension();
            extension.Checkpoint = (phase, current, shared) =>
            {
                shared.SetSectionDeadline(0);
                throw new RuleInterruptedException();
            };
            nodes = 0;
            GomokuAITests.AssertUnchanged(board, () => Assert.Throws<RuleInterruptedException>(() =>
                extension.Evaluate(board, 1, 17, new RuleBudget(), default, ref nodes, long.MaxValue)));

            // 여러 잎을 호출해도 턴 전체 카운터와 시간 몫을 유지하는 확인
            extension = new TacticalExtension();
            nodes = 0;
            budget = new RuleBudget();
            for (int leaf = 0; leaf < 40; leaf++)
            {
                extension.Evaluate(board, 1, 17, budget, default, ref nodes, long.MaxValue);
            }

            Assert.That(extension.Children, Is.LessThanOrEqualTo(128));
            Assert.That(nodes, Is.EqualTo(extension.Children));
            Assert.That(extension.StopReason, Is.EqualTo("ExtensionLimit"));
            long completedChildren = extension.Children;
            extension.Evaluate(board, 64, 17, budget, default, ref nodes, long.MaxValue);
            Assert.That(extension.Children, Is.EqualTo(completedChildren));
        }


        // 1 ply의 정적 잎 뒤 상대 열린 사를 독립 재생하는 수평선 회귀
        [Test]
        public void X1HorizonDefenseIsIndependentlyReplayed()
        {
            // DenseHorizon의 0-based 5빈칸 국면, 백 차례, 일반 깊이 1
            // OFF (7,6)는 흑 열린 사 허용, ON (4,7)은 독립 3 ply 재생에서 그 승리 제거
            var board = DenseHorizon();
            var off = new GomokuAI().FindTimedMove(board, maxDepth: 1, useVcf: false, useVct: false, useTacticalExtension: false);
            var on = new GomokuAI().FindTimedMove(board, maxDepth: 1, useVcf: false, useVct: false);
            TestContext.WriteLine($"HORIZON off={off.Move}/{off.Score} on={on.Move}/{on.Score}");
            Assert.That(Reference(off.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.True,
                "OFF must expose the fixed horizon problem");
            Assert.That(Reference(on.NextBoard.CopyCells(), Stone.Black, Stone.Black, 3), Is.False,
                "ON defense must remove the independently replayed immediate open-four win");
        }


        // 같은 고정 국면과 기본 예산의 준비 1회 이후 교대 5회 측정
        [Test]
        public void ThreeModeBenchmark()
        {
            var positions = new[]
            {
                GomokuAITests.Position("7,7 6,6 9,8 4,9", "8,7 8,6 5,8 10,9", Stone.White),
                DenseThree(),
                GomokuAITests.Position("0,7 5,4 5,5 5,6", "1,7 2,7 4,7 3,5 3,6", Stone.White),
                DenseHorizon()
            };
            TestContext.WriteLine("runtime=" + Environment.Version + " OS=" + Environment.OSVersion + " budget=1800/2000 depth=16 rule=Renju seed=fixed; GC bytes=unmeasured");

            for (int fixture = 0; fixture < positions.Length; fixture++)
            {
                TestContext.WriteLine("fixture=" + fixture + " side=" + positions[fixture].SideToMove + " cells=" + string.Join(",", positions[fixture].CopyCells()));

                for (int run = -1; run < 5; run++)
                {
                    for (int mode = 0; mode < 3; mode++)
                    {
                        var ai = new GomokuAI();
                        long beforeBytes = GC.GetAllocatedBytesForCurrentThread();
                        long allocationCount = -1;
#if UNITY_EDITOR
                        // 동일 스레드의 할당 발생 횟수와 바이트 단위의 구분
                        using var allocationRecorder = Unity.Profiling.ProfilerRecorder.StartNew(
                            Unity.Profiling.ProfilerCategory.Internal, "GC.Alloc", 1,
                            Unity.Profiling.ProfilerRecorderOptions.SumAllSamplesInFrame |
                            Unity.Profiling.ProfilerRecorderOptions.CollectOnlyOnCurrentThread);
#endif
                        long start = Stopwatch.GetTimestamp();
                        int gc = GC.CollectionCount(0);
                        var result = ai.FindTimedMove(positions[fixture], useVct: mode > 0, useTacticalExtension: mode > 1);
                        double elapsed = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
                        long allocatedBytes = GC.GetAllocatedBytesForCurrentThread() - beforeBytes;
#if UNITY_EDITOR
                        allocationRecorder.Stop();
                        Assert.That(allocationRecorder.Valid, Is.True);
                        allocationCount = allocationRecorder.Count == 0 ? 0 : allocationRecorder.GetSample(0).Count;
                        Assert.That(allocationCount, Is.GreaterThan(0));
                        // Unity Mono의 누적 바이트 미지원과 GC.Alloc Value 단위의 분리
                        allocatedBytes = -1;
#endif
                        MoveVerdict legal = ReferenceRenjuRules.Classify(positions[fixture].CopyCells(), result.Move, result.SourceColor);
                        Assert.That(legal == MoveVerdict.Legal || legal == MoveVerdict.Win, Is.True);
                        long ext = ai.Extension?.Children ?? 0;
                        TestContext.WriteLine($"BENCH fixture={fixture} run={run} mode={mode} ms={elapsed:F2} depth={result.CompletedDepth} source={result.Source} move={result.Move} legal={legal} nodes={result.Nodes} vcf={ai.VcfNodes}/{ai.VcfMilliseconds}/{ai.VcfStopReason} vct={ai.VctNodes}/{ai.VctMilliseconds}/{ai.VctStopReason} ext={ext}/{ai.Extension?.Milliseconds:F2}/{ai.Extension?.StopReason} general={result.Nodes - ai.VcfNodes - ai.VctNodes - ext} generalMs={ai.GeneralMilliseconds} stop={ai.TimedStopReason} gc0={GC.CollectionCount(0) - gc}");
                    }
                }
            }
        }


        // 0-based 배경 색=(x+2y+2)%4<2 흑, 나머지 백
        // 빈칸 (3,7),(4,7),(8,7),(9,7),(7,6), 흑 (5,7),(6,7),(7,7) 덮어쓰기
        // 백 차례, 기존 5목과 양 색 즉시 승리 없음, 수평선 전후의 전수 재생 대상
        private static GomokuBoard DenseHorizon()
        {
            var cells = new byte[225];

            for (int y = 0; y < 15; y++)
            {
                for (int x = 0; x < 15; x++)
                {
                    cells[y * 15 + x] = (byte)((x + 2 * y + 2) % 4 < 2 ? 1 : 2);
                }
            }

            foreach (int x in new[] { 3, 4, 8, 9 })
            {
                cells[105 + x] = 0;
            }

            cells[97] = 0;

            for (int x = 5; x <= 7; x++)
            {
                cells[105 + x] = 1;
            }

            return GomokuBoard.FromPosition(cells, Stone.White);
        }


        // 0-based 배경 색=(x+2y)%4<2 흑, 나머지 백, x/y=0..8 사각형 비움
        // 백 (1,3),(2,3),(3,1),(3,2), 백 차례/공격자, 기존 5목 없음
        // 5 ply VCT 증명과 24 ply VCF 미증명을 독립 재생으로 확인
        internal static GomokuBoard DenseThree()
        {
            var cells = new byte[225];

            for (int y = 0; y < 15; y++)
            {
                for (int x = 0; x < 15; x++)
                {
                    cells[y * 15 + x] = (byte)((x + 2 * y) % 4 < 2 ? 1 : 2);
                }
            }

            for (int y = 0; y <= 8; y++)
            {
                for (int x = 0; x <= 8; x++)
                {
                    cells[y * 15 + x] = 0;
                }
            }

            foreach (int i in new[] { 46, 47, 18, 33 })
            {
                cells[i] = 2;
            }

            return GomokuBoard.FromPosition(cells, Stone.White);
        }


        // 0-based 배경 색=(x+2y+2)%4<2 흑, 나머지 백, 기존 5목 없음
        // y=7,x=2..10 및 x=4/8,y=2..10 비움, 흑 (5,7),(6,7),(4,5),(4,6),(8,5),(8,6)
        // 흑 차례/공격자, 9 ply VCT 증명, 24 ply VCF 미증명 기대
        private static GomokuBoard DenseBlackThree()
        {
            var cells = new byte[225];

            for (int y = 0; y < 15; y++)
            {
                for (int x = 0; x < 15; x++)
                {
                    cells[y * 15 + x] = (byte)((x + 2 * y + 2) % 4 < 2 ? 1 : 2);
                }
            }

            for (int x = 2; x <= 10; x++)
            {
                cells[7 * 15 + x] = 0;
            }

            for (int y = 2; y <= 10; y++)
            {
                cells[y * 15 + 4] = 0;
                cells[y * 15 + 8] = 0;
            }

            foreach (int i in new[] { 110, 111, 79, 94, 83, 98 })
            {
                cells[i] = 1;
            }

            return GomokuBoard.FromPosition(cells, Stone.Black);
        }


        // 모든 성공 첫 수와 독립 참조의 전수 응수 재생 비교
        private static void Compare(GomokuBoard board, Stone attacker, int depth, ThreatStatus? expected = null)
        {
            long nodes = 0;
            ThreatResult result = default;
            GomokuAITests.AssertUnchanged(board, () => result = ThreatSearch.FindVctWin(board, attacker, depth, new RuleBudget(30000), default, ref nodes));
            Assert.That(result.Status, Is.Not.EqualTo(ThreatStatus.Aborted), "Proof exceeded correctness fixture budget");
            referenceReplies = 0;
            bool reference = Reference(board.CopyCells(), board.SideToMove, attacker, depth);
            Assert.That(result.Status, Is.EqualTo(reference ? ThreatStatus.ProvenWin : ThreatStatus.NotProven));

            if (expected.HasValue)
            {
                Assert.That(result.Status, Is.EqualTo(expected.Value));
            }

            if (result.Status == ThreatStatus.ProvenWin)
            {
                byte[] cells = board.CopyCells();
                MoveVerdict verdict = ReferenceRenjuRules.Classify(cells, result.Move, attacker);
                Assert.That(verdict == MoveVerdict.Win || verdict == MoveVerdict.Legal, Is.True);
                cells[result.Move] = (byte)attacker;
                Assert.That(verdict == MoveVerdict.Win || Reference(cells, Other(attacker), attacker, depth - 1), Is.True);
            }

            TestContext.WriteLine($"REPLAY attacker={attacker} depth={depth} result={result.Status} nodes={nodes} replies={referenceReplies}");
        }


        // LUT와 ScoreMove 및 ThreatSearch에 의존하지 않는 실제 교대 전수 참조
        private static bool Reference(byte[] cells, Stone side, Stone attacker, int depth, bool foursOnly = false)
        {
            if (depth == 0 || Array.IndexOf(cells, (byte)0) < 0)
            {
                return false;
            }

            bool attack = side == attacker;
            bool hasLegal = false;

            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0 && ReferenceRenjuRules.Classify(cells, i, side) == MoveVerdict.Win)
                {
                    return attack;
                }
            }

            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] != 0 || ReferenceRenjuRules.Classify(cells, i, side) != MoveVerdict.Legal)
                {
                    continue;
                }

                hasLegal = true;
                referenceReplies += attack ? 0 : 1;
                cells[i] = (byte)side;
                bool child;
                try
                {
                    if (Array.IndexOf(cells, (byte)0) < 0)
                    {
                        child = false;
                    }
                    else if (Other(side) == Stone.Black && !HasLegal(cells, Stone.Black))
                    {
                        child = attacker == Stone.White;
                    }
                    else if (attack && !HasWin(cells, attacker) && (foursOnly || !RealThree(cells, i, attacker)))
                    {
                        continue;
                    }
                    else
                    {
                        child = Reference(cells, Other(side), attacker, depth - 1, foursOnly);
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


        // 직접 합법 승리점 전수 열거
        private static bool HasWin(byte[] cells, Stone side)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] == 0 && ReferenceRenjuRules.Classify(cells, i, side) == MoveVerdict.Win)
                {
                    return true;
                }
            }

            return false;
        }


        // 기존 흑 합법수 소진 종료 계약의 참조
        private static bool HasLegal(byte[] cells, Stone side)
        {
            for (int i = 0; i < cells.Length; i++)
            {
                if (cells[i] != 0)
                {
                    continue;
                }

                var verdict = ReferenceRenjuRules.Classify(cells, i, side);

                if (verdict == MoveVerdict.Legal || verdict == MoveVerdict.Win)
                {
                    return true;
                }
            }

            return false;
        }


        // 후보에 연결된 길이 4 구간과 합법 연장 및 양끝 방향별 승리의 직접 검사
        private static bool RealThree(byte[] cells, int anchor, Stone side)
        {
            for (int d = 0; d < 4; d++)
            {
                for (int start = -3; start <= 0; start++)
                {
                    int left = Point(anchor, d, start - 1), right = Point(anchor, d, start + 4);

                    if (left < 0 || right < 0 || cells[left] != 0 || cells[right] != 0)
                    {
                        continue;
                    }

                    int stones = 0, gap = -1;

                    for (int k = 0; k < 4; k++)
                    {
                        int point = Point(anchor, d, start + k);

                        if (point >= 0 && cells[point] == (byte)side)
                        {
                            stones++;
                        }
                        else if (point >= 0 && cells[point] == 0)
                        {
                            gap = point;
                        }
                    }

                    if (stones != 3 || gap < 0 || ReferenceRenjuRules.Classify(cells, gap, side) != MoveVerdict.Legal)
                    {
                        continue;
                    }

                    cells[gap] = (byte)side;

                    try
                    {
                        if (LineWins(cells, left, d, side) && LineWins(cells, right, d, side) &&
                            ReferenceRenjuRules.Classify(cells, left, side) == MoveVerdict.Win &&
                            ReferenceRenjuRules.Classify(cells, right, side) == MoveVerdict.Win)
                        {
                            return true;
                        }
                    }
                    finally
                    {
                        cells[gap] = 0;
                    }
                }
            }

            return false;
        }


        // 해당 방향의 정확한 5목 또는 백 장목 확인
        private static bool LineWins(byte[] cells, int anchor, int direction, Stone side)
        {
            int count = 1;

            for (int sign = -1; sign <= 1; sign += 2)
            {
                for (int distance = 1; distance < 15; distance++)
                {
                    int point = Point(anchor, direction, sign * distance);

                    if (point < 0 || cells[point] != (byte)side)
                    {
                        break;
                    }

                    count++;
                }
            }

            return side == Stone.White ? count >= 5 : count == 5;
        }


        // 행 래핑 없는 참조 좌표 이동
        private static int Point(int anchor, int direction, int distance)
        {
            int x = anchor % 15 + Dx[direction] * distance, y = anchor / 15 + Dy[direction] * distance;
            return x < 0 || x >= 15 || y < 0 || y >= 15 ? -1 : y * 15 + x;
        }


        // 참조 차례 교대
        private static Stone Other(Stone side)
        {
            return side == Stone.Black ? Stone.White : Stone.Black;
        }
    }
}
