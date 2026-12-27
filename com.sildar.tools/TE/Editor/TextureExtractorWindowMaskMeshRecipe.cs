#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.UIElements;
using UnityEngine;
using UnityEngine.UIElements;
using Sildar.ToggleTweak.Editor;

namespace Sildar.TextureExtractor
{
    // The Mask tab, Mesh part, made masks (plan te-mask-remake): the "Made mask" field and "Replace this file", which draws the mask again
    // with the settings of now into the same file; picking a made mask loads its settings, picked vertices and painted pixels back into the card.
    // Fills the recipe that goes into the file from the card. Logic: Mask/MaskMeshRecipe.cs.
    public partial class TextureExtractorWindow
    {
        internal Texture2D _maskMade;                 // the mask in "Made mask"
        private string _maskMadeProblem;              // why it can not be replaced (null = it can); kept, because reading the mark on every brush dab is slow
        private Label _maskMadeNote;
        private ObjectField _maskMadeField;
        private Button _maskMeshReplaceButton;
        // Both live as long as the window. Asset GUID -> hash of the picture as this window last wrote it (Create mask, Replace this file);
        // and the files that were replaced once, so they are not asked about again.
        private readonly Dictionary<string, string> _maskMadeWritten = new Dictionary<string, string>();
        private readonly HashSet<string> _maskReplacedOnce = new HashSet<string>();
        internal Func<string, bool> _maskReplaceConfirm; // tests answer the questions here (null = the dialog)
        // Picking a mask waits until Unity's object picker is closed (every click in its list is a pick).
        [NonSerialized] private bool _maskLoadPending, _maskRetryPending;
        private Texture2D _maskLoadPick;
        private bool _maskLoadWaiting;                // the avatar or renderer of the made mask was not found: the rest loads when an avatar is picked
        // The picture of the made mask holds hand work that could not be loaded: Replace this file always asks.
        private bool _maskMadeLostVertices, _maskMadeLostPixels;
        // The mesh and UV set that hand work belongs to; going to another one and back can empty the card.
        private Mesh _maskHandMesh;
        private int _maskHandUv;
        private bool _maskHandLeft;
        // The hand work of the card as it is in a mask file (null = in none): anything else is asked about before a load replaces it.
        [NonSerialized] private Dictionary<int, float> _maskSavedVertices;
        [NonSerialized] private byte[] _maskSavedPixels;

        // "Made mask" in the Save block, with the line that says why a picked texture can not be replaced.
        private void AddMaskMadeField(VisualElement section)
        {
            _maskMadeField = new ObjectField("Made mask") { name = "te-mask-mesh-made", objectType = typeof(Texture2D), allowSceneObjects = false, value = _maskMade };
            _maskMadeField.tooltip = "A mask this card made: loads its settings, and Replace this file writes into it.";
            _maskMadeField.RegisterValueChangedCallback(evt => MaskMadePicked(evt.newValue as Texture2D));
            section.Add(_maskMadeField);
            _maskMadeNote = ToggleTweakUi.MakeLabel("", ToggleTweakStyle.WarningText, null, true, null, null, null, null, null, 2f);
            _maskMadeNote.name = "te-mask-mesh-made-note";
            section.Add(_maskMadeNote);
            SetMaskMade(_maskMade);
        }

        private void SetMaskMade(Texture2D mask)
        {
            _maskMade = mask;
            _maskMadeProblem = MaskMadeProblem(mask);
            if (_maskMadeField != null) _maskMadeField.SetValueWithoutNotify(mask);
            UpdateMaskMadeNote();
            UpdateMaskMeshButtons();
        }

        // The line under "Made mask": why it can not be replaced, what it waits for, or what a replace would lose (the message bar cuts a long text).
        private void UpdateMaskMadeNote()
        {
            if (_maskMadeNote == null) return;
            string lost = MaskMeshRecipe.HandWorkText(_maskMadeLostVertices, _maskMadeLostPixels);
            _maskMadeNote.text = _maskMade == null ? "" : _maskMadeProblem ?? (_maskLoadWaiting ? "Its avatar or mesh was not found. Pick the avatar above to load the rest."
                : lost.Length > 0 ? "The card does not have its " + lost + ": Replace this file would remove them from the picture." : "");
            _maskMadeNote.style.display = _maskMadeNote.text.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None;
        }

