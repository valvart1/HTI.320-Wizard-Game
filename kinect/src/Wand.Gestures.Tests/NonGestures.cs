using System;
using System.Collections.Generic;
using Wand.Gestures.Synthetic;

namespace Wand.Gestures.Tests
{
    /// <summary>Synthetic movements that are NOT spells (or are borderline), for rejection tests.</summary>
    internal static class NonGestures
    {
        /// <summary>Stroke halfway between thrust (+z) and swipe up (+y): ambiguous, must not be accepted.</summary>
        public const string Diagonal = "diagonal";
        public const string SwipeDown = "swipe_down";     // e.g. lowering the arm
        public const string Sideways = "sideways";
        public const string PullBack = "pull_back";       // -z
        public const string ZigzagUp = "zigzag_up";       // zigzag drawn upward
        public const string FlatCircle = "flat_circle";   // circle in the horizontal x/z plane
        public const string Scribble = "scribble";        // random 3-4 segment path

        public static readonly string[] All = { Diagonal, SwipeDown, Sideways, PullBack, ZigzagUp, FlatCircle, Scribble };

        /// <summary>One movement of the given kind between two still periods, 1 cm jitter.</summary>
        public static List<WandPose> Make(string kind, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            synth.Idle(synth.Uniform(0.3, 0.8));
            double length = synth.Uniform(0.25, 0.5);
            double duration = synth.Uniform(0.25, Math.Min(1.0, length / 0.5));
            switch (kind)
            {
                case Diagonal:
                {
                    double a = synth.Uniform(40, 50) * Math.PI / 180;
                    synth.Move(new Vec3(0f, (float)(length * Math.Sin(a)), (float)(length * Math.Cos(a))), duration);
                    break;
                }
                case SwipeDown:
                    synth.Move(new Vec3(0f, (float)-length, 0f), duration);
                    break;
                case Sideways:
                    synth.Move(new Vec3((float)(synth.Random.Next(2) == 0 ? -length : length), 0f, 0f), duration);
                    break;
                case PullBack:
                    synth.Move(new Vec3(0f, 0f, (float)-length), duration);
                    break;
                case ZigzagUp:
                {
                    GestureShape shape = synth.RandomShape(SpellBook.Zigzag);
                    shape.RotationAxis = Vec3.Forward;
                    shape.RotationDegrees = 180 + synth.Uniform(-15, 15);
                    synth.Perform(shape);
                    break;
                }
                case FlatCircle:
                {
                    GestureShape shape = synth.RandomShape(SpellBook.Circle);
                    shape.RotationAxis = new Vec3(1f, 0f, 0f);
                    shape.RotationDegrees = 90 + synth.Uniform(-15, 15);
                    synth.Perform(shape);
                    break;
                }
                case Scribble:
                {
                    int segments = synth.Random.Next(3, 5);
                    for (int i = 0; i < segments; i++)
                        synth.Move(synth.RandomOffset(0.2), synth.Uniform(0.15, 0.3));
                    break;
                }
                default:
                    throw new ArgumentException(kind);
            }
            synth.Idle(synth.Uniform(0.6, 1.0));
            return synth.ToList();
        }

        /// <summary>A straight stroke at <paramref name="degreesFromForward"/> from +z toward +y (0 = thrust, 90 = swipe up).</summary>
        public static List<WandPose> TiltedStroke(double degreesFromForward, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            synth.Idle(synth.Uniform(0.3, 0.8));
            double length = synth.Uniform(0.25, 0.5);
            double a = degreesFromForward * Math.PI / 180;
            synth.Move(new Vec3(0f, (float)(length * Math.Sin(a)), (float)(length * Math.Cos(a))), synth.Uniform(0.25, Math.Min(1.0, length / 0.5)));
            return synth.Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        /// <summary>
        /// A straight level stroke turned <paramref name="degreesFromForward"/> from +z toward +x (0 = thrust,
        /// 90 = sideways), e.g. a thrust by a player at the side of the sensor's view who faces the screen.
        /// </summary>
        public static List<WandPose> TurnedStroke(double degreesFromForward, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            synth.Idle(synth.Uniform(0.3, 0.8));
            double length = synth.Uniform(0.25, 0.5);
            double a = degreesFromForward * Math.PI / 180;
            synth.Move(new Vec3((float)(length * Math.Sin(a)), 0f, (float)(length * Math.Cos(a))), synth.Uniform(0.25, Math.Min(1.0, length / 0.5)));
            return synth.Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        /// <summary>A quick straight flick of only a few cm (e.g. re-aiming the wand).</summary>
        public static List<WandPose> SmallFlick(Vec3 direction, double minLength, double maxLength, int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            synth.Idle(synth.Uniform(0.3, 0.8));
            synth.Move(direction.Normalized * (float)synth.Uniform(minLength, maxLength), synth.Uniform(0.12, 0.2));
            return synth.Idle(synth.Uniform(0.6, 1.0)).ToList();
        }

        /// <summary>A thrust immediately pulled back (no pause) by 50-100% of its length.</summary>
        public static List<WandPose> ThrustWithPullBack(int seed)
        {
            var synth = new GestureSynth(seed);
            synth.StartAt(GestureSynth.DefaultRestPosition + synth.RandomOffset(0.15));
            synth.Idle(synth.Uniform(0.3, 0.8));
            GestureShape shape = synth.RandomShape(SpellBook.Thrust);
            shape.ReturnFraction = synth.Uniform(0.5, 1.0);
            shape.Duration *= 1 + shape.ReturnFraction;
            return synth.Perform(shape).Idle(synth.Uniform(0.6, 1.0)).ToList();
        }
    }
}
