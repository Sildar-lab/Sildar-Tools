using System;
using System.Diagnostics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using UnityEditor;
using UnityEditor.PackageManager;

namespace Sildar.ToggleTweak.Editor
{
    // Update check of the tool windows (no UI here). Reads how the package was installed (Git URL + tag), asks GitHub
    // for the newest tag of the tool (git ls-remote in a background thread, once a day) and compares the versions.
    // Local, embedded and registry packages are never checked. Every failure is silent (no Console line).
    // Toggle Tweak, Component Tweak and Texture Extractor use this file.
    internal static class ToolUpdateCheck
    {
        // The test base turns this off: no test may start git.
        internal static bool Enabled = true;

        private const int TimeoutMs = 15000;
        private const string KeyPrefix = "Sildar.UpdateCheck.";
        private static readonly TimeSpan CacheAge = TimeSpan.FromHours(24);

        // How a Git package was installed: repo URL, folder inside the repo (may be empty) and the tag.
        internal struct Installed
        {
            internal string RepoUrl;
            internal string Path;
            internal string Tag;
            internal string Prefix;
        }

        // Installed state of the package that holds this assembly. False = no check (not a Git package).
        internal static bool TryGetInstalled(System.Reflection.Assembly asm, out Installed installed)
        {
            installed = default(Installed);
            UnityEditor.PackageManager.PackageInfo info = null;
            try { info = UnityEditor.PackageManager.PackageInfo.FindForAssembly(asm); }
            catch (Exception) { }
            if (info == null || info.source != PackageSource.Git)
                return false;
            return TryParsePackageId(info.packageId, out installed);
        }

