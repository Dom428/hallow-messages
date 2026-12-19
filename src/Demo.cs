// Hallow Messages - a made-up phone for --snap and the tests: DemoRemote answers the msg-* commands exactly like Hallow Remote 1.32's (1.33's: Demo13.cs)
// pipe would, from invented conversations (fictional names, 555-01xx numbers), invented notifications and a drawn picture for the MMS.
// The tests serve the same answers on a test-only pipe (tests\MessagesTests.cs), so the real pipe client is tested end to end.
// Nothing here reads or sends anything real.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace HallowMessages
{
    public partial class DemoRemote : IRemote
    {
        public static readonly DateTime Now = new DateTime(2026, 12, 3, 14, 20, 0);
        public bool IsInstalled = true, Running = true, Paired = true, MessagesOn = true, CanRead = true, CanSend = true, Contacts = true, NoticeAccess = true, PhoneOnline = true;
        public bool GroupSend = true;           // 1.1: Hallow Remote 1.31.1 + Remote for Android 1.8.1 (false = an older pair)
        public string Version = "1.36";
        // 1.2: Call from PC - the phone's capabilities (Remote for Android 1.9: dial, its "Let my PC start calls" on, end-call), its SIMs (two or
        // more, else none), and what the phone does with a dial: ok (places it: a "dial" event, calling) / refuse:<reason> / quiet (never answers)
        public bool Dial = true, DialOn = true, EndCallCap = true; public object[] Sims = new object[0]; public string DialMode = "ok";
        public string SendMode = "ok";          // ok: sent at once / later: "sending", then a "sent" event / fail: an error / slow: no answer at all
        public string MmsFile;                  // the drawn picture (MakeImage)
        public readonly List<string> Seen = new List<string>();
        public readonly List<Dictionary<string, object>> Threads = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> Messages = new List<Dictionary<string, object>>();
        public readonly List<Dictionary<string, object>> Notices = new List<Dictionary<string, object>>();
        readonly Queue<Dictionary<string, object>> events = new Queue<Dictionary<string, object>>();
        int jobs, seq, incoming;
        public int WatchMs = 300;

        public DemoRemote() { Fill(); }
        static long Ms(DateTime t) { return J.UnixMs(t); }
        public static string Num(int n) { return "+1 555-01" + n.ToString("00", CultureInfo.InvariantCulture); }

        void Thread(string id, string name, string[] addr, int unread)
        {
            Threads.Add(new Dictionary<string, object> { { "id", id }, { "name", name }, { "addresses", addr }, { "unread", unread } });
        }
        void Msg(string thread, string from, bool outgoing, DateTime when, string body, string status, params object[] mms)
        {
            var id = "m" + (Messages.Count + 1);
            var d = new Dictionary<string, object> { { "id", id }, { "threadId", thread }, { "from", from }, { "body", body }, { "date", Ms(when) }, { "type", outgoing ? "out" : "in" }, { "status", status ?? (outgoing ? "sent" : "received") } };
            if (mms.Length > 0) d["mms"] = mms;
            if (!outgoing && Contacts) { var n = MemberName(thread, from); if (n != null) d["fromName"] = n; }   // 1.1: the sender's name (Remote for Android 1.8.1)
            Messages.Add(d);
        }
        // 1.1: a group's people, as Remote for Android 1.8.1 sends them (names only with Contacts allowed)
        public readonly Dictionary<string, object[]> Members = new Dictionary<string, object[]>();
        string MemberName(string thread, string from)
        {
            object[] ms; if (!Members.TryGetValue(thread, out ms)) return null;
            foreach (Dictionary<string, object> m in ms) if (Sms.SameNumber((string)m["address"], from)) return m["name"] as string;
            return null;
        }
        void GroupMembers(string thread, params string[] numberThenName)
        {
            var l = new List<object>(); for (int i = 0; i + 1 < numberThenName.Length; i += 2) l.Add(new Dictionary<string, object> { { "address", numberThenName[i] }, { "name", numberThenName[i + 1] } });
            Members[thread] = l.ToArray();
        }
        void Fill()
        {
            var t = Now;
            Thread("t1", "Alex Rivera", new[] { Num(42) }, 2); Threads[Threads.Count - 1]["device"] = "iphone";   // 1.6: the phone knows (Hallow Remote 1.38)
            Msg("t1", Num(42), false, t.AddDays(-2).AddHours(-3), "Are we still on for the climbing gym on Thursday?", null);
            Msg("t1", "me", true, t.AddDays(-2).AddHours(-3).AddMinutes(4), "Yes! 7pm works. I'll bring the spare chalk bag.", "delivered");
            Msg("t1", Num(42), false, t.AddDays(-1).AddHours(-5), "Booked the 7pm slot. Route list is here: https://example.com/routes", null);
            Msg("t1", "me", true, t.AddDays(-1).AddHours(-4), "Perfect, see you there", "delivered");
            Msg("t1", Num(42), false, t.AddMinutes(-26), "Look at the view from the top of the hill this morning", null, new Dictionary<string, object> { { "partId", "p1" }, { "mime", "image/jpeg" }, { "size", 182000 } });
            Msg("t1", Num(42), false, t.AddMinutes(-25), "Worth the 6am start 🙂", null);
            Thread("t2", "Jordan Lee", new[] { Num(17) }, 0); Threads[Threads.Count - 1]["device"] = "android";
            Msg("t2", Num(17), false, t.AddHours(-3), "Can you send me the address for Saturday?", null);
            Msg("t2", "me", true, t.AddHours(-2).AddMinutes(-50), "12 Example Street, the blue door. Parking is round the back.", "sent");
            // a group text: no name of its own (Android keeps none for SMS / MMS groups), three people - one not in the contacts
            Thread("t3", null, new[] { Num(23), Num(31), Num(58) }, 1);
            GroupMembers("t3", Num(23), "Casey Morgan", Num(31), "Robin Patel", Num(58), null);
            Msg("t3", Num(31), false, t.AddHours(-6).AddMinutes(-10), "Ride moved to 9:30 because of the rain forecast", null);
            Msg("t3", Num(31), false, t.AddHours(-6).AddMinutes(-9), "Meet at the bakery on Example Road as usual", null);
            Msg("t3", Num(23), false, t.AddHours(-5).AddMinutes(-40), "Thanks for the heads-up!", null);
            Msg("t3", "me", true, t.AddHours(-5).AddMinutes(-35), "I'll bring the spare tubes", "sent");
            Msg("t3", Num(58), false, t.AddHours(-5).AddMinutes(-20), "Can someone lend me a helmet light?", null);
            Thread("t4", null, new[] { Num(99) }, 0);
            Msg("t4", Num(99), false, t.AddDays(-3), "Your parcel is ready for collection. Code 4417.", null);
            Thread("t5", "Priya Natarajan", new[] { Num(64) }, 0);
            Msg("t5", Num(64), false, t.AddDays(-9), "Happy birthday! Hope it's a good one", null);
            Msg("t5", "me", true, t.AddDays(-9).AddHours(1), "Thank you!! Coffee next week?", "delivered");
            Thread("t6", "Sam Okafor", new[] { Num(80) }, 0);
            Msg("t6", "me", true, t.AddDays(-40), "Got the book, thanks for lending it", "sent");
            Notices.Add(new Dictionary<string, object> { { "key", "0|org.example.chat|7|null|10" }, { "app", "org.example.chat" }, { "appName", "ChatApp" }, { "title", "Jordan Lee" }, { "text", "Running 5 minutes late, save me a seat" }, { "time", Ms(t.AddMinutes(-4)) },
                { "actions", new object[] { new Dictionary<string, object> { { "index", 0 }, { "title", "Reply" }, { "reply", true } }, new Dictionary<string, object> { { "index", 1 }, { "title", "Mark as read" }, { "reply", false } } } } });
            Notices.Add(new Dictionary<string, object> { { "key", "0|org.example.calendar|3|null|10" }, { "app", "org.example.calendar" }, { "appName", "Calendar" }, { "title", "Dentist" }, { "text", "Tomorrow 09:00 - 09:30" }, { "time", Ms(t.AddMinutes(-35)) }, { "actions", new object[0] } });
            Notices.Add(new Dictionary<string, object> { { "key", "0|org.example.delivery|1|null|10" }, { "app", "org.example.delivery" }, { "appName", "Parcels" }, { "title", "Out for delivery" }, { "text", "Your parcel arrives today between 15:00 and 17:00." }, { "time", Ms(t.AddHours(-2)) }, { "actions", new object[0] } });
        }
        public void ClearAll() { Threads.Clear(); Messages.Clear(); Notices.Clear(); }
        // 1.6: the phone stopped listing a conversation (Spam & blocked): gone here, and msg-watch says so like Hallow Remote 1.38
        public void RemoveThreads(params string[] ids)
        {
            lock (Messages) { Threads.RemoveAll(t => ids.Contains((string)t["id"])); Messages.RemoveAll(m => ids.Contains((string)m["threadId"])); }
            Push(new Dictionary<string, object> { { "kind", "threads-removed" }, { "threadIds", ids.Cast<object>().ToList() } });
        }

        // a drawn picture (an orange-pink sky over hills) for the MMS - made here, never a real photo
        public string MakeImage(string dir)
        {
            Directory.CreateDirectory(dir);
            var f = Path.Combine(dir, "demo-mms-hills.png");
            using (var b = new System.Drawing.Bitmap(480, 360))
            using (var g = System.Drawing.Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var sky = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, 480, 360), System.Drawing.Color.FromArgb(255, 245, 160, 90), System.Drawing.Color.FromArgb(255, 120, 80, 170), 90f)) g.FillRectangle(sky, 0, 0, 480, 360);
                using (var sun = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(240, 255, 230, 170))) g.FillEllipse(sun, 300, 90, 90, 90);
                using (var h1 = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 70, 60, 110))) g.FillPolygon(h1, new[] { new System.Drawing.Point(0, 250), new System.Drawing.Point(140, 170), new System.Drawing.Point(260, 240), new System.Drawing.Point(380, 190), new System.Drawing.Point(480, 230), new System.Drawing.Point(480, 360), new System.Drawing.Point(0, 360) });
                using (var h2 = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(255, 40, 36, 70))) g.FillPolygon(h2, new[] { new System.Drawing.Point(0, 300), new System.Drawing.Point(180, 260), new System.Drawing.Point(330, 300), new System.Drawing.Point(480, 280), new System.Drawing.Point(480, 360), new System.Drawing.Point(0, 360) });
                b.Save(f, System.Drawing.Imaging.ImageFormat.Png);
            }
            MmsFile = f; return f;
        }

        // events the tests (and snaps) push; msg-watch hands them out
        public void Push(Dictionary<string, object> e) { lock (events) { events.Enqueue(e); Monitor.PulseAll(events); } }
        public Dictionary<string, object> IncomingText(string thread, string from, string body, params object[] mms)
        {
            var id = "m" + (Messages.Count + 1);
            var m = new Dictionary<string, object> { { "id", id }, { "threadId", thread }, { "from", from }, { "body", body }, { "date", Ms(Now.AddMinutes(++incoming)) }, { "type", "in" }, { "status", "received" } };
            if (mms.Length > 0) m["mms"] = mms;
            if (Contacts) { var n = MemberName(thread, from); if (n != null) m["fromName"] = n; }
            lock (Messages) Messages.Add(m);
            return new Dictionary<string, object> { { "kind", "sms" }, { "message", m } };
        }

        // ---- IRemote
        public string Call(string line, int replyMs) { if (!Running) return null; var r = Handle(line); return r; }
        public bool PipeThere() { return Running; }
        public bool Installed() { return IsInstalled; }
        public bool Start() { return false; }

        static string Ok(object o) { return "ok " + Family.Json(o); }
        static string FromB64(string s) { try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); } catch { return null; } }
        public string Handle(string line)
        {
            lock (Seen) Seen.Add(line);
            var parts = (line ?? "").Trim().Split(' '); var cmd = parts[0];
            System.Version v; System.Version.TryParse(Version, out v);
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Remote" }, { "version", Version } });
            if (cmd.StartsWith("msg-") && (v == null || v < new System.Version(1, 31))) return "error unknown command";
            var r13 = Handle13(cmd, parts, v); if (r13 != null) return r13;   // 1.3: msg-history, msg-schedule*, msg-backups (Demo13.cs)
            var r14 = Handle14(cmd, parts, v); if (r14 != null) return r14;   // 1.4: msg-answer-call, msg-call-audio (Demo14.cs)
            var r15 = Handle15(cmd, parts, v); if (r15 != null) return r15;   // 1.5: msg-send-picture, msg-contacts (Demo15.cs)
            switch (cmd)
            {
                case "msg-status":
                {
                    var st = new Dictionary<string, object> { { "version", Version }, { "paired", Paired }, { "messagesOn", MessagesOn }, { "phoneOnline", PhoneOnline }, { "lastSeen", Ms(Now.AddMinutes(-1)) },
                        { "groupSend", GroupSend }, { "permissions", new Dictionary<string, object> { { "readSms", CanRead }, { "sendSms", CanSend }, { "contacts", Contacts }, { "notifications", NoticeAccess }, { "calls", true }, { "groupSend", GroupSend } } },
                        { "notifications", NoticeAccess ? Notices.ToArray() : new object[0] } };
                    Status13(st, v);   // 1.3 (Demo13.cs)
                    Status14(st, v);   // 1.4 (Demo14.cs)
                    Status15(st, v);   // 1.5 (Demo15.cs)
                    if (v >= new System.Version(1, 32)) { st["dialV"] = 1; st["dial"] = Dial; st["dialOn"] = Dial && DialOn; st["endCall"] = EndCallCap; st["sims"] = Sims; }   // 1.2: as Hallow Remote 1.32 says it
                    return Ok(st);
                }
                case "msg-dial":
                case "msg-end-call":
                {
                    if (v < new System.Version(1, 32)) return "error unknown command";
                    var job = "j" + (++jobs);
                    if (cmd == "msg-end-call")
                    {
                        if (!EndCallCap) return "error Ending a call from your PC needs Hallow Remote for Android 1.9 or newer on your phone - update it there";
                        Push(new Dictionary<string, object> { { "kind", "end-call" }, { "jobId", job }, { "ok", true }, { "status", "ended" } });
                        return Ok(new Dictionary<string, object> { { "jobId", job }, { "status", "queued" }, { "queued", true }, { "phoneConnected", PhoneOnline } });
                    }
                    if (parts.Length < 2 || parts.Length > 4) return "error bad request";
                    string number, reason; var why = DialRules.Check(parts[1], out number, out reason);   // Hallow Remote checks again (the same rules)
                    if (why != null) return "error " + why;
                    if (!Dial) return "error Calling from your PC needs Hallow Remote for Android 1.9 or newer on your phone - update it there";
                    if (!DialOn) return "error Calls from your PC aren't allowed on your phone - in Hallow Remote for Android, Settings > Messages on your PC > Let my PC start calls";
                    var rid = parts.Length > 3 ? parts[3] : null;
                    if (DialMode == "ok") Push(new Dictionary<string, object> { { "kind", "dial" }, { "jobId", job }, { "requestId", rid }, { "ok", true }, { "status", "calling" } });
                    else if (DialMode.StartsWith("refuse:")) Push(new Dictionary<string, object> { { "kind", "dial" }, { "jobId", job }, { "requestId", rid }, { "ok", false }, { "status", "refused" }, { "reason", DialMode.Substring(7) }, { "error", "The phone said no (" + DialMode.Substring(7) + ")" } });
                    return Ok(new Dictionary<string, object> { { "jobId", job }, { "requestId", rid }, { "status", "queued" }, { "queued", true }, { "phoneConnected", PhoneOnline } });
                }
                case "msg-threads":
                {
                    int off = parts.Length > 1 ? int.Parse(parts[1]) : 0, count = parts.Length > 2 ? int.Parse(parts[2]) : 50;
                    List<Dictionary<string, object>> all;
                    lock (Messages)
                        all = Threads.Select(t =>
                        {
                            var last = Messages.Where(m => (string)m["threadId"] == (string)t["id"]).OrderBy(m => Convert.ToInt64(m["date"])).LastOrDefault();
                            var d = new Dictionary<string, object>(t);
                            if (!Contacts) d.Remove("name");
                            object[] ms; if (Members.TryGetValue((string)t["id"], out ms)) d["members"] = Contacts ? ms : ms.Select(m => (object)new Dictionary<string, object> { { "address", ((Dictionary<string, object>)m)["address"] } }).ToArray();
                            if (last != null) { d["snippet"] = ((string)last["body"]).Length > 0 ? last["body"] : "Picture"; d["date"] = last["date"]; }
                            return d;
                        }).OrderByDescending(d => d.ContainsKey("date") ? Convert.ToInt64(d["date"]) : 0).ToList();
                    return Ok(new Dictionary<string, object> { { "threads", all.Skip(off).Take(count).ToArray() }, { "more", all.Count > off + count } });
                }
                case "msg-thread":
                {
                    if (parts.Length < 2) return "error which thread";
                    long before = parts.Length > 2 ? long.Parse(parts[2]) : long.MaxValue;
                    List<Dictionary<string, object>> l; lock (Messages) l = Messages.Where(m => (string)m["threadId"] == parts[1] && Convert.ToInt64(m["date"]) < before).OrderBy(m => Convert.ToInt64(m["date"])).ToList();
                    var page = l.Skip(Math.Max(0, l.Count - 30)).Select(m => { if (Contacts || !m.ContainsKey("fromName")) return m; var x = new Dictionary<string, object>(m); x.Remove("fromName"); return x; }).ToArray();
                    return Ok(new Dictionary<string, object> { { "messages", page }, { "more", l.Count > 30 } });
                }
                case "msg-search":
                {
                    var q = line.Substring(Math.Min(line.Length, 11)).Trim();
                    if (q.Length == 0) return Ok(new Dictionary<string, object> { { "messages", new object[0] } });
                    List<Dictionary<string, object>> hits; lock (Messages) hits = Messages.Where(m => ((string)m["body"]).IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0).OrderByDescending(m => Convert.ToInt64(m["date"])).Take(50).ToList();
                    return Ok(new Dictionary<string, object> { { "messages", hits.ToArray() } });
                }
                case "msg-send":
                {
                    if (parts.Length < 3) return "error to and body needed";
                    var body = FromB64(parts[2]); if (body == null) return "error the body isn't base64";
                    if (!CanSend) return "error Remote for Android isn't allowed to send texts";
                    if (SendMode == "fail") return "error The phone couldn't send it (no signal)";
                    if (SendMode == "slow") { System.Threading.Thread.Sleep(200); return null; }
                    var job = "j" + (++jobs);
                    var tos = parts[1].Split(',');   // 1.1: several numbers = one group text (Hallow Remote 1.31.1)
                    if (tos.Length > 1 && !GroupSend) return "error Replying to a group text needs Hallow Remote for Android 1.8.1 or newer on your phone - update it there";
                    var thread = tos.Length > 1 ? Threads.FirstOrDefault(t => ((string[])t["addresses"]).Length == tos.Length && tos.All(x => ((string[])t["addresses"]).Any(a => Sms.SameNumber(a, x))))
                        : Threads.FirstOrDefault(t => ((string[])t["addresses"]).Length == 1 && ((string[])t["addresses"]).Any(a => Sms.SameNumber(a, parts[1])));
                    var tid = thread != null ? (string)thread["id"] : "t" + (Threads.Count + 1);
                    if (thread == null) Thread(tid, null, tos, 0);   // 1.5: a new group keeps its people
                    var m = new Dictionary<string, object> { { "id", "m" + (Messages.Count + 1) }, { "threadId", tid }, { "from", "me" }, { "body", body }, { "date", Ms(DateTime.Now) }, { "type", "out" }, { "status", SendMode == "later" ? "sending" : "sent" } };
                    lock (Messages) Messages.Add(m);
                    if (SendMode == "later") { Push(new Dictionary<string, object> { { "kind", "sent" }, { "jobId", job }, { "ok", true }, { "messageId", m["id"] }, { "threadId", tid } }); return Ok(new Dictionary<string, object> { { "jobId", job }, { "status", "sending" } }); }
                    return Ok(new Dictionary<string, object> { { "jobId", job }, { "status", "sent" }, { "messageId", m["id"] }, { "threadId", tid } });
                }
                case "msg-reply":
                    if (parts.Length < 4 || FromB64(parts[3]) == null) return "error key, action and text needed";
                    return Notices.Any(n => (string)n["key"] == parts[1]) ? "ok" : "error that notification is gone";
                case "msg-dismiss":
                    if (parts.Length < 2) return "error which notification";
                    Notices.RemoveAll(n => (string)n["key"] == parts[1]); return "ok";
                case "msg-decline-call": return "ok";
                case "msg-mms":
                    if (parts.Length < 3) return "error which picture";
                    return MmsFile != null && File.Exists(MmsFile) ? "ok " + MmsFile : "error the picture isn't here";
                case "msg-watch":
                {
                    var l = new List<object>();
                    lock (events)
                    {
                        if (events.Count == 0) Monitor.Wait(events, WatchMs);
                        while (events.Count > 0) l.Add(events.Dequeue());
                    }
                    if (l.Count == 0) return "ok";
                    return Ok(new Dictionary<string, object> { { "events", l.ToArray() }, { "cursor", (++seq).ToString(CultureInfo.InvariantCulture) } });
                }
                case "msg-forget": ClearAll(); return "ok";
            }
            return "error unknown command";
        }
    }
}
