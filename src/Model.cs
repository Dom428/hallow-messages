// Hallow Messages - what comes from the phone (through Hallow Remote's msg-* pipe commands) and the plain rules around it: conversations,
// messages, MMS picture parts, phone notifications, calls, Remote's state; the SMS character / segment counter; links in a text; times
// in plain words. The JSON from Remote is read leniently (names the contract allows, numbers or strings, seconds or milliseconds), so a
// field Remote adds later or leaves out never breaks the window.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace HallowMessages
{
    public class Conversation
    {
        public string Id, Name, Snippet; public List<string> Addresses = new List<string>();
        public DateTime Date; public int Unread; public byte[] Photo;   // the contact's photo (from the phone, when READ_CONTACTS is granted)
        public bool Pinned;                                            // local (Android keeps no pins for other apps)
        public List<Member> Members = new List<Member>();               // 1.1: a group's people with their names (Remote 1.31.1 / Remote for Android 1.8.1)
        public string Device;                                           // 1.6: "iphone" / "android" when the phone knows (Hallow Remote 1.38), else null - never guessed
        // the group's own name when it has one, else (1.1) a group is called by its people: "Casey, Robin and +1 555-0158"
        public string Title { get { return !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : Group ? Groups.Title(this) : Addresses.Count > 0 ? string.Join(", ", Addresses.Select(Fmt.Number)) : "Unknown"; } }
        public string To { get { return string.Join(",", Addresses.Select(Sms.CleanNumber).Where(a => a.Length > 0)); } }
        public bool Group { get { return Addresses.Count > 1; } }
    }

    public class MmsPart { public string PartId, Mime; public long Size; public string File; public bool Loading, Failed; public byte[] Bytes; }   // Bytes (1.5): a picture sent from this PC, shown from memory (never written to disk)

    public class Message
    {
        public string Id, ThreadId, From, FromName, Body, Status, ClientId, Error, To, JobId;   // FromName (1.1): who wrote it, in a group   // To / JobId: a text sent from here (for Retry and the phone's answer)
        public DateTime Date; public bool Out;
        public List<MmsPart> Mms = new List<MmsPart>();
        // sending (local, waiting for the phone) / sent / delivered / failed; incoming: received
        public string State
        {
            get
            {
                if (!Out) return "received";
                var s = (Status ?? "").ToLowerInvariant();
                if (s == "failed" || s == "error") return "failed";
                if (s == "delivered") return "delivered";
                if (s == "sending" || s == "pending" || s == "queued" || s == "outbox") return "sending";
                return "sent";
            }
        }
    }

    public class NoticeAction { public int Index; public string Title; public bool Reply; }
    public class PhoneNotice
    {
        public string Key, App, AppName, Title, Text; public DateTime Time; public List<NoticeAction> Actions = new List<NoticeAction>();
        public NoticeAction ReplyAction { get { return Actions.FirstOrDefault(a => a.Reply); } }
        public string Draft; public bool Sending; public string Error;   // the inline reply box
    }

    public class CallInfo { public string Number, Name, State, Audio; public DateTime Time; public string Who { get { return !string.IsNullOrWhiteSpace(Name) ? Name : Fmt.Number(Number) ?? "Unknown caller"; } } }

    public enum LinkState { Checking, NotInstalled, NotRunning, TooOld, NotPaired, MessagesOff, NoSmsPermission, Ready }

    public class RemoteStatus
    {
        public string Version; public bool Paired, MessagesOn, PhoneOnline = true;
        public bool CanRead = true, CanSend = true, Contacts = true, NoticeAccess = true, Calls = true, MmsSend;
        public bool GroupSend;   // 1.1: a reply to a group goes to everyone (Hallow Remote 1.31.1 + Remote for Android 1.8.1)
        public bool Dial, DialOn, EndCall; public int DialV; public List<SimChoice> Sims = new List<SimChoice>();   // 1.2: Call from PC (Hallow Remote 1.32 + Remote for Android 1.9, Calls12.cs)
        public int HistoryV, ScheduleV, BackupV, ScheduleCount; public bool History, Schedule;   // 1.3: full history, scheduled texts, phone backups (Hallow Remote 1.33 + Remote for Android 1.10)
        public int AnswerV; public bool Answer, AnswerSwitch, AnswerOn, CallAudio; public string PcName, PhoneName;   // 1.4: Answer calls on your PC (Hallow Remote 1.35 + Remote for Android 1.12, Answer14.cs)
        public int PictureV, PictureMax, ContactsV, ContactCount; public bool Picture, ContactsList, ContactsOn;   // 1.5: a picture from this PC, your contacts in New message (Hallow Remote 1.36 + Remote for Android 1.14, Picture15.cs)
        public DateTime? LastSeen; public List<PhoneNotice> Notices;
        public List<string> Missing { get { var l = new List<string>(); if (!CanRead) l.Add("read texts"); if (!CanSend) l.Add("send texts"); if (!Contacts) l.Add("contacts"); if (!NoticeAccess) l.Add("notification access"); if (!Calls) l.Add("phone calls"); return l; } }
    }

    // ---- lenient JSON
    public static class J
    {
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 32 * 1024 * 1024, RecursionLimit = 64 };
        public static object Parse(string s) { try { return string.IsNullOrWhiteSpace(s) ? null : js.DeserializeObject(s.Trim()); } catch { return null; } }
        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        public static IEnumerable<object> Arr(object o) { if (o is string || o == null) return Enumerable.Empty<object>(); var e = o as IEnumerable; return e == null ? Enumerable.Empty<object>() : e.Cast<object>(); }
        public static object Get(Dictionary<string, object> d, params string[] keys)
        {
            if (d == null) return null;
            foreach (var k in keys) { object v; if (d.TryGetValue(k, out v) && v != null) return v; }
            foreach (var k in keys) { var hit = d.FirstOrDefault(kv => string.Equals(kv.Key, k, StringComparison.OrdinalIgnoreCase)); if (hit.Key != null && hit.Value != null) return hit.Value; }
            return null;
        }
        public static string Str(Dictionary<string, object> d, params string[] keys)
        {
            var v = Get(d, keys); if (v == null) return null;
            if (v is string) return (string)v;
            if (v is IEnumerable) return null;
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
        public static bool? Bool(Dictionary<string, object> d, params string[] keys)
        {
            var v = Get(d, keys); if (v == null) return null;
            if (v is bool) return (bool)v;
            var s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim().ToLowerInvariant();
            if (s == "true" || s == "1" || s == "yes" || s == "on") return true;
            if (s == "false" || s == "0" || s == "no" || s == "off") return false;
            return null;
        }
        public static long? Long(Dictionary<string, object> d, params string[] keys)
        {
            var v = Get(d, keys); if (v == null) return null;
            if (v is bool) return (bool)v ? 1 : 0;
            double x; return double.TryParse(Convert.ToString(v, CultureInfo.InvariantCulture), NumberStyles.Float, CultureInfo.InvariantCulture, out x) ? (long?)(long)x : null;
        }
        // unix ms, unix seconds, or an ISO time -> local time
        public static DateTime? Time(Dictionary<string, object> d, params string[] keys)
        {
            var v = Get(d, keys); if (v == null) return null;
            var s = Convert.ToString(v, CultureInfo.InvariantCulture).Trim();
            double n;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out n))
            {
                if (n <= 0) return null;
                var ms = n > 100000000000 ? n : n * 1000;
                try { return new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc).AddMilliseconds(ms).ToLocalTime(); } catch { return null; }
            }
            DateTime t; if (DateTime.TryParse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeLocal, out t)) return t.ToLocalTime();
            return null;
        }
        public static long UnixMs(DateTime t) { return (long)(t.ToUniversalTime() - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds; }
        public static byte[] Base64(string s) { if (string.IsNullOrEmpty(s)) return null; try { var i = s.IndexOf("base64,", StringComparison.Ordinal); return Convert.FromBase64String(i >= 0 ? s.Substring(i + 7) : s); } catch { return null; } }
    }

    // ---- reading what Remote sends
    public static partial class Parse
    {
        public static Conversation Thread(object o)
        {
            var d = J.Obj(o); if (d == null) return null;
            var c = new Conversation { Id = J.Str(d, "id", "threadId", "thread_id"), Name = J.Str(d, "name", "contact", "displayName"), Snippet = J.Str(d, "snippet", "body", "text") };
            if (c.Id == null) return null;
            var a = J.Get(d, "addresses", "address", "recipients", "numbers");
            if (a is string) c.Addresses.AddRange(((string)a).Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries).Select(x => x.Trim()).Where(x => x.Length > 0));
            else foreach (var x in J.Arr(a)) { var s = x as string ?? J.Str(J.Obj(x), "address", "number"); if (!string.IsNullOrWhiteSpace(s)) c.Addresses.Add(s.Trim()); }
            c.Date = J.Time(d, "date", "time", "lastDate") ?? DateTime.MinValue;
            var un = J.Get(d, "unread", "unreadCount");
            c.Unread = un is bool ? ((bool)un ? 1 : 0) : (int)Math.Max(0, Math.Min(9999, J.Long(d, "unread", "unreadCount") ?? 0));
            c.Photo = J.Base64(J.Str(d, "photo", "avatar"));
            c.Device = PhoneKind.Of(J.Str(d, "device"));   // 1.6
            foreach (var x in J.Arr(J.Get(d, "members", "participants")))   // 1.1
            {
                var p = J.Obj(x); var ad = p != null ? J.Str(p, "address", "number") : x as string;
                if (string.IsNullOrWhiteSpace(ad) || c.Members.Any(m => Sms.SameNumber(m.Address, ad) || m.Address == ad.Trim())) continue;
                c.Members.Add(new Member { Address = ad.Trim(), Name = p != null ? Fmt.Clean(J.Str(p, "name", "displayName")) : null });
            }
            return c;
        }
        public static Message Msg(object o)
        {
            var d = J.Obj(o); if (d == null) return null;
            var m = new Message { Id = J.Str(d, "id", "messageId"), ThreadId = J.Str(d, "threadId", "thread_id", "thread"), From = J.Str(d, "from", "address"), FromName = Fmt.Clean(J.Str(d, "fromName", "senderName")), Body = J.Str(d, "body", "text") ?? "", Status = J.Str(d, "status"), ClientId = J.Str(d, "clientId") };
            var type = (J.Str(d, "type", "direction", "box") ?? "in").ToLowerInvariant();
            m.Out = type == "out" || type == "sent" || type == "outbox" || type == "2" || type == "4" || type == "5" || type == "6";
            m.Date = J.Time(d, "date", "time") ?? DateTime.MinValue;
            foreach (var x in J.Arr(J.Get(d, "mms", "parts", "attachments")))
            {
                var p = J.Obj(x); if (p == null) continue;
                var part = new MmsPart { PartId = J.Str(p, "partId", "id"), Mime = (J.Str(p, "mime", "type", "contentType") ?? "").ToLowerInvariant(), Size = J.Long(p, "size") ?? 0 };
                if (part.PartId != null) m.Mms.Add(part);
            }
            return m;
        }
        public static PhoneNotice Notice(object o)
        {
            var d = J.Obj(o); if (d == null) return null;
            var n = new PhoneNotice { Key = J.Str(d, "key", "id"), App = J.Str(d, "app", "package"), AppName = J.Str(d, "appName", "app_name", "label"), Title = J.Str(d, "title") ?? "", Text = J.Str(d, "text", "body") ?? "", Time = J.Time(d, "time", "date", "when") ?? DateTime.Now };
            if (n.Key == null) return null;
            if (string.IsNullOrWhiteSpace(n.AppName)) n.AppName = n.App ?? "An app";
            foreach (var x in J.Arr(J.Get(d, "actions")))
            {
                var a = J.Obj(x); if (a == null) continue;
                n.Actions.Add(new NoticeAction { Index = (int)(J.Long(a, "index", "i") ?? n.Actions.Count), Title = J.Str(a, "title", "label") ?? "", Reply = J.Bool(a, "reply", "remoteInput") == true });
            }
            return n;
        }
        public static RemoteStatus Status(object o)
        {
            var d = J.Obj(o); var s = new RemoteStatus(); if (d == null) return s;
            s.Version = J.Str(d, "version");
            s.Paired = J.Bool(d, "paired", "phonePaired") ?? false;
            s.MessagesOn = J.Bool(d, "messagesOn", "messages", "enabled", "on") ?? false;
            s.PhoneOnline = J.Bool(d, "phoneOnline", "online", "connected") ?? true;
            s.LastSeen = J.Time(d, "lastSeen", "lastSync", "phoneSeen");
            s.MmsSend = J.Bool(d, "mmsSend", "canSendMms") ?? false;
            s.GroupSend = J.Bool(d, "groupSend") ?? J.Bool(J.Obj(J.Get(d, "permissions")), "groupSend") ?? false;
            var perms = J.Obj(J.Get(d, "permissions", "granted"));
            if (perms != null)
            {
                s.CanRead = J.Bool(perms, "readSms", "sms", "read") ?? true; s.CanSend = J.Bool(perms, "sendSms", "send") ?? true;
                s.Contacts = J.Bool(perms, "contacts", "readContacts") ?? true; s.NoticeAccess = J.Bool(perms, "notifications", "notificationAccess") ?? true;
                s.Calls = J.Bool(perms, "calls", "phone", "readPhoneState") ?? true;
            }
            foreach (var x in J.Arr(J.Get(d, "missing", "missingPermissions")))
            {
                var m = (x as string ?? "").ToLowerInvariant();
                if (m.Contains("read_sms") || m == "sms" || m == "readsms" || m == "read" || m.Contains("receive_sms")) s.CanRead = false;
                else if (m.Contains("send")) s.CanSend = false;
                else if (m.Contains("contact")) s.Contacts = false;
                else if (m.Contains("notification")) s.NoticeAccess = false;
                else if (m.Contains("phone") || m.Contains("call")) s.Calls = false;
            }
            Calls(d, s);   // 1.2
            Text13(d, s);  // 1.3
            Answer14(d, s);   // 1.4
            Picture15(d, s);   // 1.5
            var ns = J.Get(d, "notifications");
            if (ns != null) s.Notices = J.Arr(ns).Select(Notice).Where(n => n != null).ToList();
            return s;
        }
        public static CallInfo Call(Dictionary<string, object> d)
        {
            return new CallInfo { Number = J.Str(d, "number", "from", "address"), Name = J.Str(d, "name", "contact"), State = (J.Str(d, "state", "status") ?? "ringing").ToLowerInvariant(), Audio = (J.Str(d, "audio") ?? "").ToLowerInvariant(), Time = J.Time(d, "time", "date") ?? DateTime.Now };
        }
    }

    // ---- SMS rules
    public class SmsCount { public int Units, Segments, Left, PerSegment; public bool Unicode; }
    public static class Sms
    {
        // GSM 03.38: the basic set (one septet each) and the extension set (two: escape + char)
        const string Basic = "@£$¥èéùìòÇ\nØø\rÅåΔ_ΦΓΛΩΠΨΣΘΞÆæßÉ !\"#¤%&'()*+,-./0123456789:;<=>?¡ABCDEFGHIJKLMNOPQRSTUVWXYZÄÖÑÜ§¿abcdefghijklmnopqrstuvwxyzäöñüà";
        const string Ext = "^{}\\[~]|€\f";
        public static SmsCount Count(string text)
        {
            text = text ?? ""; var c = new SmsCount();
            int septets = 0; bool gsm = true;
            foreach (var ch in text) { if (Basic.IndexOf(ch) >= 0) septets++; else if (Ext.IndexOf(ch) >= 0) septets += 2; else { gsm = false; break; } }
            if (gsm) { c.Units = septets; c.PerSegment = septets <= 160 ? 160 : 153; }
            else { c.Unicode = true; c.Units = text.Length; c.PerSegment = c.Units <= 70 ? 70 : 67; }   // UTF-16 code units (an emoji is two)
            c.Segments = c.Units == 0 ? 0 : (c.Units + c.PerSegment - 1) / c.PerSegment;
            c.Left = c.Segments == 0 ? c.PerSegment : c.Segments * c.PerSegment - c.Units;
            return c;
        }
        public static string CounterText(string text)
        {
            var c = Count(text);
            if (c.Segments <= 1) return c.Units + "/" + c.PerSegment;
            return c.Segments + " texts · " + c.Left + " left";
        }
        // "+1 (555) 010-0199" -> "+15550100199" (what msg-send gets)
        public static string CleanNumber(string s)
        {
            if (s == null) return "";
            var t = s.Trim(); var sb = new StringBuilder();
            foreach (var ch in t) if (char.IsDigit(ch) || ch == '+' && sb.Length == 0 || ch == '*' || ch == '#') sb.Append(ch);
            return sb.ToString();
        }
        // a number someone can text (or an e-mail-style address some carriers allow is NOT accepted here)
        public static bool ValidNumber(string s) { var c = CleanNumber(s); var digits = c.Count(char.IsDigit); return digits >= 3 && digits <= 18 && s.Trim().All(ch => char.IsDigit(ch) || " +-().*#".IndexOf(ch) >= 0); }
        // the same phone number written two ways ("+1 555 0100" / "5550100")
        public static bool SameNumber(string a, string b)
        {
            var x = new string(CleanNumber(a).Where(char.IsDigit).ToArray()); var y = new string(CleanNumber(b).Where(char.IsDigit).ToArray());
            if (x.Length == 0 || y.Length == 0) return false;
            if (x == y) return true;
            int n = Math.Min(Math.Min(x.Length, y.Length), 9);
            return n >= 7 && x.Substring(x.Length - n) == y.Substring(y.Length - n);
        }
    }

    // ---- links: shown as links, opened only when clicked (never fetched, no previews)
    public class TextPiece { public string Text, Url; }
    public static class Links
    {
        static readonly Regex Rx = new Regex(@"\b(?:https?://|www\.)[^\s<>""]+", RegexOptions.IgnoreCase);
        public static List<TextPiece> Split(string text)
        {
            var l = new List<TextPiece>(); text = text ?? ""; int at = 0;
            foreach (Match m in Rx.Matches(text))
            {
                var v = m.Value.TrimEnd('.', ',', ';', ':', '!', '?', ')', '\'', '"');
                if (v.Length < 5) continue;
                if (m.Index > at) l.Add(new TextPiece { Text = text.Substring(at, m.Index - at) });
                var url = v.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? "https://" + v : v;
                l.Add(new TextPiece { Text = v, Url = Safe(url) ? url : null });
                at = m.Index + v.Length;
            }
            if (at < text.Length) l.Add(new TextPiece { Text = text.Substring(at) });
            return l;
        }
        public static bool Safe(string url) { Uri u; return Uri.TryCreate(url ?? "", UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https") && !string.IsNullOrEmpty(u.Host); }
    }

    // ---- times and names in plain words
    public static partial class Fmt
    {
        
        // the conversation list: 14:02 today, "Yesterday", a weekday this week, "3 Dec" this year, "3 Dec 2025" before
        public static string ListTime(DateTime t, DateTime now)
        {
            if (t == DateTime.MinValue) return "";
            if (t.Date == now.Date) return t.ToString("HH:mm", CultureInfo.InvariantCulture);
            if (t.Date == now.Date.AddDays(-1)) return "Yesterday";
            if (t.Date > now.Date.AddDays(-7)) return t.ToString("ddd", CultureInfo.InvariantCulture);
            return t.Year == now.Year ? t.ToString("d MMM", CultureInfo.InvariantCulture) : t.ToString("d MMM yyyy", CultureInfo.InvariantCulture);
        }
        // the day line in a conversation
        public static string Day(DateTime t, DateTime now)
        {
            if (t.Date == now.Date) return "Today";
            if (t.Date == now.Date.AddDays(-1)) return "Yesterday";
            if (t.Date > now.Date.AddDays(-7)) return t.ToString("dddd", CultureInfo.InvariantCulture);
            return t.Year == now.Year ? t.ToString("dddd d MMMM", CultureInfo.InvariantCulture) : t.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);
        }
        public static string Number(string n) { return string.IsNullOrWhiteSpace(n) ? null : n.Trim(); }
        public static string Initials(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "#";
            var t = name.Trim(); if (t.StartsWith("+") || char.IsDigit(t[0])) return "#";
            var parts = t.Split(new[] { ' ', '-', '.' }, StringSplitOptions.RemoveEmptyEntries).Where(p => char.IsLetter(p[0])).ToList();
            if (parts.Count == 0) return t.Substring(0, 1).ToUpperInvariant();
            return (parts[0].Substring(0, 1) + (parts.Count > 1 ? parts[parts.Count - 1].Substring(0, 1) : "")).ToUpperInvariant();
        }
        public static string OneLine(string s, int max)
        {
            var t = Regex.Replace(s ?? "", @"\s+", " ").Trim();
            return t.Length <= max ? t : t.Substring(0, Math.Max(0, max - 1)).TrimEnd() + "…";
        }
    }
}
