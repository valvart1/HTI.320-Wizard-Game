namespace WandQuest
{
    /// <summary>
    /// The exact names of the scene objects the parts of the quest agree on (QUEST-SPEC.md 6.4,
    /// QUEST-SPEC-ACTS-2-3.md 8.3). Scripts normally reach these through QuestLevel's fields; the names are for the
    /// Hierarchy, for logs, for QuestLevel.Anchor(name) and for Transform.Find in editor code.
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
        public const string RoomStairs = "Room4_Stairs";
        public const string RoomGateChamber = "Room5_GateChamber";
        public const string RoomYard = "Room6_Yard";
        public const string RoomCave = "Room7_Cave";

        /// <summary>The eight rooms in QuestLevel.rooms order.</summary>
        public static readonly string[] Rooms = { RoomHall, RoomChasm, RoomCorridor, RoomSanctum, RoomStairs, RoomGateChamber, RoomYard, RoomCave };

        // ---- camera stations (children of Level/Stations), in QuestLevel.stations order
        public const string Stations = "Stations";
        public const string StationEntrance = "Station0_Entrance";
        public const string StationChasm = "Station1_Chasm";
        public const string StationBarrier = "Station2_Barrier";
        public const string StationSanctum = "Station3_Sanctum";
        public const string StationVictory = "Station4_Victory";
        public const string StationHallDoor = "Station5_HallDoor";
        public const string StationCorridor = "Station6_Corridor";
        public const string StationGate = "Station7_Gate";
        public const string StationYard = "Station8_Yard";
        public const string StationGatehouse = "Station9_Gatehouse";
        public const string StationCave = "Station10_Cave";
        public const string StationDawn = "Station11_Dawn";

        /// <summary>The twelve stations in QuestLevel.stations order.</summary>
        public static readonly string[] StationNames =
        {
            StationEntrance, StationChasm, StationBarrier, StationSanctum, StationVictory, StationHallDoor, StationCorridor,
            StationGate, StationYard, StationGatehouse, StationCave, StationDawn,
        };

        // ---- targets (QuestTarget.id and object name)
        public const string Lantern = "Lantern";
        public const string Plank = "Plank";
        public const string Barrier = "Barrier";
        public const string Crystal = "Crystal";
        public const string HallDoor = "HallDoor";              // CodeDoor (no cast; for the HUD and the glow); also a length part
        public const string Fireball = "Fireball";              // CorridorDragon (noAim; QuestDragon moves its root)
        public const string Shade1 = "Shade1", Shade2 = "Shade2", Shade3 = "Shade3", Shade4 = "Shade4";   // the Shades (full)
        public const string GateKey = "GateKey";                // GateKey
        public const string DragonBreath = "DragonBreath";      // DragonFire (noAim, at the Mouth socket)
        public const string DragonChest = "DragonChest";        // DragonArmour (follows the Chest socket)
        public const string DragonHead = "DragonHead";          // DragonDive (follows the Head socket, radius 4 m)
        public const string Portcullis = "Portcullis";          // DragonPortcullis (flat 5 x 6 m; its root at the rectangle's centre)
        public const string FinalCrystal = "FinalCrystal";      // FinalCrystal

        // ---- anchors
        public const string AimPoint = "AimPoint";              // child of every target
        public const string Body = "Body";                      // empty child of a moving target: FX builds its body here
        public const string LanternFlame = "LanternFlame";      // where the lantern's flame burns
        public const string PlankSlot = "PlankSlot";            // the plank's pose as the bridge
        public const string PlankPlane = "PlankPlane";          // the plane the levitated plank moves in
        public const string CrystalCore = "CrystalCore";        // the middle of the crystal: light and motes come from here
        public const string CodeNumerals = "CodeNumerals";      // the four digit cards on the hall's door: CodeNumeral1 .. 4 under it
        public const string HallDoorLeaves = "HallDoorLeaves";  // the hall door's two leaves: LeafL, LeafR under it
        public const string WardPoint = "WardPoint";            // FX's ward object: QuestLevel.WardPoint(station, row.wardMetres), not an anchor
        public const string VisionCard = "VisionCard";          // the round panel in the sanctum's far wall
        public const string StairDoor = "StairDoor";            // the far wall's door in the sanctum (every length; it opens in medium and full)
        public const string StairDoorLeaves = "StairDoorLeaves";    // its two stone leaves: LeafL, LeafR under it
        public const string StairsLanding = "StairsLanding";    // also path 8's waypoint where the rooms swap
        public const string ShadeStart1 = "ShadeStart1", ShadeStart2 = "ShadeStart2", ShadeStart3 = "ShadeStart3", ShadeStart4 = "ShadeStart4";
        public const string GateKeySlot = "GateKeySlot";        // the lock
        public const string GateKeyPlane = "GateKeyPlane";
        public const string GateKeyChain = "GateKeyChain";
        public const string GateLeaves = "GateLeaves";          // the gate's two iron leaves: LeafL, LeafR under it

        /// <summary>
        /// The parts under an anchor that FX animates (QuestCodeDoorFx, QuestStairDoorFx, QuestGateFx):
        ///  - CodeNumerals holds CodeNumeral1 .. CodeNumeral4, left to right as the player reads them: each a quad
        ///    (MeshRenderer, UV 0..1 over the card, 0.45 m tall, facing the player along the door's -z). LEVEL places
        ///    them; FX gives them their material and draws the run's digits on them (QuestEvents.Code).
        ///  - HallDoorLeaves, StairDoorLeaves and GateLeaves each hold LeafL and LeafR: each leaf's origin on its
        ///    hinge (the outer jamb, at the floor), the leaf reaching from there toward the middle, shut at its
        ///    identity local rotation. A leaf opens by turning about its local +y, away from the player (LeafL by a
        ///    negative angle, LeafR by a positive one); its renderers are its children. QuestLevel.Problems checks
        ///    that the parts are there.
        /// </summary>
        public const string CodeNumeral = "CodeNumeral";        // CodeNumeral1 .. CodeNumeral4
        public const int CodeNumeralCount = 4;
        public const string LeafL = "LeafL", LeafR = "LeafR";
        public const string PortcullisDown = "PortcullisDown";  // the Portcullis root's pose when shut: its centre, the bottom rail portcullisRestHeight above the yard (on the shoulders)
        public const string FinalCrystalCore = "FinalCrystalCore";
        public const string DawnSky = "DawnSky";                // the cave roof opening's sky card
        public const string DawnLight = "DawnLight";

        // ---- the dragon's points (QuestLevel.dragonAnchors)
        public const string SmallDragonDrop = "SmallDragonDrop";    // in the dark chamber above the breach
        public const string SmallDragonLand = "SmallDragonLand";    // on the rubble heap, (0, 1.0, 35.5)
        public const string SmallDragonFlee = "SmallDragonFlee";    // the shaft's top
        public const string DragonSky = "DragonSky";                // where the boss drops from
        public const string DragonLand = "DragonLand";              // (0, 6.0, 92.5), facing the player
        public const string DragonOrbit = "DragonOrbit";            // DragonOrbit1 .. DragonOrbitN, N 6-8 (the circling)
        public const int DragonOrbitMin = 6;
        public const string DragonDiveStart = "DragonDiveStart";
        public const string DragonPullUp = "DragonPullUp";          // (0, 10.5, 92.5)
        public const string DragonCrash = "DragonCrash";            // (9, 6.0, 102.1), facing +z

        // ---- the parts of Act I that exist only in some lengths (QuestLevel.lengthParts)
        public const string DragonShaft = "DragonShaft";        // the breach in the corridor's vault (medium, full)
        public const string VaultPatch = "VaultPatch";          // the whole vault segment that hides it (short)

        // ---- the dragon models: the wrappers QuestDragon moves (QuestLevel.dragon, smallDragon), the models under
        //      them (each with a QuestDragonModel), and the contract's sockets
        public const string Dragons = "Dragons";                // under Level: both wrappers
        public const string Dragon = "Dragon";
        public const string SmallDragon = "SmallDragon";
        public const string GreyboxDragon = "GreyboxDragon";    // the stand-in model under each wrapper (QuestDragonModel.placeholder); kept beside FX's real one, for -quest-dragon placeholder
        public const string SocketMouth = "Mouth", SocketHead = "Head", SocketChest = "Chest", SocketTailTip = "TailTip";
        public const string SocketEyeL = "EyeL", SocketEyeR = "EyeR";   // optional
        public const string ArmourPlatePrefix = "ArmourPlate_";        // ArmourPlate_01 .. ArmourPlate_N (N 4-8)

        // ---- arena objects the quest scene reuses (built by ArenaSceneBuilder's shared steps)
        public const string CameraRig = "CameraRig";            // moved along the path by the gameplay's camera mover
        public const string MainCamera = "Main Camera";
    }
}
