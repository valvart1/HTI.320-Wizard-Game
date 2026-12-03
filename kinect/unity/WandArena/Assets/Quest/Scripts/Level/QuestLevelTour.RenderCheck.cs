using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The render check of the swap on the landing (QUEST-SPEC-ACTS-2-3.md 8.3 points 3-5). QuestLevelTour.RenderCheck
    /// renders a view twice in one frame (so time stands still and no particle moves between the two pictures; the
    /// pictures are 1280 x 720, dithering and ambient occlusion off) and fails if a pixel differs by more than 2 of
    /// 255. For the climb's views (swapCheck) the second picture is the state after the swap: rooms 1-3 off and 6-7 on
    /// (the shot's renderCheck objects) and, here, the moon set for the yard (no cookie, its colour, intensity and
    /// direction, real shadows at 45 m and 2 cascades), as FX's QuestLighting sets them at RoomsSwapped(2). The far clip
    /// is not switched: changing it alone moves the depth buffer's steps, so a few pixels where two stones touch change
    /// colour anywhere in any room (no room shows through); FX sets the outdoor far clip when the gate opens instead. The stair and the gate chamber are on their own rendering layer, so none of it may show.
    /// If this check cannot pass, the fallback is a 0.4 s dip to black on the landing (data, GAMEPLAY).
    /// </summary>
    public partial class QuestLevelTour
    {
        partial void RenderCheckSwitch(QuestTourShot shot, bool switched)
        {
            if (shot == null || !shot.swapCheck) return;
            if (checkMode == "moonlight" || checkMode == "shadowcfg")
            {
                // Diagnosis: only the moon's light (colour, intensity, direction, cookie), or only the pipeline's shadow settings.
                var urp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline as UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset;
                float distance = urp != null ? urp.shadowDistance : 0f;
                int cascades = urp != null ? urp.shadowCascadeCount : 1;
                float far = viewCamera != null ? viewCamera.farClipPlane : 0f;
                Light moon = level.moon;
                Color colour = moon != null ? moon.color : Color.white;
                float intensity = moon != null ? moon.intensity : 0f;
                Quaternion turn = moon != null ? moon.transform.rotation : Quaternion.identity;
                Texture cookie = moon != null ? moon.cookie : null;
                ApplyMoon(switched);
                if (checkMode == "moonlight")
                {
                    if (urp != null) { urp.shadowDistance = distance; urp.shadowCascadeCount = cascades; }
                    if (viewCamera != null) viewCamera.farClipPlane = far;
                }
                else if (moon != null)
                {
                    moon.color = colour;
                    moon.intensity = intensity;
                    moon.transform.rotation = turn;
                    moon.cookie = cookie;
                    if (viewCamera != null) viewCamera.farClipPlane = far;
                }
                return;
            }
            // The moon and the pipeline's shadows as at RoomsSwapped(2); the far clip stays (FX sets the outdoor far clip
            // when the gate opens, not at the swap: a far clip change alone flips the depth test's winner on a few pixels
            // where stones touch, everywhere in the picture).
            float keepFar = viewCamera != null ? viewCamera.farClipPlane : 0f;
            ApplyMoon(switched);
            if (viewCamera != null) viewCamera.farClipPlane = keepFar;
        }

        private static string checkMode;
        private static GameObject nothing;

        /// <summary>
        /// A diagnosis of the swap's check (-quest-check-mode none|rooms|moon): only that part is switched for the
        /// second picture ('none' switches an empty object: the two pictures of one frame must then be equal).
        /// </summary>
        private void DiagnoseSwapCheck(QuestTourShot shot)
        {
            if (!shot.swapCheck && checkMode == null) return;
            if (checkMode == null)
            {
                string[] args = System.Environment.GetCommandLineArgs();
                int i = System.Array.IndexOf(args, "-quest-check-mode");
                checkMode = i >= 0 && i + 1 < args.Length ? args[i + 1] : "";
            }
            if (checkMode == "" || !shot.swapCheck) return;
            if (nothing == null) nothing = new GameObject("RenderCheckNothing");
            if (checkMode != "rooms") shot.renderCheck = new[] { nothing };
            shot.swapCheck = checkMode == "moon" || checkMode == "moonlight" || checkMode == "shadowcfg";
        }
    }
}