        // After a write: remembers the picture and the hand work in it, and shows the file in "Made mask".
        private void RememberMaskMade(string path)
        {
            _maskMadeWritten[AssetDatabase.AssetPathToGUID(path)] = MaskMeshRecipe.HashBytes(File.ReadAllBytes(path));
            var mask = AssetDatabase.LoadAssetAtPath<Texture2D>(path);
            MaskMeshRecipe written = MaskMeshRecipe.Read(mask);
            _maskSavedVertices = written != null && written.Vertices.Length > 0 ? _maskMeshSelection.ToAmounts() : null;
            _maskSavedPixels = written != null && written.Pixels.Length > 0 ? (byte[])_maskPaintLayer.PaintedData.Clone() : null;
            SetMaskLoadState(false, false, false);
            SetMaskMade(mask);
        }

        private void SetMaskLoadState(bool waiting, bool lostVertices, bool lostPixels)
        {
            _maskLoadWaiting = waiting;
            _maskMadeLostVertices = lostVertices;
            _maskMadeLostPixels = lostPixels;
            _maskHandMesh = _maskMeshMesh;
            _maskHandUv = _maskMeshUv;
            _maskHandLeft = false;
        }

        // Why this texture can not be replaced (null = it can).
        private static string MaskMadeProblem(Texture2D mask)
        {
            if (mask == null) return "Pick a mask this card made.";
            MaskMeshRecipe recipe = MaskMeshRecipe.Read(mask);
            if (recipe != null) return recipe.Newer ? "Made by a newer version of Texture Extractor: update the tool to load or replace it." : null;
            return MaskMeshRecipe.InAssets(AssetDatabase.GetAssetPath(mask))
                ? "Not made by this card (or by an older version), so it can not be replaced."
                : "Not a file inside Assets, so it can not be replaced.";
        }

        private void AddMaskReplaceButton(VisualElement into)
        {
            _maskMeshReplaceButton = ToggleTweakUi.MakeSmallButton("Replace this file", null, MaskMeshReplaceClicked, 4f);
            _maskMeshReplaceButton.name = "te-mask-mesh-replace-button";
            ToggleTweakStyle.StyleColorBold(_maskMeshReplaceButton, ToggleTweakStyle.Red, Color.white);
            into.Add(_maskMeshReplaceButton);
            NoteMaskHandWorkLeft();
        }

        // Runs on every rebuild of the card, so after every change of mesh or UV set and before the user can pick or paint there: another mesh
        // empties the hand work, and it does not always come back with the mesh. What did not come back is lost for the made mask.
        private void NoteMaskHandWorkLeft()
        {
            if (_maskMade == null || _maskMadeProblem != null) return;
            if (_maskMeshMesh != _maskHandMesh || _maskMeshUv != _maskHandUv) { _maskHandLeft = true; return; }
            if (!_maskHandLeft) return;
            _maskHandLeft = false;
            MaskMeshRecipe made = MaskMeshRecipe.Read(_maskMade);
            if (made == null) return;
            if (made.MadeWithVertices && !MaskHasVertices()) _maskMadeLostVertices = true;
            if (made.MadeWithPixels && !MaskHasPixels()) _maskMadeLostPixels = true;
            UpdateMaskMadeNote();
        }

        private bool MaskHasVertices() { return _maskMeshSelection != null && _maskMeshSelection.Count > 0; }

        // Only a file this card made shows the button; it is grey with the reason while the card is not ready.
        private void UpdateMaskReplaceButton(string tip)
        {
            if (_maskMeshReplaceButton == null) return;
            _maskMeshReplaceButton.style.display = _maskMade != null && _maskMadeProblem == null ? DisplayStyle.Flex : DisplayStyle.None;
            _maskMeshReplaceButton.SetEnabled(MaskMeshReady());
            _maskMeshReplaceButton.tooltip = tip ?? "";
        }

