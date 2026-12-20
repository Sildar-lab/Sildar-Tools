using System;
using UnityEngine;
using VRC.Dynamics;
using VRC.SDK3.Dynamics.PhysBone;
using VRC.SDKBase.Validation.Performance;
using VRC.SDKBase.Validation.Performance.Stats;

namespace Sildar.ComponentTweak.Editor
{
    // The numbers of the VRChat SDK. This is the only file that touches the SDK performance API,
    // so an SDK upgrade only needs a fix here. If anything fails, Component Tweak uses its own formula.
    //
    // API used (all public):
    //   AvatarPerformance.CalculatePerformanceStats(name, avatar, stats, isMobile)  -> the four totals
    //   AvatarPerformanceStats.CalculateAllPerformanceRatings / GetPerformanceRatingForCategory -> the ranks
    //   PhysBonePerformanceScanner.RunPerformanceScan(avatar, stats, ignore) -> the numbers of ONE PhysBone
    // Not used on purpose: AvatarPerformance.ShouldIgnoreComponent (a global static; setting it could leak).
    internal static partial class AvatarScanner
    {
        private static void ApplySdk(GameObject avatar, ScanResult result)
        {
            // Start with the CT estimate, so the fallback is already in place.
            result.sdkComponents = result.estComponents;
            result.sdkTransforms = result.estTransforms;
            result.sdkColliders = result.estColliders;
            result.sdkChecks = result.estChecks;
            result.sdkOk = false;

            try
            {
                // PC only for now (isMobile = false). Quest comes later.
                var stats = new AvatarPerformanceStats(false);
                AvatarPerformance.CalculatePerformanceStats(avatar.name, avatar, stats, false);
                if (!stats.physBone.HasValue)
                    throw new Exception("The SDK returned no PhysBone stats.");

                int components = stats.physBone.Value.componentCount;
                int transforms = stats.physBone.Value.transformCount;
                int colliders = stats.physBone.Value.colliderCount;
                int checks = stats.physBone.Value.collisionCheckCount;

                stats.CalculateAllPerformanceRatings(false);
                result.rankComponents = stats.GetPerformanceRatingForCategory(AvatarPerformanceCategory.PhysBoneComponentCount);
                result.rankTransforms = stats.GetPerformanceRatingForCategory(AvatarPerformanceCategory.PhysBoneTransformCount);
                result.rankColliders = stats.GetPerformanceRatingForCategory(AvatarPerformanceCategory.PhysBoneColliderCount);
                result.rankChecks = stats.GetPerformanceRatingForCategory(AvatarPerformanceCategory.PhysBoneCollisionCheckCount);
                FillNextLimits(stats, result);

                // Per PhysBone: the SDK scanner with a local ignore filter that keeps only this component.
                var scanner = new PhysBonePerformanceScanner();
                foreach (PhysBoneInfo info in result.physBones)
                {
                    VRCPhysBoneBase target = info.component;
                    var one = new AvatarPerformanceStats(false);
                    // The synchronous version. (The enumerator version waits for the next frame after a few scans and never ends inside one call.)
                    scanner.RunPerformanceScan(avatar, one,
                        c => IsEditorOnly(c, avatar) || (c is VRCPhysBoneBase && c != target));
                    if (!one.physBone.HasValue)
                        continue;
                    info.transforms = one.physBone.Value.transformCount;
                    info.colliders = one.physBone.Value.colliderCount;
                    info.checks = one.physBone.Value.collisionCheckCount;
                }

                result.sdkComponents = components;
                result.sdkTransforms = transforms;
                result.sdkColliders = colliders;
                result.sdkChecks = checks;
                result.sdkOk = true;
            }
            catch (Exception e)
            {
                // Fallback: the CT estimate (per PhysBone numbers keep the estimate), ranks stay None.
                result.sdkOk = false;
                result.sdkError = e.Message;
                result.sdkComponents = result.estComponents;
                result.sdkTransforms = result.estTransforms;
                result.sdkColliders = result.estColliders;
                result.sdkChecks = result.estChecks;
                result.rankComponents = result.rankTransforms = result.rankColliders = result.rankChecks = PerformanceRating.None;
                foreach (PhysBoneInfo info in result.physBones)
                {
                    info.transforms = info.estTransforms;
                    info.colliders = info.estColliders;
                    info.checks = info.estChecks;
                }
            }
        }

        // The limit of the next better rank, for the tooltips. Any failure just leaves the limit out.
        private static void FillNextLimits(AvatarPerformanceStats stats, ScanResult result)
        {
            try
            {
                PerformanceRating[] ranks = { result.rankComponents, result.rankTransforms, result.rankColliders, result.rankChecks };
                for (int i = 0; i < 4; i++)
                {
                    PerformanceRating better;
                    switch (ranks[i])
                    {
                        case PerformanceRating.VeryPoor: better = PerformanceRating.Poor; break;
                        case PerformanceRating.Poor: better = PerformanceRating.Medium; break;
                        case PerformanceRating.Medium: better = PerformanceRating.Good; break;
                        case PerformanceRating.Good: better = PerformanceRating.Excellent; break;
                        default: continue;
                    }
                    int limit = LimitFor(better, i);
                    if (limit < 0)
                        continue;
                    result.nextLimit[i] = limit;
                    result.nextRank[i] = RankName(better);
                }
            }
            catch (Exception)
            {
            }
        }

        // The PC rank a value would get in one stat (0 PhysBones, 1 transforms, 2 colliders, 3 collision checks), from the
        // SDK's limits. None when the SDK can't tell (then the window shows no rank).
        internal static PerformanceRating RankFor(int index, int value)
        {
            try
            {
                foreach (PerformanceRating r in new[] { PerformanceRating.Excellent, PerformanceRating.Good, PerformanceRating.Medium, PerformanceRating.Poor })
                {
                    int limit = LimitFor(r, index);
                    if (limit < 0)
                        return PerformanceRating.None;
                    if (value <= limit)
                        return r;
                }
                return PerformanceRating.VeryPoor;
            }
            catch (Exception)
            {
                return PerformanceRating.None;
            }
        }

        // The SDK's PC limit of one stat (0 PhysBones, 1 transforms, 2 colliders, 3 collision checks) for a rank; -1 when
        // the SDK has no level for it. May throw like the SDK call: callers catch.
        internal static int LimitFor(PerformanceRating rating, int index)
        {
            AvatarPerformanceStatsLevel level = AvatarPerformanceStats.GetStatLevelForRating(rating, false);
            if (level == null)
                return -1;
            return index == 0 ? level.physBone.componentCount
                 : index == 1 ? level.physBone.transformCount
                 : index == 2 ? level.physBone.colliderCount
                 : level.physBone.collisionCheckCount;
        }

        internal static string RankName(PerformanceRating rating)
        {
            switch (rating)
            {
                case PerformanceRating.Excellent: return "Excellent";
                case PerformanceRating.Good: return "Good";
                case PerformanceRating.Medium: return "Medium";
                case PerformanceRating.Poor: return "Poor";
                case PerformanceRating.VeryPoor: return "Very Poor";
                default: return "";
            }
        }
    }
}
