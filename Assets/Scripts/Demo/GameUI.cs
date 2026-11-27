using UnityEngine;

namespace SliceDemo
{
    public class GameUI : MonoBehaviour
    {
        public SliceController sliceController;
        public bool showUI = false;

        private GUIStyle boxStyle;
        private GUIStyle labelStyle;
        private GUIStyle buttonStyle;

        private void OnGUI()
        {
            if (!showUI) return;

            InitStyles();

            GUILayout.BeginArea(new Rect(20, 20, 340, 140), boxStyle);
            GUILayout.Label("<b>SLICE AWAY - WATERMELON DEMO</b>", labelStyle);
            GUILayout.Space(4);
            GUILayout.Label($"Số mảnh hiện tại: {SliceableObject.ActiveObjects.Count}", labelStyle);
            GUILayout.Label("Kéo chuột qua quả dưa để cắt | Phím [R] để tạo lại", labelStyle);
            GUILayout.Space(6);

            if (GUILayout.Button("Tạo Quả Dưa Mới (R)", buttonStyle, GUILayout.Height(34)))
            {
                if (sliceController != null)
                    sliceController.RespawnWatermelon();
            }

            GUILayout.EndArea();
        }

        private void InitStyles()
        {
            if (boxStyle != null) return;

            boxStyle = new GUIStyle(GUI.skin.box);
            boxStyle.padding = new RectOffset(14, 14, 12, 12);

            labelStyle = new GUIStyle(GUI.skin.label);
            labelStyle.fontSize = 14;
            labelStyle.richText = true;
            labelStyle.normal.textColor = Color.white;

            buttonStyle = new GUIStyle(GUI.skin.button);
            buttonStyle.fontSize = 14;
            buttonStyle.fontStyle = FontStyle.Bold;
        }
    }
}