        // The values of the card as a recipe. The hand work is packed separately (AddMaskHandWork): it is slow and the question does not need it.
        private MaskMeshRecipe BuildMaskRecipe()
        {
            Renderer renderer = _maskMeshRenderers[_maskMeshRendererIndex];
            var recipe = new MaskMeshRecipe
            {
                AvatarId = MaskMeshRecipe.StableId(_maskMeshRoot),
                AvatarName = _maskMeshRoot != null ? _maskMeshRoot.name : "",
                RendererId = MaskMeshRecipe.StableId(renderer),
                RendererPath = MaskPathBelowAvatar(renderer.transform),
                RendererName = renderer.name,
                Uv = _maskMeshUv,
                Source = _maskMeshSource.ToString(),
                IncludeChildren = _maskMeshChildren,
                BlendShape = _maskMeshShape >= 0 && _maskMeshShape < _maskMeshMesh.blendShapeCount ? _maskMeshMesh.GetBlendShapeName(_maskMeshShape) : "",
                ShapeThreshold = _maskMeshShapeThreshold,
                DistanceCm = _maskMeshDistanceCm,
                Falloff = MaskFalloffName(_maskMeshFalloffSmooth),
                Axis = _maskMeshAxis == 0 ? "X" : _maskMeshAxis == 1 ? "Y" : "Z",
                AxisSpace = _maskMeshAxisWorld ? "World" : "Local",
                AxisFromCm = _maskMeshAxisFromCm,
                AxisToCm = _maskMeshAxisToCm,
                AxisFalloff = MaskFalloffName(_maskMeshAxisSmooth),
                CurveKind = _maskMeshCurveMode.ToString(),
                CurveStrength = _maskMeshCurveStrength,
                Edge = _maskMeshHard ? "Hard" : "Soft",
                Blur = _maskMeshBlur,
                Soften = _maskMeshSoften,
                Invert = _maskMeshInvert,
                Facing = _maskMeshFacing.ToString(),
                FacingWhite = _maskMeshFacingWhite,
                FacingBlack = _maskMeshFacingBlack,
                Resolution = MaskResolutions[_maskMeshResolution],
                Padding = _maskMeshPadding
            };
            recipe.SetMesh(_maskMeshMesh);
            MaskTickedSubmeshes(out recipe.Materials);
            if (_maskMeshOther != null)
            {
                recipe.OtherId = MaskMeshRecipe.StableId(_maskMeshOther);
                recipe.OtherPath = MaskPathBelowAvatar(_maskMeshOther.transform);
                recipe.OtherName = _maskMeshOther.name;
            }
            var bones = new List<int>(_maskMeshBonePicked);
            bones.Sort();
            foreach (int b in bones)
            {
                Transform bone = _maskMeshBones != null && b < _maskMeshBones.Length ? _maskMeshBones[b] : null;
                recipe.Bones.Add(new MaskMeshRecipe.Bone { Index = b, Path = bone != null ? MaskPathBelowAvatar(bone) : "" });
            }
            return recipe;
        }

        private static string MaskFalloffName(bool smooth) { return smooth ? "Smooth" : "Linear"; }

        // The path without the avatar's own name ("" = the avatar itself).
        private string MaskPathBelowAvatar(Transform t)
        {
            return AnimationUtility.CalculateTransformPath(t, _maskMeshRoot != null ? _maskMeshRoot.transform : null);
        }

        // Puts the picked vertices (only when they make the mask) and the painted pixels (they always count) into the recipe. Returns a
        // warning when they are too big to keep, else "".
        private string AddMaskHandWork(MaskMeshRecipe recipe)
        {
            Dictionary<int, float> vertices = _maskMeshSource == MaskSource.Selection && _maskMeshSelection != null ? _maskMeshSelection.ToAmounts() : null;
            int size = recipe.SetHandWork(vertices, _maskPaintLayer != null ? _maskPaintLayer.PaintedData : null);
            return recipe.HandWorkLeftOut
                ? " The " + MaskMeshRecipe.HandWorkText(recipe.VerticesLeftOut, recipe.PixelsLeftOut) + " are in the picture, but too big to keep as settings (" + Mathf.CeilToInt(size / 1024f) + " KB, the limit is " + MaskMeshRecipe.MaxHandWork / 1024 + " KB)."
                : "";
        }

