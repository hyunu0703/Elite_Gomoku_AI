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
