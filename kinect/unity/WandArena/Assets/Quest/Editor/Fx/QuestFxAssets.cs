using UnityEditor;
using UnityEngine;

/// <summary>
/// The effects' own assets, made before the scene is built: textures (QuestFxTextures), meshes (QuestFxMeshes,
/// QuestWandModel), the HUD skin's atlas (QuestHudSkin) and the materials below, saved under
/// Assets/Quest/Materials/Fx (overwritten in place on every build, so references from the scene stay valid).
/// Colours that belong to a spell are not set here: the effect scripts take them from the spell table at runtime.
/// </summary>
public static class QuestFxAssets
{
    public const string Barrier = "M_QFxBarrier";         // Quest/Barrier: the wall of runes (QuestBarrierFx)
    public const string Crystal = "M_QFxCrystal";         // Quest/Crystal: the crystal and its circling shards (QuestCrystalFx)
    public const string Ghost = "M_QFxGhost";             // Quest/Ghost: outlines of light around the plank and its slot
    public const string GhostMask = "M_QFxGhostMask";     // Quest/GhostMask: the invisible body behind the slot's outline
    public const string RuneCircle = "M_QFxRuneCircle";   // Quest/GroundGlow: the circle under the plank
    public const string Bridgehead = "M_QFxBridgehead";   // Quest/GroundGlow: a soft pool of light on each ledge
    public const string HexFloor = "M_QFxHexFloor";       // Quest/GroundGlow: the barrier's hexagons on the floor
    public const string Pillar = "M_QFxPillar";           // the pillars of light at the slot's corners
    public const string Chevrons = "M_QFxChevrons";       // the arrow heads running from the plank to the slot
    public const string Sigil = "M_QFxSigil";             // the thin ring of runes on the sanctum's wall
    // the dragon storyline, Act I (QuestDragonFx, QuestCodeDoorFx); the dragon's own materials are QuestDragonAssets'
    public const string Fireball = "M_QFxFireball";       // Quest/Fireball: the young dragon's churning fireball
    public const string ShieldDisc = "M_QFxShieldDisc";   // the Shield's disc of silver-white runes (additive, tinted at runtime)
    public const string ShieldRing = "M_QFxShieldRing";   // a soft ring of light round the disc (the arena's T_Ring)
    public const string WardCrackle = "M_QFxWardCrackle"; // the ward hit's gold crackle over the screen (additive, tinted at runtime)
    public const string Numeral = "M_QFxNumeral";         // Quest/Numeral: the code's numerals burnt into the hall's door
    public const string Rubble = "M_QFxRubble";           // the stones that fall from the corridor's breach
    // The wand's materials are in QuestWandModel.

    public static string MaterialFolder => QuestPaths.Folder("Materials", "Fx");
    public static string ShaderFolder => QuestPaths.Folder("Shaders", "Fx");

