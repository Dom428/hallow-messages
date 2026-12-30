// Hallow Messages 1.6 - who is on iPhone or Android, the other person's bubbles in their own colour, and conversations the phone no longer
// lists (Spam & blocked in Hallow Messages for Android 1.12, or deleted on the phone) gone from this PC too.
//  - Phone type: Hallow Remote 1.38 passes Remote for Android 1.17's optional thread field `device` ("iphone" / "android") on, from what
//    Hallow Messages for Android knows for sure (set by you, or strong evidence). Absent = not known: nothing is shown, never a guess. The
//    newest thread object wins (one without it clears the label). Shown in a one-to-one conversation's header only.
//  - Bubbles (Settings > Window and look): Default = the other person's bubbles get a soft tint - blue for iPhone, lilac for Android,
//    slate when not known - with another one when the accent in use is too close to it, so theirs never look like yours; Grey = the old
//    look. Every tint keeps the bubble text at 4.5:1 or more (WCAG AA) in light and dark.
//  - "threads-removed" (msg-watch, Hallow Remote 1.38): those conversations leave the list, the full history on this PC (rewritten without
//    them), pins, read marks, drafts, unsent texts, search results, pop-ups and the open view. Hallow Remote 1.37 never sends it.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace HallowMessages
{
    public static class PhoneKind
    {
        /// <summary>"iphone" / "android" as Remote sends them; anything else = not known</summary>
        public static string Of(string raw)
        {
            var s = (raw ?? "").Trim().ToLowerInvariant();
            return s == "iphone" || s == "android" ? s : null;
        }
        /// <summary>the header's label: one person only, and only when the phone knows</summary>
        public static string Label(Conversation c)
        {
            if (c == null || c.Group) return null;
            return c.Device == "iphone" ? "iPhone" : c.Device == "android" ? "Android" : null;
        }
    }

    public static class BubbleTint
    {
        public const string Default = "default", Grey = "grey";
        public static string Normalize(string s) { return s == Grey ? Grey : Default; }
        // [dark, light] per tint; the bubble text is Theme's Text (#ECEEF1 dark, #16181C light)
        static readonly Dictionary<string, string[]> Tints = new Dictionary<string, string[]> {
            { "blue", new[] { "#1F3352", "#D6E5FA" } }, { "lilac", new[] { "#33284D", "#E2D7F5" } }, { "slate", new[] { "#262F3D", "#DFE5EE" } },
            { "sand", new[] { "#3A2F1E", "#F5E9D3" } }, { "rose", new[] { "#43263A", "#F7DFEA" } } };
        public const string DarkText = "#ECEEF1", LightText = "#16181C";
        public static IEnumerable<string> All(bool light) { return Tints.Values.Select(v => light ? v[1] : v[0]); }
        /// <summary>which tint the other person's bubbles get: by phone type, moved off the accent's hue when they're too close</summary>
        public static string Name(string device, string accentHex)
        {
            var first = device == "iphone" ? "blue" : device == "android" ? "lilac" : "slate";
            var other = device == "android" ? "rose" : "sand";
            double ah, asat; if (!Hue(accentHex, out ah, out asat) || asat < 0.15) return first;
            double th, ts; Hue(Tints[first][0], out th, out ts);
            var d = Math.Abs(ah - th); d = Math.Min(d, 360 - d);
            return d < 40 ? other : first;
        }
        public static Color For(string device, bool light, string accentHex) { return Parse(Tints[Name(device, accentHex)][light ? 1 : 0]); }
        public static Color Parse(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }
        static bool Hue(string hex, out double h, out double s)
        {
            h = 0; s = 0; Color c; try { c = Parse(hex); } catch { return false; }
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0, mx = Math.Max(r, Math.Max(g, b)), mn = Math.Min(r, Math.Min(g, b)), dd = mx - mn;
            s = mx == 0 ? 0 : dd / mx;
            if (dd == 0) return true;
            h = mx == r ? 60 * (((g - b) / dd) % 6) : mx == g ? 60 * ((b - r) / dd + 2) : 60 * ((r - g) / dd + 4);
            if (h < 0) h += 360; return true;
        }
        // WCAG 2 contrast ratio
        static double Lum(Color c)
        {
            Func<byte, double> f = v => { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); };
            return 0.2126 * f(c.R) + 0.7152 * f(c.G) + 0.0722 * f(c.B);
        }
        public static double Contrast(Color a, Color b) { double x = Lum(a), y = Lum(b); return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05); }
    }

    public partial class HistoryStore
    {
        /// <summary>conversations the phone no longer lists: they and their texts leave memory, the search words and (rewritten) the file.
        /// Returns how many texts went</summary>
        public int DropThreads(IEnumerable<string> ids)
        {
            var set = new HashSet<string>((ids ?? Enumerable.Empty<string>()).Where(x => x != null));
            if (set.Count == 0) return 0;
            lock (gate)
            {
                var gone = msgs.Values.Where(m => set.Contains(m.ThreadId)).ToList();
                foreach (var m in gone) { Unindex(m); msgs.Remove(m.Id); }
                int t = 0; foreach (var id in set) if (threads.Remove(id)) t++;
                if (gone.Count == 0 && t == 0) return 0;
                if (memory) liveBytes = threads.Values.Sum(c => (long)js.Serialize(new Dictionary<string, object> { { "t", ThreadJson(c) } }).Length) + msgs.Values.Sum(m => (long)js.Serialize(new Dictionary<string, object> { { "m", MsgJson(m) } }).Length);
                else Compact();
                return gone.Count;
            }
        }
    }

    public partial class Controller
    {
        public string BubbleMode { get { return BubbleTint.Normalize(S.Bubbles); } }
        /// <summary>the other person's bubble colour in this conversation (null = the old grey look)</summary>
        public Color? InBubble(Conversation c)
        {
            if (BubbleMode == BubbleTint.Grey) return null;
            return BubbleTint.For(c == null || c.Group ? null : c.Device, Look.IsLight, Accent.FillHex);
        }
        public void SetBubbles(string mode) { S.Bubbles = BubbleTint.Normalize(mode); S.Save(); Fire(); }

        public static List<string> RemovedIds(Dictionary<string, object> e)
        {
            return J.Arr(J.Get(e, "threadIds", "ids")).Select(x => x as string ?? (x == null ? null : Convert.ToString(x, CultureInfo.InvariantCulture)))
                .Where(x => !string.IsNullOrWhiteSpace(x) && x.Length <= 64).Distinct().Take(5000).ToList();
        }
        /// <summary>Hallow Remote 1.38: conversations the phone no longer lists - gone from every place this app keeps them</summary>
        public int OnThreadsRemoved(List<string> ids)
        {
            if (ids == null || ids.Count == 0) return 0;
            var set = new HashSet<string>(ids);
            int n = Threads.RemoveAll(c => c.Id != null && set.Contains(c.Id));
            if (History != null) History.DropThreads(set);
            bool local = L.Pinned.RemoveAll(set.Contains) > 0;
            foreach (var id in set) { if (L.ReadUpTo.Remove(id)) local = true; Drafts.Remove(id); PopupRead(id); Photos.Book.Invalidate("t:" + id); }   // 1.7: its photo leaves memory too
            if (local) L.Save();
            Pending.RemoveAll(p => p.ThreadId != null && set.Contains(p.ThreadId));
            if (Hits != null) Hits.RemoveAll(m => m.ThreadId != null && set.Contains(m.ThreadId));
            if (Open != null && Open.Id != null && set.Contains(Open.Id)) { Open = null; OpenMsgs = new List<Message>(); OpenMore = false; JumpId = null; JumpOlderOnly = false; }
            if (LastToastThread != null && set.Contains(LastToastThread)) LastToastThread = null;
            return n;
        }
    }
}

