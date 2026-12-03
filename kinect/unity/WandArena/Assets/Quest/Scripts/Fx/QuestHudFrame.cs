using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// A frame for a HUD panel, drawn from one cell of the HUD skin's atlas (T_QFxHud, painted by the editor
    /// script QuestHudSkin) as a "nine-slice": the cell's four corners keep their size, its edges stretch along
    /// the panel's sides, and its middle fills the rest. So one small picture frames a panel of any size, and
    /// the frame follows whatever size the gameplay gives the panel.
    /// </summary>
    [RequireComponent(typeof(CanvasRenderer))]
    public class QuestHudFrame : MaskableGraphic
    {
        [Tooltip("The HUD skin's atlas.")]
        public Texture2D atlas;
        [Tooltip("The cell in the atlas, in pixels (x, y from the lower left; width, height).")]
        public Rect cell = new Rect(0f, 0f, 128f, 128f);
        [Tooltip("How much of the cell's left, bottom, right and top is corner (pixels).")]
        public Vector4 border = new Vector4(40f, 40f, 40f, 40f);
        [Tooltip("Size of one atlas pixel on the canvas.")]
        public float scale = 1f;

        public override Texture mainTexture => atlas != null ? atlas : s_WhiteTexture;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            if (atlas == null) return;
            Rect r = GetPixelAdjustedRect();
            // A panel smaller than its corners: shrink the corners rather than let them overlap.
            float fit = Mathf.Min(scale, r.width / Mathf.Max(border.x + border.z, 1f), r.height / Mathf.Max(border.y + border.w, 1f));
            float[] x = { r.xMin, r.xMin + border.x * fit, r.xMax - border.z * fit, r.xMax };
            float[] y = { r.yMin, r.yMin + border.y * fit, r.yMax - border.w * fit, r.yMax };
            float[] u = { cell.xMin, cell.xMin + border.x, cell.xMax - border.z, cell.xMax };
            float[] v = { cell.yMin, cell.yMin + border.y, cell.yMax - border.w, cell.yMax };
            Color32 tint = color;
            for (int row = 0; row < 3; row++)
                for (int column = 0; column < 3; column++)
                {
                    if (x[column + 1] - x[column] <= 0f || y[row + 1] - y[row] <= 0f) continue;
                    int first = vh.currentVertCount;
                    for (int corner = 0; corner < 4; corner++)
                    {
                        // Corners in the order lower left, upper left, upper right, lower right.
                        int cx = column + (corner >= 2 ? 1 : 0), cy = row + (corner == 1 || corner == 2 ? 1 : 0);
                        vh.AddVert(new Vector3(x[cx], y[cy]), tint, new Vector2(u[cx] / atlas.width, v[cy] / atlas.height));
                    }
                    vh.AddTriangle(first, first + 1, first + 2);
                    vh.AddTriangle(first, first + 2, first + 3);
                }
        }
    }
}
