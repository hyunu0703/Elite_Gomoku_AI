using System;
using Object = UnityEngine.Object;
using System.Collections.Concurrent;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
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
            // 기존 1920×1080 화면의 전체 Sidebar가 보이는 검증용 Game View 비율
            ConfigureGameView();
            yield return null;

            // 빌드 설정의 씬을 통해 에셋 연결까지 확인
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
        }


        // UI 참조와 정상 턴 및 재시작 확인
        [UnityTest]
        public IEnumerator SceneAcceptsOpeningAndRestarts()
        {
            // 런타임 문서의 화면 요소와 실제 게임 객체 확인
            GomokuGame game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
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


        // 검증 복사본의 Game View만 기존 씬의 기준 비율로 선택
        private static void ConfigureGameView()
        {
#if UNITY_EDITOR
            // 프로젝트 설정이나 씬을 변경하지 않고 기본 16:9 표시 항목 사용
            Type sizesType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameViewSizes");
            object sizes = sizesType.GetProperty("instance", BindingFlags.Public | BindingFlags.Static | BindingFlags.FlattenHierarchy).GetValue(null);
            object group = sizesType.GetProperty("currentGroup").GetValue(sizes);
            string[] labels = (string[])group.GetType().GetMethod("GetDisplayTexts").Invoke(group, null);
            int selected = Array.FindIndex(labels, text => text.StartsWith("16:9"));
            Assert.That(selected, Is.GreaterThanOrEqualTo(0));
            Type gameViewType = typeof(UnityEditor.Editor).Assembly.GetType("UnityEditor.GameView");
            UnityEditor.EditorWindow window = UnityEditor.EditorWindow.GetWindow(gameViewType);
            gameViewType.GetProperty("selectedSizeIndex", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).SetValue(window, selected);
#endif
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


        // 실제 EventSystem의 로컬 모드와 AI 모드 입력 및 자동 백 착수 확인
        [UnityTest]
        public IEnumerator P1ToggleAndPointerFlowUseSerializedScene()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var toggle = ModeToggle(game);
            Assert.That(toggle.isOn, Is.False);
            Assert.That(toggle.transform.Find("Label").GetComponent<Text>().text, Is.EqualTo("AI 대국"));
            Click(Cell(game, "Row08/H8"));
            Assert.That(toggle.interactable, Is.False);
            yield return FinishMove(game);
            Click(Cell(game, "Row08/I8"));
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
            game.StartGame();
            Click(toggle.gameObject);
            Assert.That(game.PlayAgainstAi, Is.True);
            yield return null;
            Click(ColorButton(game, "ChooseBlack"));
            Click(Cell(game, "Row08/H8"));
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot[112], Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot[113], Is.EqualTo(Stone.White));
            Assert.That(toggle.interactable, Is.False);
            game.StartGame();
            Assert.That(toggle.isOn, Is.True);
            Assert.That(toggle.interactable, Is.True);
        }


        // 백 선택 시 실제 흑 AI 중앙 선공과 이후 교대 및 새 대국 선택 확인
        [UnityTest]
        public IEnumerator PlayerWhiteStartsWithAiBlackAtCenter()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var white = ColorButton(game, "ChooseWhite");
            Assert.That(white.activeSelf, Is.False);
            Click(ModeToggle(game).gameObject);
            Assert.That(white.activeSelf, Is.True);
            yield return null;
            Click(white);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            Assert.That(game.Snapshot[GomokuBoard.Center], Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));
            Assert.That(BoardInput(game).interactable, Is.True);
            Assert.That(white.activeSelf, Is.False);

            Click(Cell(game, "Row08/I8"));
            yield return FinishMove(game);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(3));
            Assert.That(game.Snapshot[GomokuBoard.Center + 1], Is.EqualTo(Stone.White));
            Assert.That(game.Snapshot[GomokuBoard.Center + 2], Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));

            Click(Restart(game).gameObject);
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(white.activeSelf, Is.True);
            Assert.That(BoardInput(game).interactable, Is.True);
        }


        // 흑 AI 첫 수 진행 중 입력 차단과 새 대국 뒤 낡은 결과 폐기 확인
        [UnityTest]
        public IEnumerator RestartDiscardsPendingBlackOpening()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            yield return null;
            Click(ColorButton(game, "ChooseWhite"));
            yield return WaitFor(() => control.Requests.Count == 1);
            Assert.That(control.Requests.TryDequeue(out PendingAi old), Is.True);
            Assert.That(old.Snapshot.SideToMove, Is.EqualTo(Stone.Black));
            Assert.That(BoardInput(game).interactable, Is.False);
            game.TryPlayerMove(GomokuBoard.Center);
            Assert.That(game.Snapshot.MoveCount, Is.Zero);

            Click(Restart(game).gameObject);
            Assert.That(old.Token.IsCancellationRequested, Is.True);
            old.Completion.SetResult(old.Prepared);
            yield return WaitFor(() => control.Finished == 1);
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(BoardInput(game).interactable, Is.True);
            Assert.That(ColorButton(game, "ChooseWhite").activeSelf, Is.True);
        }


        // 초반 응수의 보드 경계와 한도 및 이후 정상 탐색 경로 검증
        [UnityTest]
        public IEnumerator OpeningAdjacencyRespectsBudgetEdgesAndMidgame()
        {
            // 백의 첫 수와 흑의 첫 응수에서 원본 및 선택 범위 확인
            var board = new GomokuBoard();
            const int edge = GomokuBoard.Size - 1;
            Assert.That(board.TryPlay(GomokuBoard.Center), Is.EqualTo(MoveVerdict.Legal));
            var ai = new GomokuAI();
            var white = ai.FindTimedMove(board, targetMilliseconds: 0, useAdjacentOpeningReply: true);
            Assert.That(white.Source, Is.EqualTo(TimedMoveSource.OpeningReply));
            Assert.That(white.Move, Is.EqualTo(GomokuBoard.Center + 1));
            Assert.That(board.MoveCount, Is.EqualTo(1));

            Assert.That(board.TryPlay(edge), Is.EqualTo(MoveVerdict.Legal));
            var black = ai.FindTimedMove(board, targetMilliseconds: 0, useAdjacentOpeningReply: true);
            Assert.That(black.Source, Is.EqualTo(TimedMoveSource.OpeningReply));
            Assert.That(black.Move, Is.EqualTo(edge - 1));

            // 미확정 예산 중단에서 떨어진 기본수 반환 금지
            var interrupted = ai.FindTimedMove(board, targetMilliseconds: 0, maxChecks: 1, useAdjacentOpeningReply: true);
            Assert.That(interrupted.Status, Is.EqualTo(SearchStatus.Unresolved));
            Assert.That(interrupted.Move, Is.EqualTo(-1));
            Assert.That(board.MoveCount, Is.EqualTo(2));

            // 세 번째 돌 이후 일반 기본수 경로 복귀 확인
            var later = ai.FindTimedMove(black.NextBoard, targetMilliseconds: 0, useAdjacentOpeningReply: true);
            Assert.That(later.Source, Is.EqualTo(TimedMoveSource.Fallback));
            yield return null;
        }


        // 제어된 작업의 대기 및 실패 복구와 중복 재시도 차단
        [UnityTest]
        public IEnumerator P2PendingRecoveryAndRetryOwnExactlyOneRequest()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            Click(Cell(game, "Row08/H8"));
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi first);
            Assert.That(game.IsPending, Is.True);
            Assert.That(Status(game), Is.EqualTo("AI가 생각 중…"));
            Assert.That(BoardInput(game).interactable, Is.False);
            Assert.That(Retry(game).gameObject.activeSelf, Is.False);
            Click(Cell(game, "Row08/I8"));
            game.TryPlayerMove(113);
            Retry(game).onClick.Invoke();
            Assert.That(control.Requests.Count, Is.Zero);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            first.Completion.SetResult(new GomokuAI().FindTimedMove(first.Snapshot, targetMilliseconds: 0, maxMilliseconds: 0, useVct: false, useTacticalExtension: false));
            yield return WaitFor(() => control.Finished == 1);
            Assert.That(game.IsAiRecovery, Is.True);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));
            Assert.That(BoardInput(game).interactable, Is.False);
            Assert.That(Retry(game).gameObject.activeSelf, Is.True);
            Assert.That(Status(game), Is.EqualTo("AI가 착수를 확정하지 못했어요. 재시도하거나 새 대국을 시작하세요."));
            game.TryPlayerMove(113);
            Retry(game).onClick.Invoke();
            Retry(game).onClick.Invoke();
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi second);
            second.Completion.SetResult(second.Prepared);
            yield return WaitFor(() => control.Finished == 2);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
            Assert.That(game.IsAiRecovery, Is.False);
            Assert.That(BoardInput(game).interactable, Is.True);
        }


        // 오류와 문맥 불일치 및 예기치 않은 종료 결과의 복구 유지
        [UnityTest]
        public IEnumerator P2ErrorsAndMismatchesNeverApplyMoves()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            int completed = 0;

            foreach (string failure in new[] { "Error", "Mismatch", "Terminal", "NoLegalMove", "Exception" })
            {
                game.StartGame();
                game.TryPlayerMove(112);
                yield return WaitFor(() => control.Requests.Count == 1);
                control.Requests.TryDequeue(out PendingAi request);

                if (failure == "Exception")
                {
                    LogAssert.Expect(LogType.Exception, new System.Text.RegularExpressions.Regex("InvalidOperationException: controlled AI exception"));
                    request.Completion.SetException(new InvalidOperationException("controlled AI exception"));
                }
                else
                {
                    TimedSearchResult rejected;

                    if (failure == "Error")
                    {
                        var ai = new GomokuAI();
                        typeof(GomokuAI).GetField("TimedCheckpoint", BindingFlags.Instance | BindingFlags.NonPublic)
                            .SetValue(ai, (Action<string, int, RuleBudget>)((stage, depth, budget) => throw new InvalidOperationException("controlled Core error")));
                        rejected = ai.FindTimedMove(request.Snapshot, useVct: false, useTacticalExtension: false);
                    }
                    else if (failure == "Mismatch")
                    {
                        rejected = new GomokuAI().FindTimedMove(new GomokuBoard(), targetMilliseconds: 0, useVct: false, useTacticalExtension: false);
                    }
                    else
                    {
                        var cells = new byte[225];
                        Array.Fill(cells, (byte)Stone.Black);
                        cells[112] = failure == "Terminal" ? (byte)Stone.Black : (byte)0;
                        var source = (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                            .Invoke(null, new object[] { cells, Stone.Black });
                        rejected = new GomokuAI().FindTimedMove(source, useVct: false, useTacticalExtension: false);
                    }

                    LogAssert.Expect(LogType.Error, new System.Text.RegularExpressions.Regex("AI result rejected:"));
                    request.Completion.SetResult(rejected);
                }

                completed++;
                yield return WaitFor(() => control.Finished == completed);
                Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1), failure);
                Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.White));
                Assert.That(game.IsAiRecovery, Is.True);
                Assert.That(BoardInput(game).interactable, Is.False);
                game.enabled = false;
                game.enabled = true;
                Assert.That(control.Requests.Count, Is.Zero, "Recovery must not automatically retry");
                Assert.That(Retry(game).gameObject.activeSelf, Is.True);
            }
        }


        // 새 대국 이후의 예전 완료 결과와 finally가 새 요청을 변경하지 않는지 확인
        [UnityTest]
        public IEnumerator P3RestartDiscardsLateResultWhileNewRequestWaits()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            game.TryPlayerMove(112);
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi old);
            Restart(game).onClick.Invoke();
            Assert.That(old.Token.IsCancellationRequested, Is.True);
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            game.TryPlayerMove(112);
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi current);
            old.Completion.SetResult(old.Prepared);
            yield return WaitFor(() => control.Finished == 1);
            Assert.That(game.IsPending, Is.True);
            Assert.That(Status(game), Is.EqualTo("AI가 생각 중…"));
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            Assert.That(current.Token.IsCancellationRequested, Is.False);
            current.Completion.SetResult(current.Prepared);
            yield return WaitFor(() => control.Finished == 2);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
        }


        // 비활성화와 재활성화 사이의 새 작업 및 늦은 완료 결과 격리
        [UnityTest]
        public IEnumerator P3DisableReenableUsesIndependentRequest()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            game.TryPlayerMove(112);
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi old);
            game.enabled = false;
            Assert.That(old.Token.IsCancellationRequested, Is.True);
            game.enabled = true;
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi current);
            old.Completion.SetResult(old.Prepared);
            yield return WaitFor(() => control.Finished == 1);
            Assert.That(game.IsPending, Is.True);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(1));
            current.Completion.SetResult(current.Prepared);
            yield return WaitFor(() => control.Finished == 2);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(2));
        }


        // 실제 씬 종료 후의 늦은 AI 결과가 새 씬의 게임과 UI에 영향 없는지 확인
        [UnityTest]
        public IEnumerator P3SceneExitDiscardsControlledLateResult()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            game.TryPlayerMove(112);
            yield return WaitFor(() => control.Requests.Count == 1);
            control.Requests.TryDequeue(out PendingAi old);
            yield return SceneManager.LoadSceneAsync("SampleScene");
            yield return null;
            var current = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            string message = Status(current);
            old.Completion.SetResult(old.Prepared);
            yield return WaitFor(() => control.Finished == 1);
            Assert.That(game == null, Is.True);
            Assert.That(old.Token.IsCancellationRequested, Is.True);
            Assert.That(current.Snapshot.MoveCount, Is.Zero);
            Assert.That(current.IsPending, Is.False);
            Assert.That(Status(current), Is.EqualTo(message));
            Assert.That(BoardInput(current).interactable, Is.True);
        }


        // 종료 착수 뒤 AI 미시작과 종료 상태의 모드 전환 확인
        [UnityTest]
        public IEnumerator P3HumanWinDoesNotStartAi()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            var control = new ControlledAi(game);
            ModeToggle(game).isOn = true;
            var board = new GomokuBoard();

            foreach (int move in new[] { 112, 0, 113, 2, 114, 4, 115, 6 })
            {
                Assert.That(board.TryPlay(move), Is.EqualTo(MoveVerdict.Legal));
            }

            SetField(game, "board", board);
            game.TryPlayerMove(116);
            yield return FinishMove(game);
            Assert.That(game.Snapshot.Outcome, Is.EqualTo(GameOutcome.BlackWin));
            Assert.That(control.Requests.Count, Is.Zero);
            game.TryPlayerMove(118);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(9));
            Assert.That(ModeToggle(game).interactable, Is.True);
            ModeToggle(game).isOn = false;
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
            Assert.That(game.PlayAgainstAi, Is.False);
        }


        // Unity 작업 완료 시간과 요청부터 적용까지의 시간을 분리 측정
        [UnityTest]
        [Timeout(180000)]
        public IEnumerator StageSevenTimedMeasurements()
        {
            var game = UnityEngine.Object.FindFirstObjectByType<GomokuGame>();
            ModeToggle(game).isOn = true;
            var middle = new GomokuBoard();

            // 고정 합법 중반 입력의 정확한 착수 순서 보존
            foreach (int move in new[] { 112, 113, 97, 127, 98, 126, 81, 141, 95, 129, 65 })
            {
                Assert.That(middle.TryPlay(move), Is.EqualTo(MoveVerdict.Legal));
            }

            var cells = new byte[225];

            for (int index = 0; index < cells.Length; index++)
            {
                cells[index] = (byte)((index % 15 + 2 * (index / 15)) % 4 < 2 ? Stone.Black : Stone.White);
            }

            foreach (int gap in new[] { 37, 73, 103, 115, 147, 199 })
            {
                cells[gap] = 0;
            }

            var dense = (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { cells, Stone.White });
            var boards = new[] { new GomokuBoard(), middle, dense };
            string[] names = { "empty", "middle", "dense4107" };
            TestContext.WriteLine("BENCH Unity=" + Application.unityVersion + " OS=" + SystemInfo.operatingSystem +
                " CPU=" + SystemInfo.processorType + " editor=" + Application.isEditor +
                " target=1800 maximum=2000 depth=16 Selective AlphaBeta Tactical TT=OFF maxNodes/maxChecks=long.MaxValue");

            for (int fixture = 0; fixture < boards.Length; fixture++)
            {
                // 각 입력의 첫 호출 한 번과 준비 한 번 및 준비 후 다섯 표본
                for (int sample = -1; sample <= 5; sample++)
                {
                    string label = sample == -1 ? "cold-first-fixture" : sample == 0 ? "warmup" : "warm" + sample;
                    GomokuBoard input = boards[fixture].Clone();
                    string position = "";

                    for (int cell = 0; cell < 225; cell++)
                    {
                        position += (int)input[cell];
                    }

                    TimedSearchResult result = default;
                    double worker = 0;
                    double applied = -1;
                    string stop = "";

                    if (fixture == 0)
                    {
                        // 빈 보드는 사람 흑 차례이므로 Core 작업만 측정하고 적용 시간은 해당 없음
                        Task task = Task.Run(() =>
                        {
                            var ai = new GomokuAI();
                            var watch = System.Diagnostics.Stopwatch.StartNew();
                            result = ai.FindTimedMove(input, useVcf: false, useVct: false, useTacticalExtension: false);
                            worker = watch.Elapsed.TotalMilliseconds;
                            stop = (string)typeof(GomokuAI).GetProperty("TimedStopReason", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ai);
                        });
                        yield return WaitFor(() => task.IsCompleted);
                        Assert.That(task.IsFaulted, Is.False);
                    }
                    else
                    {
                        // 실제 Runtime 작업과 적용 경로에서 메인 스레드 대기 지연까지 측정
                        game.enabled = false;
                        SetField(game, "board", input);
                        bool measured = false;
                        Func<GomokuBoard, CancellationToken, Task<TimedSearchResult>> work = (snapshot, token) =>
                        {
                            var ai = new GomokuAI();
                            TimedSearchResult value = ai.FindTimedMove(snapshot, token, useVcf: false, useVct: false, useTacticalExtension: false);
                            stop = (string)typeof(GomokuAI).GetProperty("TimedStopReason", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(ai);
                            return Task.FromResult(value);
                        };
                        SetField(game, "aiWork", work);
                        SetField(game, "aiMeasured", (Action<TimedSearchResult, double, double>)((value, workMs, applyMs) =>
                        {
                            result = value;
                            worker = workMs;
                            applied = applyMs;
                            measured = true;
                        }));
                        game.enabled = true;
                        yield return WaitFor(() => measured);
                        Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
                        Assert.That(game.IsAiRecovery, Is.False);
                    }

                    Assert.That(result.Status, Is.EqualTo(SearchStatus.Completed));
                    TestContext.WriteLine("BENCH fixture=" + names[fixture] + " sample=" + label + " workerMs=" + worker.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) +
                        " requestApplyMs=" + applied.ToString("F4", System.Globalization.CultureInfo.InvariantCulture) +
                        " status=" + result.Status + " depth=" + result.CompletedDepth + " nodes=" + result.Nodes +
                        " fallback=" + (result.CompletedDepth == 0) + " stop=" + stop + " move=" + result.Move +
                        " side=" + input.SideToMove + " cells=" + position);
                }
            }
        }


        // 막을 수 없는 사삼의 실제 게임 종료와 보드 보존 확인
        [UnityTest]
        public IEnumerator BlackAiResignsAgainstProvenFourThree()
        {
            var game = Object.FindFirstObjectByType<GomokuGame>();
            ModeToggle(game).isOn = true;
            game.enabled = false;
            SetField(game, "playerColor", Stone.White);

            // 가로 사의 유일 차단 뒤 다른 방향의 열린 삼으로 강제승하는 합성 국면
            var cells = BlackLossFixture(blockLeft: true);
            for (int y = 4; y <= 6; y++)
            {
                cells[y * GomokuBoard.Size + 10] = (byte)Stone.White;
            }

            var input = BlackTurn(cells);
            SetField(game, "board", input);
            game.enabled = true;
            yield return FinishMove(game);
            Assert.That(game.Snapshot.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount));
            Assert.That(game.Snapshot.Version, Is.EqualTo(input.Version + 1));
            var final = game.Snapshot;

            for (int i = 0; i < GomokuBoard.CellCount; i++)
            {
                Assert.That(final[i], Is.EqualTo(input[i]));
            }
            Assert.That(game.IsAiRecovery, Is.False);
            Assert.That(BoardInput(game).interactable, Is.False);
            Assert.That(Status(game), Does.Contain("기권"));
            Assert.That(input.Outcome, Is.EqualTo(GameOutcome.Ongoing));
        }


        // 양끝 사와 차단 가능 국면 및 예산 종료 구분 확인
        [UnityTest]
        public IEnumerator BlackResignationRequiresProof()
        {
            var ai = new GomokuAI();
            var losing = BlackTurn(BlackLossFixture(blockLeft: false));
            var proven = ai.FindTimedMove(losing, allowBlackResignation: true);
            Assert.That(proven.Status, Is.EqualTo(SearchStatus.ForcedLoss));
            Assert.That(proven.Move, Is.EqualTo(-1));
            Assert.That(proven.NextBoard.Outcome, Is.EqualTo(GameOutcome.WhiteWin));

            var timeout = ai.FindTimedMove(losing, maxChecks: 1, allowBlackResignation: true);
            Assert.That(timeout.Status, Is.EqualTo(SearchStatus.Unresolved));
            var cancelled = ai.FindTimedMove(losing, new CancellationToken(true), allowBlackResignation: true);
            Assert.That(cancelled.Status, Is.EqualTo(SearchStatus.Cancelled));

            var blockable = BlackTurn(BlackLossFixture(blockLeft: true));
            var defense = ai.FindTimedMove(blockable, useVcf: false, useVct: false, allowBlackResignation: true);
            Assert.That(defense.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(defense.Move, Is.EqualTo(8 * GomokuBoard.Size + 7));

            var winCells = BlackLossFixture(blockLeft: false);
            for (int x = 1; x <= 4; x++)
            {
                winCells[GomokuBoard.Size + x] = (byte)Stone.Black;
            }

            var counter = ai.FindTimedMove(BlackTurn(winCells), allowBlackResignation: true);
            Assert.That(counter.Status, Is.EqualTo(SearchStatus.Completed));
            Assert.That(counter.NextBoard.Outcome, Is.EqualTo(GameOutcome.BlackWin));
            yield return null;
        }


        // 가로 사 합성 국면의 양쪽 또는 단일 완성점 구성
        private static byte[] BlackLossFixture(bool blockLeft)
        {
            var cells = new byte[GomokuBoard.CellCount];
            cells[0] = (byte)Stone.Black;
            cells[GomokuBoard.Center] = (byte)Stone.Black;

            for (int x = 3; x <= 6; x++)
            {
                cells[8 * GomokuBoard.Size + x] = (byte)Stone.White;
            }

            if (blockLeft)
            {
                cells[8 * GomokuBoard.Size + 2] = (byte)Stone.Black;
            }

            // 실제 수순 대신 흑 차례 검증용 판 반환
            return cells;
        }


        // 합성 보드만 기존 참조 진입점으로 구성
        private static GomokuBoard BlackTurn(byte[] cells) =>
            (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { cells, Stone.Black });


        // 실제 엔진이 증명한 백 VCF 한 수의 씬 적용과 종료 확인
        [UnityTest]
        public IEnumerator VcfResultAppliesOneWhiteStoneInScene()
        {
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            ModeToggle(game).isOn = true;
            game.enabled = false;
            // 흑 0,0 / 백 3,7~6,7 / 백 차례의 한 수 승리 합성 국면
            var cells = new byte[225];
            cells[0] = (byte)Stone.Black;

            for (int x = 3; x <= 6; x++)
            {
                cells[7 * 15 + x] = (byte)Stone.White;
            }

            var input = (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { cells, Stone.White });
            SetField(game, "board", input);
            TimedSearchResult observed = default;
            bool measured = false;
            SetField(game, "aiMeasured", (Action<TimedSearchResult, double, double>)((value, work, applied) =>
            {
                observed = value;
                measured = true;
            }));
            game.enabled = true;
            yield return WaitFor(() => measured);
            Assert.That(observed.Source, Is.EqualTo(TimedMoveSource.VcfWin));
            Assert.That(observed.CompletedDepth, Is.Zero);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
            Assert.That(game.Snapshot[observed.Move], Is.EqualTo(Stone.White));
            Assert.That(game.Snapshot.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.Black));
            game.TryPlayerMove(1);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
        }


        // 제한 방어 출처의 확정 보드를 실제 백 AI 턴에 한 번 적용
        [UnityTest]
        public IEnumerator TacticalDefenseAppliesOneWhiteStoneInScene()
        {
            // 0-based 복합 합성 열린 삼, 백 차례와 완료 깊이 1의 재현 조건
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            ModeToggle(game).isOn = true;
            game.enabled = false;
            var cells = new byte[225];

            foreach (int index in new[] { 110, 111, 112, 32, 48, 56, 72 })
            {
                cells[index] = (byte)Stone.Black;
            }

            foreach (int index in new[] { 144, 160, 50, 78, 40, 152 })
            {
                cells[index] = (byte)Stone.White;
            }

            var input = (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { cells, Stone.White });
            SetField(game, "board", input);
            TimedSearchResult observed = default;
            bool measured = false;
            SetField(game, "aiMeasured", (Action<TimedSearchResult, double, double>)((value, work, applied) =>
            {
                observed = value;
                measured = true;
            }));
            SetField(game, "aiWork", (Func<GomokuBoard, CancellationToken, Task<TimedSearchResult>>)((snapshot, token) =>
                Task.Run(() => new GomokuAI().FindTimedMove(snapshot, token, maxDepth: 1), token)));
            game.enabled = true;
            yield return WaitFor(() => measured);

            // 일반 완료 깊이가 없는 방어도 기존 확정 보드 적용 계약 유지
            Assert.That(observed.Source, Is.EqualTo(TimedMoveSource.TacticalDefense));
            Assert.That(observed.CompletedDepth, Is.Zero);
            Assert.That(observed.Move, Is.EqualTo(109).Or.EqualTo(113));
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
            Assert.That(game.Snapshot[observed.Move], Is.EqualTo(Stone.White));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.Black));
            Assert.That(game.Snapshot.Outcome, Is.EqualTo(GameOutcome.Ongoing));
            game.StartGame();
            yield return null;
            Assert.That(game.Snapshot.MoveCount, Is.Zero);
        }


        // 실제 엔진이 증명한 백 VCT 한 수의 씬 적용과 종료 확인
        [UnityTest]
        public IEnumerator VctResultAppliesOneWhiteStoneInScene()
        {
            GomokuGame game = Object.FindFirstObjectByType<GomokuGame>();
            ModeToggle(game).isOn = true;
            game.enabled = false;
            // 흑 0,0 / 백 3,7~6,7 / 백 차례의 한 수 승리 합성 국면
            var cells = new byte[225];
            cells[0] = (byte)Stone.Black;

            for (int x = 3; x <= 6; x++)
            {
                cells[7 * 15 + x] = (byte)Stone.White;
            }

            var input = (GomokuBoard)typeof(GomokuBoard).GetMethod("FromPosition", BindingFlags.Static | BindingFlags.NonPublic)
                .Invoke(null, new object[] { cells, Stone.White });
            SetField(game, "board", input);
            TimedSearchResult observed = default;
            bool measured = false;
            SetField(game, "aiMeasured", (Action<TimedSearchResult, double, double>)((value, work, applied) =>
            {
                observed = value;
                measured = true;
            }));
            SetField(game, "aiWork", (Func<GomokuBoard, CancellationToken, Task<TimedSearchResult>>)((snapshot, token) =>
                Task.Run(() => new GomokuAI().FindTimedMove(snapshot, token, useVcf: false), token)));
            game.enabled = true;
            yield return WaitFor(() => measured);
            Assert.That(observed.Source, Is.EqualTo(TimedMoveSource.VctWin));
            Assert.That(observed.CompletedDepth, Is.Zero);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
            Assert.That(game.Snapshot[observed.Move], Is.EqualTo(Stone.White));
            Assert.That(game.Snapshot.Outcome, Is.EqualTo(GameOutcome.WhiteWin));
            Assert.That(game.Snapshot.SideToMove, Is.EqualTo(Stone.Black));
            game.TryPlayerMove(1);
            Assert.That(game.Snapshot.MoveCount, Is.EqualTo(input.MoveCount + 1));
        }


        // 실제 씬의 입력 컴포넌트 조회
        private static Toggle ModeToggle(GomokuGame game) => game.transform.Find("Canvas/Sidebar/PlayAgainstAiToggle").GetComponent<Toggle>();


        // 씬에 배치된 플레이어 돌 선택 버튼 조회
        private static GameObject ColorButton(GomokuGame game, string name) =>
            game.transform.Find("Canvas/Sidebar/" + name).gameObject;


        // 현재 상태 문구 조회
        private static string Status(GomokuGame game) => game.transform.Find("Canvas/Sidebar/TurnCard/Status").GetComponent<Text>().text;


        // 보드 입력 소유 상태 조회
        private static CanvasGroup BoardInput(GomokuGame game) => game.GetComponentInChildren<CanvasGroup>();


        // 재시도 조작 참조 조회
        private static Button Retry(GomokuGame game) => game.transform.Find("Canvas/Sidebar/TurnCard/Retry").GetComponent<Button>();


        // 새 대국 조작 참조 조회
        private static Button Restart(GomokuGame game) => game.transform.Find("Canvas/Sidebar/TurnCard/Restart").GetComponent<Button>();


        // 지정 교차점의 실제 씬 오브젝트 조회
        private static GameObject Cell(GomokuGame game, string path) => game.transform.Find("Canvas/BoardPanel/Board/Intersections/" + path).gameObject;


        // 실제 EventSystem 레이캐스트의 최상단 오브젝트로 포인터 클릭 전달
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
            Assert.That(hits.Count, Is.GreaterThan(0), target.name + " screen=" + Screen.width + "x" + Screen.height + " point=" + pointer.position);
            Assert.That(hits[0].gameObject, Is.EqualTo(target));
            ExecuteEvents.Execute(target, pointer, ExecuteEvents.pointerClickHandler);
        }


        // 비공개 연결점에만 테스트 제어 전달
        private static void SetField(GomokuGame game, string name, object value)
        {
            typeof(GomokuGame).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(game, value);
        }


        // 완료 신호 순서를 프레임 단위로 기다리는 테스트 마감
        private static IEnumerator WaitFor(Func<bool> ready)
        {
            float end = Time.realtimeSinceStartup + 5f;

            while (!ready() && Time.realtimeSinceStartup < end)
            {
                yield return null;
            }

            Assert.That(ready(), Is.True, "Controlled operation did not reach its signal");
        }


        /// <summary>
        /// 작업 스레드의 결과 반환 순서와 취소 관찰을 제어하는 요청
        /// </summary>
        private sealed class PendingAi
        {
            // 독립 보드와 실제 엔진의 기본수 및 외부 완료 신호
            internal GomokuBoard Snapshot;
            internal CancellationToken Token;
            internal TimedSearchResult Prepared;
            internal readonly TaskCompletionSource<TimedSearchResult> Completion = new TaskCompletionSource<TimedSearchResult>(TaskCreationOptions.RunContinuationsAsynchronously);
        }


        /// <summary>
        /// 실제 엔진의 확정 결과와 작업 완료 시점만 분리하는 테스트 연결
        /// </summary>
        private sealed class ControlledAi
        {
            // 작업 스레드 요청 전달과 메인 스레드 finally 관찰
            internal readonly ConcurrentQueue<PendingAi> Requests = new ConcurrentQueue<PendingAi>();
            internal int Finished;

            // 비직렬화 연결점만 교체하고 실제 모드와 게임 적용 경로 유지
            internal ControlledAi(GomokuGame game)
            {
                Func<GomokuBoard, CancellationToken, Task<TimedSearchResult>> work = (snapshot, token) =>
                {
                    var pending = new PendingAi
                    {
                        Snapshot = snapshot,
                        Token = token,
                        Prepared = new GomokuAI().FindTimedMove(snapshot, targetMilliseconds: 0, useVct: false, useTacticalExtension: false)
                    };
                    Requests.Enqueue(pending);
                    return pending.Completion.Task;
                };
                SetField(game, "aiWork", work);
                SetField(game, "aiFinished", (Action<long>)(request => Finished++));
            }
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
