using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEditor.PackageManager;
using UnityEditor.PackageManager.Requests;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "Update" button of the tool windows (header) and the menu item Tools > Sildar > Check for updates.
    // The check itself is ToolUpdateCheck. A Git package with a newer tag gets the button; Local / embedded packages never.
    // The button is green with a Lucide "download" icon and sits directly left of the "?" (guide) button; with no update
    // it is not in the header at all.
    // Click = confirm dialog (Update / Cancel / What's new), then Package Manager gets the new tag (one AddAndRemove).
    // Toggle Tweak and Component Tweak use this file (all tools are one package, com.sildar.tools, tags "st-x.y.z");
    // Texture Extractor uses it too (one Update button per window, one menu item).
    internal static class ToolUpdateButton
    {
        // Adds the button to the header (also before the header is in the window: a fresh cache answers at once) when GitHub has a newer tag than the installed one. Asynchronous and silent:
        // nothing is added while the answer is pending, offline, or when the package is not a Git package.
        internal static void Attach(VisualElement header, string toolName, Assembly asm)
        {
            if (!ToolUpdateCheck.Enabled || header == null)
                return;
            ToolUpdateCheck.Installed self;
            if (!ToolUpdateCheck.TryGetInstalled(asm, out self))
                return;
            ToolUpdateCheck.Check(self.Prefix, self.RepoUrl, self.Prefix, newest =>
            {
                if (!ToolUpdateCheck.IsNewer(self.Tag, newest))
                    return;
                Place(header, MakeButton(toolName, self, newest));
            }, false);
        }

        internal static Button MakeButton(string toolName, ToolUpdateCheck.Installed self, string newestTag)
        {
            var button = new Button(() => ConfirmAndUpdate(toolName, self, newestTag));
            button.text = "Update " + VersionOf(newestTag);
            button.name = "tool-update-button";
            button.tooltip = toolName + " " + VersionOf(self.Tag) + " is installed, " + VersionOf(newestTag)
                + " is out. Click to read what changes and update.";
            button.style.flexShrink = 0;
            button.style.marginLeft = 6;
            ToggleTweakStyle.StyleColorBold(button, ToggleTweakStyle.GreenButton, Color.white);
            // Icon in front of the word; the word ("Update x.y.z") stays as the label after it.
            ToggleTweakUi.WithLucide(button, "download", button.text);
            return button;
        }

        // Puts the button directly left of the header's "?" (guide) button, so it reads "Update x.y.z  ?  Report".
        // A header without the "?" button gets it at the end.
        internal static void Place(VisualElement header, VisualElement button)
        {
            if (header == null || button == null)
                return;
            VisualElement help = null;
            foreach (VisualElement child in header.Children())
                if (child.name == ReportLink.HelpButtonName)
                {
                    help = child;
                    break;
                }
            if (help == null)
                header.Add(button);
            else
                header.Insert(header.IndexOf(help), button);
        }

        // ---- Pure rules (tests) ----

        // "tt-0.41.0" -> "0.41.0"
        internal static string VersionOf(string tag)
        {
            int dash = tag == null ? -1 : tag.IndexOf('-');
            return dash < 0 ? tag : tag.Substring(dash + 1);
        }

        // The package id Unity gets: "<repo>?path=<path>#<tag>".
        internal static string PackageId(ToolUpdateCheck.Installed i, string tag)
        {
            return i.RepoUrl + (string.IsNullOrEmpty(i.Path) ? "" : "?path=" + i.Path) + "#" + tag;
        }

        // What one click adds: the one package at its newest tag (it holds every tool, so nothing else moves).
        internal static List<string> BuildAddList(ToolUpdateCheck.Installed self, string newestTag)
        {
            return new List<string> { PackageId(self, newestTag) };
        }

        // The tag's CHANGELOG on GitHub, or null (not an https GitHub URL).
        internal static string WhatsNewUrl(ToolUpdateCheck.Installed i, string tag)
        {
            if (string.IsNullOrEmpty(i.RepoUrl) || !i.RepoUrl.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
                return null;
            string repo = i.RepoUrl.EndsWith(".git", StringComparison.OrdinalIgnoreCase)
                ? i.RepoUrl.Substring(0, i.RepoUrl.Length - 4) : i.RepoUrl;
            string folder = (i.Path ?? "").Trim('/');
            return repo + "/blob/" + tag + "/" + (folder.Length > 0 ? folder + "/" : "") + "CHANGELOG.md";
        }

        // ---- Click ----

        private static void ConfirmAndUpdate(string toolName, ToolUpdateCheck.Installed self, string newestTag)
        {
            List<string> add = BuildAddList(self, newestTag);

            string text = "Update " + toolName + ": " + VersionOf(self.Tag) + " -> " + VersionOf(newestTag) + ".";
            text += "\n\nUnity downloads it from GitHub and recompiles. Open Sildar windows close and reopen.";
            string whatsNew = WhatsNewUrl(self, newestTag);
            while (true)
            {
                if (whatsNew == null)
                {
                    if (EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Update", "Cancel"))
                        Apply(add, null);
                    return;
                }
                int choice = EditorUtility.DisplayDialogComplex(ToggleTweakUi.DialogTitle, text, "Update", "Cancel", "What's new");
                if (choice == 0) { Apply(add, null); return; }
                if (choice == 1) return;
                Application.OpenURL(whatsNew); // then the dialog comes back
            }
        }

        private static void Apply(List<string> add, List<string> remove)
        {
            try
            {
                AddAndRemoveRequest request = Client.AddAndRemove(add.ToArray(), remove == null ? null : remove.ToArray());
                // The request runs on its own; a failure (no git, bad tag, no network) is only visible in its status.
                EditorApplication.CallbackFunction pump = null;
                pump = () =>
                {
                    if (!request.IsCompleted)
                        return;
                    EditorApplication.update -= pump;
                    if (request.Status == StatusCode.Failure)
                        Debug.LogWarning("Update failed: " + request.Error.message);
                };
                EditorApplication.update += pump;
            }
            catch (Exception e) { Debug.LogWarning("Update failed: " + e.Message); }
        }

        // ---- Menu: Tools > Sildar > Check for updates (the one package, ignores the daily cache) ----

        private sealed class Target
        {
            internal string Name;
            internal ToolUpdateCheck.Installed Inst;
            internal string Newest;
            internal bool Done;
        }

        private static readonly string[][] Tools =
        {
            new[] { "Sildar Tools", "Sildar.ToggleTweak" },
        };

        [MenuItem("Tools/Sildar/Check for updates")]
        internal static void CheckAll()
        {
            var targets = new List<Target>();
            foreach (string[] tool in Tools)
            {
                Assembly asm = FindAssembly(tool[1]);
                ToolUpdateCheck.Installed inst;
                if (asm != null && ToolUpdateCheck.TryGetInstalled(asm, out inst))
                    targets.Add(new Target { Name = tool[0], Inst = inst });
            }
            if (targets.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle,
                    "Check for updates: the Sildar tools in this project are not installed from GitHub (local folder or embedded), so there is nothing to update here.", "OK");
                return;
            }
            DateTime started = DateTime.UtcNow;
            EditorApplication.CallbackFunction pump = null;
            foreach (Target t in targets)
            {
                Target target = t;
                ToolUpdateCheck.Check(target.Inst.Prefix, target.Inst.RepoUrl, target.Inst.Prefix, newest =>
                {
                    target.Newest = newest;
                    target.Done = true;
                }, true);
            }
            pump = () =>
            {
                bool all = targets.TrueForAll(t => t.Done);
                if (!all && (DateTime.UtcNow - started).TotalSeconds < 20)
                    return;
                EditorApplication.update -= pump;
                ShowResult(targets);
            };
            EditorApplication.update += pump;
        }

        private static void ShowResult(List<Target> targets)
        {
            var add = new List<string>();
            var lines = new System.Text.StringBuilder();
            foreach (Target t in targets)
            {
                if (!t.Done)
                    lines.AppendLine(t.Name + ": could not reach GitHub.");
                else if (ToolUpdateCheck.IsNewer(t.Inst.Tag, t.Newest))
                {
                    lines.AppendLine(t.Name + ": " + VersionOf(t.Inst.Tag) + " -> " + VersionOf(t.Newest));
                    add.Add(PackageId(t.Inst, t.Newest));
                }
                else
                    lines.AppendLine(t.Name + ": " + VersionOf(t.Inst.Tag) + " is the newest.");
            }
            if (add.Count == 0)
            {
                EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, lines.ToString().TrimEnd(), "OK");
                return;
            }
            string text = "Updates available:\n" + lines.ToString() + "\nUnity downloads it from GitHub and recompiles. Open Sildar windows close and reopen.";
            if (EditorUtility.DisplayDialog(ToggleTweakUi.DialogTitle, text, "Update all", "Cancel"))
                Apply(add, null);
        }

        private static Assembly FindAssembly(string name)
        {
            foreach (Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                if (a.GetName().Name == name)
                    return a;
            return null;
        }
    }
}
