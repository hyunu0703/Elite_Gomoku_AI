using System;
using System.Collections.Generic;
using System.Threading;
using NUnit.Framework;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 설계서 합성 국면과 독립 참조기 및 착수 복원 회귀 검증
    /// </summary>
    public sealed class GomokuRulesTests
    {
        // 설계서 15장 합성 좌표와 독립 검증 대상
        private static readonly object[] RuleCases =
        {
            new object[] { "exact-five", "3,7 4,7 5,7 6,7", "", Stone.Black, MoveVerdict.Win },
            new object[] { "overline", "3,7 4,7 5,7 6,7 8,7", "", Stone.Black, MoveVerdict.ForbiddenOverline },
            new object[] { "white-overline", "", "3,7 4,7 5,7 6,7 8,7", Stone.White, MoveVerdict.Win },
            new object[] { "five-priority", "3,7 4,7 5,7 6,7 7,3 7,4 7,5 7,6 7,8", "", Stone.Black, MoveVerdict.Win },
            new object[] { "double-four", "5,7 6,7 8,7 7,5 7,6 7,8", "", Stone.Black, MoveVerdict.ForbiddenDoubleFour },
            new object[] { "one-open-four", "5,7 6,7 8,7", "", Stone.Black, MoveVerdict.Legal },
            new object[] { "same-direction-fours", "4,7 6,7 8,7 10,7", "", Stone.Black, MoveVerdict.ForbiddenDoubleFour },
            new object[] { "double-three", "6,7 8,7 7,6 7,8", "", Stone.Black, MoveVerdict.ForbiddenDoubleThree },
            new object[] { "fake-three", "6,7 8,7 7,6 7,8", "4,7 10,7", Stone.Black, MoveVerdict.Legal },
            new object[] { "white-double-three", "", "6,7 8,7 7,6 7,8", Stone.White, MoveVerdict.Legal },
            new object[] { "white-double-four", "", "5,7 6,7 8,7 7,5 7,6 7,8", Stone.White, MoveVerdict.Legal },
            new object[] { "broken-three", "5,7 8,7 7,6 7,8", "", Stone.Black, MoveVerdict.ForbiddenDoubleThree },
            new object[] { "winning-extensions-excluded", "6,7 8,7 7,6 7,8 5,3 5,4 5,5 5,6 9,3 9,4 9,5 9,6", "", Stone.Black, MoveVerdict.Legal },
            new object[] { "overline-extensions-excluded", "6,7 8,7 7,6 7,8 5,4 5,5 5,6 5,8 5,9 9,4 9,5 9,6 9,8 9,9", "", Stone.Black, MoveVerdict.Legal },
            new object[] { "double-four-extensions-excluded", "6,7 8,7 7,6 7,8 5,5 5,6 5,8 9,5 9,6 9,8", "", Stone.Black, MoveVerdict.Legal },
            new object[] { "five-priority-over-fours-and-threes", "3,7 4,7 5,7 6,7 7,5 7,6 7,8 6,6 8,8", "", Stone.Black, MoveVerdict.Win },
            new object[] { "one-extension-still-legal", "6,7 8,7 7,6 7,8 5,3 5,4 5,5 5,6", "", Stone.Black, MoveVerdict.ForbiddenDoubleThree },
            new object[] { "recursive-double-three-extensions", "6,7 8,7 7,6 7,8 5,6 5,8 4,6 6,8 9,6 9,8 10,6 8,8", "", Stone.Black, MoveVerdict.Legal }
        };

        // 합성 국면의 기대값과 참조 판정 및 대칭 변환 비교
        [TestCaseSource(nameof(RuleCases))]
        public void RuleFixturesAgreeWithReferenceAndSymmetry(string name, string black, string white, Stone color, MoveVerdict expected)
        {
            // 좌표 원본을 보존하며 회전 및 반사의 판정 불변 확인
            byte[] original = Position(black, white);
            Assert.That(ReferenceRenjuRules.Classify((byte[])original.Clone(), GomokuBoard.Center, color), Is.EqualTo(expected), name + " reference");

            for (int symmetry = 0; symmetry < 8; symmetry++)
            {
                byte[] cells = Transform(original, symmetry);
                GomokuBoard board = GomokuBoard.FromPosition(cells, color);
                Assert.That(RenjuRules.ClassifyMove(board, GomokuBoard.Center, color), Is.EqualTo(expected), name + " symmetry " + symmetry);
                CollectionAssert.AreEqual(cells, board.CopyCells());
            }
        }


        // 중앙 첫 수와 교대 착수 및 잘못된 입력의 상태 불변 검증
        [Test]
        public void OpeningDuplicateBoundsAndTurnsAreProtected()
        {
            // 입력 거부 후 돌과 차례 유지
            var board = new GomokuBoard();
            Assert.That(board.TryPlay(0), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.TryPlay(-1), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.TryPlay(225), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.MoveCount, Is.Zero);
            Assert.That(board.SideToMove, Is.EqualTo(Stone.Black));
            Assert.That(board.TryPlay(112), Is.EqualTo(MoveVerdict.Legal));
            Assert.That(board.SideToMove, Is.EqualTo(Stone.White));
            Assert.That(board.TryPlay(112), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.TryPlay(113), Is.EqualTo(MoveVerdict.Legal));
            Assert.That(board.SideToMove, Is.EqualTo(Stone.Black));
            Assert.That(board.MoveCount, Is.EqualTo(2));
        }


        // 네 방향의 승리와 종료 후 입력 차단
        [TestCase(1, 0)]
        [TestCase(0, 1)]
        [TestCase(1, 1)]
        [TestCase(1, -1)]
        public void WinsInEveryDirectionBlockFurtherPlay(int dx, int dy)
        {
            // 마지막 빈 칸으로 정확한 다섯 돌 완성
            var cells = new byte[225];

            for (int step = 1; step <= 4; step++)
            {
                cells[(7 - dy * step) * 15 + 7 - dx * step] = 1;
            }

            GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
            Assert.That(board.TryPlay(112), Is.EqualTo(MoveVerdict.Win));
            Assert.That(board.Outcome, Is.EqualTo(GameOutcome.BlackWin));
            Assert.That(board.TryPlay(0), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.Undo(), Is.True);
            Assert.That(board.Outcome, Is.EqualTo(GameOutcome.Ongoing));
            CollectionAssert.AreEqual(cells, board.CopyCells());
        }


        // 보드 가장자리에서 끊긴 삼과 행 래핑 방지
        [Test]
        public void EdgesDoNotWrapOrCreateOpenThrees()
        {
            // 행 끝의 돌이 다음 행과 연결되지 않는지 확인
            byte[] cells = Position("13,6 14,6 0,7 1,7", "");
            Assert.That(RenjuRules.ClassifyMove(GomokuBoard.FromPosition(cells, Stone.Black), 2 + 7 * 15, Stone.Black), Is.EqualTo(MoveVerdict.Legal));
            cells = Position("0,1 0,3 1,2 2,2", "");
            Assert.That(RenjuRules.ClassifyMove(GomokuBoard.FromPosition(cells, Stone.Black), 0 + 2 * 15, Stone.Black), Is.EqualTo(MoveVerdict.Legal));
        }


        // 꽉 찬 보드의 무승부와 종료 후 입력 거부
        [Test]
        public void LastNonWinningMoveDraws()
        {
            // 가로 두 돌과 세로 교대의 무승리 색상 배치
            var cells = new byte[225];

            for (int y = 0; y < 15; y++)
            {
                for (int x = 0; x < 15; x++)
                {
                    cells[y * 15 + x] = (byte)((x + 2 * y) % 4 < 2 ? 1 : 2);
                }
            }

            cells[2] = 0;
            GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.White);
            Assert.That(board.TryPlay(2), Is.EqualTo(MoveVerdict.Legal));
            Assert.That(board.Outcome, Is.EqualTo(GameOutcome.Draw));
            Assert.That(board.TryPlay(2), Is.EqualTo(MoveVerdict.Invalid));
            Assert.That(board.Undo(), Is.True);
            Assert.That(board.MoveCount, Is.EqualTo(224));
        }


        // 빈 칸이 남는 전체 금수 국면의 패배와 복원 확인
        [Test]
        public void NoLegalBlackMoveLosesOnlyAfterCompleteScan()
        {
            // 합성 국면의 유일한 흑 착수를 장목으로 제한
            var cells = new byte[225];
            Array.Fill(cells, (byte)2);
            cells[0] = 0;
            cells[1] = cells[15] = cells[16] = 1;

            for (int x = 3; x <= 9; x++)
            {
                cells[7 * 15 + x] = 1;
            }

            cells[112] = 0;
            GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.White);
            Assert.That(ReferenceRenjuRules.Classify((byte[])cells.Clone(), 112, Stone.Black), Is.EqualTo(MoveVerdict.ForbiddenOverline));
            Assert.That(board.TryPlay(0), Is.EqualTo(MoveVerdict.Legal));
            Assert.That(board.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
            Assert.That(board[112], Is.EqualTo(Stone.Empty));
            Assert.That(board.Undo(), Is.True);
            CollectionAssert.AreEqual(cells, board.CopyCells());
        }


        // 예산 중단과 취소 및 후속 합법수 확인 중단의 상태 복원
        [Test]
        public void InterruptedAndCancelledQueriesLeaveStateUntouched()
        {
            // 재귀 진입 도중 여러 지점에서 판정 중단
            byte[] cells = Position("6,7 8,7 7,6 7,8", "");
            GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);
            var completedBudget = new RuleBudget();
            Assert.That(board.IsLegal(112, completedBudget), Is.EqualTo(MoveVerdict.ForbiddenDoubleThree));

            foreach (long checks in new[] { 0L, completedBudget.Checks / 4, completedBudget.Checks / 2, completedBudget.Checks - 1 })
            {
                Assert.That(board.TryPlay(112, new RuleBudget(maxChecks: checks)), Is.EqualTo(MoveVerdict.Unknown));
                CollectionAssert.AreEqual(cells, board.CopyCells());
                Assert.That(board.SideToMove, Is.EqualTo(Stone.Black));
                Assert.That(board.Version, Is.Zero);
            }

            using (var cancellation = new CancellationTokenSource())
            {
                cancellation.Cancel();
                Assert.That(board.TryPlay(112, new RuleBudget(token: cancellation.Token)), Is.EqualTo(MoveVerdict.Unknown));
            }

            // 백 착수 이후 흑 합법수 확인 중 중단 시 백 착수도 복원
            board = new GomokuBoard();
            board.TryPlay(112);
            byte[] before = board.CopyCells();
            Assert.That(board.TryPlay(113, new RuleBudget(maxChecks: 1)), Is.EqualTo(MoveVerdict.Unknown));
            CollectionAssert.AreEqual(before, board.CopyCells());
            Assert.That(board.SideToMove, Is.EqualTo(Stone.White));
            Assert.That(board.MoveCount, Is.EqualTo(1));
        }


        // 고정 시드 전체 빈 칸의 양 색상을 독립 참조기와 비교
        [Test]
        public void SeededPositionsAgreeAtEveryEmptyCellForBothColors()
        {
            // 선택적 후보 제한 없이 전체 빈 칸 비교
            var random = new Random(20261205);

            for (int sample = 0; sample < 6; sample++)
            {
                var cells = new byte[225];

                for (int i = 0; i < 45; i++)
                {
                    cells[random.Next(225)] = (byte)random.Next(1, 3);
                }

                GomokuBoard board = GomokuBoard.FromPosition(cells, Stone.Black);

                for (int index = 0; index < 225; index++)
                {
                    if (cells[index] != 0)
                    {
                        continue;
                    }

                    foreach (Stone color in new[] { Stone.Black, Stone.White })
                    {
                        MoveVerdict expected = ReferenceRenjuRules.Classify((byte[])cells.Clone(), index, color);
                        Assert.That(RenjuRules.ClassifyMove(board, index, color), Is.EqualTo(expected), $"sample={sample} point={index} color={color}");
                    }
                }

                CollectionAssert.AreEqual(cells, board.CopyCells());
            }
        }


        // 무작위 합법 착수와 전체 역복원의 상태 동일성
        [Test]
        public void RandomPlayUndoAndSnapshotIsolation()
        {
            // 중간 복원 및 독립 스냅샷 변경의 원본 비간섭 확인
            var random = new Random(19);
            var board = new GomokuBoard();
            var snapshots = new List<GomokuBoard>();
            board.TryPlay(112);

            for (int step = 0; step < 80 && board.Outcome == GameOutcome.Ongoing; step++)
            {
                GomokuBoard before = board.Clone();
                int move = random.Next(225);
                MoveVerdict result = board.TryPlay(move);

                if (result == MoveVerdict.Legal || result == MoveVerdict.Win)
                {
                    snapshots.Add(before);
                    Assert.That(before[move], Is.EqualTo(Stone.Empty));
                }
            }

            for (int i = snapshots.Count - 1; i >= 0; i--)
            {
                Assert.That(board.Undo(), Is.True);
                CollectionAssert.AreEqual(snapshots[i].CopyCells(), board.CopyCells());
                Assert.That(board.SideToMove, Is.EqualTo(snapshots[i].SideToMove));
                Assert.That(board.LastMove, Is.EqualTo(snapshots[i].LastMove));
                Assert.That(board.Outcome, Is.EqualTo(snapshots[i].Outcome));
                Assert.That(board.Version, Is.EqualTo(snapshots[i].Version));
            }

            Assert.That(board.Undo(), Is.True);
            Assert.That(board.Undo(), Is.False);
            Assert.That(board.MoveCount, Is.Zero);
        }


        // 합성 좌표 문자열을 테스트 배열로 변환
        private static byte[] Position(string black, string white)
        {
            // 출처가 명시된 좌표 데이터를 공통 배열로 변환
            var cells = new byte[225];
            AddStones(cells, black, 1);
            AddStones(cells, white, 2);
            return cells;
        }


        // 색상별 합성 좌표 적용
        private static void AddStones(byte[] cells, string points, byte color)
        {
            // 원본 좌표의 열과 행을 명시적으로 분리
            foreach (string point in points.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string[] parts = point.Split(',');
                cells[int.Parse(parts[1]) * 15 + int.Parse(parts[0])] = color;
            }
        }


        // 정사각형의 회전과 반사 대칭 국면 생성
        private static byte[] Transform(byte[] cells, int symmetry)
        {
            // 네 회전과 좌우 반사의 여덟 조합 적용
            var result = new byte[225];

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

                result[y * 15 + x] = cells[index];
            }

            return result;
        }
    }
}
