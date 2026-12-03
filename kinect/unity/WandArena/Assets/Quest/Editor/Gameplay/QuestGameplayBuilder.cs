using System.Collections.Generic;
using UnityEngine;
using WandQuest;

/// <summary>
/// The gameplay objects of the quest scene, under Systems/Gameplay, with every reference wired (no script
/// searches the scene at runtime):
///   Director      QuestDirector (the rules) + QuestKeys (R, N) + QuestNoKinect (mouse and keys while the bridge has no Kinect)
///   Aim           QuestAim (is the wand on the target? writes QuestTarget.Highlight)
///   Plank         PlankController (the levitated plank)
///   CameraMover   QuestCameraMover (glides the CameraRig between the stations)
///   Dragon        QuestDragon (the young dragon: its moves, clips, fireballs and attack windows)
///   Keypad        QuestKeypad (the box's keypad: the code door's code and clock, the operator keys)
///   Arduino       QuestArduino (the box's commands: successes, SHOW, the code door, ward hits)
///   Autopilot     QuestAutopilot (does nothing unless started with -quest-autopilot)
///   TitleAudio    QuestTitleAudio (the title screen's music; QuestDirector.Title.cs)
///   Keeper        QuestNarrator (the Keeper's ten lines; the prologue and the holds wait for him)
///   Presenter     QuestPresenterOverlay (F1: the presenter's panel)
/// plus the HUD canvas (QuestHudBuilder) and the restart fade. F2 (QuestSceneSwitch) needs no object: it
/// creates itself when the game starts.
/// </summary>
public static class QuestGameplayBuilder
{
    public static void Build(QuestBuildContext q)
    {
        // The frame loads the spell table before the parts' asset steps; an import in any of them (here: the HUD
        // icons) lets Unity unload unused assets, and a ScriptableObject that was unloaded reads as null in C#.
        // Load it again from its path so the director, the HUD and the autopilot get a live table.
        if (q.events.spells == null) q.events.spells = QuestSceneBuilder.SpellTable();
        if (q.spells == null) q.spells = q.events.spells;

        Transform root = q.gameplayRoot;
        Camera camera = q.arena.mainCamera;

        var director = ArenaSceneBuilder.Child("Director", root).AddComponent<QuestDirector>();
        director.events = q.events;
        director.level = q.level;
        director.gameObject.AddComponent<QuestKeys>().director = director;
        director.gameObject.AddComponent<QuestNoKinect>();     // the mouse and keys play while the bridge has no Kinect

        var aim = ArenaSceneBuilder.Child("Aim", root).AddComponent<QuestAim>();
        aim.viewCamera = camera;
        aim.level = q.level;

        var plank = ArenaSceneBuilder.Child("Plank", root).AddComponent<PlankController>();
        plank.level = q.level;
        plank.viewCamera = camera;

        var mover = ArenaSceneBuilder.Child("CameraMover", root).AddComponent<QuestCameraMover>();
        mover.rig = q.arena.cameraRig;
        mover.level = q.level;

        var dragon = ArenaSceneBuilder.Child("Dragon", root).AddComponent<QuestDragon>();
        dragon.events = q.events;
        dragon.level = q.level;
        dragon.director = director;

        var keypad = ArenaSceneBuilder.Child("Keypad", root).AddComponent<QuestKeypad>();
        keypad.events = q.events;
        keypad.director = director;

        var arduino = ArenaSceneBuilder.Child("Arduino", root).AddComponent<QuestArduino>();
        arduino.events = q.events;
        arduino.keypad = keypad;

        var autopilot = ArenaSceneBuilder.Child("Autopilot", root).AddComponent<QuestAutopilot>();
        autopilot.events = q.events;
        autopilot.level = q.level;
        autopilot.director = director;
        autopilot.plank = plank;
        autopilot.viewCamera = camera;
        autopilot.keypad = keypad;
        autopilot.dragon = dragon;

        var titleAudio = ArenaSceneBuilder.Child("TitleAudio", root).AddComponent<QuestTitleAudio>();
        titleAudio.events = q.events;      // its 2D source is made at run time (none with -arena-mute)
        titleAudio.director = director;

        var narrator = ArenaSceneBuilder.Child("Keeper", root).AddComponent<QuestNarrator>();
        narrator.events = q.events;        // its 2D voice is made at run time (none with -arena-mute: the events still come)
        director.narrator = narrator;

        ArenaSceneBuilder.Child("Presenter", root).AddComponent<QuestPresenterOverlay>().director = director;

        director.aim = aim;
        director.plank = plank;
        director.mover = mover;
        director.dragon = dragon;
        director.keypad = keypad;
        director.fade = QuestHudBuilder.Fade();
        QuestHudBuilder.Build(q, director, aim, plank, QuestGestureIcons.Load(), keypad, dragon);

        Check(director, aim, plank, mover, autopilot, q);
    }

    /// <summary>Stops the build if a reference is missing: better a clear message now than a NullReference in the player.</summary>
    private static void Check(QuestDirector director, QuestAim aim, PlankController plank, QuestCameraMover mover, QuestAutopilot autopilot, QuestBuildContext q)
    {
        var missing = new List<string>();
        void Need(Object thing, string what) { if (thing == null) missing.Add(what); }
        Need(director.events, "director.events");
        Need(director.level, "director.level");
        Need(director.fade, "director.fade");
        Need(director.fade != null ? director.fade.image : null, "fade.image");
        Need(aim.viewCamera, "aim.viewCamera");
        Need(plank.viewCamera, "plank.viewCamera");
        Need(mover.rig, "mover.rig (the CameraRig)");
        Need(autopilot.viewCamera, "autopilot.viewCamera");
        Need(q.arena.hudCanvas, "the HUD canvas");
        Need(q.events.spells, "the spell table");
        Need(q.level.plank != null ? q.level.plank.transform : null, "level.plank");
        Need(director.dragon, "director.dragon");
        Need(director.keypad, "director.keypad");
        Need(q.level.smallDragon, "level.smallDragon (the young dragon's wrapper)");
        if (missing.Count > 0)
            throw new System.InvalidOperationException("[QuestGameplayBuilder] Missing references: " + string.Join(", ", missing));
        Debug.Log("[QuestGameplayBuilder] Built the gameplay: director, aim, plank, camera mover, dragon, keypad, Arduino, autopilot, title audio, the Keeper, presenter panel, HUD" +
                  (q.level.titlePose != null ? "; the title pose is there (the title screen plays)" : "; no title pose yet: the quest starts at the lantern"));
    }
}
