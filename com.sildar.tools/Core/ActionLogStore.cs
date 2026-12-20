using System;
using System.Collections.Generic;
using UnityEditor;

namespace Sildar.ToggleTweak.Editor
{
    // The action log types shared by the tools: entry, level and the SessionState store (each tool owns its ActionLog.Add).

    internal enum ActionLevel { Ok, Warning, Error }

    internal class ActionLogEntry
    {
        public string time;
        public string action;
        public string result;
        public ActionLevel level;
    }

    // One tool's action history. History only: kept in SessionState under its own key (survives a domain reload), newest
    // first, the last 20 entries. Toggle Tweak and Component Tweak each keep one (their ActionLog), so the Consoles never mix.
    internal sealed class ActionLogStore
    {
        private readonly string Key;
        private const int MaxEntries = 20;
        private const int MaxResultLength = 200;
        private const char FieldSeparator = '\u001f';
        private const char RowSeparator = '\u001e';

        internal ActionLogStore(string key) { Key = key; }

        internal void Add(string action, string result, ActionLevel level)
        {
            try
            {
                string row = Clean(DateTime.Now.ToString("HH:mm:ss")) + FieldSeparator + Clean(action) + FieldSeparator +
                             Clean(result) + FieldSeparator + (int)level;
                var rows = new List<string> { row };
                foreach (string old in SessionState.GetString(Key, "").Split(RowSeparator))
                    if (old.Length > 0)
                        rows.Add(old);
                if (rows.Count > MaxEntries)
                    rows.RemoveRange(MaxEntries, rows.Count - MaxEntries);
                SessionState.SetString(Key, string.Join(RowSeparator.ToString(), rows.ToArray()));
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Sildar Tools: the action log could not save an entry: " + e.Message);
            }
        }

        // Forgets this tool's history (the Log tab's Clear button).
        internal void Clear()
        {
            try { SessionState.EraseString(Key); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("Sildar Tools: the action log could not be cleared: " + e.Message); }
        }

        internal List<ActionLogEntry> Read()
        {
            var entries = new List<ActionLogEntry>();
            try
            {
                foreach (string row in SessionState.GetString(Key, "").Split(RowSeparator))
                {
                    string[] parts = row.Split(FieldSeparator);
                    int level;
                    if (parts.Length != 4 || !int.TryParse(parts[3], out level) || level < 0 || level > 2)
                        continue;
                    entries.Add(new ActionLogEntry { time = parts[0], action = parts[1], result = parts[2], level = (ActionLevel)level });
                }
            }
            catch (Exception e)
            {
                UnityEngine.Debug.LogWarning("Sildar Tools: the action log could not be read: " + e.Message);
            }
            return entries;
        }

        // One line, no separator characters, not too long.
        private static string Clean(string text)
        {
            if (text == null)
                return "";
            text = text.Replace(FieldSeparator, ' ').Replace(RowSeparator, ' ').Replace("\r", " ").Replace("\n", " ").Trim();
            return text.Length > MaxResultLength ? text.Substring(0, MaxResultLength) + "..." : text;
        }
    }
}
