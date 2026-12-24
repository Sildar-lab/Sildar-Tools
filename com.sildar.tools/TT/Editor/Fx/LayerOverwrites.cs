using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

namespace Sildar.ToggleTweak.Editor
{
    // A later layer that wins over a card (Check tab, FX layers): a layer that is not Toggle Tweak's, after the card's own
    // layer or the combined DBT layer, whose clips write the same path, type and property. Only Override layers with weight
    // above 0. A card in the combined DBT writes through its own tree there. The layer a Reaction card loses to gets no
    // line for that card. Read only.
    internal static class LayerOverwrites
    {
        internal const int MaxLines = 6;

        // The Check tab lines: one per pair, at most MaxLines (the last one counts the rest).
        public static List<string> Lines(AnimatorController fx, ToggleTweakProjectData project)
        {
            List<KeyValuePair<string, string>> pairs = Find(fx, project);
            int shown = pairs.Count > MaxLines ? MaxLines - 1 : pairs.Count;
            List<string> lines = pairs.Take(shown)
                .Select(p => "'" + p.Key + "' comes after the card '" + p.Value + "' and writes the same value: '" + p.Key + "' wins while it plays.")
                .ToList();
            if (pairs.Count > shown)
                lines.Add("... and " + (pairs.Count - shown) + " more like these.");
            return lines;
        }

        // (later layer, card name), in layer order.
        public static List<KeyValuePair<string, string>> Find(AnimatorController fx, ToggleTweakProjectData project)
        {
            var pairs = new List<KeyValuePair<string, string>>();
            if (fx == null || project == null || project.toggles == null)
                return pairs;
            var cards = new List<KeyValuePair<string, HashSet<string>>>(); // card name, curves; the layers so far
            var losesTo = new Dictionary<HashSet<string>, string>(); // a Reaction card's curves -> the layer it loses to
            foreach (AnimatorControllerLayer layer in fx.layers)
            {
                ToggleConfiguration card;
                FxLayerOwner owner = FxLayerOwners.OwnerOf(project, layer.name, out card);
                IEnumerable<Motion> motions = MenuImportScanner.AllStates(layer.stateMachine).Select(s => s.motion);
                if (owner == FxLayerOwner.TtCard)
                {
                    cards.Add(new KeyValuePair<string, HashSet<string>>(card.toggleName, Curves(motions.SelectMany(m => Clips(m, 0)))));
                    if (card.liveSetup && card.live != null)
                        losesTo[cards[cards.Count - 1].Value] = card.live.losesToLayer;
                }
                else if (owner == FxLayerOwner.Dbt)
                    AddDbtCards(cards, project, motions);
                else if (owner == FxLayerOwner.Creator && cards.Count > 0 && layer.defaultWeight > 0f &&
                         layer.blendingMode == AnimatorLayerBlendingMode.Override)
                {
                    HashSet<string> written = Curves(motions.SelectMany(m => Clips(m, 0)));
                    pairs.AddRange(cards.Where(c => c.Value.Overlaps(written) && !(losesTo.TryGetValue(c.Value, out string to) && to == layer.name))
                        .Select(c => new KeyValuePair<string, string>(layer.name, c.Key)));
                }
            }
            return pairs.Distinct().ToList();
        }

        // Every value the layer's clips write (path, type, property).
        internal static HashSet<string> CurvesOf(AnimatorControllerLayer layer) =>
            Curves(MenuImportScanner.AllStates(layer.stateMachine).SelectMany(s => Clips(s.motion, 0)));

        // The cards of the combined DBT layer: each owns the tree that blends on its parameter.
        private static void AddDbtCards(List<KeyValuePair<string, HashSet<string>>> cards, ToggleTweakProjectData project,
            IEnumerable<Motion> motions)
        {
            foreach (BlendTree tree in motions.SelectMany(m => Trees(m, 0)))
            {
                if (tree.blendType == BlendTreeType.Direct)
                    continue;
                ToggleConfiguration card = project.toggles.FirstOrDefault(t => t != null && t.inDbt && t.parameterName == tree.blendParameter);
                if (card != null)
                    cards.Add(new KeyValuePair<string, HashSet<string>>(card.toggleName, Curves(Clips(tree, 0))));
            }
        }

        private static IEnumerable<BlendTree> Trees(Motion motion, int depth)
        {
            if (motion is BlendTree tree && depth < 8)
            {
                yield return tree;
                foreach (ChildMotion child in tree.children)
                    foreach (BlendTree t in Trees(child.motion, depth + 1))
                        yield return t;
            }
        }

        private static IEnumerable<AnimationClip> Clips(Motion motion, int depth)
        {
            if (motion is AnimationClip clip)
                yield return clip;
            else if (motion is BlendTree tree && depth < 8)
                foreach (ChildMotion child in tree.children)
                    foreach (AnimationClip c in Clips(child.motion, depth + 1))
                        yield return c;
        }

        private static HashSet<string> Curves(IEnumerable<AnimationClip> clips)
        {
            var set = new HashSet<string>();
            foreach (AnimationClip clip in clips.Where(c => c != null).Distinct())
                foreach (EditorCurveBinding b in AnimationUtility.GetCurveBindings(clip)
                             .Concat(AnimationUtility.GetObjectReferenceCurveBindings(clip)))
                    set.Add(b.path + "|" + b.type.Name + "|" + b.propertyName);
            return set;
        }
    }
}
