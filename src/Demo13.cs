// Hallow Messages 1.3 - the made-up phone's side of Hallow Remote 1.33's new pipe commands (for --snap and the tests): msg-history pages over
// the invented texts (plus OldTexts made-up older ones), msg-schedule / msg-schedule-cancel / msg-schedules over an in-memory list, and
// msg-backups with invented backup names. Answers are shaped like Hallow Remote 1.33's (src\Text133.cs and src\Backup133.cs there).
// Nothing here reads or sends anything real.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowMessages
{
    public partial class DemoRemote
    {
        public bool HistoryCap = true, ScheduleCap = true, ExactAlarms = true;   // the phone's 1.10 capabilities / its "Alarms & reminders" permission
        public string HistoryMode = "ok";        // ok / pending (every other ask: the phone is still reading) / fail (an error) / busy
        public readonly List<string> HistoryAsks = new List<string>();
        public readonly List<Dictionary<string, object>> Scheduled = new List<Dictionary<string, object>>();
        public bool BackupsOn = true, BackupsNetwork; public string BackupFolder = @"C:\Users\you\Documents\Hallow Messages backups"; public int BackupKeep = 10;
        public readonly List<Dictionary<string, object>> BackupList = new List<Dictionary<string, object>>();
        public Dictionary<string, object> Receiving;
        int pendingFlip, schedSeq;

        bool At133(Version v) { return v != null && v >= new Version(1, 33); }
        void Status13(Dictionary<string, object> st, Version v)
        {
            if (!At133(v)) return;
            st["historyV"] = 1; st["scheduleV"] = 1; st["backupV"] = 1; st["history"] = HistoryCap; st["schedule"] = ScheduleCap;
            st["scheduleCount"] = Scheduled.Count(x => (string)x["state"] == "waiting" || (string)x["state"] == "late");
        }
        /// <summary>made-up older texts (n of them, one every 12 days going back from 30 days ago) in the given conversation - only msg-history and msg-thread see them</summary>
        public void OldTexts(string thread, int n, string from)
        {
            for (int i = 0; i < n; i++)
            {
                var when = Now.AddDays(-30 - i * 12).AddHours(-(i % 7));   // every 12 days: 40 of them go back more than a year
                var outgoing = i % 3 == 1;
                var body = i % 10 == 0 ? "The ferry times for the island trip are on the board by the harbour" : i % 4 == 0 ? "Did you get the tickets for the concert?" : i % 4 == 1 ? "Yes, two seats near the front" : i % 4 == 2 ? "Running late, ten minutes" : "See you at the station";
                lock (Messages) Messages.Add(new Dictionary<string, object> { { "id", "h" + thread + "-" + i }, { "threadId", thread }, { "from", outgoing ? "me" : from }, { "body", body }, { "date", J.UnixMs(when) }, { "type", outgoing ? "out" : "in" }, { "status", outgoing ? "sent" : "received" } });
            }
        }
        public Dictionary<string, object> AddScheduled(string to, string name, string body, DateTime at, string state)
        {
            var d = new Dictionary<string, object> { { "id", "s" + (++schedSeq) }, { "to", new object[] { to } }, { "name", name }, { "body", body }, { "at", J.UnixMs(at) }, { "made", J.UnixMs(Now.AddHours(-2)) }, { "state", state }, { "exact", ExactAlarms } };
            if (state == "sent") d["sentAt"] = J.UnixMs(at);
            if (state == "failed") d["error"] = "No signal";
            Scheduled.Add(d); return d;
        }
        public void AddBackup(string name, long size, DateTime date) { BackupList.Insert(0, new Dictionary<string, object> { { "name", name }, { "size", size }, { "date", J.UnixMs(date) } }); }

        string Handle13(string cmd, string[] parts, Version v)
        {
            if (cmd != "msg-history" && cmd != "msg-schedule" && cmd != "msg-schedule-cancel" && cmd != "msg-schedules" && cmd != "msg-backups") return null;
            if (!At133(v)) return "error unknown command";
            if (cmd == "msg-backups")
                return Ok(new Dictionary<string, object> { { "v", 1 }, { "on", BackupsOn }, { "folder", BackupFolder }, { "defaultFolder", BackupFolder }, { "keep", BackupKeep }, { "network", BackupsNetwork }, { "folderOk", true },
                    { "backups", BackupList.ToArray() }, { "last", BackupList.Count > 0 ? new Dictionary<string, object> { { "name", BackupList[0]["name"] }, { "size", BackupList[0]["size"] }, { "at", BackupList[0]["date"] } } : null }, { "receiving", Receiving } });
            if (!MessagesOn) return "error Messages are off in Hallow Remote - turn on Messages on its Phone app tab";
            var a = parts.Skip(1).ToArray();
            if (cmd == "msg-history")
            {
                lock (HistoryAsks) HistoryAsks.Add(string.Join(" ", a));
                if (a.Length < 1 || a.Length > 4) return "error bad request";
                if (!HistoryCap) return "error Full history on this PC needs Hallow Remote for Android 1.10 or newer on your phone - update it there";
                if (HistoryMode == "fail") return "error Your phone couldn't read its texts";
                if (HistoryMode == "busy") return "error busy - one page at a time";
                if (HistoryMode == "pending" && (pendingFlip++ % 2) == 0) return Ok(new Dictionary<string, object> { { "pending", true }, { "phoneConnected", PhoneOnline } });
                long cv = a[0] == "-" ? 0 : long.Parse(a[0].Split(':')[0], CultureInfo.InvariantCulture);   // an offset here, or (from the history's oldest text) a date
                int limit = a.Length > 1 ? Math.Max(1, Math.Min(500, int.Parse(a[1], CultureInfo.InvariantCulture))) : 200;
                long since = a.Length > 2 ? long.Parse(a[2], CultureInfo.InvariantCulture) : 0;
                List<Dictionary<string, object>> all; lock (Messages) all = Messages.Where(m => Convert.ToInt64(m["date"]) >= since).OrderByDescending(m => Convert.ToInt64(m["date"])).ToList();
                int off = cv > 100000000L ? Math.Max(0, all.FindIndex(m => Convert.ToInt64(m["date"]) < cv)) : (int)cv;
                if (cv > 100000000L && !all.Any(m => Convert.ToInt64(m["date"]) < cv)) off = all.Count;
                var page = all.Skip(off).Take(limit).ToList();
                var tids = page.Select(m => (string)m["threadId"]).Distinct().ToList();
                var threads = Threads.Where(t => tids.Contains((string)t["id"])).Select(t => { var d = new Dictionary<string, object>(t); if (!Contacts) d.Remove("name"); object[] ms; if (Members.TryGetValue((string)t["id"], out ms)) d["members"] = ms; return (object)d; }).ToArray();
                var done = off + limit >= all.Count;
                return Ok(new Dictionary<string, object> { { "messages", page.ToArray() }, { "threads", threads }, { "next", done ? null : (off + limit).ToString(CultureInfo.InvariantCulture) }, { "done", done }, { "count", page.Count } });
            }
            if (cmd == "msg-schedules")
                return Ok(new Dictionary<string, object> { { "known", ScheduleCap }, { "can", ScheduleCap }, { "at", J.UnixMs(Now) }, { "schedules", ScheduleCap ? Scheduled.ToArray() : new object[0] }, { "fetching", false }, { "phoneConnected", PhoneOnline } });
            if (!ScheduleCap) return "error Scheduled texts need Hallow Remote for Android 1.10 or newer on your phone - update it there";
            var job = "j" + (++jobs);
            if (cmd == "msg-schedule-cancel")
            {
                if (a.Length != 1) return "error bad request";
                var s = Scheduled.FirstOrDefault(x => (string)x["id"] == a[0]);
                if (s != null && (string)s["state"] != "sent") s["state"] = "cancelled";
                Push(new Dictionary<string, object> { { "kind", "schedule-cancel" }, { "jobId", job }, { "ok", s != null }, { "error", s == null ? "That scheduled text is gone" : null }, { "scheduleId", a[0] } });
                return Ok(new Dictionary<string, object> { { "jobId", job }, { "status", "queued" }, { "scheduleId", a[0] }, { "phoneConnected", PhoneOnline } });
            }
            // msg-schedule <to[,to]> <atMs> <base64> [clientId|-] [scheduleId]
            if (a.Length < 3 || a.Length > 5) return "error bad request";
            var tos = a[0].Split(',').Where(x => x.Length > 0).ToList();
            long at; if (tos.Count == 0 || !long.TryParse(a[1], out at)) return "error bad request";
            var nowMs = J.UnixMs(DateTime.Now);
            if (at < nowMs - 5 * 60000L && at < J.UnixMs(Now) - 5 * 60000L) return "error That time has passed - pick a time from now on";
            var body = FromB64(a[2]); if (body == null || body.Trim().Length == 0) return "error A text is 1 to 5000 characters";
            if (!CanSend) return "error Your phone hasn't allowed sending texts - in Hallow Remote for Android, Settings > Messages on your PC";
            if (tos.Count > 1 && !GroupSend) return "error Replying to a group text needs Hallow Remote for Android 1.8.1 or newer on your phone - update it there";
            var cid = a.Length > 3 && a[3] != "-" ? a[3] : null; var sid = a.Length > 4 ? a[4] : null;
            Dictionary<string, object> sch = sid != null ? Scheduled.FirstOrDefault(x => (string)x["id"] == sid) : null;
            if (sid != null && sch == null) { Push(new Dictionary<string, object> { { "kind", "schedule" }, { "jobId", job }, { "clientId", cid }, { "ok", false }, { "error", "That scheduled text is gone" }, { "scheduleId", sid } }); }
            else
            {
                if (sch == null)
                {
                    var thread = Threads.FirstOrDefault(t => ((string[])t["addresses"]).Length == tos.Count && tos.All(x => ((string[])t["addresses"]).Any(y => Sms.SameNumber(y, x))));
                    sch = AddScheduled(tos[0], thread != null ? thread["name"] as string : null, body, DateTime.Now, "waiting"); sch["to"] = tos.Cast<object>().ToArray();
                }
                sch["body"] = body; sch["at"] = at; sch["state"] = "waiting"; sch["exact"] = ExactAlarms;
                Push(new Dictionary<string, object> { { "kind", "schedule" }, { "jobId", job }, { "clientId", cid }, { "ok", true }, { "scheduleId", sch["id"] }, { "at", at }, { "exact", ExactAlarms } });
            }
            return Ok(new Dictionary<string, object> { { "jobId", job }, { "status", "queued" }, { "clientId", cid }, { "scheduleId", sid }, { "phoneConnected", PhoneOnline } });
        }
    }
}
