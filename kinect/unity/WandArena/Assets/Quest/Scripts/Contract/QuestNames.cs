namespace WandQuest
{
    /// <summary>
    /// The exact names of the scene objects the three parts of the quest agree on (QUEST-SPEC.md, "Contract").
    /// Scripts normally reach these through QuestLevel's fields; the names are for the Hierarchy, for logs and
    /// for Transform.Find in editor code.
    /// </summary>
    public static class QuestNames
    {
        // ---- roots
        public const string QuestRoot = "Quest";            // QuestEvents + QuestLevel
        public const string LevelRoot = "Level";            // everything the level builder makes, under World
        public const string GameplayRoot = "Gameplay";      // the gameplay scripts' objects, under Systems
        public const string FxRoot = "QuestFx";             // the quest's effect objects, under FX
        public const string HudCanvas = "QuestHud";         // the quest's HUD canvas (root object)

        // ---- rooms (children of Level), in QuestLevel.rooms order
        public const string RoomHall = "Room0_Hall";
        public const string RoomChasm = "Room1_Chasm";
        public const string RoomCorridor = "Room2_Corridor";
        public const string RoomSanctum = "Room3_Sanctum";

        // ---- camera stations (children of Level/Stations), in QuestLevel.stations order
        public const string Stations = "Stations";
        public const string StationEntrance = "Station0_Entrance";
        public const string StationChasm = "Station1_Chasm";
        public const string StationBarrier = "Station2_Barrier";
        public const string StationSanctum = "Station3_Sanctum";
        public const string StationVictory = "Station4_Victory";

        // ---- targets (QuestTarget.id and object name)
        public const string Lantern = "Lantern";
        public const string Plank = "Plank";
        public const string Barrier = "Barrier";
        public const string Crystal = "Crystal";

        // ---- anchors
        public const string AimPoint = "AimPoint";              // child of every target
        public const string LanternFlame = "LanternFlame";      // where the lantern's flame burns
        public const string PlankSlot = "PlankSlot";            // the plank's pose as the bridge
        public const string PlankPlane = "PlankPlane";          // the plane the levitated plank moves in
        public const string CrystalCore = "CrystalCore";        // the middle of the crystal: light and motes come from here

        // ---- arena objects the quest scene reuses (built by ArenaSceneBuilder's shared steps)
        public const string CameraRig = "CameraRig";            // moved along the path by the gameplay's camera mover
        public const string MainCamera = "Main Camera";
    }
}
