using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.UIElements;

namespace Sildar.ToggleTweak.Editor
{
    // The "Report" button of the tool windows (header): opens the repo's bug form on GitHub with tool, tool version,
    // Unity version and VRChat Avatars SDK version filled in. Nothing else goes in the link (no path, avatar or scene
    // name); the user reads and sends the form on GitHub. BuildUrl is pure (tests).
    internal static class ReportLink
    {
        // One place for the repo URL (the issue page is private until the repo goes public).
        internal const string RepoUrl = "https://github.com/Sildar-lab/Sildar-Tools";
        internal const string Template = "bug.yml";
        internal const string SdkPackage = "com.vrchat.avatars";
        // Element name of the "?" button: the Update button (ToolUpdateButton.Place) goes directly left of it.
        internal const string HelpButtonName = "tool-help-button";

        // What a click does with the link (a click test swaps it to read the link without opening a page).
        internal static Action<string> OpenUrl = Application.OpenURL;

        // Adds the "?" (guide) and Report buttons at the end of a header made by ToolWindowChrome.MakeHeader.
        // The "?" sits directly before Report and opens the tool's guide on GitHub for the installed version.
        internal static Button Attach(VisualElement header, string toolName, string toolVersion)
        {
            Button help = ToggleTweakUi.MakeSmallButton("?",
                "Open this tool's guide on GitHub (for your installed version).",
                () => OpenUrl(HelpUrl(toolName, toolVersion)),
                6f);
            help.name = HelpButtonName;
            header.Add(help);
            Button button = ToggleTweakUi.MakeSmallButton("Report",
                "Open a bug report on GitHub with the tool and Unity versions filled in.",
                () => OpenUrl(BuildUrl(toolName, toolVersion, Application.unityVersion, FindSdkVersion())),
                6f);
            button.name = "tool-report-button";
            header.Add(button);
            return button;
        }

        // The guide page of a tool for one installed version: <RepoUrl>/blob/st-<version>/docs/<tt|ct|te>.md. An unknown
        // tool name or an empty version falls back to the repo's README. Only the tool name and version go in the link.
        internal static string HelpUrl(string toolName, string toolVersion)
        {
            string page;
            switch (toolName)
            {
                case "Toggle Tweak": page = "tt"; break;
                case "Component Tweak": page = "ct"; break;
                case "Texture Extractor": page = "te"; break;
                default: page = null; break;
            }
            string version = string.IsNullOrWhiteSpace(toolVersion) ? "" : toolVersion.Trim();
            if (version.StartsWith("v", StringComparison.OrdinalIgnoreCase))
                version = version.Substring(1);
            if (page == null || version.Length == 0)
                return RepoUrl + "/blob/main/README.md";
            return RepoUrl + "/blob/st-" + Uri.EscapeDataString(version) + "/docs/" + page + ".md";
        }

        // The new-issue link with the form fields (ids of .github/ISSUE_TEMPLATE/bug.yml). Empty values are left out,
        // so the user fills them on GitHub.
        internal static string BuildUrl(string toolName, string toolVersion, string unityVersion, string sdkVersion)
        {
            var fields = new List<KeyValuePair<string, string>>
            {
                new KeyValuePair<string, string>("template", Template),
                new KeyValuePair<string, string>("tool", toolName),
                new KeyValuePair<string, string>("tool_version", toolVersion),
                new KeyValuePair<string, string>("unity_version", unityVersion),
                new KeyValuePair<string, string>("vrchat_sdk_version", sdkVersion),
            };
            var sb = new StringBuilder(RepoUrl).Append("/issues/new");
            char sep = '?';
            foreach (KeyValuePair<string, string> f in fields)
            {
                if (string.IsNullOrWhiteSpace(f.Value))
                    continue;
                sb.Append(sep).Append(f.Key).Append('=').Append(Uri.EscapeDataString(f.Value.Trim()));
                sep = '&';
            }
            return sb.ToString();
        }

        // The installed VRChat Avatars SDK version, or null when the package is not found.
        internal static string FindSdkVersion()
        {
            try
            {
                foreach (UnityEditor.PackageManager.PackageInfo p in UnityEditor.PackageManager.PackageInfo.GetAllRegisteredPackages())
                {
                    if (p != null && p.name == SdkPackage)
                        return p.version;
                }
            }
            catch (Exception)
            {
                // Package list not ready: the user fills the field.
            }
            return null;
        }
    }
}
