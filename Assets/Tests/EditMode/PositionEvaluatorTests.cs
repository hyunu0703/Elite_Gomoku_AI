using System;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 평가의 부호와 잠재력 상한 및 합법 후속 전술 검증
    /// </summary>
    public sealed class PositionEvaluatorTests
    {
        // 중앙을 포함하는 기하학적 패턴 참조 분류 확인
        [TestCase(".XXXX..", GeometricPattern.OpenFour)]
        [TestCase("#X.XXX#", GeometricPattern.Four)]
        [TestCase("..XXX..", GeometricPattern.OpenThree)]
        [TestCase(".X.XX..", GeometricPattern.OpenThree)]
        [TestCase("##XXX..", GeometricPattern.ClosedThree)]
        [TestCase("..XX...", GeometricPattern.OpenTwo)]
        [TestCase("#XXXXX#", GeometricPattern.Five)]
        public void GeometryIsOnlyAPotential(string line, GeometricPattern expected)
        {
            // 최종 합법성과 분리된 형태 분류 확인
            Assert.That(PositionEvaluator.ClassifyLine(line), Is.EqualTo(expected));
        }


        // 실제 규칙으로 확인된 후보 정렬과 복합 위협 검사
        [TestCase("5,7 6,7 8,7", "", Stone.Black, MoveVerdict.Legal, 100000)]
        [TestCase("4,7 5,7 8,7", "", Stone.Black, MoveVerdict.Legal, 12000)]
        [TestCase("6,7 8,7", "", Stone.Black, MoveVerdict.Legal, 1500)]
        [TestCase("6,7 8,7", "4,7 10,7", Stone.Black, MoveVerdict.Legal, 18)]
        [TestCase("4,7", "5,7 6,7 8,7 7,6 7,8", Stone.White, MoveVerdict.Legal, 30000)]
        [TestCase("6,7 8,7 7,6 7,8", "", Stone.Black, MoveVerdict.ForbiddenDoubleThree, 0)]
        [TestCase("", "6,7 8,7 7,6 7,8", Stone.White, MoveVerdict.Legal, 8000)]
        [TestCase("", "5,7 6,7 8,7 7,5 7,6 7,8", Stone.White, MoveVerdict.Legal, 100000)]
        [TestCase("3,7 4,7 5,7 6,7", "", Stone.Black, MoveVerdict.Win, PositionEvaluator.Mate)]
        public void OrderingRequiresVerifiedFollowups(string black, string white, Stone color, MoveVerdict verdict, int score)
        {
            // 합성 국면의 정렬 점수와 원본 불변 확인
            GomokuBoard board = Position(black, white);
            byte[] before = board.CopyCells();
            MoveInfo info = PositionEvaluator.ScoreMove(board, 112, color);
            Assert.That(info.Verdict, Is.EqualTo(verdict));
            Assert.That(info.OrderingScore, Is.EqualTo(score));
            CollectionAssert.AreEqual(before, board.CopyCells());
        }


        // 동일한 사의 두 완성점과 중복 없는 삼 검사
        [Test]
        public void ThreatIdentitiesAreDeduplicated()
        {
            // 완성점 수와 위협 구성 돌 집합의 수 분리
            MoveInfo four = PositionEvaluator.ScoreMove(Position("5,7 6,7 8,7", ""), 112, Stone.Black);
            Assert.That(four.FourCount, Is.EqualTo(1));
            Assert.That(four.WinningPointCount, Is.EqualTo(2));
            MoveInfo three = PositionEvaluator.ScoreMove(Position("6,7 8,7", ""), 112, Stone.Black);
            Assert.That(three.OpenThreeCount, Is.EqualTo(1));
        }


        // 후속 연장의 승리와 금수 및 경계는 진짜 삼에서 제외
        [TestCase("6,7 8,7 5,3 5,4 5,5 5,6 9,3 9,4 9,5 9,6")]
        [TestCase("6,7 8,7 5,4 5,5 5,6 5,8 5,9 9,4 9,5 9,6 9,8 9,9")]
        [TestCase("6,7 8,7 5,5 5,6 5,8 9,5 9,6 9,8")]
        public void FakeExtensionsDoNotReceiveThreeBonus(string black)
        {
            // 중앙 가로 삼의 두 연장이 모두 부적합한 독립 회귀 국면
            MoveInfo info = PositionEvaluator.ScoreMove(Position(black, ""), 112, Stone.Black);
            Assert.That(info.Verdict, Is.EqualTo(MoveVerdict.Legal));
            Assert.That(info.OpenThreeCount, Is.Zero);
        }


        // 정적 평가는 호출 순서와 관계없이 낮은 잠재력만 사용
        [Test]
        public void EvaluationIsBoundedDeterministicAndAntisymmetric()
        {
            // 같은 전체 보드의 전술 쿼리 전후 결과 비교
            GomokuBoard board = Position("5,7 6,7 8,7", "4,4 4,5");
            int expected = PositionEvaluator.Evaluate(board, Stone.Black);
            PositionEvaluator.ScoreMove(board, 112, Stone.Black);
            Assert.That(PositionEvaluator.Evaluate(board, Stone.Black), Is.EqualTo(expected));
            Assert.That(PositionEvaluator.Evaluate(board, Stone.White), Is.EqualTo(-expected));
            Assert.That(Math.Abs(expected), Is.LessThanOrEqualTo(board.MoveCount * 30));

            for (int index = 0; index < 225; index++)
            {
                Assert.That(PositionEvaluator.PointPotential(board, index, Stone.Black), Is.InRange(0, 30));
                Assert.That(PositionEvaluator.PointPotential(board, index, Stone.White), Is.InRange(0, 30));
            }
        }


        // 경계와 회전 변환의 전술 의미 보존
        [Test]
        public void EdgeThreeAndRotatedFourKeepTheirMeaning()
        {
            // 경계에 막힌 삼과 네 방향 열린 사의 분류 확인
            GomokuBoard edge = Position("1,2 2,2", "");
            MoveInfo edgeInfo = PositionEvaluator.ScoreMove(edge, 30, Stone.Black);
            Assert.That(edgeInfo.OpenThreeCount, Is.Zero);
            int[,] directions = { { 1, 0 }, { 0, 1 }, { 1, 1 }, { 1, -1 } };

            for (int direction = 0; direction < 4; direction++)
            {
                var cells = new byte[225];

                foreach (int offset in new[] { -2, -1, 1 })
                {
                    cells[(7 + directions[direction, 1] * offset) * 15 + 7 + directions[direction, 0] * offset] = 1;
                }

                GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
                MoveInfo info = PositionEvaluator.ScoreMove(board, 112, Stone.Black);
                Assert.That(info.FourCount, Is.EqualTo(1));
                Assert.That(info.WinningPointCount, Is.EqualTo(2));
                Assert.That(info.OrderingScore, Is.EqualTo(100000));
            }
        }


        // 후속 판정 중단의 부분 전술 결과와 원본 변경 차단
        [Test]
        public void InterruptionClearsPartialTacticalInformation()
        {
            // 초기 합법 판정 이후를 포함한 여러 중단 지점 확인
            GomokuBoard board = Position("6,7 8,7", "");
            var full = new RuleBudget();
            PositionEvaluator.ScoreMove(board, 112, Stone.Black, full);
            byte[] before = board.CopyCells();

            foreach (long limit in new[] { 0L, full.Checks / 2, full.Checks - 1 })
            {
                MoveInfo info = PositionEvaluator.ScoreMove(board, 112, Stone.Black, new RuleBudget(maxChecks: limit));
                Assert.That(info.Verdict, Is.EqualTo(MoveVerdict.Unknown));
                Assert.That(info.OrderingScore, Is.Zero);
                Assert.That(info.FourCount + info.OpenThreeCount + info.WinningPointCount, Is.Zero);
                CollectionAssert.AreEqual(before, board.CopyCells());
            }
        }


        // 65536개 LUT 키의 문자열 참조 및 반사 대칭 전수 비교
        [Test]
        public void EveryLutKeyMatchesStringReferenceAndReflection()
        {
            // 경계와 상대 돌 인코딩을 구분한 전체 입력 열거
            var line = new char[9];
            line[4] = 'X';

            for (int key = 0; key < 65536; key++)
            {
                int bits = key;
                int reverse = 0;

                for (int point = 0; point < 9; point++)
                {
                    if (point == 4)
                    {
                        continue;
                    }

                    int value = bits & 3;
                    line[point] = value == 0 ? '.' : value == 1 ? 'X' : '#';
                    reverse = (reverse << 2) | value;
                    bits >>= 2;
                }

                GeometricPattern actual = PositionEvaluator.LookupPattern(key);
                Assert.That(actual, Is.EqualTo(PositionEvaluator.ClassifyLine(new string(line))), "key " + key);
                Assert.That(actual, Is.EqualTo(PositionEvaluator.LookupPattern(reverse)), "reflection " + key);
            }
        }


        // 무작위 합법 착수와 복원 매 단계의 전체 재계산 일치 확인
        [TestCase(501)]
        [TestCase(502)]
        [TestCase(503)]
        public void RandomLegalPlayUndoAndCloneMatchFullCalculation(int seed)
        {
            // 고정 시드와 실제 착수 API로 재현 가능한 전체 대국 경로 구성
            var random = new Random(seed);
            var board = new GomokuBoard();
            AssertCaches(board);
            int played = 0;

            for (int step = 0; step < 60 && board.Outcome == GameOutcome.Ongoing; step++)
            {
                int start = board.MoveCount == 0 ? GomokuBoard.Center : random.Next(225);
                bool hasPlayed = false;

                for (int offset = 0; offset < 225; offset++)
                {
                    MoveVerdict result = board.TryPlay((start + offset) % 225);

                    if (result == MoveVerdict.Legal || result == MoveVerdict.Win)
                    {
                        hasPlayed = true;
                        played++;
                        break;
                    }
                }

                Assert.That(hasPlayed, Is.True);
                AssertCaches(board);
                GomokuBoard copy = board.Clone();
                AssertCaches(copy);
                Assert.That(copy.Undo(), Is.True);
                AssertCaches(copy);
                AssertCaches(board);
            }

            while (played-- > 0)
            {
                Assert.That(board.Undo(), Is.True);
                AssertCaches(board);
            }

            Assert.That(board.Undo(), Is.False);
            Assert.That(board.Version, Is.Zero);
            Assert.That(board.LastMove, Is.EqualTo(-1));
            Assert.That(board.SideToMove, Is.EqualTo(Stone.Black));
            CollectionAssert.AreEqual(new byte[225], board.CopyCells());
        }


        // 반경 5의 여섯째 돌과 흑백 승리 비대칭 및 승리 우선 확인
        [TestCase(1, 0)]
        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(1, -1)]
        public void FifthDistanceChangesExactFiveCache(int dx, int dy)
        {
            // 가상 중앙의 오른쪽 다섯째 칸이 연속 길이 5를 6으로 변경
            foreach (Stone color in new[] { Stone.Black, Stone.White })
            {
                var cells = new byte[225];

                for (int distance = 1; distance <= 4; distance++)
                {
                    cells[(7 + dy * distance) * 15 + 7 + dx * distance] = (byte)color;
                }

                GomokuBoard board = GomokuBoard.FromPosition(cells, color);
                AssertCaches(board);
                int far = (7 + dy * 5) * 15 + 7 + dx * 5;
                Assert.That(board.TryPlay(far), Is.EqualTo(MoveVerdict.Win));
                AssertCaches(board);
                var wins = new int[225];
                int count = board.CollectImmediateWins(color, wins);
                Assert.That(Array.IndexOf(wins, 112, 0, count) >= 0, Is.EqualTo(color == Stone.White));
                Assert.That(board.Undo(), Is.True);
                AssertCaches(board);
            }
        }


        // 판정 및 후속 합법수 중단 시 증분 캐시와 복원 이력 불변
        [Test]
        public void AbortedRejectedAndCancelledMovesRestoreEveryCache()
        {
            // 백 착수 이후 흑 합법수 확인의 모든 예산 중단 지점 열거
            var board = new GomokuBoard();
            board.TryPlay(112);
            var completed = new RuleBudget();
            GomokuBoard probe = board.Clone();
            Assert.That(probe.TryPlay(113, completed), Is.EqualTo(MoveVerdict.Legal));

            for (long limit = 0; limit < completed.Checks; limit++)
            {
                Assert.That(board.TryPlay(113, new RuleBudget(maxChecks: limit)), Is.EqualTo(MoveVerdict.Unknown));
                Assert.That(board.MoveCount, Is.EqualTo(1));
                Assert.That(board.Version, Is.EqualTo(1));
                Assert.That(board.SideToMove, Is.EqualTo(Stone.White));
                Assert.That(board.LastMove, Is.EqualTo(112));
                Assert.That(board.Outcome, Is.EqualTo(GameOutcome.Ongoing));
                AssertCaches(board);
            }

            using (var cancellation = new System.Threading.CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.That(board.TryPlay(113, new RuleBudget(token: cancellation.Token)), Is.EqualTo(MoveVerdict.Unknown));
                AssertCaches(board);
            }

            foreach (int invalid in new[] { -1, 225, 112 })
            {
                Assert.That(board.TryPlay(invalid), Is.EqualTo(MoveVerdict.Invalid));
                AssertCaches(board);
            }

            Assert.That(board.Undo(), Is.True);
            Assert.That(board.MoveCount, Is.Zero);
            Assert.That(board.Undo(), Is.False);
            AssertCaches(board);
            GomokuBoard forbidden = Position("6,7 8,7 7,6 7,8", "");
            Assert.That(forbidden.TryPlay(112), Is.EqualTo(MoveVerdict.ForbiddenDoubleThree));
            AssertCaches(forbidden);
        }


        // 모든 방향과 경계를 포함한 합성 국면의 독립 참조 비교
        [Test]
        public void DenseEdgesAndCrossDirectionFivePriorityMatchReference()
        {
            // 정확한 오목과 다른 방향 장목의 동시 발생에서 흑 승리 우선
            AssertCaches(Position("3,7 4,7 5,7 6,7 7,3 7,4 7,5 7,6 7,8", ""));
            var random = new Random(505);

            for (int sample = 0; sample < 8; sample++)
            {
                var cells = new byte[225];

                for (int point = 0; point < 225; point++)
                {
                    cells[point] = (byte)random.Next(3);
                }

                AssertCaches(GomokuBoard.FromPosition(cells, Stone.Black));
            }
        }


        // LUT 전술 필터와 전체 후속 수 열거의 동일 결과 비교
        [Test]
        public void CachedTacticalFilterMatchesFullEnumeration()
        {
            // 고정 시드의 경계와 중앙 및 끊어진 모양을 양색으로 검사
            var random = new Random(506);

            for (int sample = 0; sample < 4; sample++)
            {
                var cells = new byte[225];

                for (int stone = 0; stone < sample * 30; stone++)
                {
                    cells[random.Next(225)] = (byte)random.Next(1, 3);
                }

                GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);

                for (int index = 0; index < 225; index += 7)
                {
                    foreach (Stone color in new[] { Stone.Black, Stone.White })
                    {
                        Assert.That(PositionEvaluator.ScoreMove(board, index, color), Is.EqualTo(PositionEvaluator.ScoreMoveFull(board, index, color)));
                    }
                }

                AssertCaches(board);
            }

            foreach (GomokuBoard board in new[]
            {
                Position("5,7 6,7 8,7 7,5 7,6 7,8", ""),
                Position("6,7 8,7 7,6 7,8", "4,7 10,7"),
                Position("5,7 8,7 7,6 7,8", "")
            })
            {
                foreach (Stone color in new[] { Stone.Black, Stone.White })
                {
                    Assert.That(PositionEvaluator.ScoreMove(board, 112, color), Is.EqualTo(PositionEvaluator.ScoreMoveFull(board, 112, color)));
                }
            }
        }


        // 보드 회전과 반사의 방향 인코딩 및 경계 처리 비교
        [Test]
        public void BoardSymmetriesPreserveGeometricEvaluation()
        {
            // 비대칭 가장자리 국면을 여덟 방향으로 변환
            byte[] original = Position("0,0 1,0 2,1 3,2 4,3 6,7 8,7 7,6", "14,0 14,1 13,2 12,3 7,8").CopyCells();
            int expected = PositionEvaluator.EvaluateFull(GomokuBoard.FromPosition(original, Stone.Black), Stone.Black);

            for (int symmetry = 0; symmetry < 8; symmetry++)
            {
                var cells = new byte[225];

                for (int index = 0; index < 225; index++)
                {
                    int x = index % 15;
                    int y = index / 15;

                    if (symmetry >= 4)
                    {
                        x = 14 - x;
                    }

                    for (int turn = 0; turn < symmetry % 4; turn++)
                    {
                        int previousX = x;
                        x = 14 - y;
                        y = previousX;
                    }

                    cells[y * 15 + x] = original[index];
                }

                GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
                Assert.That(PositionEvaluator.Evaluate(board, Stone.Black), Is.EqualTo(expected));
                AssertCaches(board);
            }
        }


        // 캐시 없는 전체 재계산과 집합의 포함 관계 검사
        internal static void AssertCaches(GomokuBoard board)
        {
            // 문자열 패턴과 전체 후보 스캔 및 독립 렌주 참조기 사용
            var expectedCandidates = new System.Collections.Generic.List<int>();
            var buffer = new int[225];
            var neighbors = (byte[])typeof(GomokuBoard).GetField("neighbors", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).GetValue(board);

            for (int index = 0; index < 225; index++)
            {
                int neighborCount = 0;

                for (int point = 0; point < 225; point++)
                {
                    neighborCount += board[point] != Stone.Empty && Math.Abs(point % 15 - index % 15) <= 2 && Math.Abs(point / 15 - index / 15) <= 2 ? 1 : 0;
                }

                Assert.That(neighbors[index], Is.EqualTo(neighborCount));
                bool isCandidate = board[index] == Stone.Empty && neighborCount > 0;
                Assert.That(board.IsActiveCandidate(index), Is.EqualTo(isCandidate));

                if (isCandidate)
                {
                    expectedCandidates.Add(index);
                }
            }

            int count = board.CollectActiveCandidates(buffer);
            CollectionAssert.AreEquivalent(expectedCandidates, new ArraySegment<int>(buffer, 0, count));

            foreach (Stone color in new[] { Stone.Black, Stone.White })
            {
                Assert.That(PositionEvaluator.Evaluate(board, color), Is.EqualTo(PositionEvaluator.EvaluateFull(board, color)));
                var expectedWins = new System.Collections.Generic.List<int>();
                byte[] cells = board.CopyCells();
                int expectedTotal = 0;

                for (int index = 0; index < 225; index++)
                {
                    Assert.That(board.GetPotential(index, color), Is.EqualTo(PositionEvaluator.PointPotentialFull(board, index, color)));
                    expectedTotal += board[index] == color ? PositionEvaluator.PointPotentialFull(board, index, color) : 0;

                    for (int direction = 0; direction < 4; direction++)
                    {
                        GeometricPattern expected = board[index] != Stone.Empty && board[index] != color ? GeometricPattern.Other
                            : PositionEvaluator.ClassifyLine(PositionEvaluator.ReadLine(board, index, color, direction));
                        Assert.That(board.GetPattern(index, color, direction), Is.EqualTo(expected));
                    }

                    if (cells[index] == 0 && ReferenceRenjuRules.Classify(cells, index, color) == MoveVerdict.Win)
                    {
                        expectedWins.Add(index);
                    }
                }

                count = board.CollectImmediateWins(color, buffer);
                Assert.That(color == Stone.Black ? board.BlackPotential : board.WhitePotential, Is.EqualTo(expectedTotal));
                CollectionAssert.AreEquivalent(expectedWins, new ArraySegment<int>(buffer, 0, count));
                CollectionAssert.AreEqual(cells, board.CopyCells());
            }
        }


        // 합성 국면을 독립 보드로 구성
        private static GomokuBoard Position(string black, string white)
        {
            // 원본 좌표에서 돌 배열로 변환
            var cells = new byte[225];
            string[] groups = { black, white };

            for (int group = 0; group < 2; group++)
            {
                foreach (string pair in groups[group].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    string[] xy = pair.Split(',');
                    cells[int.Parse(xy[1]) * 15 + int.Parse(xy[0])] = (byte)(group + 1);
                }
            }

            return GomokuBoard.FromPosition(cells, Stone.Black);
        }
    }
}
