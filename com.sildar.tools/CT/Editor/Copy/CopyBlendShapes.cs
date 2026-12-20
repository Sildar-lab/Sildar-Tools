using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Sildar.ComponentTweak.Editor
{
    // One blendshape whose weight may be copied: same mesh path on both avatars, same shape name, different weight.
    internal sealed class CopyBlendEntry
    {
        public string path;                 // mesh object path below the avatar root ("" = the root)
        public string shape;                // blendshape name (the same on both meshes)
        public SkinnedMeshRenderer source;  // null for an entry made from a shapes file (the weight is `to`)
        public SkinnedMeshRenderer target;
        public float from, to;              // target weight now, source weight (after the copy)

        public string Key { get { return CopyBlendShapes.KeyOf(path, shape); } }
    }

    // Copy tab engine, blendshapes option: every Skinned Mesh Renderer of the source whose object exists on the target (same path,
    // a clear name at every level) and every blendshape name both meshes have whose weight differs is a candidate. The window
    // lists them per mesh and the user unticks the ones to leave out (CopyOptions.blendSkip). Only the weights change: never the
    // mesh, materials or bones. Never inside an add-on (prefab, unpacked, Modular Avatar / VRCFury) on either side.
    internal static class CopyBlendShapes
    {
        internal const float WeightEps = 0.01f;

        internal static string KeyOf(string path, string shape)
        {
            return path + "|" + shape;
        }

        internal static void Plan(CopyPlan plan, SafetyChecks sourceSafety, SafetyChecks targetSafety)
        {
            CopyOptions o = plan.options;
            if (!o.copyBlendShapes)
                return;
            foreach (CopyBlendEntry c in Candidates(plan.source, plan.target, sourceSafety, targetSafety))
                if (!o.blendSkip.Contains(c.Key))
                    plan.blendShapes.Add(c);
        }

        // Every shape that differs, mesh by mesh in hierarchy order, shapes in the source mesh's order. Shared by the plan and the window.
        internal static List<CopyBlendEntry> Candidates(GameObject source, GameObject target, SafetyChecks sourceSafety, SafetyChecks targetSafety)
        {
            var list = new List<CopyBlendEntry>();
            if (source == null || target == null)
                return list;
            Transform sRoot = source.transform, tRoot = target.transform;
            foreach (SkinnedMeshRenderer s in source.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                string path;
                Transform t = Match(s.transform, sRoot, tRoot, sourceSafety, targetSafety, out path);
                SkinnedMeshRenderer tm = t != null ? t.GetComponent<SkinnedMeshRenderer>() : null;
                if (tm == null || s.sharedMesh == null || tm.sharedMesh == null)
                    continue;
                Mesh sMesh = s.sharedMesh, tMesh = tm.sharedMesh;
                for (int i = 0; i < sMesh.blendShapeCount; i++)
                {
                    string name = sMesh.GetBlendShapeName(i);
                    int j = tMesh.GetBlendShapeIndex(name);
                    if (j < 0)
                        continue;
                    float to = s.GetBlendShapeWeight(i), from = tm.GetBlendShapeWeight(j);
                    if (Mathf.Abs(to - from) > WeightEps)
                        list.Add(new CopyBlendEntry { path = path, shape = name, source = s, target = tm, from = from, to = to });
                }
            }
            return list;
        }

        // The target object at the same path as s, or null: every level must have one child of that name on both sides, and no
        // level may be an add-on on either side.
        private static Transform Match(Transform s, Transform sRoot, Transform tRoot, SafetyChecks sourceSafety, SafetyChecks targetSafety, out string path)
        {
            path = "";
            var chain = new List<Transform>();
            for (Transform p = s; p != null && p != sRoot; p = p.parent)
                chain.Insert(0, p);
            if (s != sRoot && (chain.Count == 0 || chain[0].parent != sRoot))
                return null;   // not under the source root
            Transform sCur = sRoot, tCur = tRoot;
            foreach (Transform sc in chain)
            {
                Transform tc = CopyTransforms.UniqueChild(tCur, sc.name);
                if (tc == null || CopyTransforms.UniqueChild(sCur, sc.name) != sc)
                    return null;
                if (CopyTransforms.IsAddon(sc, sRoot, sourceSafety) || CopyTransforms.IsAddon(tc, tRoot, targetSafety))
                    return null;
                path = path.Length == 0 ? sc.name : path + "/" + sc.name;
                sCur = sc;
                tCur = tc;
            }
            return tCur;
        }

        // Called inside the Undo group of ComponentCopier.Apply. One report line per mesh.
        internal static void Apply(CopyPlan plan, CopyResult result)
        {
            ApplyEntries(plan.blendShapes, ComponentCopier.UndoName, result);
        }

        // The weights of the entries onto their target meshes. The source weight is read from the source mesh (an avatar copy); an entry
        // with no source at all (a shapes file) carries its weight in `to`. The caller owns the Undo group.
        internal static void ApplyEntries(List<CopyBlendEntry> entries, string undoName, CopyResult result)
        {
            var perMesh = new Dictionary<SkinnedMeshRenderer, int>();
            var order = new List<SkinnedMeshRenderer>();
            var pathOf = new Dictionary<SkinnedMeshRenderer, string>();
            foreach (CopyBlendEntry c in entries)
            {
                bool fromFile = ReferenceEquals(c.source, null);
                if ((!fromFile && (c.source == null || c.source.sharedMesh == null)) || c.target == null || c.target.sharedMesh == null)
                {
                    result.skipped++;
                    result.lines.Add("Blendshape: " + c.path + " / " + c.shape + ": skipped (the mesh is gone)");
                    continue;
                }
                int i = fromFile ? 0 : c.source.sharedMesh.GetBlendShapeIndex(c.shape), j = c.target.sharedMesh.GetBlendShapeIndex(c.shape);
                if (i < 0 || j < 0)
                {
                    result.skipped++;
                    result.lines.Add("Blendshape: " + c.path + " / " + c.shape + ": skipped (the shape is gone)");
                    continue;
                }
                float to = fromFile ? c.to : c.source.GetBlendShapeWeight(i);
                if (Mathf.Approximately(c.target.GetBlendShapeWeight(j), to))
                    continue;   // already the same: no line, nothing recorded
                if (!perMesh.ContainsKey(c.target))
                {
                    Undo.RecordObject(c.target, undoName);
                    perMesh[c.target] = 0;
                    order.Add(c.target);
                    pathOf[c.target] = c.path;
                }
                c.target.SetBlendShapeWeight(j, to);
                perMesh[c.target]++;
                result.blendShapes++;
            }
            foreach (SkinnedMeshRenderer t in order)
            {
                EditorUtility.SetDirty(t);
                PrefabUtility.RecordPrefabInstancePropertyModifications(t);
                int n = perMesh[t];
                result.lines.Add("Blendshapes: " + (pathOf[t].Length > 0 ? pathOf[t] : t.name) + ": " + n + (n == 1 ? " weight" : " weights") + " copied");
            }
        }
    }
}
