using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

// The small parts the four rooms are put together from. Every room object stands at the origin, so the
// positions given here are world positions.
public static partial class QuestLevelBuilder
{
    private static Material Arena(string name) => ArenaSceneBuilder.Mat(name);
    private static Material Own(string name) => QuestLevelMaterials.Load(name);

    /// <summary>One of the level's own meshes as an object. Only things inside a moon pool need to cast shadows.</summary>
    private static MeshRenderer Part(string name, Transform parent, string mesh, int layer, bool castShadows, params Material[] materials)
    {
        return ArenaSceneBuilder.MeshObject(name, parent, QuestLevelMeshes.Load(mesh), layer,
                                            castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off, materials);
    }

    /// <summary>A room's flames: one mesh, one draw call (shader Arena/Flame).</summary>
    private static void Flames(Transform room, string mesh)
    {
        Part("Flames", room, mesh, ArenaLayers.FX, false, Arena("M_Flame")).receiveShadows = false;
    }

    /// <summary>
    /// Something the wand can be pointed at: the QuestTarget object, its visible mesh, a copy of that mesh
    /// with the arena's energy overlay (switched off; the effects use it for the aim highlight and spell
    /// glows) and the aim point.
    /// </summary>
    private static QuestTarget Target(string id, Transform room, QuestStage stage, Vector3 position, Quaternion rotation,
                                      Vector3 aimPoint, float aimRadius, string mesh, params Material[] materials)
    {
        GameObject root = ArenaSceneBuilder.Child(id, room, position, ArenaLayers.Props);
        root.transform.rotation = rotation;
        MeshRenderer visual = Part("Visual", root.transform, mesh, ArenaLayers.Props, true, materials);

        var overlayMaterials = new Material[materials.Length];
        for (int i = 0; i < overlayMaterials.Length; i++) overlayMaterials[i] = Arena("M_EnergyOverlay");
        MeshRenderer overlay = Part("Overlay", root.transform, mesh, ArenaLayers.FX, false, overlayMaterials);
        overlay.receiveShadows = false;
        overlay.enabled = false;

        var target = root.AddComponent<QuestTarget>();
        target.stage = stage;
        target.id = id;
        target.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform, aimPoint).transform;
        target.aimRadius = aimRadius;
        target.visuals = new Renderer[] { visual };
        target.overlays = new Renderer[] { overlay };
        return target;
    }

    // What hangs and moves: collected while the rooms are built, handed to one QuestSway at the end.
    private static readonly List<(Transform thing, float degrees, float seconds)> Swaying = new List<(Transform, float, float)>();

    /// <summary>Lets a hanging thing swing around its own origin: by so many degrees, one swing in so many seconds.</summary>
    private static void Sway(Transform thing, float degrees, float seconds)
    {
        Swaying.Add((thing, degrees, seconds));
    }

    /// <summary>A soft dark blob that grounds a loose thing on the floor (the fixed things have their shade baked into the floor's mesh).</summary>
    private static void Blob(Transform room, Vector3 at, float size, float height = 0.012f)
    {
        ArenaSceneBuilder.Card("Blob", room, new Vector3(at.x, height, at.z), Quaternion.identity, new Vector2(size, size),
                               Arena("M_BlobShadow"), ArenaLayers.FloorDecal, true);
    }
}
