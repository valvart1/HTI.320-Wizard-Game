using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

namespace WandQuest
{
    /// <summary>Act III's state of a tour view (QuestLevelTour.Act3.cs): rooms, the act's light, the boss's pose, the portcullis, the dawn.</summary>
    public partial class QuestTourShot
    {
        [Header("Acts II and III (QuestLevelTour.Act3.cs)")]
        [Tooltip("The first room that is switched on (-1 = room 0, as ShowRoomsUpTo(lastRoom)).")]
        public int firstRoom = -1;
        [Tooltip("Whose ambient light and fog show (1-3). 3: also the yard's moon (real shadows, 45 m, 2 cascades) and the outdoor far clip.")]
        public int act = 1;
        [Tooltip("The boss (QuestLevel.dragon): the clip to show (empty = no boss) and where in it (0..1), at a dragon anchor plus an offset in metres.")]
        public string bossClip = "";
        public float bossTime;
        public string bossAt = "";
        public Vector3 bossOffset;
        [Tooltip("The portcullis down on the dragon's shoulders (at PortcullisDown), its chains snapped.")]
        public bool portcullisDown;
        [Tooltip("The dawn in the cave: DawnLight, the final glows and DawnSky at full, the act's restored ambient light.")]
        public bool dawn;
    }

    public partial class QuestLevelTour
    {
        [Header("Act III (set by the level's scene builder)")]
        [Tooltip("The portcullis' chains (hidden when it is down).")]
        public GameObject portcullisChains;
        [Tooltip("The final lights' full intensities (QuestLevel.finalLights), saved by the scene build: FX switches them to 0 before the tour's first view.")]
        public float[] finalLightFull = new float[0];

        private bool act3Ready;
        private Vector3 portcullisHome;
        private float moonActIIntensity = -1f;

        partial void ApplyAct3(QuestTourShot shot)
        {
            QuestTarget portcullis = level.TargetFor(QuestStage.DragonPortcullis);
            if (!act3Ready)
            {
                act3Ready = true;
                if (portcullis != null) portcullisHome = portcullis.transform.position;
            }
            if (shot.firstRoom >= 0) level.ShowRooms(shot.firstRoom, shot.lastRoom);
            // The Shades are full's (not in this build's views): hidden in Act III's views.
            foreach (QuestTarget t in level.targets)
                if (t != null && t.enemy != QuestEnemyKind.None && shot.act >= 3) t.gameObject.SetActive(false);

            // The act's ambient light and fog: Act III's 'lit' is the dark cave, which comes up as the camera walks in.
            if (shot.act >= 2)
            {
                float lit = shot.act >= 3 ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(104f, 111f, shot.position.z)) : (shot.lit ? 1f : 0f);
                level.ApplyLighting(shot.act, lit, shot.dawn ? 1f : 0f);
            }
            ApplyMoon(shot.act >= 3 || shot.yardMoon);     // yardMoon: Act II's views after the swap (QuestLevelTour.Act2.cs)

            // The boss in one moment of a clip.
            Transform boss = level.dragon;
            if (boss != null)
            {
                bool show = !string.IsNullOrEmpty(shot.bossClip);
                boss.gameObject.SetActive(show);
                if (show)
                {
                    Transform at = level.Anchor(shot.bossAt);
                    if (at != null) boss.SetPositionAndRotation(at.position + shot.bossOffset, at.rotation);
                    QuestDragonModel model = QuestDragonModel.Use(boss, false);
                    if (model != null && model.animator != null)
                    {
                        model.animator.speed = 1f;
                        model.animator.Play(shot.bossClip, 0, Mathf.Clamp01(shot.bossTime));
                        model.animator.Update(0f);
                        model.animator.speed = 0f;
                    }
                }
            }

            // The portcullis.
            if (portcullis != null)
            {
                Transform down = level.Anchor(QuestNames.PortcullisDown);
                portcullis.transform.position = shot.portcullisDown && down != null ? down.position : portcullisHome;
            }
            if (portcullisChains != null) portcullisChains.SetActive(!shot.portcullisDown);

            // The dawn.
            Light[] finals = level.finalLights ?? new Light[0];
            for (int i = 0; i < finals.Length; i++)
            {
                if (finals[i] == null) continue;
                finals[i].enabled = shot.dawn;
                finals[i].intensity = shot.dawn && i < finalLightFull.Length ? finalLightFull[i] : 0f;
            }
            foreach (Renderer glow in level.finalGlows ?? new Renderer[0])
            {
                if (glow == null) continue;
                glow.SetPropertyBlock(null);
                glow.enabled = shot.dawn;
            }
            Transform sky = level.Anchor(QuestNames.DawnSky);
            Renderer skyCard = sky != null ? sky.GetComponent<Renderer>() : null;
            if (skyCard != null)
            {
                // At the dawn the card shows its own full colour (as FX's QuestDawnFx brings it up to); at night it is off
                // and the night's card (DawnSkyNight, always on) shows the sky.
                skyCard.SetPropertyBlock(null);
                skyCard.enabled = shot.dawn;
            }
        }

        /// <summary>The yard's moon (as FX's QuestLighting sets it at RoomsSwapped(2)) or Act I's, with the far clip and the shadows.</summary>
        private void ApplyMoon(bool yard)
        {
            Light moon = level.moon;
            if (moon == null) return;
            MoonBeams beams = moon.GetComponent<MoonBeams>();
            if (moonActIIntensity < 0f) moonActIIntensity = beams != null ? beams.moonIntensity : moon.intensity;
            QuestMoonState s = yard && level.moonYard.IsSet ? level.moonYard : level.moonActI;
            if (!s.IsSet) return;
            if (beams != null)
            {
                beams.moonIntensity = s.intensity;
                beams.moonColor = s.color;
            }
            moon.intensity = s.intensity;
            moon.color = s.color;
            moon.transform.rotation = s.rotation;
            moon.cookie = s.cookie;
            moon.shadows = s.shadows;
            moon.shadowStrength = s.shadowStrength;
            var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            if (urp != null)
            {
                urp.shadowDistance = yard ? 45f : 18f;
                urp.shadowCascadeCount = yard ? 2 : 1;
            }
            if (viewCamera != null) viewCamera.farClipPlane = yard ? level.farClipOutdoor : level.farClipIndoor;
        }
    }
}