        private void MaskMeshReplaceClicked()
        {
            if (_maskLoadPending || MaskMeshRereadIfChanged() || !MaskMeshReady()) return;
            MaskMeshRecipe old = MaskMeshRecipe.Read(_maskMade);
            if (old == null || old.Newer) // deleted or its mark removed since it was picked
            {
                SetMaskMade(_maskMade);
                SetMessage("Made mask: " + MaskMadeProblem(_maskMade), ToggleTweakStyle.WarningText);
                return;
            }
            string path = AssetDatabase.GetAssetPath(_maskMade);
            string problem = MaskMeshRecipe.WriteProblem(path);
            if (problem != null) { SetMessage(problem, ToggleTweakStyle.WarningText); return; }

            string guid = AssetDatabase.AssetPathToGUID(path), last;
            bool changed = _maskMadeWritten.TryGetValue(guid, out last) && last != MaskMeshRecipe.HashBytes(File.ReadAllBytes(path));
            string missing = MaskMeshRecipe.HandWorkText(old.MadeWithVertices && (_maskMadeLostVertices || !MaskHasVertices()), old.MadeWithPixels && (_maskMadeLostPixels || old.Uv != _maskMeshUv || !MaskHasPixels())); // paint of one UV set is not the paint of another
            string question = MaskMeshRecipe.ReplaceQuestion(path, old, BuildMaskRecipe(), !_maskReplacedOnce.Contains(guid), changed, missing);
            if (question != null && !AskMask(question, "Replace"))
            {
                SetMessage("Cancelled: " + path + " was not changed.", ToggleTweakStyle.LightGrey);
                return;
            }
            try
            {
                string note;
                if (DrawMaskFile((pixels, userData) => { MaskChannels.WriteAt(pixels, path, false, userData); return path; }, out note) == null) return;
                _maskReplacedOnce.Add(guid);
                RememberMaskMade(path);
                string text = path + " replaced (" + MaskResolutions[_maskMeshResolution] + " px)." + note;
                ActionLog.Add("Mask from mesh", text, note.Length > 0 ? ActionLevel.Warning : ActionLevel.Ok);
                SetMessage(text + " See the Log tab.", note.Length > 0 ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) // locked while the mask was drawn, or the disk is full
            {
                string text = path + " could not be replaced: " + ex.Message;
                ActionLog.Add("Mask from mesh", text, ActionLevel.Warning);
                SetMessage(text, ToggleTweakStyle.WarningText);
            }
        }

        private bool AskMask(string question, string yes)
        {
            return _maskReplaceConfirm != null ? _maskReplaceConfirm(question) : EditorUtility.DisplayDialog(Title, question, yes, "Cancel");
        }

        // ---- Load the settings of a made mask ----

        private void MaskMadePicked(Texture2D mask)
        {
            _maskLoadPick = mask;
            if (_maskLoadPending) return;
            _maskLoadPending = true;
            AfterObjectPicker(() => { _maskLoadPending = false; LoadMaskMade(_maskLoadPick); });
        }

        // The avatar of the card changed: a load that waits for it goes on.
        private void RetryMaskLoad()
        {
            if (!_maskLoadWaiting || _maskRetryPending) return;
            _maskRetryPending = true;
            AfterObjectPicker(() => { _maskRetryPending = false; LoadMaskRest(); });
        }

        private void AfterObjectPicker(Action run)
        {
            rootVisualElement.schedule.Execute(() => { if (ObjectPickerOpen()) rootVisualElement.schedule.Execute(() => AfterObjectPicker(run)).StartingIn(150); else run(); });
        }

        internal void LoadMaskMade(Texture2D mask)
        {
            if (MaskMadeProblem(mask) != null) // also None: the card stays as it is
            {
                SetMaskLoadState(false, false, false);
                SetMaskMade(mask);
                return;
            }
            LoadMaskRecipe(mask, MaskMeshRecipe.Read(mask), false);
        }

        internal void LoadMaskRest()
        {
            if (!_maskLoadWaiting || _maskMeshRoot == null) return;
            if (MaskMadeProblem(_maskMade) != null) LoadMaskMade(_maskMade);
            else LoadMaskRecipe(_maskMade, MaskMeshRecipe.Read(_maskMade), true);
        }

        // Puts a recipe into the card. rest = the values are already there, only what needs the mesh is loaded, for the avatar in the card.
        private void LoadMaskRecipe(Texture2D mask, MaskMeshRecipe recipe, bool rest)
        {
            GameObject own = rest ? null : FromId<GameObject>(recipe.AvatarId);
            GameObject avatar = own;
            Renderer renderer = own != null ? recipe.FindRenderer(own) : null;
            if (renderer == null && _maskMeshRoot != null) { avatar = _maskMeshRoot; renderer = recipe.FindRenderer(avatar); }

            var notes = new List<string>();
            var missing = new List<string>();
            var vertices = new Dictionary<int, float>();
            byte[] pixels = null;
            Mesh mesh = null;
            if (renderer != null)
            {
                string note = "";
                mesh = MaskWeightSource.MeshOf(renderer, out note);
                if (mesh != null)
                {
                    vertices = recipe.VerticesFor(mesh, out note);
                    if (MaskWeightSource.Uvs(mesh, recipe.Uv) != null) pixels = recipe.UnpackPixels(); // painted in that UV set: they mean nothing in another one
                    if (recipe.Pixels.Length > 0 && pixels == null) notes.Add("The painted pixels could not be loaded.");
                }
                if (!string.IsNullOrEmpty(note)) notes.Insert(0, note);
                if (own == null && !rest && avatar.name != recipe.AvatarName) notes.Insert(0, "Its avatar " + recipe.AvatarName + " was not found, so it is loaded for " + avatar.name + ".");
            }
            // Also when the avatar is missing: picking it for the rest of the load empties the hand work of the card.
            string question = MaskLoadQuestion(mask, recipe, mesh, vertices, pixels);
            if (question != null && !AskMask(question, "Load"))
            {
                SetMaskMade(_maskMade); // the field shows the old one again
                SetMessage("Cancelled: the settings of " + mask.name + " were not loaded.", ToggleTweakStyle.LightGrey);
                return;
            }

            if (!rest) SetMaskCardValues(recipe, missing);
            if (renderer != null) SetMaskCardMesh(recipe, avatar, renderer, vertices, pixels, missing);
            bool lostVertices = recipe.MadeWithVertices && vertices.Count == 0, lostPixels = recipe.MadeWithPixels && pixels == null;
            SetMaskLoadState(renderer == null, lostVertices, lostPixels);
            SetMaskMade(mask);
            ApplyMaskPaint();
            ClearMaskMeshPreview();
            BuildShell();

            string text = "Settings of " + mask.name + " loaded.";
            if (renderer == null)
            {
                text = own == null && !rest ? "The avatar " + recipe.AvatarName + " of " + mask.name + " was not found (is its scene open?)."
                    : "The mesh " + recipe.RendererPath + " of " + mask.name + " was not found below " + (own != null ? own : _maskMeshRoot).name + ".";
                text += " Only the settings that need no mesh are loaded. Pick the avatar to load the rest.";
            }
            if (missing.Count > 5) { int more = missing.Count - 5; missing.RemoveRange(5, more); missing.Add(more + " more"); }
            if (missing.Count > 0) text += " Not found: " + string.Join(", ", missing) + ".";
            if (notes.Count > 0) text += " " + string.Join(" ", notes);
            if (recipe.HandWorkLeftOut) text += " The " + MaskMeshRecipe.HandWorkText(recipe.VerticesLeftOut, recipe.PixelsLeftOut) + " were too big to keep in the file.";
            if (renderer != null && (lostVertices || lostPixels)) text += " Replace this file would remove the " + MaskMeshRecipe.HandWorkText(lostVertices, lostPixels) + " from the picture.";
            bool warn = renderer == null || missing.Count > 0 || notes.Count > 0 || lostVertices || lostPixels;
            ActionLog.Add("Mask from mesh", text, warn ? ActionLevel.Warning : ActionLevel.Ok);
            SetMessage(warn ? "See the Log tab. " + text : text, warn ? ToggleTweakStyle.WarningText : ToggleTweakStyle.OkText);
        }

        // The question before a load replaces hand work that is in no mask file, or null when there is none.
        private string MaskLoadQuestion(Texture2D mask, MaskMeshRecipe recipe, Mesh mesh, Dictionary<int, float> vertices, byte[] pixels)
        {
            bool lostVertices = false, lostPixels = false;
            if (MaskHasVertices())
            {
                Dictionary<int, float> now = _maskMeshSelection.ToAmounts();
                bool replaced = _maskMeshSelection.Mesh != mesh || recipe.Source == MaskSource.Selection.ToString() && !MaskSelection.SameAmounts(now, vertices);
                lostVertices = replaced && (_maskSavedVertices == null || !MaskSelection.SameAmounts(now, _maskSavedVertices));
            }
            if (MaskHasPixels()) lostPixels = !SameMaskPixels(_maskPaintLayer.PaintedData, pixels) && !SameMaskPixels(_maskPaintLayer.PaintedData, _maskSavedPixels);
            string work = MaskMeshRecipe.HandWorkText(lostVertices, lostPixels);
            return work.Length == 0 ? null : "Load the settings of " + mask.name + "?\n\nThe " + work + " in the card are not saved in a mask. Loading replaces them.";
        }

        private static bool SameMaskPixels(byte[] a, byte[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // The values that need no mesh.
        private void SetMaskCardValues(MaskMeshRecipe r, List<string> missing)
        {
            _maskMeshSource = MaskChoice(r.Source, _maskMeshSource, "White where", missing);
            _maskMeshChildren = r.IncludeChildren;
            _maskMeshShapeThreshold = Mathf.Clamp(r.ShapeThreshold, 0, 100);
            _maskMeshDistanceCm = Mathf.Max(0.01f, r.DistanceCm);
            _maskMeshFalloffSmooth = r.Falloff == MaskFalloffName(true);
            _maskMeshAxis = r.Axis == "X" ? 0 : r.Axis == "Y" ? 1 : 2;
            _maskMeshAxisWorld = r.AxisSpace != "Local";
            _maskMeshAxisFromCm = r.AxisFromCm;
            _maskMeshAxisToCm = r.AxisToCm;
            _maskMeshAxisSmooth = r.AxisFalloff == MaskFalloffName(true);
            _maskMeshCurveMode = MaskChoice(r.CurveKind, _maskMeshCurveMode, "Kind", missing);
            _maskMeshCurveStrength = Mathf.Max(0.01f, r.CurveStrength);
            _maskMeshHard = r.Edge == "Hard";
            _maskMeshBlur = Mathf.Clamp(r.Blur, 0, 32);
            _maskMeshSoften = Mathf.Clamp(r.Soften, 0, 50);
            _maskMeshInvert = r.Invert;
            _maskMeshFacing = MaskChoice(r.Facing, _maskMeshFacing, "Facing", missing);
            _maskMeshFacingWhite = Mathf.Clamp(r.FacingWhite, 0, 180);
            _maskMeshFacingBlack = Mathf.Clamp(r.FacingBlack, 0, 180);
            _maskMeshPadding = Mathf.Clamp(r.Padding, 0, 64);
            int resolution = Array.IndexOf(MaskResolutions, r.Resolution);
            if (resolution >= 0) _maskMeshResolution = resolution; else missing.Add("resolution " + r.Resolution);
        }

        private static T MaskChoice<T>(string name, T now, string label, List<string> missing) where T : struct
        {
            T value;
            if (Enum.TryParse(name, out value) && Enum.IsDefined(typeof(T), value)) return value;
            missing.Add(label + " \"" + name + "\"");
            return now;
        }

        // Avatar, renderer, and everything that means something only on its mesh. The order counts: a new renderer resets the materials and the
        // bones, and a new mesh or UV set empties the hand work. Only what the source of the mask uses is named when it is missing.
        private void SetMaskCardMesh(MaskMeshRecipe r, GameObject avatar, Renderer renderer, Dictionary<int, float> vertices, byte[] pixels, List<string> missing)
        {
            _maskMeshRoot = avatar;
            _maskMeshRendererRef = renderer;
            _maskMeshUv = r.Uv;
            _maskMeshBonePicked.Clear();
            _maskMeshResetSubs = true;
            _maskMeshDirty = true;
            RefreshMaskMesh();

            _maskMeshOther = FromId<Renderer>(r.OtherId);
            if (_maskMeshOther == null && r.OtherName.Length > 0)
                _maskMeshOther = _maskMeshRenderers.Find(o => MaskPathBelowAvatar(o.transform) == r.OtherPath);
            if (_maskMeshOther == null && r.Source == MaskSource.Distance.ToString()) missing.Add("other mesh " + r.OtherName);
            if (_maskMeshMesh == null) return; // the card shows why

            _maskMeshSubs.Clear();
            foreach (int s in r.Materials)
                if (s >= 0 && s < _maskMeshMesh.subMeshCount) _maskMeshSubs.Add(s); else missing.Add("material " + s);
            if (_maskMeshUv != r.Uv) missing.Add("UV" + r.Uv);
            _maskMeshDirty = true;
            RefreshMaskMesh();

            foreach (MaskMeshRecipe.Bone bone in r.Bones)
            {
                int at = MaskBoneIndex(bone);
                if (at >= 0) _maskMeshBonePicked.Add(at);
                else if (r.Source == MaskSource.Bones.ToString()) missing.Add("bone " + bone.Path);
            }
            int shape = _maskMeshMesh.GetBlendShapeIndex(r.BlendShape);
            _maskMeshShape = Mathf.Max(0, shape);
            if (shape < 0 && r.Source == MaskSource.BlendShape.ToString()) missing.Add("blend shape " + r.BlendShape);
            SetMaskHandWork(vertices, pixels, r.Source == MaskSource.Selection.ToString());
        }

        // The bone at the same place in the list, else the one at the same path; -1 when none moves a vertex of the checked materials.
        private int MaskBoneIndex(MaskMeshRecipe.Bone bone)
        {
            if (_maskMeshBones == null) return -1;
            if (_maskMeshBoneList.Contains(bone.Index) && MaskPathBelowAvatar(_maskMeshBones[bone.Index]) == bone.Path) return bone.Index;
            foreach (int b in _maskMeshBoneList) if (MaskPathBelowAvatar(_maskMeshBones[b]) == bone.Path) return b;
            return -1;
        }

        // The hand work of a mask as one Undo step. The vertices only for a mask of the source Selection; else the card keeps its own.
        private void SetMaskHandWork(Dictionary<int, float> vertices, byte[] pixels, bool useVertices)
        {
            const string step = "Load mask settings";
            Undo.IncrementCurrentGroup();
            int group = Undo.GetCurrentGroup();
            MaskSelection selection = MaskMeshSelection();
            if (useVertices && !MaskSelection.SameAmounts(selection.ToAmounts(), vertices))
            {
                int[] mirror = selection.MirrorMap; // the mirror of the UV select window must not change what is loaded
                selection.MirrorMap = null;
                try { selection.AssignAmounts(vertices, step); }
                finally { selection.MirrorMap = mirror; }
            }
            MaskPaintLayer layer = MaskPixelLayer();
            if (!SameMaskPixels(layer.PaintedData, pixels)) layer.SetAll(pixels, step);
            Undo.CollapseUndoOperations(group);
            if (useVertices) _maskSavedVertices = selection.ToAmounts();
            _maskSavedPixels = layer.PaintedData != null ? (byte[])layer.PaintedData.Clone() : null;
        }
    }
}
#endif
