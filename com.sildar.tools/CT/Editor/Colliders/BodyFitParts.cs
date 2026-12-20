using System;
using System.Collections.Generic;
using UnityEngine;
using VRC.Dynamics;

namespace Sildar.ComponentTweak.Editor
{
    // The part catalog of BodyFit (moved out of BodyFit.cs, unchanged): names, defaults, regions, bone -> part,
    // the part list's groups and the part helpers (NameOf, IsDefaultOn, IsEnd, IsSoft, ListRegionOf, PartOfBone, IsTorso...).
    internal static partial class BodyFit
    {
        internal static string NameOf(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.ShoulderL: return "Shoulder L";
                case BodyPart.ShoulderR: return "Shoulder R";
                case BodyPart.UpperArmL: return "Upper arm L";
                case BodyPart.UpperArmR: return "Upper arm R";
                case BodyPart.LowerArmL: return "Lower arm L";
                case BodyPart.LowerArmR: return "Lower arm R";
                case BodyPart.UpperLegL: return "Upper leg L";
                case BodyPart.UpperLegR: return "Upper leg R";
                case BodyPart.LowerLegL: return "Lower leg L";
                case BodyPart.LowerLegR: return "Lower leg R";
                case BodyPart.UpperChest: return "Upper chest";
                case BodyPart.HandL: return "Hand L";
                case BodyPart.HandR: return "Hand R";
                case BodyPart.FootL: return "Foot L";
                case BodyPart.FootR: return "Foot R";
                case BodyPart.BoobL: return "Boob L";
                case BodyPart.BoobR: return "Boob R";
                case BodyPart.ButtL: return "Butt L";
                case BodyPart.ButtR: return "Butt R";
                default: return p.ToString();
            }
        }

        // On by default: 13 parts (dcain: 11 + shoulders) + the upper chest (half of the old chest). Neck, Spine, hands, feet
        // and Floor are optional (VRChat already gives every avatar hand colliders; Auto checks a hand or foot when a chain
        // reaches it).
        internal static bool IsDefaultOn(BodyPart p)
        {
            return p != BodyPart.Neck && p != BodyPart.Spine && p != BodyPart.Floor && !IsEnd(p);
        }

        // Hands and feet: fitted along the hand / foot with the finger / toe vertices merged in.
        internal static bool IsEnd(BodyPart p)
        {
            return p == BodyPart.HandL || p == BodyPart.HandR || p == BodyPart.FootL || p == BodyPart.FootR;
        }

        // Boobs and butt (dcain, 2026-11-16): one collider on each Boob_L / Boob_R / Butt_L / Butt_R bone (the PhysBone's
        // own bones, so the collider moves with them), fitted to the vertices those bones move.
        internal static bool IsSoft(BodyPart p)
        {
            return p == BodyPart.BoobL || p == BodyPart.BoobR || p == BodyPart.ButtL || p == BodyPart.ButtR;
        }

        // The part list's groups: Boobs and Butt sit inside Torso there (the chains table keeps their own columns, RegionOf).
        internal static readonly string[] ListRegions = { "Head", "Torso", "Arms", "Legs", "Floor" };

        internal static string ListRegionOf(BodyPart p) { return IsSoft(p) ? "Torso" : RegionOf(p); }

