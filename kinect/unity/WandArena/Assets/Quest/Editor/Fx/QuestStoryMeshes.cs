using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Meshes of the dragon storyline's effects (Build 1), saved under Assets/Quest/Meshes/Fx:
///  - QFxRubble: a broken stone for the rubble that falls from the corridor's breach, a jittered icosahedron with
///    flat faces (about 1 m across: the effect scales each stone).
/// </summary>
public static class QuestStoryMeshes
{
    public const string Rubble = "QFxRubble";

    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(QuestFxMeshes.Folder);
        ArenaEditorUtil.SaveAsset(BuildRubble(), QuestFxMeshes.Folder + "/" + Rubble + ".asset");
    }

    public static Mesh Load(string name) => QuestFxMeshes.Load(name);

    private static Mesh BuildRubble()
    {
        float t = (1f + Mathf.Sqrt(5f)) * 0.5f;
        var corners = new List<Vector3>
        {
            new Vector3(-1, t, 0), new Vector3(1, t, 0), new Vector3(-1, -t, 0), new Vector3(1, -t, 0),
            new Vector3(0, -1, t), new Vector3(0, 1, t), new Vector3(0, -1, -t), new Vector3(0, 1, -t),
            new Vector3(t, 0, -1), new Vector3(t, 0, 1), new Vector3(-t, 0, -1), new Vector3(-t, 0, 1),
        };
        int[] faces =
        {
            0, 11, 5, 0, 5, 1, 0, 1, 7, 0, 7, 10, 0, 10, 11, 1, 5, 9, 5, 11, 4, 11, 10, 2, 10, 7, 6, 7, 1, 8,
            3, 9, 4, 3, 4, 2, 3, 2, 6, 3, 6, 8, 3, 8, 9, 4, 9, 5, 2, 4, 11, 6, 2, 10, 8, 6, 7, 9, 8, 1,
        };
        // Each corner pushed in or out a little (fixed seed): a broken stone, not a ball.
        for (int i = 0; i < corners.Count; i++)
            corners[i] = corners[i].normalized * (0.5f * (0.7f + 0.6f * ArenaRaster.Hash(i, 5, 31)));
        var vertices = new List<Vector3>();
        var normals = new List<Vector3>();
        var uvs = new List<Vector2>();
        var triangles = new List<int>();
        for (int f = 0; f < faces.Length; f += 3)
        {
            Vector3 a = corners[faces[f]], b = corners[faces[f + 1]], c = corners[faces[f + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a).normalized;
            if (Vector3.Dot(n, a + b + c) < 0f) { Vector3 swap = b; b = c; c = swap; n = -n; }
            int start = vertices.Count;
            foreach (Vector3 p in new[] { a, b, c })
            {
                vertices.Add(p);
                normals.Add(n);
                uvs.Add(new Vector2(p.x + p.z, p.y + p.z));
            }
            // Unity's front faces wind clockwise seen from outside.
            triangles.Add(start);
            triangles.Add(start + 2);
            triangles.Add(start + 1);
        }
        var mesh = new Mesh { name = Rubble };
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        return mesh;
    }
}
