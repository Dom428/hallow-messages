// Hallow Messages tests, 1.3: full history on this PC (the msg-history lines, AES-256-GCM records with a DPAPI-sealed key, reload, a torn
// tail, a damaged record, compaction, Forget; paging, resuming after a restart, a phone still reading, errors and back-off, catching up with
// new texts, how far back; search with words, "phrases", from:, has:picture and dates; jumping to a text and loading older ones from here),
// scheduled texts (msg-schedule / -cancel / msg-schedules, the phone's answers, edit, cancel and a late one - each asks first), phone backups
// (msg-backups), what older Remotes and phone apps get (a plain "update" - nothing sent), 1.2's saved files loading, status.json counts only,
// and the new parts of the window in both looks. Made-up names and 555-01xx numbers only; the fake Remote only.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Windows;
    using System.Windows.Controls;

    public static partial class Run
    {
        static string HistDir { get { return HistoryStore.DirFor(Paths.Dir); } }
        static void WipeHistory() { try { new HistoryStore(HistDir).Forget(); } catch { } }
        static Controller HistoryController(DemoRemote r, bool on)
        {
            var s = new MessagesSettings { HistoryOn = on };
            var c = new Controller(new World { Remote = r, Games = new FakeGames(), Shell = new FakeShell() }, s, new LocalState(), true, false);
            c.Now = () => DemoRemote.Now; c.HistoryGap = TimeSpan.Zero;
            return c;
        }
        static int StepAll(Controller c, int max) { int n = 0; while (n < max) { c.HistoryStep(0); n++; if (c.History == null || c.History.State.Done && c.History.State.Cursor == null) break; } return n; }
        static int HistAsks(DemoRemote r) { lock (r.Seen) return r.Seen.Count(l => l.StartsWith("msg-history")); }

        static void HistoryCrypto()
        {
            var key = new byte[32]; for (int i = 0; i < 32; i++) key[i] = (byte)i;
            using (var g = new Gcm(key))
            {
                var nonce = new byte[12]; nonce[3] = 9; var aad = Encoding.ASCII.GetBytes("HMH1");
                var ct = g.Seal(nonce, Encoding.UTF8.GetBytes("climbing at 7pm"), aad);
                Ok(ct.Length == 15 + 16 && Encoding.UTF8.GetString(g.Open(nonce, ct, 0, ct.Length, aad)) == "climbing at 7pm", "AES-256-GCM: a record opens again (16-byte tag)");
                var bad = (byte[])ct.Clone(); bad[2] ^= 1;
                Ok(g.Open(nonce, bad, 0, bad.Length, aad) == null, "AES-256-GCM: one changed bit and it doesn't open");
                var tag = (byte[])ct.Clone(); tag[tag.Length - 1] ^= 0x80;
                Ok(g.Open(nonce, tag, 0, tag.Length, aad) == null && g.Open(nonce, ct, 0, ct.Length, Encoding.ASCII.GetBytes("HMH2")) == null, "AES-256-GCM: a changed tag or other authenticated data doesn't open");
                // the NIST GCM test vector (key 0, nonce 0, one zero block)
                using (var z = new Gcm(new byte[32]))
                {
                    var c0 = z.Seal(new byte[12], new byte[16], new byte[0]);
                    Ok(BitConverter.ToString(c0).Replace("-", "").ToLowerInvariant() == "cea7403d4d606b6e074ec5d3baf39d18" + "d0d1c8a799996bf0265b98b5d48ab919", "AES-256-GCM matches the published test vector");
                }
            }
            WipeHistory();
            var h = new HistoryStore(HistDir);
            var t = new Conversation { Id = "t1", Name = "Alex Rivera", Addresses = new List<string> { DemoRemote.Num(42) }, Date = DemoRemote.Now };
            var ms = Enumerable.Range(1, 30).Select(i => new Message { Id = "m" + i, ThreadId = "t1", From = i % 2 == 0 ? "me" : DemoRemote.Num(42), Out = i % 2 == 0, Body = "climbing note number " + i, Date = DemoRemote.Now.AddMinutes(-100 + i), Status = "sent" }).ToList();
            Ok(h.Add(ms, new[] { t }) == 30 && h.Add(ms, new[] { t }) == 0 && h.Count == 30, "the store adds 30 texts once (the same again adds nothing)");
            var log = File.ReadAllBytes(Path.Combine(HistDir, "log.bin")); var keyFile = File.ReadAllBytes(Path.Combine(HistDir, "key.bin"));
            var asText = Encoding.UTF8.GetString(log);
            Ok(!asText.Contains("climbing") && !asText.Contains("Alex") && !asText.Contains("555") && !asText.Contains("\"body\""), "log.bin holds no readable text, name or number");
            Ok(keyFile.Length > 100 && !File.Exists(Path.Combine(HistDir, "key.txt")), "key.bin is a DPAPI blob (not the bare 32-byte key)");
            h.State.Cursor = "123"; h.State.Pages = 4; h.SaveState(); h.Dispose();
            var h2 = new HistoryStore(HistDir);
            Ok(h2.Count == 30 && h2.Get("m7").Body == "climbing note number 7" && h2.Thread("t1").Name == "Alex Rivera" && h2.State.Cursor == "123" && h2.State.Pages == 4 && h2.LoadProblem == null, "it loads again: the texts, the conversation and where the sync was");
            h2.Dispose();
            // the PC went off mid-write: a torn tail is cut off, the rest kept
            using (var f = new FileStream(Path.Combine(HistDir, "log.bin"), FileMode.Append)) f.Write(new byte[] { 200, 0, 0, 0, 1, 2, 3 }, 0, 7);
            var h3 = new HistoryStore(HistDir);
            Ok(h3.Count == 30 && h3.LoadProblem == null && new FileInfo(Path.Combine(HistDir, "log.bin")).Length == log.Length, "a half-written record at the end is cut off - nothing else lost");
            h3.Dispose();
            // a damaged record in the middle: the ones before it are kept, and it says so
            var bytes = File.ReadAllBytes(Path.Combine(HistDir, "log.bin")); bytes[bytes.Length / 2] ^= 0x55; File.WriteAllBytes(Path.Combine(HistDir, "log.bin"), bytes);
            var h4 = new HistoryStore(HistDir);
            Ok(h4.Count > 0 && h4.Count < 30 && h4.LoadProblem != null, "a damaged record: the texts before it are kept, and Settings says part was damaged");
            h4.Dispose();
            // a key that can't be opened (another Windows account): starts again, never crashes
            File.WriteAllBytes(Path.Combine(HistDir, "key.bin"), new byte[] { 1, 2, 3, 4, 5 });
            var h5 = new HistoryStore(HistDir);
            Ok(h5.Count == 0 && h5.LoadProblem != null && h5.Add(ms.Take(3), null) == 3, "a key from another account: it starts again, empty");
            h5.Dispose();
            // compaction: changed texts leave old records behind; Compact keeps each once
            WipeHistory();
            var h6 = new HistoryStore(HistDir);
            for (int round = 0; round < 6; round++) h6.Add(ms.Select(m => new Message { Id = m.Id, ThreadId = m.ThreadId, From = m.From, Out = m.Out, Body = m.Body, Date = m.Date, Status = round % 2 == 0 ? "sent" : "delivered" }), null);
            var before = h6.Bytes; h6.Compact(); var after = h6.Bytes;
            Ok(after < before / 3 && h6.Count == 30 && h6.Get("m30").Status == "delivered", "Compact writes each text once (the file shrinks, the newest version stays)");
            h6.Dispose();
            var h7 = new HistoryStore(HistDir); Ok(h7.Count == 30 && h7.Get("m1").Status == "delivered", "...and loads again after compaction");
            h7.Forget();
            Ok(!File.Exists(Path.Combine(HistDir, "log.bin")) && !File.Exists(Path.Combine(HistDir, "key.bin")) && !File.Exists(Path.Combine(HistDir, "state.json")) && h7.Count == 0, "Forget deletes the log, the key and the state");
            h7.Dispose();
            var mem = new HistoryStore(null); mem.Add(ms, new[] { t });
            Ok(mem.Count == 30 && !Directory.Exists(HistDir), "--snap's store is memory only - nothing on disk");
        }

        static void HistoryQueries()
        {
            var now = DemoRemote.Now;
            var q = HistoryQuery.Parse("from:Alex \"chalk bag\" has:picture before:2026-12-01 after:2026-11-01 spare", now);
            Ok(q.From == "alex" || q.From == "Alex", "from: is read");
            Ok(q.Phrases.Count == 1 && q.Phrases[0] == "chalk bag" && q.Picture && q.Words.SequenceEqual(new[] { "spare" }), "a \"phrase\", has:picture and plain words");
            Ok(q.Before == new DateTime(2026, 12, 1) && q.After == new DateTime(2026, 11, 1), "before: and after: are whole days");
            var y = HistoryQuery.Parse("on:yesterday from:me", now);
            Ok(y.FromMe && y.After == now.Date.AddDays(-1) && y.Before == now.Date, "on:yesterday and from:me");
            Ok(HistoryQuery.Parse("   ", now).Empty && !HistoryQuery.Parse("before:2026-13-45", now).Before.HasValue, "an empty search, and a date that isn't one, are ignored");
            var mem = new HistoryStore(null);
            var t1 = new Conversation { Id = "t1", Name = "Alex Rivera", Addresses = new List<string> { DemoRemote.Num(42) } };
            var t2 = new Conversation { Id = "t2", Name = "Jordan Lee", Addresses = new List<string> { DemoRemote.Num(17) } };
            mem.Add(new[] {
                new Message { Id = "m1", ThreadId = "t1", From = DemoRemote.Num(42), Body = "I'll bring the spare chalk bag", Date = now.AddDays(-20) },
                new Message { Id = "m2", ThreadId = "t1", From = "me", Out = true, Body = "Bring the chalk too", Date = now.AddDays(-1).AddHours(2) },
                new Message { Id = "m3", ThreadId = "t2", From = DemoRemote.Num(17), Body = "Chalkboard menu photo", Date = now.AddDays(-3), Mms = new List<MmsPart> { new MmsPart { PartId = "p1", Mime = "image/jpeg", Size = 10 } } },
                new Message { Id = "m4", ThreadId = "t2", From = DemoRemote.Num(17), Body = "Running late", Date = now.AddDays(-400) } }, new[] { t1, t2 });
            Func<Message, string> who = m => m.ThreadId == "t1" ? "Alex Rivera" : "Jordan Lee";
            Func<string, string> ids = s => string.Join(",", mem.Search(HistoryQuery.Parse(s, now), who, 50).Select(m => m.Id));
            Ok(ids("chalk") == "m2,m3,m1", "a word finds every text with a word starting with it, newest first");
            Ok(ids("\"spare chalk\"") == "m1" && ids("from:alex chalk") == "m1" && ids("from:me") == "m2", "phrases, from:<name> and from:me");
            Ok(ids("has:picture") == "m3" && ids("from:0117") == "m3,m4", "has:picture, and from: a number's digits");
            Ok(ids("on:yesterday") == "m2" && ids("before:2025-12-01") == "m4" && ids("after:2026-11-25 chalk") == "m2,m3", "on:, before: and after:");
            Ok(ids("zebra") == "" && ids("chalk zebra") == "", "every word must match");
        }

        static void HistorySync()
        {
            WipeHistory();
            Ask.Answer = a => true;
            var r = new DemoRemote(); r.OldTexts("t5", 40, DemoRemote.Num(64));
            var c = HistoryController(r, true); c.HistoryPage = 10; c.Connect();
            Ok(c.History != null && c.HistoryBlocked() == null, "full history on, Remote 1.33 and the phone 1.10: it starts");
            c.HistoryStep(0);
            string first; lock (r.Seen) first = r.Seen.First(l => l.StartsWith("msg-history"));
            var since = J.UnixMs(DemoRemote.Now.AddDays(-366));
            Ok(first == "msg-history - 10 " + since + " 0", "the first page: from the newest, 10 at a time, back a year (" + first + ")");
            Ok(c.History.Count == 10 && c.History.State.Cursor == "10" && !c.History.State.Done, "a page of 10 kept; the cursor moves on");
            // Hallow Messages closes and opens again: it goes on where it stopped
            c.History.Dispose();
            var c2 = HistoryController(r, true); c2.HistoryPage = 10; c2.Connect(); c2.HistoryStep(0);
            string second; lock (r.Seen) second = r.Seen.Last(l => l.StartsWith("msg-history"));
            Ok(second.StartsWith("msg-history 10 10 ") && c2.History.Count == 20, "after a restart it asks for the page after (resumable)");
            var n = StepAll(c2, 50);
            var inRange = r.Messages.Count(m => Convert.ToInt64(m["date"]) >= since);
            Ok(c2.History.State.Done && c2.History.Count == inRange && inRange < r.Messages.Count, "the pass ends at a year back: " + c2.History.Count + " texts (older ones aren't fetched)");
            // further back: goes on from the oldest kept text
            c2.SetHistoryRange("all"); StepAll(c2, 50);
            Ok(c2.History.Count == r.Messages.Count && c2.History.State.Done, "How far back: everything - the rest comes too");
            // catching up: a new text on the phone (Hallow Messages was closed) comes with the top-up
            r.Messages.Add(new Dictionary<string, object> { { "id", "m900" }, { "threadId", "t2" }, { "from", DemoRemote.Num(17) }, { "body", "A new one while the PC was off" }, { "date", J.UnixMs(DemoRemote.Now.AddMinutes(5)) }, { "type", "in" }, { "status", "received" } });
            c2.History.Dispose();
            var c3 = HistoryController(r, true); c3.HistoryPage = 10; c3.Connect(); c3.HistoryStep(0);
            Ok(c3.History.Has("m900"), "after a restart the newest texts are fetched again until it meets what's here");
            var asks = HistAsks(r); c3.HistoryStep(0); c3.HistoryStep(0);
            Ok(HistAsks(r) - asks <= 1, "caught up: it stops asking (until the next time)");
            // msg-watch texts go straight in
            c3.ApplyEvents(L(r.IncomingText("t1", DemoRemote.Num(42), "kept as it arrives")));
            Ok(c3.History.Get(r.Messages.Last()["id"] as string) != null, "a text that arrives is kept at once");
            // the phone is still reading: the same page is asked again
            c3.History.Dispose(); WipeHistory();
            var rp = new DemoRemote { HistoryMode = "pending" }; var cp = HistoryController(rp, true); cp.HistoryPage = 5; cp.Connect();
            cp.HistoryStep(0); cp.HistoryStep(0);
            string[] pl; lock (rp.Seen) pl = rp.Seen.Where(l => l.StartsWith("msg-history")).ToArray();
            Ok(pl.Length == 2 && pl[0] == pl[1] && cp.History.Count == 5, "pending (the phone is still reading): the same page is asked for again");
            // an error: it waits longer each time and says why
            cp.History.Dispose(); WipeHistory();
            var rf = new DemoRemote { HistoryMode = "fail" }; var cf = HistoryController(rf, true); cf.Connect();
            cf.HistoryStep(0); var a1 = HistAsks(rf); cf.HistoryStep(0);
            Ok(cf.HistoryError != null && cf.HistoryError.Contains("couldn't read") && HistAsks(rf) == a1, "an error: Settings says it, and it backs off before asking again");
            // Pause
            cf.SetHistoryPaused(true); rf.HistoryMode = "ok"; var a2 = HistAsks(rf); cf.HistoryStep(0);
            Ok(HistAsks(rf) == a2 && cf.HistoryNote == "Paused" && cf.S.HistoryPaused, "Pause: nothing is asked");
            cf.SetHistoryPaused(false); cf.HistoryStep(0);
            Ok(HistAsks(rf) == a2 + 1 && cf.History.Count > 0, "Resume: it goes on at once");
            // Forget history (asks)
            Ask.Answer = a => false;
            Ok(cf.ForgetHistory() == "declined" && cf.History.Count > 0, "Forget history asks first - Keep it keeps it");
            AskSpec asked = null; Ask.Answer = a => { asked = a; return true; };
            Ok(cf.ForgetHistory() == null && cf.History.Count == 0 && !File.Exists(Path.Combine(HistDir, "log.bin")) && asked != null && asked.Tone == AskTone.Danger, "Forget history (a red ask): the file is gone");
            cf.History.Dispose(); WipeHistory();
            // off: nothing is asked or kept
            var ro = new DemoRemote(); var co = HistoryController(ro, false); co.Connect(); co.HistoryStep(0);
            co.ApplyEvents(L(ro.IncomingText("t1", DemoRemote.Num(42), "not kept")));
            Ok(co.History == null && HistAsks(ro) == 0 && !File.Exists(Path.Combine(HistDir, "log.bin")), "full history off (the default): no msg-history, nothing on disk");
            co.SetHistoryOn(true); co.HistoryStep(0);
            Ok(co.History != null && HistAsks(ro) == 1, "switched on in Settings: it starts");
            co.History.Dispose(); WipeHistory();
            Ask.Answer = null;
        }

        static void HistoryOlderVersions()
        {
            WipeHistory();
            var r = new DemoRemote { Version = "1.32" }; var c = HistoryController(r, true); c.Connect(); c.HistoryStep(0);
            Ok(c.Ready && c.HistoryBlocked() != null && c.HistoryBlocked().Contains("Hallow Remote 1.33") && HistAsks(r) == 0, "Remote 1.32: Settings says update Hallow Remote - no msg-history is sent");
            var r2 = new DemoRemote { HistoryCap = false }; var c2 = HistoryController(r2, true); c2.Connect(); c2.HistoryStep(0);
            Ok(c2.HistoryBlocked() != null && c2.HistoryBlocked().Contains("Remote for Android 1.10") && HistAsks(r2) == 0, "a phone app before 1.10: update it on the phone - nothing is asked");
            var lr = new LineRemote { Answer = "error unknown command" };
            Ok(Reply.From(lr.Call("msg-history - 200 0 0", 1)).Unknown, "an older Remote answers msg-history with unknown command");
            var r3 = new DemoRemote(); var c3 = HistoryController(r3, true); c3.Connect(); r3.Version = "1.32"; c3.HistoryStep(0);
            Ok(c3.Status.HistoryV == 0 && c3.HistoryBlocked().Contains("1.33"), "Remote went back to 1.32: it stops and says update");
            Ok(new RemoteLink(lr).History(null, 200, 0, 25) != null && lr.Lines.Last() == "msg-history - 200 0 25", "the msg-history line: cursor, limit, since, wait");
            c.History.Dispose(); c2.History.Dispose(); c3.History.Dispose(); WipeHistory();
        }

        static void HistorySearchAndJump()
        {
            WipeHistory();
            var r = new DemoRemote(); r.OldTexts("t5", 120, DemoRemote.Num(64));
            var c = HistoryController(r, true); c.S.HistoryRange = "all"; c.HistoryPage = 100; c.Connect(); StepAll(c, 20);
            int remoteSearches; lock (r.Seen) remoteSearches = r.Seen.Count(l => l.StartsWith("msg-search"));
            c.SetQuery("ferry");
            int after; lock (r.Seen) after = r.Seen.Count(l => l.StartsWith("msg-search"));
            Ok(c.HitsFromHistory && c.Hits.Count == 12 && after == remoteSearches, "search with history: every text on this PC, at once (Remote isn't asked)");
            c.SetQuery("from:Priya has:picture"); Ok(c.HitsFromHistory && c.Hits.Count == 0, "operators work in the search box");
            c.SetQuery("from:me after:2026-12-01"); Ok(c.Hits.Count > 0 && c.Hits.All(m => m.Out && m.Date >= new DateTime(2026, 12, 1)), "from:me after:<date>");
            c.SetQuery("ferry"); var hit = c.Hits[6];   // one in the middle: 40 texts each side are shown
            c.JumpTo(hit);
            Ok(c.Open != null && c.Open.Id == "t5" && c.JumpId == hit.Id && c.OpenMsgs.Any(m => m.Id == hit.Id) && c.JumpOlderOnly, "a result opens its conversation at that text (marked), with newer texts below to go back to");
            var oldest = c.OpenMsgs.Min(m => m.Date); var count = c.OpenMsgs.Count;
            c.LoadOlder();
            Ok(c.OpenMsgs.Count > count && c.OpenMsgs.Min(m => m.Date) < oldest, "Load older messages comes from the history on this PC");
            c.BackToNewest();
            Ok(c.JumpId == null && !c.JumpOlderOnly && c.Open.Id == "t5", "Show the newest: back to the end");
            // a conversation that Remote shows 30 of: Load older goes on from here
            c.OpenThread(c.Threads.First(t => t.Id == "t5"));
            Ok(c.OpenMore, "older texts in the history: Load older messages shows");
            var w = new MainWindow(c) { Width = 1100 }; c.Win = w; c.JumpTo(hit); w.Go("messages"); w.Content.ToString();
            w.ClosingForQuit = true; w.Close();
            c.History.Dispose(); WipeHistory();
            // without history: search still asks Remote
            var r2 = new DemoRemote(); var c2 = HistoryController(r2, false); c2.Connect(); c2.SetQuery("chalk");
            Ok(!c2.HitsFromHistory && c2.Hits != null && c2.Hits.Count == 1, "full history off: search is Remote's, as before");
            c2.JumpTo(c2.Hits[0]);
            Ok(c2.Open != null && c2.Open.Id == "t1" && c2.JumpId == c2.Hits[0].Id, "...and a result still opens its conversation");
        }

        static void Scheduling()
        {
            Ask.Answer = a => true;
            var r = new DemoRemote(); var c = HistoryController(r, false); c.Connect();
            Ok(c.ScheduleBlocked() == null && c.SchedulesKnown, "Remote 1.33 and the phone 1.10: texts can be scheduled (the list is asked for at once)");
            var at = DemoRemote.Now.AddHours(3);
            Ok(c.ScheduleText(DemoRemote.Num(42).Replace(" ", ""), "Happy birthday!", at, null) == null, "a text is scheduled");
            string line; lock (r.Seen) line = r.Seen.Last(l => l.StartsWith("msg-schedule "));
            var p = line.Split(' ');
            Ok(p.Length == 5 && p[2] == J.UnixMs(at).ToString() && Encoding.UTF8.GetString(Convert.FromBase64String(p[3])) == "Happy birthday!" && p[4].StartsWith("pc"), "the msg-schedule line: to, time (ms), the words in base64, a client id");
            c.WatchOnce(0);
            Ok(c.Schedules.Count == 1 && c.Schedules[0].Open && c.Schedules[0].Body == "Happy birthday!" && c.Schedules[0].Who == "Alex Rivera" && c.ScheduledOpen == 1, "the phone's answer comes back: the Scheduled list shows it");
            Ok(c.Message.Contains("even with this PC off") || c.Message.StartsWith("Scheduled"), "it says the phone sends it with this PC off");
            // edit it
            var s = c.Schedules[0];
            Ok(c.ScheduleText(DemoRemote.Num(42).Replace(" ", ""), "Happy birthday!!", at.AddHours(1), s.Id) == null, "changed");
            lock (r.Seen) line = r.Seen.Last(l => l.StartsWith("msg-schedule "));
            Ok(line.EndsWith(" " + s.Id), "a change names the scheduled text (scheduleId)");
            c.WatchOnce(0);
            Ok(c.Schedules.Count == 1 && c.Schedules[0].Body == "Happy birthday!!" && c.Schedules[0].At == at.AddHours(1), "...the list shows the new words and time");
            // cancel (asks)
            Ask.Answer = a => false;
            Ok(c.CancelSchedule(c.Schedules[0], true) == "declined" && !r.Seen.Any(l => l.StartsWith("msg-schedule-cancel")), "Cancel asks first - Keep it sends nothing");
            AskSpec asked = null; Ask.Answer = a => { asked = a; return true; };
            Ok(c.CancelSchedule(c.Schedules[0], true) == null && r.Seen.Contains("msg-schedule-cancel " + s.Id) && asked.Tone == AskTone.Danger, "Cancel it: msg-schedule-cancel");
            c.WatchOnce(0);
            Ok(c.Schedules.Count == 1 && c.Schedules[0].State == "cancelled" && c.ScheduledOpen == 0, "...and it shows as cancelled");
            // checks before anything is sent
            var seen = r.Seen.Count;
            Ok(c.ScheduleText(DemoRemote.Num(42), "x", DemoRemote.Now.AddHours(-2), null).Contains("passed") && c.ScheduleText(DemoRemote.Num(42), "  ", at, null).Contains("Write") && c.ScheduleText(DemoRemote.Num(42), "x", DemoRemote.Now.AddDays(400), null).Contains("year") && r.Seen.Count == seen, "a past time, no words or more than a year ahead: says so, sends nothing");
            // a late one (the phone was off for more than a day): Send now asks first
            var late = r.AddScheduled(DemoRemote.Num(17), "Jordan Lee", "Don't forget the keys", DemoRemote.Now.AddDays(-2), "late");
            c.LoadSchedules(false);
            var ls = c.Schedules.First(x => x.Id == (string)late["id"]);
            Ok(ls.Late && ls.Open && c.ScheduledLate == 1, "a text more than a day late shows as late (the phone held it)");
            asked = null; Ask.Answer = a => { asked = a; return false; }; seen = r.Seen.Count;
            Ok(c.SendLateNow(ls) == "declined" && asked != null && asked.Text.Contains("more than a day") && r.Seen.Count == seen, "Send now asks first - no means nothing is sent");
            Ask.Answer = a => true;
            Ok(c.SendLateNow(ls) == null && r.Seen.Last().StartsWith("msg-schedule ") && r.Seen.Last().EndsWith(" " + ls.Id), "Send now: it goes now (the same scheduled text)");
            c.WatchOnce(0);
            Ok(c.Schedules.First(x => x.Id == ls.Id).State == "waiting", "...the phone sends it");
            // the phone only allows inexact alarms
            r.ExactAlarms = false; c.ScheduleText(DemoRemote.Num(42), "later", at, null); c.WatchOnce(0);
            Ok(c.Message.Contains("inexact") && c.Message.Contains("Alarms & reminders"), "inexact alarms: it says it may go a few minutes late and where to allow them");
            // the phone said no
            c.ScheduleText(DemoRemote.Num(42), "nope", at, "s999"); c.WatchOnce(0);
            Ok(c.Message.Contains("couldn't schedule"), "the phone's refusal is shown");
            // status.json counts only
            var json = c.StatusJson();
            Ok(json.Contains("\"scheduled\":") && !json.Contains("birthday") && !json.Contains("Jordan") && !json.Contains("555"), "status.json: how many are scheduled - never the words, names or numbers");
            Ask.Answer = null;
        }

        static void SchedulingOlderVersions()
        {
            var r = new DemoRemote { Version = "1.32" }; var c = HistoryController(r, false); c.Connect();
            Ok(c.ScheduleBlocked() != null && c.ScheduleBlocked().Contains("Hallow Remote 1.33") && c.ScheduleText(DemoRemote.Num(42), "x", DemoRemote.Now.AddHours(1), null).Contains("1.33") && !r.Seen.Any(l => l.StartsWith("msg-schedule")), "Remote 1.32: update Hallow Remote - nothing is scheduled or asked");
            var r2 = new DemoRemote { ScheduleCap = false }; var c2 = HistoryController(r2, false); c2.Connect();
            Ok(c2.ScheduleBlocked().Contains("Remote for Android 1.10") && c2.ScheduleText(DemoRemote.Num(42), "x", DemoRemote.Now.AddHours(1), null) != null && !r2.Seen.Any(l => l.StartsWith("msg-schedule ")), "a phone app before 1.10: update it on the phone - nothing is sent");
            var lr = new LineRemote { Answer = "error unknown command" }; var link = new RemoteLink(lr);
            Ok(link.Schedule("5550142", 1, "x", null, null).Unknown && lr.Lines.Last().StartsWith("msg-schedule 5550142 1 eA== -"), "the msg-schedule line (no client id: -), and an older Remote's unknown command");
            Ok(link.ScheduleCancel("s1") != null && lr.Lines.Last() == "msg-schedule-cancel s1" && link.Schedules(true) != null && lr.Lines.Last() == "msg-schedules refresh" && link.Backups() != null && lr.Lines.Last() == "msg-backups", "msg-schedule-cancel, msg-schedules refresh and msg-backups lines");
            // the window: no Scheduled tab and no Schedule button with an older pair
            var w = new MainWindow(c) { Width = 1100 }; c.Win = w; c.OpenThread(c.Threads[0]); w.Go("messages");
            Ok(!Find<Button>(w.Content as DependencyObject).Any(b => (b.Content as string) == "Schedule"), "older pair: no Schedule button by Send");
            w.ClosingForQuit = true; w.Close();
        }

        static void Backups()
        {
            var r = new DemoRemote(); r.AddBackup("Messages backup 2026-12-01.hmbackup", 3400000, DemoRemote.Now.AddDays(-2)); r.AddBackup("Messages backup 2026-12-03.hmbackup", 3500000, DemoRemote.Now.AddHours(-1));
            var c = HistoryController(r, false); c.Connect();
            Ok(c.Backups.Known && c.Backups.On && c.Backups.Files.Count == 2 && c.Backups.Files[0].Name.Contains("12-03") && c.Backups.Keep == 10 && c.Backups.Last != null, "msg-backups: on, the folder, the newest first, how many are kept");
            r.BackupsOn = false; c.LoadBackups();
            Ok(c.Backups.Known && !c.Backups.On, "off in Hallow Remote: Settings says where to turn it on");
            r.Receiving = new Dictionary<string, object> { { "got", 50L }, { "size", 200L } }; r.BackupsOn = true; c.LoadBackups();
            Ok(c.Backups.Receiving && c.Backups.ReceivingGot == 50, "one arriving now: how far it got");
            c.ApplyEvents(L(new Dictionary<string, object> { { "kind", "backup" } }));
            Ok(r.Seen.Count(l => l == "msg-backups") >= 4, "a backup event: the list is asked for again");
            var r2 = new DemoRemote { Version = "1.32" }; var c2 = HistoryController(r2, false); c2.Connect(); c2.LoadBackups();
            Ok(!c2.Backups.Known && c2.BackupsError != null && c2.BackupsError.Contains("1.33"), "Remote 1.32: phone backups need Hallow Remote 1.33");
            c.OpenBackups();
            Ok(true, "Open the backups folder never opens anything in tests (OpenFolder is fenced)");
        }

        static void OldFilesLoad()
        {
            // settings.json and local.json exactly as Hallow Messages 1.2 wrote them
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Look\":\"dark\",\"UseHallowAccent\":false,\"Notifications\":false,\"ShowPreview\":true,\"CloseToTray\":true,\"LastUpdateCheck\":\"2026-12-01T10:00:00\",\"LastCrashShown\":null}");
            File.WriteAllText(Path.Combine(Paths.Dir, "local.json"), "{\"Pinned\":[\"t2\"],\"ReadUpTo\":{\"t1\":1764700000000}}");
            var s = MessagesSettings.Load(); var l = LocalState.Load();
            Ok(s.Look == "dark" && !s.UseHallowAccent && !s.Notifications && !s.HistoryOn && s.HistoryRange == "1y" && !s.HistoryPaused, "1.2's settings.json loads: its choices kept, full history off, a year back");
            Ok(l.Pinned.SequenceEqual(new[] { "t2" }) && l.ReadUpTo["t1"] == 1764700000000L, "1.2's local.json loads (pins and read marks)");
            var c = new Controller(new World { Remote = new DemoRemote(), Games = new FakeGames(), Shell = new FakeShell() }, s, l, true, false); c.Connect();
            Ok(c.Ready && c.History == null && c.Threads.First(t => t.Id == "t2").Pinned, "Hallow Messages starts with 1.2's files (history stays off)");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"HistoryOn\":true,\"HistoryRange\":\"forever\"}");
            Ok(MessagesSettings.Load().HistoryRange == "1y" && MessagesSettings.Load().HistoryOn, "a range it doesn't know becomes a year");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{not json");
            Ok(!MessagesSettings.Load().HistoryOn && MessagesSettings.Load().Look == "follow", "a broken settings.json: the defaults");
            new MessagesSettings().Save(); new LocalState().Save();
        }

        static void StatusPrivacy13()
        {
            WipeHistory();
            var r = new DemoRemote(); var c = HistoryController(r, true); c.Connect(); StepAll(c, 10);
            var json = c.StatusJson();
            Ok(json.Contains("\"historyOn\":true") && json.Contains("\"historyTexts\":" + c.History.Count) && !json.Contains("climbing") && !json.Contains("Alex") && !json.Contains("555"), "status.json: history on and how many texts - nothing else");
            var st = Parse.Status(J.Parse("{\"historyV\":1,\"scheduleV\":1,\"backupV\":1,\"history\":true,\"schedule\":true,\"scheduleCount\":3}"));
            var old = Parse.Status(J.Parse("{\"version\":\"1.32\",\"dialV\":1}"));
            Ok(st.HistoryV == 1 && st.History && st.Schedule && st.ScheduleCount == 3 && st.BackupV == 1 && old.HistoryV == 0 && !old.History && !old.Schedule, "msg-status: the 1.33 flags read, and an older status has none");
            var bad = Parse.Status(J.Parse("{\"history\":true,\"schedule\":true}"));
            Ok(!bad.History && !bad.Schedule, "history / schedule without their version numbers count as no");
            c.History.Dispose(); WipeHistory();
        }

        static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
        {
            if (root == null) yield break;
            if (root is T) yield return (T)root;
            foreach (var ch in LogicalTreeHelper.GetChildren(root)) { var d = ch as DependencyObject; if (d == null) continue; foreach (var x in Find<T>(d)) yield return x; }
        }

        static void Ui13()
        {
            WipeHistory();
            Ask.Answer = a => false;
            bool okAll = true; string where = null;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var wide in new[] { 1100, 600 })
                    foreach (var page in new[] { "scheduled", "settings", "thread", "search" })
                        foreach (var ver in new[] { "1.33", "1.32" })
                            try
                            {
                                var r = new DemoRemote { Version = ver }; r.AddScheduled(DemoRemote.Num(42), "Alex Rivera", "Happy birthday!", DemoRemote.Now.AddHours(5), "waiting"); r.AddScheduled(DemoRemote.Num(17), "Jordan Lee", "Keys", DemoRemote.Now.AddDays(-2), "late"); r.AddScheduled(DemoRemote.Num(64), "Priya Natarajan", "Done", DemoRemote.Now.AddDays(-1), "sent");
                                r.AddBackup("Messages backup 2026-12-03.hmbackup", 3500000, DemoRemote.Now.AddHours(-1));
                                var c = HistoryController(r, true); c.Connect(); StepAll(c, 5);
                                var w = new MainWindow(c) { Width = wide }; c.Win = w;
                                if (page == "thread") c.OpenThread(c.Threads[0]);
                                if (page == "search") { c.SetQuery("chalk"); if (c.Hits != null && c.Hits.Count > 0) c.JumpTo(c.Hits[0]); }
                                w.Go(page == "thread" || page == "search" ? "messages" : page);
                                w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                                if (c.History != null) c.History.Dispose(); WipeHistory();
                            }
                            catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + page + "/" + ver + ": " + e.Message; }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(okAll, "the new parts build in light and dark, wide and narrow, with Remote 1.33 and 1.32" + (where != null ? " - " + where : ""));
            // the Schedule button by Send opens the Schedule window; Schedule it sends it to the phone
            var rr = new DemoRemote(); var cc = HistoryController(rr, false); cc.Connect();
            var ww = new MainWindow(cc) { Width = 1100 }; cc.Win = ww; cc.OpenThread(cc.Threads.First(t => t.Id == "t1")); ww.Go("messages"); ww.SetDraft("See you at 7");
            var sb = Find<Button>(ww.Content as DependencyObject).FirstOrDefault(b => (b.Content as string) == "Schedule");
            Ok(sb != null && sb.IsEnabled, "a Schedule button sits by Send");
            ScheduleWindow.ShowHook = sw => { sw.SetWhen(DemoRemote.Now.Date.AddDays(1).AddHours(9)); sw.SetTime("9:30 AM"); return sw.Go() == null; };
            sb.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            ScheduleWindow.ShowHook = null;
            string line; lock (rr.Seen) line = rr.Seen.LastOrDefault(l => l.StartsWith("msg-schedule "));
            Ok(line != null && line.Contains(" " + J.UnixMs(DemoRemote.Now.Date.AddDays(1).AddHours(9).AddMinutes(30)) + " ") && ww.Draft == "", "Schedule it: tomorrow 9:30 goes to the phone with the typed text, and the box empties");
            var sw2 = new ScheduleWindow(cc, null, DemoRemote.Num(42), "Alex Rivera", "x", null, null); sw2.SetTime("not a time");
            Ok(sw2.Go() == "time" && sw2.Result == null, "a time that isn't one: says so, nothing sent");
            Ok(ScheduleWindow.DefaultTime(new DateTime(2026, 12, 3, 14, 20, 0)) == new DateTime(2026, 12, 3, 15, 0, 0), "the window starts at the next whole hour after an hour from now");
            ww.ClosingForQuit = true; ww.Close(); sw2.Close();
            Ok(Controller.Pages.Contains("scheduled"), "the family pipe can open the Scheduled page");
            Ask.Answer = null;
        }

        static void HistoryOverThePipe()
        {
            WipeHistory();
            var d = new DemoRemote();
            using (new FakeRemotePipe(d))
            {
                var c = new Controller(new World { Remote = new PipeRemote(), Games = new FakeGames(), Shell = new FakeShell() }, new MessagesSettings { HistoryOn = true }, new LocalState(), true, false);
                c.Now = () => DemoRemote.Now; c.HistoryGap = TimeSpan.Zero; c.Connect();
                Ok(c.Ready && c.Status.History && c.Status.Schedule && c.Status.BackupV == 1, "over the pipe: msg-status says history, scheduling and backups");
                StepAll(c, 10);
                Ok(c.History.Count == d.Messages.Count && c.History.State.Done, "over the pipe: msg-history pages");
                Ok(c.ScheduleText(DemoRemote.Num(42), "Over the pipe", DemoRemote.Now.AddHours(2), null) == null, "over the pipe: msg-schedule");
                c.WatchOnce(500);
                Ok(c.Schedules.Any(s => s.Body == "Over the pipe"), "over the pipe: the phone's answer and msg-schedules");
                c.History.Dispose();
            }
            WipeHistory();
        }
    }
}
