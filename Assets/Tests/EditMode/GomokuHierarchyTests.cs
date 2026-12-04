using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

namespace EliteGomoku.Tests
{
    /// <summary>
    /// Play 이전 씬에 저장된 그래픽과 직렬화 참조 검증
    /// </summary>
    public sealed class GomokuHierarchyTests
    {
        // 실제 씬을 격리해서 열고 미리 배치된 UI 확인
        [Test]
        public void GraphicsAndReferencesAreSavedInScene()
        {
            // 현재 편집 중인 씬을 보존하는 프리뷰 씬 사용
            var scene = EditorSceneManager.OpenPreviewScene("Assets/Scenes/SampleScene.unity");

            try
            {
                GomokuGame game = null;

                foreach (GameObject root in scene.GetRootGameObjects())
                {
                    if (root.TryGetComponent(out GomokuGame candidate))
                    {
                        game = candidate;
                    }
                }

                Assert.That(game, Is.Not.Null);
                Assert.That(game.GetComponent<UnityEngine.UIElements.UIDocument>(), Is.Null);
                Transform canvas = game.transform.Find("Canvas");
                Assert.That(canvas.GetComponent<Canvas>(), Is.Not.Null);
                Assert.That(canvas.GetComponent<GraphicRaycaster>(), Is.Not.Null);
                Assert.That(canvas.Find("BoardPanel/Board/Grid").childCount, Is.EqualTo(30));
                Assert.That(canvas.Find("BoardPanel/Board/Coordinates").childCount, Is.EqualTo(30));
                Assert.That(canvas.Find("BoardPanel/Board/StarPoints").childCount, Is.EqualTo(5));
                Assert.That(canvas.GetComponentsInChildren<Button>(true).Length, Is.EqualTo(227));
                Assert.That(game.GetComponentInChildren<EventSystem>().GetComponent<InputSystemUIInputModule>(), Is.Not.Null);

                // 각 착수 칸과 돌의 Inspector 참조 및 빈 칸 초기 상태 검증
                var serialized = new SerializedObject(game.GetComponent<GomokuView>());

                foreach (string field in new[] { "intersections", "stones", "highlights" })
                {
                    SerializedProperty array = serialized.FindProperty(field);
                    Assert.That(array.arraySize, Is.EqualTo(225), field);

                    for (int index = 0; index < array.arraySize; index++)
                    {
                        Assert.That(array.GetArrayElementAtIndex(index).objectReferenceValue, Is.Not.Null, field + index);
                    }
                }

                foreach (string field in new[] { "boardInput", "lastMoveMarker", "status", "turn", "moves", "lastMove", "retry", "restart" })
                {
                    Assert.That(serialized.FindProperty(field).objectReferenceValue, Is.Not.Null, field);
                }

                for (int y = 0; y < 15; y++)
                {
                    for (int x = 0; x < 15; x++)
                    {
                        string path = "BoardPanel/Board/Intersections/Row" + (y + 1).ToString("D2") + "/" + (char)('A' + x) + (y + 1);
                        Transform cell = canvas.Find(path);
                        Assert.That(cell.GetComponent<Button>(), Is.Not.Null, path);
                        Assert.That(cell.Find("Stone").gameObject.activeSelf, Is.False, path);
                    }
                }
            }
            finally
            {
                // 성공 및 실패 모두에서 프리뷰 씬 해제
                EditorSceneManager.ClosePreviewScene(scene);
            }
        }
    }
}
