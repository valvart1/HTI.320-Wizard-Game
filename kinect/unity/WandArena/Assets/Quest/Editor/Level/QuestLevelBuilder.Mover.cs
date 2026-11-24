using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

/// <summary>
/// GAMEPLAY's camera curve (WandQuest.QuestCameraMover.Evaluate / Progress), reached by name so that LEVEL compiles
/// against the contract alone (Tools/mac-check.sh --own-as level, the laptop's quest-check.sh level). Without
/// GAMEPLAY's folder in the compile, ClimbCheck logs that it is skipped. (Integration fix, merge round 1.)
/// </summary>
public static partial class QuestLevelBuilder
{
    private static bool moverLooked;
    private static MethodInfo moverEvaluate, moverProgress;

    /// <summary>True when QuestCameraMover is in this compile (always with --all and in the real project).</summary>
    private static bool MoverAvailable()
    {
        if (!moverLooked)
        {
            moverLooked = true;
            System.Type mover = System.Type.GetType("WandQuest.QuestCameraMover, Assembly-CSharp");
            if (mover != null)
            {
                moverEvaluate = mover.GetMethod("Evaluate", BindingFlags.Public | BindingFlags.Static);
                moverProgress = mover.GetMethod("Progress", BindingFlags.Public | BindingFlags.Static);
            }
        }
        return moverEvaluate != null && moverProgress != null;
    }

    /// <summary>QuestCameraMover.Evaluate(points, turns, s, out position, out rotation).</summary>
    private static void MoverEvaluate(IList<Vector3> points, IList<Quaternion> turns, float s, out Vector3 position, out Quaternion rotation)
    {
        object[] args = { points, turns, s, Vector3.zero, Quaternion.identity };
        moverEvaluate.Invoke(null, args);
        position = (Vector3)args[3];
        rotation = (Quaternion)args[4];
    }

    /// <summary>QuestCameraMover.Progress(elapsed, seconds, steadyFrom, ease).</summary>
    private static float MoverProgress(float elapsed, float seconds, float steadyFrom, float ease)
    {
        return (float)moverProgress.Invoke(null, new object[] { elapsed, seconds, steadyFrom, ease });
    }
}