    public static void Run()
    {
        QuestFxTextures.Run();
        QuestStoryTextures.Run();
        QuestFxMeshes.Run();
        QuestStoryMeshes.Run();
        QuestHudSkin.Assets();

        ArenaEditorUtil.EnsureFolder(MaterialFolder);
        Texture2D noise = ArenaMaterialGen.Generated("T_Noise");

        Material barrier = Create(Barrier, "QuestBarrier");
        barrier.SetTexture("_RuneTex", ArenaMaterialGen.Generated("T_RuneAtlas"));
        barrier.SetTexture("_NoiseTex", noise);
        barrier.SetTexture("_CrackTex", ArenaMaterialGen.Generated("T_Scorch"));
        barrier.SetTexture("_CrackTexB", ArenaMaterialGen.Generated("T_Lichtenberg"));
        barrier.SetFloat("_CellSize", QuestFxTextures.HexCell);
        EditorUtility.SetDirty(barrier);

        Material crystal = Create(Crystal, "QuestCrystal");
        crystal.SetTexture("_NoiseTex", noise);
        EditorUtility.SetDirty(crystal);

        Create(Ghost, "QuestGhost");
        Create(GhostMask, "QuestGhostMask");

        Ground(RuneCircle, QuestFxTextures.Load(QuestFxTextures.RuneCircle), 0.25f);
        Ground(Bridgehead, ArenaMaterialGen.Generated("T_Glow"), 0.35f);
        Material hexFloor = Ground(HexFloor, QuestFxTextures.Load(QuestFxTextures.HexFloor), 0.3f);
        hexFloor.SetVector("_Pulse", new Vector4(0.3f, 1.5f, 0.4f, 0f));        // slow waves that run out from the wall

        Additive(Pillar, QuestFxTextures.Load(QuestFxTextures.Beam), Color.white, 0.25f);
        Material chevrons = Additive(Chevrons, QuestFxTextures.Load(QuestFxTextures.Chevron), Color.white, 0.2f);
        chevrons.SetTextureScale("_MainTex", new Vector2(1f / 0.34f, 1f));     // one arrow head every 34 cm of the line
        chevrons.SetVector("_Scroll", new Vector4(-1.5f, 0f, 0f, 0f));          // they run toward the line's end
        Additive(Sigil, QuestFxTextures.Load(QuestFxTextures.Sigil), ArenaEditorUtil.HexHdr(0x9FFFE8, 1.1f), 0f);
        Additive(QuestWandModel.TipFlare, QuestFxTextures.Load(QuestFxTextures.Flare), Color.white, 0f);

        Material fireball = Create(Fireball, "QuestFireball");
        fireball.SetTexture("_NoiseTex", noise);
        // A yellow-white heart and a golden body (polish, 22 Nov): orange on the young dragon's orange belly in the
        // orange-lit corridor read late; the ball now stands out from the glow it leaves.
        fireball.SetColor("_HotColor", new Color(4.4f, 3.7f, 2.3f, 1f));
        fireball.SetColor("_Color", new Color(3.1f, 1.45f, 0.38f, 1f));
        EditorUtility.SetDirty(fireball);
        Additive(ShieldDisc, QuestFxTextures.Load(QuestStoryTextures.ShieldDisc), Color.white, 0f);
        Additive(ShieldRing, ArenaMaterialGen.Generated("T_Ring"), Color.white, 0f);
        Additive(WardCrackle, QuestFxTextures.Load(QuestStoryTextures.WardCrackle), Color.white, 0f);
        Material numeral = Create(Numeral, "QuestNumeral");
        numeral.SetTexture("_MainTex", QuestFxTextures.Load(QuestStoryTextures.Numerals));
        numeral.SetTexture("_NoiseTex", noise);
        EditorUtility.SetDirty(numeral);
        RubbleMaterial();

        QuestWandModel.Assets();
        QuestDragonAssets.Run();        // the dragon: import settings, materials, AC_Dragon
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestFxAssets] Generated the effects' textures, meshes and materials");
    }

    /// <summary>The breach's stones: plain lit stone, a little rough (URP/Lit, no textures).</summary>
    private static void RubbleMaterial()
    {
        Shader lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit == null) throw new System.InvalidOperationException("[QuestFxAssets] Shader not found: Universal Render Pipeline/Lit");
        Material m = ArenaEditorUtil.SaveAsset(new Material(lit) { name = Rubble }, MaterialFolder + "/" + Rubble + ".mat");
        m.SetColor("_BaseColor", ArenaEditorUtil.Hex(0x7A6E62));
        m.SetFloat("_Smoothness", 0.15f);
        m.SetFloat("_Metallic", 0f);
        EditorUtility.SetDirty(m);
    }

    public static Material Load(string name)
    {
        return ArenaEditorUtil.Load<Material>(MaterialFolder + "/" + name + ".mat");
    }

    private static Material Create(string name, string shaderFile)
    {
        var shader = ArenaEditorUtil.Load<Shader>(ShaderFolder + "/" + shaderFile + ".shader");
        return ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, MaterialFolder + "/" + name + ".mat");
    }

    /// <summary>Light lying on the ground (Quest/GroundGlow). contact: how far above or below the card the ground may be (m).</summary>
    private static Material Ground(string name, Texture texture, float contact)
    {
        Material m = Create(name, "QuestGroundGlow");
        m.SetTexture("_MainTex", texture);
        m.SetFloat("_Contact", contact);
        EditorUtility.SetDirty(m);
        return m;
    }

    /// <summary>The arena's additive effect shader with one of our textures.</summary>
    private static Material Additive(string name, Texture texture, Color hdrTint, float softFade)
    {
        var shader = Shader.Find("Arena/FX/Additive");
        if (shader == null) throw new System.InvalidOperationException("[QuestFxAssets] Shader not found: Arena/FX/Additive");
        Material m = ArenaEditorUtil.SaveAsset(new Material(shader) { name = name }, MaterialFolder + "/" + name + ".mat");
        m.SetTexture("_MainTex", texture);
        m.SetColor("_Color", hdrTint);
        m.SetFloat("_SoftFade", softFade);
        EditorUtility.SetDirty(m);
        return m;
    }
}
