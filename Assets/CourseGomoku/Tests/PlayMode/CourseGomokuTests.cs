#if UNITY_EDITOR
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Linq;
using NUnit.Framework;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.UI;

namespace EliteGomoku.Coursework.Tests
{
    /// <summary>
    /// 제출용 씬의 실제 입력과 선형 AI 선택 및 렌주 판정 검증
    /// </summary>
    public sealed class CourseGomokuTests
    {
        // Build Settings를 변경하지 않고 제출 씬을 Editor Play Mode에서 검증
        [UnityTest]
        public IEnumerator CourseScenePlaysBothColorsAndRestarts()
        {
            var scene = EditorSceneManager.LoadSceneInPlayMode("Assets/Scenes/CourseGomoku.unity",
                new LoadSceneParameters(LoadSceneMode.Single));
            yield return null;

            var game = Object.FindFirstObjectByType<CourseGomokuGame>();
            Assert.That(game, Is.Not.Null);
            Assert.That(game.gameObject.scene, Is.EqualTo(scene));
            const string Sidebar = "Canvas/Sidebar/";
            Assert.That(game.transform.Find(Sidebar + "PlayAgainstAiToggle").GetComponent<Toggle>().isOn, Is.True);

            // 플레이어 흑은 중앙 선공하고 백 AI가 인접 응수
            yield return null;
            yield return null;
            Click(game.transform.Find(Sidebar + "ChooseBlack").gameObject);
            Click(game.transform.Find("Canvas/BoardPanel/Board/Intersections/Row08/H8").gameObject);
            yield return WaitForMove(game, 2);
            Assert.That(game.Snapshot[CourseGomokuBoard.Center + 1], Is.EqualTo(Stone.White));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.Black));

            // 새 대국에서는 다시 색을 고르고 백 선택 시 흑 AI 선공
            Click(game.transform.Find(Sidebar + "TurnCard/Restart").gameObject);
            yield return null;
            Click(game.transform.Find(Sidebar + "ChooseWhite").gameObject);
            yield return WaitForMove(game, 1);
            Assert.That(game.Snapshot[CourseGomokuBoard.Center], Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));
            Click(game.transform.Find("Canvas/BoardPanel/Board/Intersections/Row08/I8").gameObject);
            yield return WaitForMove(game, 3);
            Assert.That(game.Snapshot[CourseGomokuBoard.Center + 2], Is.EqualTo(Stone.Black));
        }


        // 눈앞의 승리가 차단보다 우선이며 원본 판을 바꾸지 않는지 확인
        [Test]
        public void ImmediateWinIsSelectedWithoutChangingTheBoard()
        {
            var board = new CourseGomokuBoard();
            int[] black = { CourseGomokuBoard.Center, 0, 2, 4, 6 };

            for (int i = 0; i < black.Length; i++)
            {
                Play(board, black[i]);

                if (i < 4)
                {
                    Play(board, 6 * CourseGomokuBoard.Size + 3 + i);
                }
            }

            int selected = CourseGomokuAI.ChooseMove(board, new RuleBudget());
            Assert.That(board.MoveCount, Is.EqualTo(9));
            Assert.That(board[selected], Is.EqualTo(Stone.Empty));
            Assert.That(board.TryPlay(selected, new RuleBudget()), Is.EqualTo(MoveVerdict.Win));
            Assert.That(board.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
        }


        // 상대의 유일한 다음 승리점에 합법 차단을 선택하는지 확인
        [Test]
        public void SingleWinningPointIsBlocked()
        {
            var board = new CourseGomokuBoard();
            int[] black = { CourseGomokuBoard.Center, 6 * CourseGomokuBoard.Size + 2, 0, 2 };

            for (int i = 0; i < black.Length; i++)
            {
                Play(board, black[i]);
                Play(board, 6 * CourseGomokuBoard.Size + 3 + i);
            }

            Assert.That(CourseGomokuAI.ChooseMove(board, new RuleBudget()), Is.EqualTo(6 * CourseGomokuBoard.Size + 7));
            Assert.That(board.MoveCount, Is.EqualTo(8));
        }


        // 기본 렌주 오프닝과 흑 사사 금수 회귀
        [Test]
        public void CenterAndBlackDoubleFourRemainIllegalWhereRequired()
        {
            var board = new CourseGomokuBoard();
            int h8 = CourseGomokuBoard.Center;
            Assert.That(board.TryPlay(h8 + 1, new RuleBudget()), Is.EqualTo(MoveVerdict.Invalid));
            int n = CourseGomokuBoard.Size;
            var cells = (byte[])typeof(CourseGomokuBoard).GetField("cells", BindingFlags.Instance | BindingFlags.NonPublic)
                .GetValue(board);

            // 중앙 착수로 두 방향의 삼 또는 사가 생기는 규칙 국면
            foreach (int index in new[] { h8 - 1, h8 + 1, h8 - n, h8 + n })
            {
                cells[index] = (byte)Stone.Black;
            }

            Assert.That(CourseRenjuRules.ClassifyMove(board, h8, Stone.Black), Is.EqualTo(MoveVerdict.ForbiddenDoubleThree));
            cells[h8 - 2] = (byte)Stone.Black;
            cells[h8 - 2 * n] = (byte)Stone.Black;
            Assert.That(CourseRenjuRules.ClassifyMove(board, h8, Stone.Black), Is.EqualTo(MoveVerdict.ForbiddenDoubleFour));
            Assert.That(board[h8], Is.EqualTo(Stone.Empty));
        }


        // 검증 수순이 정해진 차례로 계속 진행되는지 확인
        private static void Play(CourseGomokuBoard board, int index)
        {
            Assert.That(board.TryPlay(index, new RuleBudget()), Is.EqualTo(MoveVerdict.Legal), "setup move " + index);
        }


        // 실제 그리드와 메뉴의 레이캐스트 및 포인터 이벤트 전달 확인
        private static void Click(GameObject target)
        {
            Canvas.ForceUpdateCanvases();
            var rect = target.GetComponent<RectTransform>();
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.FirstOrDefault().gameObject, Is.EqualTo(target), target.name + " active=" + target.activeInHierarchy + " point=" + pointer.position);
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }


        // 비동기 착수를 기다리는 테스트의 제한 시간
        private static IEnumerator WaitForMove(CourseGomokuGame game, int count)
        {
            float until = Time.realtimeSinceStartup + 5f;

            while ((game.IsPending || game.Snapshot.MoveCount != count) && Time.realtimeSinceStartup < until)
            {
                yield return null;
            }

            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(count));
            Assert.That(game.IsPending, Is.False);
        }
    }
}
#endif
