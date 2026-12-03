namespace WandArena
{
    /// <summary>
    /// The project's layers (created by ArenaProjectSetup). They decide what the planar reflection camera
    /// renders: Architecture, Props and FX are mirrored in the floor; the rest is not.
    /// </summary>
    public static class ArenaLayers
    {
        public const int Floor = 6;
        public const int Architecture = 7;
        public const int Props = 8;
        public const int FX = 9;
        public const int FXNoReflect = 10;
        public const int Wand = 11;
        public const int FloorDecal = 12;

        public static readonly string[] Names =
        {
            "Floor", "Architecture", "Props", "FX", "FXNoReflect", "Wand", "FloorDecal",
        };

        /// <summary>Layers the floor mirrors.</summary>
        public const int ReflectionMask = (1 << Architecture) | (1 << Props) | (1 << FX);
    }
}