        internal static string RegionOf(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.Head: case BodyPart.Neck: return "Head";
                case BodyPart.UpperChest: case BodyPart.Chest: case BodyPart.Spine: case BodyPart.Hips: return "Torso";
                case BodyPart.Floor: return "Floor";
                case BodyPart.BoobL: case BodyPart.BoobR: return "Boobs";
                case BodyPart.ButtL: case BodyPart.ButtR: return "Butt";
                case BodyPart.UpperLegL: case BodyPart.UpperLegR: case BodyPart.LowerLegL: case BodyPart.LowerLegR:
                case BodyPart.FootL: case BodyPart.FootR: return "Legs";
                default: return "Arms"; // shoulders, arms, hands
            }
        }

        // One name for a left / right pair: "Upper arm L" + "Upper arm R" -> "Upper arm L/R", "Shoulder.L" + "Shoulder.R" ->
        // "Shoulder.L/R"; names that differ in more than a short side word -> "a / b".
        internal static string PairName(string a, string b)
        {
            if (a == b)
                return a;
            int pre = 0;
            while (pre < a.Length && pre < b.Length && a[pre] == b[pre])
                pre++;
            int suf = 0;
            while (suf < a.Length - pre && suf < b.Length - pre && a[a.Length - 1 - suf] == b[b.Length - 1 - suf])
                suf++;
            // Don't cut inside a word: "LeftArm" / "RightArm" share "tArm", but the side word is "Left" / "Right".
            while (suf > 0 && a.Length - suf - 1 >= pre && char.IsLower(a[a.Length - suf]) && char.IsLetter(a[a.Length - suf - 1]))
                suf--;
            string ma = a.Substring(pre, a.Length - pre - suf), mb = b.Substring(pre, b.Length - pre - suf);
            if (ma.Length == 0 || mb.Length == 0 || ma.Length > 5 || mb.Length > 5)
                return a + " / " + b;
            return a.Substring(0, pre) + ma + "/" + mb + a.Substring(a.Length - suf);
        }

        // The other side of a left / right part, or the part itself.
        internal static BodyPart Mirror(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.ShoulderL: return BodyPart.ShoulderR;
                case BodyPart.ShoulderR: return BodyPart.ShoulderL;
                case BodyPart.UpperArmL: return BodyPart.UpperArmR;
                case BodyPart.UpperArmR: return BodyPart.UpperArmL;
                case BodyPart.LowerArmL: return BodyPart.LowerArmR;
                case BodyPart.LowerArmR: return BodyPart.LowerArmL;
                case BodyPart.UpperLegL: return BodyPart.UpperLegR;
                case BodyPart.UpperLegR: return BodyPart.UpperLegL;
                case BodyPart.LowerLegL: return BodyPart.LowerLegR;
                case BodyPart.LowerLegR: return BodyPart.LowerLegL;
                case BodyPart.HandL: return BodyPart.HandR;
                case BodyPart.HandR: return BodyPart.HandL;
                case BodyPart.FootL: return BodyPart.FootR;
                case BodyPart.FootR: return BodyPart.FootL;
                case BodyPart.BoobL: return BodyPart.BoobR;
                case BodyPart.BoobR: return BodyPart.BoobL;
                case BodyPart.ButtL: return BodyPart.ButtR;
                case BodyPart.ButtR: return BodyPart.ButtL;
                default: return p;
            }
        }

        // The part a Humanoid bone belongs to, or -1. Eyes and jaw are the head; fingers are the hand, toes the foot (no
        // parts of their own: dcain, 2026-11-12).
        internal static int PartOf(HumanBodyBones b)
        {
            string n = b.ToString();
            if (n.StartsWith("Left") && (n.Contains("Thumb") || n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little")))
                return (int)BodyPart.HandL;
            if (n.StartsWith("Right") && (n.Contains("Thumb") || n.Contains("Index") || n.Contains("Middle") || n.Contains("Ring") || n.Contains("Little")))
                return (int)BodyPart.HandR;
            switch (b)
            {
                case HumanBodyBones.Head: case HumanBodyBones.Jaw: case HumanBodyBones.LeftEye: case HumanBodyBones.RightEye:
                    return (int)BodyPart.Head;
                case HumanBodyBones.Neck: return (int)BodyPart.Neck;
                case HumanBodyBones.UpperChest: return (int)BodyPart.UpperChest;
                case HumanBodyBones.Chest: return (int)BodyPart.Chest;
                case HumanBodyBones.LeftHand: return (int)BodyPart.HandL;
                case HumanBodyBones.RightHand: return (int)BodyPart.HandR;
                case HumanBodyBones.LeftFoot: case HumanBodyBones.LeftToes: return (int)BodyPart.FootL;
                case HumanBodyBones.RightFoot: case HumanBodyBones.RightToes: return (int)BodyPart.FootR;
                case HumanBodyBones.Spine: return (int)BodyPart.Spine;
                case HumanBodyBones.Hips: return (int)BodyPart.Hips;
                case HumanBodyBones.LeftShoulder: return (int)BodyPart.ShoulderL;
                case HumanBodyBones.RightShoulder: return (int)BodyPart.ShoulderR;
                case HumanBodyBones.LeftUpperArm: return (int)BodyPart.UpperArmL;
                case HumanBodyBones.RightUpperArm: return (int)BodyPart.UpperArmR;
                case HumanBodyBones.LeftLowerArm: return (int)BodyPart.LowerArmL;
                case HumanBodyBones.RightLowerArm: return (int)BodyPart.LowerArmR;
                case HumanBodyBones.LeftUpperLeg: return (int)BodyPart.UpperLegL;
                case HumanBodyBones.RightUpperLeg: return (int)BodyPart.UpperLegR;
                case HumanBodyBones.LeftLowerLeg: return (int)BodyPart.LowerLegL;
                case HumanBodyBones.RightLowerLeg: return (int)BodyPart.LowerLegR;
                default: return -1;
            }
        }

        // The bone a part's collider sits on.
        private static HumanBodyBones BoneOf(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.Head: return HumanBodyBones.Head;
                case BodyPart.Neck: return HumanBodyBones.Neck;
                case BodyPart.UpperChest: return HumanBodyBones.UpperChest;
                case BodyPart.Chest: return HumanBodyBones.Chest;
                case BodyPart.HandL: return HumanBodyBones.LeftHand;
                case BodyPart.HandR: return HumanBodyBones.RightHand;
                case BodyPart.FootL: return HumanBodyBones.LeftFoot;
                case BodyPart.FootR: return HumanBodyBones.RightFoot;
                case BodyPart.Spine: return HumanBodyBones.Spine;
                case BodyPart.Hips: return HumanBodyBones.Hips;
                case BodyPart.ShoulderL: return HumanBodyBones.LeftShoulder;
                case BodyPart.ShoulderR: return HumanBodyBones.RightShoulder;
                case BodyPart.UpperArmL: return HumanBodyBones.LeftUpperArm;
                case BodyPart.UpperArmR: return HumanBodyBones.RightUpperArm;
                case BodyPart.LowerArmL: return HumanBodyBones.LeftLowerArm;
                case BodyPart.LowerArmR: return HumanBodyBones.RightLowerArm;
                case BodyPart.UpperLegL: return HumanBodyBones.LeftUpperLeg;
                case BodyPart.UpperLegR: return HumanBodyBones.RightUpperLeg;
                case BodyPart.LowerLegL: return HumanBodyBones.LeftLowerLeg;
                case BodyPart.LowerLegR: return HumanBodyBones.RightLowerLeg;
                default: return HumanBodyBones.LastBone;
            }
        }

        // Where the part's axis ends: the next bone of the limb (or of the spine for the torso). First one found wins.
        private static HumanBodyBones[] EndOf(BodyPart p)
        {
            switch (p)
            {
                case BodyPart.Neck: return new[] { HumanBodyBones.Head };
                case BodyPart.UpperChest: return new[] { HumanBodyBones.Neck, HumanBodyBones.Head };
                case BodyPart.Chest: return new[] { HumanBodyBones.UpperChest, HumanBodyBones.Neck, HumanBodyBones.Head };
                // Hands and feet: only the direction (the fingers / toes are part of them).
                case BodyPart.HandL: return new[] { HumanBodyBones.LeftMiddleProximal, HumanBodyBones.LeftIndexProximal, HumanBodyBones.LeftRingProximal };
                case BodyPart.HandR: return new[] { HumanBodyBones.RightMiddleProximal, HumanBodyBones.RightIndexProximal, HumanBodyBones.RightRingProximal };
                case BodyPart.FootL: return new[] { HumanBodyBones.LeftToes };
                case BodyPart.FootR: return new[] { HumanBodyBones.RightToes };
                case BodyPart.Spine: return new[] { HumanBodyBones.Chest, HumanBodyBones.UpperChest, HumanBodyBones.Neck };
                case BodyPart.Hips: return new[] { HumanBodyBones.Spine, HumanBodyBones.Chest };
                case BodyPart.ShoulderL: return new[] { HumanBodyBones.LeftUpperArm };
                case BodyPart.ShoulderR: return new[] { HumanBodyBones.RightUpperArm };
                case BodyPart.UpperArmL: return new[] { HumanBodyBones.LeftLowerArm };
                case BodyPart.UpperArmR: return new[] { HumanBodyBones.RightLowerArm };
                case BodyPart.LowerArmL: return new[] { HumanBodyBones.LeftHand };
                case BodyPart.LowerArmR: return new[] { HumanBodyBones.RightHand };
                case BodyPart.UpperLegL: return new[] { HumanBodyBones.LeftLowerLeg };
                case BodyPart.UpperLegR: return new[] { HumanBodyBones.RightLowerLeg };
                case BodyPart.LowerLegL: return new[] { HumanBodyBones.LeftFoot };
                case BodyPart.LowerLegR: return new[] { HumanBodyBones.RightFoot };
                default: return new HumanBodyBones[0];
            }
        }

        // The next limb part (a twist bone beside it, on its axis, joins it), or -1.
        private static int NextLimb(int part)
        {
            switch ((BodyPart)part)
            {
                case BodyPart.ShoulderL: return (int)BodyPart.UpperArmL;
                case BodyPart.ShoulderR: return (int)BodyPart.UpperArmR;
                case BodyPart.UpperArmL: return (int)BodyPart.LowerArmL;
                case BodyPart.UpperArmR: return (int)BodyPart.LowerArmR;
                case BodyPart.UpperLegL: return (int)BodyPart.LowerLegL;
                case BodyPart.UpperLegR: return (int)BodyPart.LowerLegR;
                default: return -1;
            }
        }

        private static bool IsTorso(BodyPart p) { return p == BodyPart.UpperChest || p == BodyPart.Chest || p == BodyPart.Spine || p == BodyPart.Hips; }
    }
}