        // "com.sildar.toggletweak@https://github.com/x/y.git?path=/com.sildar.toggletweak#tt-0.40.3"
        // -> repo "https://github.com/x/y.git", path "/com.sildar.toggletweak", tag "tt-0.40.3", prefix "tt".
        // Anything without a "<prefix>-x.y.z" tag (a branch, a commit, a file: id) gives false.
        internal static bool TryParsePackageId(string packageId, out Installed installed)
        {
            installed = default(Installed);
            if (string.IsNullOrEmpty(packageId))
                return false;
            string rest = packageId;
            int at = rest.IndexOf('@');
            if (at >= 0)
                rest = rest.Substring(at + 1);
            if (rest.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
                return false;

            int hash = rest.LastIndexOf('#');
            if (hash < 0)
                return false;
            string tag = rest.Substring(hash + 1);
            rest = rest.Substring(0, hash);

            string path = "";
            int q = rest.IndexOf('?');
            if (q >= 0)
            {
                string query = rest.Substring(q + 1);
                rest = rest.Substring(0, q);
                foreach (string part in query.Split('&'))
                    if (part.StartsWith("path=", StringComparison.Ordinal))
                        path = part.Substring(5);
            }
            if (rest.Length == 0)
                return false;

            string prefix;
            int[] version;
            if (!TryParseTag(tag, out prefix, out version))
                return false;
            installed = new Installed { RepoUrl = rest, Path = path, Tag = tag, Prefix = prefix };
            return true;
        }

        // "tt-0.40.3" -> prefix "tt", version {0, 40, 3}. Pre-release tags ("tt-0.41.0-pre") are not accepted.
        internal static bool TryParseTag(string tag, out string prefix, out int[] version)
        {
            prefix = null;
            version = null;
            if (string.IsNullOrEmpty(tag))
                return false;
            Match m = Regex.Match(tag, @"^([a-z]+)-(\d+)\.(\d+)\.(\d+)$");
            if (!m.Success)
                return false;
            int major, minor, patch;
            if (!int.TryParse(m.Groups[2].Value, out major) || !int.TryParse(m.Groups[3].Value, out minor)
                || !int.TryParse(m.Groups[4].Value, out patch))
                return false;
            prefix = m.Groups[1].Value;
            version = new[] { major, minor, patch };
            return true;
        }

        // Numeric compare: 0.40.3 < 0.40.10 < 0.41.0. Negative = a older, 0 equal, positive = a newer.
        internal static int CompareVersions(int[] a, int[] b)
        {
            for (int i = 0; i < 3; i++)
                if (a[i] != b[i])
                    return a[i] < b[i] ? -1 : 1;
            return 0;
        }

        // True when newTag is a tag of the same tool (same prefix) with a higher version than currentTag.
        internal static bool IsNewer(string currentTag, string newTag)
        {
            string p1, p2;
            int[] v1, v2;
            if (!TryParseTag(currentTag, out p1, out v1) || !TryParseTag(newTag, out p2, out v2) || p1 != p2)
                return false;
            return CompareVersions(v2, v1) > 0;
        }

        // The output of "git ls-remote --tags": lines "<sha>\trefs/tags/<tag>" and peeled "<tag>^{}" lines.
        // Returns the highest "<prefix>-x.y.z" tag, or null when there is none.
        internal static string NewestTag(string lsRemoteOutput, string prefix)
        {
            if (string.IsNullOrEmpty(lsRemoteOutput) || string.IsNullOrEmpty(prefix))
                return null;
            string best = null;
            int[] bestVersion = null;
            foreach (string raw in lsRemoteOutput.Split('\n'))
            {
                string line = raw.Trim();
                int tab = line.IndexOf('\t');
                if (tab < 0)
                    line = line.Substring(line.LastIndexOf(' ') + 1);
                else
                    line = line.Substring(tab + 1).Trim();
                const string refs = "refs/tags/";
                if (!line.StartsWith(refs, StringComparison.Ordinal))
                    continue;
                string tag = line.Substring(refs.Length);
                if (tag.EndsWith("^{}", StringComparison.Ordinal))
                    tag = tag.Substring(0, tag.Length - 3);
                string tagPrefix;
                int[] version;
                if (!TryParseTag(tag, out tagPrefix, out version) || tagPrefix != prefix)
                    continue;
                if (bestVersion == null || CompareVersions(version, bestVersion) > 0)
                {
                    best = tag;
                    bestVersion = version;
                }
            }
            return best;
        }

        // ---- Daily cache (EditorPrefs): the last check time and the newest tag it found ----

        internal static bool IsCacheFresh(long lastCheckTicks, long nowTicks)
        {
            if (lastCheckTicks <= 0 || lastCheckTicks > nowTicks)
                return false;
            return nowTicks - lastCheckTicks < CacheAge.Ticks;
        }

        internal static void StoreCache(string key, string tag, DateTime nowUtc)
        {
            try
            {
                EditorPrefs.SetString(KeyPrefix + key + ".time", nowUtc.Ticks.ToString());
                EditorPrefs.SetString(KeyPrefix + key + ".tag", tag ?? "");
            }
            catch (Exception) { }
        }

        // A finished attempt that found nothing (offline, no login, timeout): only the time is stored, the old tag stays,
        // so the next check waits a day too ("at most one git run per day").
        internal static void StoreFailedAttempt(string key, DateTime nowUtc)
        {
            try { EditorPrefs.SetString(KeyPrefix + key + ".time", nowUtc.Ticks.ToString()); }
            catch (Exception) { }
        }

        // True when the last attempt (good or failed) is less than a day old; tag = its stored tag or null.
        internal static bool TryGetFreshCache(string key, DateTime nowUtc, out string tag)
        {
            tag = null;
            try
            {
                long last;
                if (!long.TryParse(EditorPrefs.GetString(KeyPrefix + key + ".time", ""), out last))
                    return false;
                if (!IsCacheFresh(last, nowUtc.Ticks))
                    return false;
                string stored = EditorPrefs.GetString(KeyPrefix + key + ".tag", "");
                tag = stored.Length == 0 ? null : stored;
                return true;
            }
            catch (Exception) { return false; }
        }

        internal static void ClearCache(string key)
        {
            try
            {
                EditorPrefs.DeleteKey(KeyPrefix + key + ".time");
                EditorPrefs.DeleteKey(KeyPrefix + key + ".tag");
            }
            catch (Exception) { }
        }

        // ---- The check ----

        // Asks for the newest tag of the tool (prefix) in the repo. onNewest(tag) runs on the main thread, only when a
        // tag was found; every failure (no git, offline, no login, timeout) calls nothing. A fresh cache answers at once
        // without git. force = ignore the cache (menu item "Check for updates"). Enabled false = does nothing.
        internal static void Check(string key, string repoUrl, string prefix, Action<string> onNewest, bool force)
        {
            if (!Enabled || onNewest == null || !IsSafeUrl(repoUrl))
                return;
            if (!force)
            {
                string cached;
                if (TryGetFreshCache(key, DateTime.UtcNow, out cached))
                {
                    if (cached != null)
                        onNewest(cached);
                    return; // fresh, also after a failed attempt: no git today
                }
            }
            Started++;
            // The worker thread only fills this holder; the main thread (EditorApplication.update, registered here)
            // picks it up. EditorApplication.delayCall is not safe to add to from another thread.
            var done = new Result();
            EditorApplication.CallbackFunction pump = null;
            pump = () =>
            {
                if (!Volatile.Read(ref done.Finished))
                    return;
                EditorApplication.update -= pump;
                if (done.Newest == null)
                    StoreFailedAttempt(key, DateTime.UtcNow);
                else
                {
                    StoreCache(key, done.Newest, DateTime.UtcNow);
                    if (Enabled)
                        onNewest(done.Newest);
                }
            };
            EditorApplication.update += pump;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                try { done.Newest = NewestTag(RunLsRemote(repoUrl), prefix); }
                catch (Exception) { done.Newest = null; }
                Volatile.Write(ref done.Finished, true);
            });
        }

