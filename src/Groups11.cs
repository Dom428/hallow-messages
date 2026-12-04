// Hallow Messages 1.1 - group texts shown properly, and "is Windows' Do Not Disturb / Focus Assist on?".
//  - A group conversation is called by its people ("Casey, Robin and +1 555-0158") unless it has a name; each incoming text in it says who
//    wrote it - the name the phone sent with it (Remote for Android 1.8.1: fromName), the group's member list (members), a one-to-one
//    conversation with that number, or the number. A reply goes to everyone, as one group text (Hallow Remote 1.31.1 + Remote for Android
//    1.8.1 say groupSend); with older ones the reply box says so instead of sending separate texts.
//  - Do Not Disturb / Focus Assist: Windows' own "quiet hours" state (read only): the shell's WNF state for the active quiet-hours profile,
//    SHQueryUserNotificationState's quiet time, and "Get notifications from apps" switched off. Test mode and --snap never read any of it.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace HallowMessages
{
    public class Member { public string Address, Name; }

    public static class Groups
    {
        // the name the phone has for a number in this conversation (null when none)
        public static string NameIn(Conversation c, string number)
        {
            if (c == null || string.IsNullOrWhiteSpace(number)) return null;
            var m = c.Members.FirstOrDefault(x => x.Address == number.Trim() || Sms.SameNumber(x.Address, number));
            return m != null && !string.IsNullOrWhiteSpace(m.Name) ? m.Name.Trim() : null;
        }
        static string First(string name) { var t = name.Trim(); var i = t.IndexOf(' '); return i > 0 ? t.Substring(0, i) : t; }
        static bool IsNumber(string s) { return s.Length > 0 && (s[0] == '+' || char.IsDigit(s[0])); }

        // the people as the title shows them: first names (full names when two share one), numbers for the ones without a name - named first
        public static List<string> People(Conversation c)
        {
            var all = c.Addresses.Select(a => new { a, n = NameIn(c, a) }).ToList();
            var firsts = all.Where(x => x.n != null).Select(x => First(x.n)).ToList();
            var named = all.Where(x => x.n != null).Select(x => firsts.Count(f => string.Equals(f, First(x.n), StringComparison.OrdinalIgnoreCase)) > 1 ? x.n : First(x.n));
            return named.Concat(all.Where(x => x.n == null).Select(x => Fmt.Number(x.a))).Where(x => !string.IsNullOrEmpty(x)).ToList();
        }
        // "Casey and Robin", "Casey, Robin and Sam", "Casey, Robin, Sam +2"
        public static string Title(Conversation c)
        {
            var p = People(c);
            if (p.Count == 0) return "Group";
            if (p.Count == 1) return p[0];
            if (p.Count <= 3) return string.Join(", ", p.Take(p.Count - 1)) + " and " + p[p.Count - 1];
            return string.Join(", ", p.Take(3)) + " +" + (p.Count - 3);
        }
        // the line under a group's title: how many, and everyone's full name or number
        public static string Subtitle(Conversation c)
        {
            var names = c.Addresses.Select(a => NameIn(c, a) ?? Fmt.Number(a)).Where(x => !string.IsNullOrEmpty(x)).ToList();
            return c.Addresses.Count + " people · " + string.Join(", ", names.Take(5)) + (names.Count > 5 ? " +" + (names.Count - 5) : "");
        }
        // who wrote a text in a group
        public static string Who(Conversation c, Message m, IEnumerable<Conversation> all)
        {
            if (m == null) return "Someone";
            if (!string.IsNullOrWhiteSpace(m.FromName)) return m.FromName.Trim();
            var n = NameIn(c, m.From); if (n != null) return n;
            if (string.IsNullOrWhiteSpace(m.From)) return "Someone";
            var one = (all ?? Enumerable.Empty<Conversation>()).FirstOrDefault(x => !x.Group && !string.IsNullOrWhiteSpace(x.Name) && x.Addresses.Any(a => Sms.SameNumber(a, m.From)));
            return one != null ? one.Name.Trim() : Fmt.Number(m.From);
        }
        // an older Remote sends no members: the names come from one-to-one conversations with the same numbers (and a name the phone
        // didn't have is never made up - the number stays)
        public static void Fill(Conversation c, IEnumerable<Conversation> all)
        {
            if (c == null || !c.Group) return;
            foreach (var a in c.Addresses)
            {
                if (NameIn(c, a) != null) continue;
                var one = all.FirstOrDefault(x => !x.Group && !string.IsNullOrWhiteSpace(x.Name) && x.Addresses.Any(y => Sms.SameNumber(y, a)));
                if (one == null) continue;
                var m = c.Members.FirstOrDefault(x => x.Address == a || Sms.SameNumber(x.Address, a));
                if (m == null) c.Members.Add(new Member { Address = a, Name = one.Name.Trim() }); else m.Name = one.Name.Trim();
            }
        }
    }

    public static partial class Fmt
    {
        // a name from the phone: one line, at most 100 characters, null when empty
        public static string Clean(string s)
        {
            if (s == null) return null;
            var t = Regex.Replace(s, @"[\u0000-\u001F\u007F]+", " ").Trim();
            if (t.Length == 0) return null;
            return t.Length > 100 ? t.Substring(0, 100) : t;
        }
    }

    // ---- Do Not Disturb / Focus Assist
    public interface IQuietCheck { bool Quiet(); }

    public class RealQuiet : IQuietCheck
    {
        [DllImport("ntdll.dll")] static extern int NtQueryWnfStateData(ref ulong stateName, IntPtr typeId, IntPtr explicitScope, out uint changeStamp, byte[] buffer, ref uint bufferSize);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        const ulong QuietHoursProfile = 0x0D83063EA3BF1C75;   // WNF_SHEL_QUIETHOURS_ACTIVE_PROFILE_CHANGED: 0 off, 1 priority only, 2 alarms only

        public bool Quiet()
        {
            if (Paths.TestMode) { try { return File.Exists(Path.Combine(Paths.TestDir, "test-quiet.txt")); } catch { return false; } }
            if (Snap.On) return false;
            return Profile() > 0 || QuietTime() || ToastsOff();
        }
        public static int Profile()
        {
            try
            {
                ulong name = QuietHoursProfile; uint stamp; var buf = new byte[16]; uint size = (uint)buf.Length;
                if (NtQueryWnfStateData(ref name, IntPtr.Zero, IntPtr.Zero, out stamp, buf, ref size) != 0 || size < 4) return 0;
                return BitConverter.ToInt32(buf, 0);
            }
            catch { return 0; }
        }
        static bool QuietTime() { try { int st; return SHQueryUserNotificationState(out st) == 0 && st == 6; } catch { return false; } }   // QUNS_QUIET_TIME
        static bool ToastsOff()   // Settings > Notifications > off (read only)
        {
            try { var v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", "NOC_GLOBAL_SETTING_TOASTS_ENABLED", null); return v is int && (int)v == 0; }
            catch { return false; }
        }
    }

    // tests and --snap
    public class FakeQuiet : IQuietCheck { public bool On; public bool Quiet() { return On; } }
}
