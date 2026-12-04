using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// 실제 씬의 참조와 비동기 착수 및 지연 결과 폐기 검증
    /// </summary>
    public sealed class GomokuGameTests
    {
        // 매 테스트마다 직렬화된 실제 게임 씬 로드
        [UnitySetUp]
        public IEnumerator LoadGameScene()
        {
            // 빌드 설정의 씬을 통해 에셋 연결까지 확인
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
        }


        // UI 참조와 정상 턴 및 재시작 확인
        [UnityTest]
        public IEnumerator SceneAcceptsOpeningAndRestarts()
        {
            // 런타임 문서의 화면 요소와 실제 게임 객체 확인
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            Assert.That(game, Is.Not.Null);
            Canvas canvas = game.GetComponentInChildren<Canvas>();
            Assert.That(canvas, Is.Not.Null);
            Assert.That(canvas.GetComponentsInChildren<Button>(true).Length, Is.EqualTo(227));
            Assert.That(EventSystem.current.GetComponent<InputSystemUIInputModule>(), Is.Not.Null);
            game.TryPlayerMove(0);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            game.TryPlayerMove(112);
            game.TryPlayerMove(113);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));
            game.TryPlayerMove(113);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
            Button restart = canvas.transform.Find("Sidebar/TurnCard/Restart").GetComponent<Button>();
            restart.onClick.Invoke();
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(canvas.transform.Find("Sidebar/TurnCard/Moves").GetComponent<Text>().text, Is.EqualTo("00"));
            Assert.That(canvas.transform.Find("BoardPanel/Board/Intersections/Row08/H8/Stone").gameObject.activeSelf, Is.False);
        }


        // 새 대국 및 비활성화 이후 지연 결과 폐기
        [UnityTest]
        public IEnumerator RestartAndDisableDiscardPendingResults()
        {
            // 작업이 시작된 프레임에서 새 게임으로 전환
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            game.TryPlayerMove(112);
            game.StartGame();

            for (int i = 0; i < 15; i++)
            {
                yield return null;
            }

            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(game.IsPending, Is.False);
            game.TryPlayerMove(112);
            game.enabled = false;

            for (int i = 0; i < 15; i++)
            {
                yield return null;
            }

            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(game.IsPending, Is.False);
            game.enabled = true;
            game.TryPlayerMove(112);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
        }


        // 실제 UI 포인터 이벤트의 좌표 변환과 화면 렌더 확인
        [UnityTest]
        public IEnumerator PointerEventsPlaceStonesAndRenderBoard()
        {
            // 씬에 저장된 중앙 버튼의 레이아웃과 입력 전달
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            Canvas canvas = game.GetComponentInChildren<Canvas>();
            RectTransform center = canvas.transform.Find("BoardPanel/Board/Intersections/Row08/H8").GetComponent<RectTransform>();
            int initialObjects = canvas.GetComponentsInChildren<Transform>(true).Length;
            yield return null;
            Canvas.ForceUpdateCanvases();
            var pointer = new PointerEventData(EventSystem.current)
            {
                position = RectTransformUtility.WorldToScreenPoint(null, center.position),
                button = PointerEventData.InputButton.Left
            };
            var hits = new List<RaycastResult>();
            EventSystem.current.RaycastAll(pointer, hits);
            Assert.That(hits.Count, Is.GreaterThan(0));
            Assert.That(hits[0].gameObject, Is.EqualTo(center.gameObject));
            ExecuteEvents.Execute(hits[0].gameObject, pointer, ExecuteEvents.pointerClickHandler);

            yield return FinishMove(game);
            Assert.That(game.Snapshot[112], Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            Assert.That(center.Find("Stone").gameObject.activeSelf, Is.True);
            game.TryPlayerMove(113);
            yield return FinishMove(game);
            yield return null;
            Assert.That(canvas.GetComponentsInChildren<Transform>(true).Length, Is.EqualTo(initialObjects));
            RectTransform whiteStone = canvas.transform.Find("BoardPanel/Board/Intersections/Row08/I8/Stone").GetComponent<RectTransform>();
            Transform marker = canvas.transform.Find("BoardPanel/Board/LastMoveMarker");
            Assert.That(Vector3.Distance(marker.position, whiteStone.TransformPoint(whiteStone.rect.center)), Is.LessThan(0.01f));

            // 외부 이미지 생성 없이 실제 Game View 캡처만 검증 로그에 저장
            ScreenCapture.CaptureScreenshot("Logs/GomokuHierarchyPreview.png");
            yield return null;
        }


        // 씬 종료 이후 판정 결과 폐기 확인
        [UnityTest]
        public IEnumerator SceneExitCancelsPendingMove()
        {
            // 독립 빈 씬으로 이동 후 기존 게임의 비동기 수명 종료
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            game.TryPlayerMove(112);
            Scene oldScene = game.gameObject.scene;
            Scene empty = SceneManager.CreateScene("GomokuExitTest");
            SceneManager.SetActiveScene(empty);
            yield return SceneManager.UnloadSceneAsync(oldScene);
            yield return null;
            Assert.That(game == null, Is.True);
        }


        // 제한 시간 내 작업 완료 대기
        private static IEnumerator FinishMove(GomokuGame game)
        {
            // 무한 대기를 방지하는 테스트 전용 마감 시간
            float end = Time.realtimeSinceStartup + 4f;

            while (game.IsPending && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Assert.That(game.IsPending, Is.False, "Move did not finish within test budget");
        }
    }
}