        // How many times a check really went to git (the tests look at it).
        internal static int Started;

        private sealed class Result
        {
            internal string Newest;
            internal bool Finished;
        }

        // The URL goes into a command line: no quote, space or control character allowed.
        internal static bool IsSafeUrl(string url)
        {
            if (string.IsNullOrEmpty(url))
                return false;
            if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("ssh://", StringComparison.OrdinalIgnoreCase)
                && !url.StartsWith("git@", StringComparison.OrdinalIgnoreCase))
                return false;
            foreach (char c in url)
                if (c == '"' || c == '\'' || c == ' ' || c < 32)
                    return false;
            return true;
        }

        // Runs "git ls-remote --tags <url>" and returns its output, or null on any failure. Blocks up to 15 s:
        // call it from a background thread only (or from a test of a real run). Never asks for a login.
        internal static string RunLsRemote(string repoUrl)
        {
            if (!IsSafeUrl(repoUrl))
                return null;
            try
            {
                var psi = new ProcessStartInfo("git", "ls-remote --tags \"" + repoUrl + "\"")
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true
                };
                psi.EnvironmentVariables["GIT_TERMINAL_PROMPT"] = "0";
                psi.EnvironmentVariables["GCM_INTERACTIVE"] = "never";
                var output = new StringBuilder();
                using (var p = new Process { StartInfo = psi })
                {
                    p.OutputDataReceived += (s, e) =>
                    {
                        if (e.Data != null)
                            lock (output) output.Append(e.Data).Append('\n');
                    };
                    p.ErrorDataReceived += (s, e) => { };
                    p.Start();
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    if (!p.WaitForExit(TimeoutMs))
                    {
                        try { p.Kill(); } catch (Exception) { }
                        return null;
                    }
                    p.WaitForExit(); // lets the async output readers finish
                    if (p.ExitCode != 0)
                        return null;
                }
                lock (output) return output.ToString();
            }
            catch (Exception)
            {
                return null;
            }
        }
    }
}
