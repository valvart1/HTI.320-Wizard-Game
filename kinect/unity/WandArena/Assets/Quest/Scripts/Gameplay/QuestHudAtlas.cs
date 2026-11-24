using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The layout of the HUD's icon atlas, Assets/Quest/Textures/Gameplay/T_QGestureIcons.png (painted by the
    /// editor script QuestGestureIcons): 4 x 4 cells of 128 px, white line art with the shape in alpha, so a
    /// RawImage's colour tints it.
    ///   row 1   the four gesture movements, in the order of the arena's glyph cells
    ///           (ArenaAssets.SpellGlyph: 0 thrust, 1 circle, 2 zigzag, 3 swipe up)
    ///   row 2   4 pointer ring, 5 filled pip, 6 empty pip, 7 soft glow
    ///   row 3   8 the sideways swipe (swipe_side: ready for the Shield's switch, 2.3), 9 the keypad,
    ///           10 the box on its stand (the code door's card), 11 an arrow (the box's side; turned for the wand cues)
    ///   row 4   12 a computer keyboard (the code door without a keypad: the code is typed on the keyboard)
    /// </summary>
    public static class QuestHudAtlas
    {
        public const int Columns = 4, Rows = 4, CellPixels = 128;
        public const int Width = Columns * CellPixels, Height = Rows * CellPixels;

        public const int PointerRing = 4, PipDone = 5, PipOpen = 6, Glow = 7;
        public const int SwipeSide = 8, Keypad = 9, Box = 10, Arrow = 11;
        public const int Keyboard = 12;

        /// <summary>The icon cell of a gesture (WandInput's name), -1 if the gesture has no icon.</summary>
        public static int GestureCell(string gesture)
        {
            if (string.Equals(gesture, "swipe_side", System.StringComparison.OrdinalIgnoreCase)) return SwipeSide;
            return ArenaAssets.SpellGlyph(gesture);     // 0..3, the same order as the arena's rune atlas
        }

        /// <summary>The cell's rectangle in texture coordinates, for RawImage.uvRect. Cells 0..3 are the top row.</summary>
        public static Rect Uv(int cell)
        {
            if (cell < 0) cell = Glow;
            int column = cell % Columns, row = Rows - 1 - cell / Columns;
            return new Rect(column / (float)Columns, row / (float)Rows, 1f / Columns, 1f / Rows);
        }

        /// <summary>The cell's lower-left corner in pixels (for the painter).</summary>
        public static Vector2Int Origin(int cell)
        {
            int column = cell % Columns, row = Rows - 1 - cell / Columns;
            return new Vector2Int(column * CellPixels, row * CellPixels);
        }
    }
}
