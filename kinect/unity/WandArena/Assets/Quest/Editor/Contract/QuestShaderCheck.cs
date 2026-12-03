using UnityEditor;
using UnityEditor.Rendering;
using UnityEngine;

/// <summary>
/// Compiles every shader under Assets/Quest now and reports the compiler's messages. Unity normally compiles a
/// shader variant only when something is drawn with it, so a mistake in a hand-written shader would otherwise
/// show up as late as the player build. Run it with
///   Tools/quest-check.sh &lt;name&gt; --method QuestShaderCheck.Run
/// Output lines start with [QuestShaderCheck]; it fails (exit code 1 in batch mode) if any shader has an error.
/// </summary>
public static class QuestShaderCheck
{
    [MenuItem("Wizard Quest/Check Shaders")]
    public static void Run()
    {
        int shaders = 0, errors = 0, warnings = 0;
        foreach (string guid in AssetDatabase.FindAssets("t:Shader", new[] { QuestPaths.Root }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (shader == null) continue;
            shaders++;

            // A material makes the shader's default variant of every pass compile, synchronously.
            var material = new Material(shader);
            for (int pass = 0; pass < material.passCount; pass++) ShaderUtil.CompilePass(material, pass, true);
            Object.DestroyImmediate(material);

            foreach (ShaderMessage message in ShaderUtil.GetShaderMessages(shader))
            {
                bool isError = message.severity == ShaderCompilerMessageSeverity.Error;
                if (isError) errors++; else warnings++;
                Debug.Log("[QuestShaderCheck] " + (isError ? "ERROR " : "warning ") + path + "(" + message.line + "): " + message.message);
            }
        }
        Debug.Log("[QuestShaderCheck] " + shaders + " shader(s), " + errors + " error(s), " + warnings + " warning(s)");
        if (errors > 0)
        {
            Debug.LogError("[QuestShaderCheck] FAILED");
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }
}
