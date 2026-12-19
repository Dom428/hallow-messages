// Hallow Messages - where things live and the settings.
//   %APPDATA%\HallowMessages      settings.json, local.json (pinned conversations and "read on this PC" marks - conversation ids and
//                                 times only, never a message, a name or a number), status.json (counts only), crashes\
// Your messages themselves are never written here: Hallow Remote keeps its own encrypted cache, and Hallow Messages only holds
// what it shows in memory. "Forget everything on this PC" clears both (Remote's cache through msg-forget, local.json here).
// Test mode: HALLOW_MESSAGES_TESTDIR = a folder; everything goes there, Hallow Remote is a test pipe (Remote.cs), nothing else is touched.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Web.Script.Serialization;

namespace HallowMessages
{
    public static class Paths
    {
        static string Env(string n) { var v = Environment.GetEnvironmentVariable(n); return string.IsNullOrWhiteSpace(v) ? null : v.Trim(); }
        public static string TestDir { get { return Env("HALLOW_MESSAGES_TESTDIR"); } }
        public static bool TestMode { get { return TestDir != null; } }
        public static string Dir { get { return TestDir ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "HallowMessages"); } }
        public static string Work { get { return TestMode ? Path.Combine(TestDir, "work") : Path.Combine(Path.GetTempPath(), "HallowMessages"); } }
    }

    public class MessagesSettings
    {
        public string Look = "follow";
        public bool UseHallowAccent = true;
        public bool Notifications = true;       // a small notice on the PC for new texts and calls (never during a game)
        public bool ShowPreview = true;         // the notice shows the text (off: "New message from ...")
        public bool CloseToTray = true;         // the window's X keeps Hallow Messages in the tray (Quit is in the tray menu)
        public string LastUpdateCheck, LastCrashShown;
        public bool HistoryOn;                  // 1.3: full history on this PC, encrypted (History13.cs) - off until you turn it on
        public string HistoryRange = "1y";     // 1.3: how far back: 3m, 1y or all
        public string HandsFreeDevice;          // 1.4: which Bluetooth hands-free device is the phone, when several are paired (null = the one named like it)
        public bool HistoryPaused;              // 1.3: the background fetch waits
        public string Bubbles = "default";     // 1.6: the other person's bubbles - default (a tint by phone type) or grey (the old look)

        public static bool Frozen;   // --snap: nothing is written
        static string FilePath { get { return Path.Combine(Paths.Dir, "settings.json"); } }
        public static MessagesSettings Load()
        {
            MessagesSettings s = null;
            try { if (File.Exists(FilePath)) s = new JavaScriptSerializer().Deserialize<MessagesSettings>(File.ReadAllText(FilePath)); } catch { s = null; }
            return Fix(s);
        }
        public static MessagesSettings Fix(MessagesSettings s)
        {
            if (s == null) s = new MessagesSettings();
            s.Look = HallowMessages.Look.Normalize(s.Look);
            if (s.HistoryRange != "3m" && s.HistoryRange != "1y" && s.HistoryRange != "all") s.HistoryRange = "1y";
            if (s.HandsFreeDevice != null && (s.HandsFreeDevice.Trim().Length == 0 || s.HandsFreeDevice.Length > 80)) s.HandsFreeDevice = null;   // 1.4
            s.Bubbles = BubbleTint.Normalize(s.Bubbles);   // 1.6: older settings files have none
            return s;
        }
        public void Save()
        {
            if (Frozen) return;
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); } catch { }
        }
    }

    // pinned conversations and "read on this PC" (Android doesn't let another app mark a text read, so it's kept here)
    public class LocalState
    {
        public List<string> Pinned = new List<string>();
        public Dictionary<string, long> ReadUpTo = new Dictionary<string, long>();   // conversation id -> newest message time read here (unix ms)

        public static bool Frozen;
        static string FilePath { get { return Path.Combine(Paths.Dir, "local.json"); } }
        public static LocalState Load()
        {
            LocalState s = null;
            try { if (File.Exists(FilePath)) s = new JavaScriptSerializer().Deserialize<LocalState>(File.ReadAllText(FilePath)); } catch { s = null; }
            if (s == null) s = new LocalState();
            if (s.Pinned == null) s.Pinned = new List<string>();
            if (s.ReadUpTo == null) s.ReadUpTo = new Dictionary<string, long>();
            s.Pinned = s.Pinned.Where(x => !string.IsNullOrEmpty(x)).Distinct().Take(50).ToList();
            return s;
        }
        public void Save()
        {
            if (Frozen) return;
            try { Directory.CreateDirectory(Paths.Dir); File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this), new UTF8Encoding(false)); } catch { }
        }
        public void Clear() { Pinned.Clear(); ReadUpTo.Clear(); Save(); }
    }
}