namespace HallowMessages
{
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Media;

    public partial class MainWindow
    {
        // a small quiet tag next to the number: "iPhone" / "Android"
        static UIElement DeviceTag(string label)
        {
            var t = new TextBlock { Text = label, FontSize = 11, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center };
            var b = new Border { Child = t, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(7, 1, 7, 2), VerticalAlignment = VerticalAlignment.Center, ToolTip = "Your phone's Hallow Messages knows they're on " + label };
            AName(b, "On " + label);
            return b;
        }
        Brush InBrush(Conversation c)
        {
            var col = C.InBubble(c); if (col == null) return Ui.Res("GreyBubble");
            var b = new SolidColorBrush(col.Value); b.Freeze(); return b;
        }
        UIElement BubblesChoice()
        {
            var cb = new ComboBox { Style = Ui.St("Combo"), Width = 260, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var o in new[] { new[] { BubbleTint.Default, "Their bubbles: by phone type" }, new[] { BubbleTint.Grey, "Their bubbles: grey (the old look)" } }) cb.Items.Add(new ComboBoxItem { Content = o[1], Tag = o[0] });
            cb.SelectedIndex = C.BubbleMode == BubbleTint.Grey ? 1 : 0;
            AName(cb, "Their bubbles");
            cb.SelectionChanged += (s, e) => { var it = cb.SelectedItem as ComboBoxItem; if (it != null) C.SetBubbles((string)it.Tag); };
            return cb;
        }
    }
}
