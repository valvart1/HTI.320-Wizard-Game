# The dragon in Unity: import test (21 Nov 2026)

Run in a scratch copy of the WandArena project with Unity 6000.3.28f1 (URP 17, Metal, on the Mac). The game's own import (FX) follows these settings.

The dragon imports into Unity 6000.3.28f1 (URP 17, Metal) with nothing that blocks its use in the game. Unity's skinned vertices match Blender's for the same FBX to within 0.1 mm in every sampled frame (52 frames, 4 per clip), as long as Unity's animation compression is tightened. Unity logged no import warnings or errors. Everything ran in the scratch copy; the real project, its settings and the .meta files were not touched, and nothing was committed.

**What Unity imported**
- **Triangles:** 16,910 (body 13,646, wings 2,976, six plates of 48). That is 11,000 vertices in Unity, because Unity splits vertices at UV seams.
- **Bones:** all 59 expected bones are present and used by the two skinned meshes. At most 4 influences per vertex, and every vertex has weights.
- **Clips:** 13, with exactly the names and lengths in `Dragon.clips.json`. All takes start at 0 s at 30 fps. Root never moves (root motion is zero).
- **Loops:** every loop's first and last frame match, and all the shared start and end poses between clips match (0.00 degrees).
- **Scale and orientation:** correct. 1 unit is 1 m, the root object has an identity transform at scale 1, and the dragon faces +Z with its origin on the ground between the feet. The bind pose is 9.48 m long and 14.17 m wide, the same as Blender. The prefab's default pose is exactly Idle frame 0.
- **Sockets:** all six (Mouth, Head, Chest, TailTip, EyeL, EyeR) sit under the right bones with the right axes. Mouth +Z points out of the snout, Chest +Z out of the breast, and TailTip +Z along the tail (0.3 degrees off).
- **Materials:** nothing renders pink. The FBX's own materials are not usable, though: they have no base-colour map and the wings are single-sided, so the game needs its own materials (as the design already says). URP/Lit materials built to the design (base, normal, mask, emission x3; wing cut-out at 0.5 and two-sided) work. The eyes, furnace cracks and violet plate runes glow and bloom. The 0.35-scale rust-tinted small dragon with plates hidden also reads well.

**Settings the game must use**
1. **Animation compression:** Unity's default (keyframe reduction, error 0.5) drifts up to 13 cm at the wing and tail tips. That puts Death and Downed 4.7-6.4 cm under the floor in 21 frames and raises the prone shoulder line from 2.156 to 2.176 m (the game's band is 2.05-2.20 m).
   | Setting | Worst difference from Blender | Clip memory (editor estimate) |
   |---|---|---|
   | Default (error 0.5) | 13 cm | 17.7 MB |
   | Error 0.1 | 1.9 cm | 20.3 MB |
   | **Error 0.02 (recommended)** | 5 mm | 22.6 MB |
   | Off | exact | 60.4 MB |
2. **Textures:** all six PNG .meta files are currently Default and sRGB. The two normal maps must be set to Normal map, and the mask to linear (sRGB off).
3. **Emission:** URP 17 removes `_EMISSION` from a material when it is saved unless its GI flags include an emissive flag. The game's material code should set them to `RealtimeEmissive`. This is what blanked the glow in my first renders.
4. **Rig:** Generic, root node `Dragon/Root`, Optimize Game Objects off.

**Things the game code needs to know**
- The clips also animate the six plates and the sockets, with constant values. An Animator will therefore pin the plates to the chest every frame. To shatter them, hide the originals and spawn copies, or strip those curves on import.
- The sockets `Head` and `Chest` have the same names as their parent bones. Look them up by path (`.../Head/Head`), not by a name search.
- URP/Lit does not flip normals on the back faces of the two-sided membranes. A light behind a wing lights the side the player sees, which reads as translucency.

**Decisions I made**
- **Loop flags:** taken from the clip file, so Dive and Downed loop as well as Idle, Hover and Stunned.
- **Texture import:** I set the texture types above.
- **Materials:** assigned per instance rather than remapped in the importer.
- **Test scene:** set up like the Act III yard: moon #9DB8FF at 1.5, 60 degrees down from behind the player; dark trilight ambient; fog 0.012; the quest renderer and the QuestLightBase grade.
- **Shadow distance:** 45 m, in the scratch copy only.
- **Lights:** a #FF9A45 brazier behind and to the side of the boss, and a small torch behind the small dragon.
- **Small dragon:** on a 1 m ledge.
- **Final renders:** made with compression Off.

**How it was checked**
I looked at every render: 21 single shots, 13 per-clip sheets of 4 frames each, and one sheet of every clip from the player's camera. The motion was judged on sampled frames only; nobody has watched it play.

Batch rendering exposed one problem in my own test script, not in the model. After scripted posing, the skinned meshes were not redrawn by a manual camera render (only the rigid plates moved). Setting `forceMatrixRecalculationPerRender` on the skinned renderers fixed it, and all renders were made after that.

**Files**
- `unity-test/DragonImportTest.cs`: the editor test script (it ran in a scratch copy of the Unity project, not in the real one).
- `unity-test/blender_refs.py`: writes Blender's reference vertex positions for the comparison.
- `unity-test/report-compression-*.txt`: the comparison reports for each animation compression setting.
- `renders/unity-*.jpg`: four screenshots taken in Unity.
