// Hallow Messages tests, part 2: end to end over the fake Remote pipe, the window's flows (sending, notices, calls, search, forget), privacy and UI smoke.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Text.RegularExpressions;
    using System.Threading;
    using System.Windows;

    public static partial class Run
    {
        static void PipeEndToEnd()
        {
            var d = new DemoRemote(); d.MakeImage(Path.Combine(Dir, "work"));
            using (new FakeRemotePipe(d))
            {
                var link = new RemoteLink(new PipeRemote());
                RemoteStatus st; string det;
                Ok(link.Check(out st, out det) == LinkState.Ready && st.Paired && st.Notices.Count == 3, "over the pipe: msg-status says ready, with the phone's notifications");
                bool more; var th = link.ParseThreads(link.Threads(0, 50), out more);
                Ok(th != null && th.Count == 6 && th[0].Id == "t1" && th[0].Snippet == "Worth the 6am start 🙂" && !more, "over the pipe: msg-threads (newest first, emoji intact)");
                var page = link.ParseThreads(link.Threads(0, 2), out more);
                Ok(page.Count == 2 && more, "over the pipe: msg-threads pages (more)");
                var ms = link.ParseMessages(link.Thread("t1", null), out more);
                Ok(ms.Count == 6 && ms.Any(m => m.Mms.Count == 1) && ms.Count(m => m.Out) == 2, "over the pipe: msg-thread with the MMS part");
                var older = link.ParseMessages(link.Thread("t1", J.UnixMs(ms[2].Date)), out more);
                Ok(older.Count == 2, "over the pipe: msg-thread before = older messages");
                var hits = link.ParseMessages(link.Search("route"), out more);
                Ok(hits.Count == 1 && hits[0].ThreadId == "t1", "over the pipe: msg-search");
                var body = "Line one\nLine two – ünïcode 🙂";
                var sr = link.Send("+15550117", body);
                Ok(sr.Ok && d.Seen.Any(l => l == "msg-send +15550117 " + B64(body)), "over the pipe: msg-send sends the body as base64 (newlines and emoji intact)");
                var mf = link.MmsFile(link.Mms("m5", "p1"));
                Ok(mf != null && File.Exists(mf), "over the pipe: msg-mms gives a picture file");
                var big = new string('x', 300000); d.Messages.Add(D("id", "big", "threadId", "t6", "from", "me", "body", big, "date", J.UnixMs(DateTime.Now), "type", "out"));
                var bm = link.ParseMessages(link.Thread("t6", null), out more);
                Ok(bm.Any(m => m.Body.Length == 300000), "over the pipe: a long answer arrives whole");
                d.Push(D("kind", "notification-removed", "key", "k"));
                string cur; var ev = link.Events(link.Watch(null, 3000), out cur);
                Ok(ev.Count == 1 && cur == "1", "over the pipe: msg-watch hands out events with a cursor");
                Ok(link.Watch("1", 3000).Ok && d.Seen.Contains("msg-watch 1"), "over the pipe: msg-watch sends the cursor back; 'ok' alone = nothing new");
                Ok(link.Forget().Ok && d.Threads.Count == 0, "over the pipe: msg-forget");
            }
        }
        static void LinkStates()
        {
            var link = new RemoteLink(new PipeRemote()); RemoteStatus st = null; string det = null;
            Ok(link.Check(out st, out det) == LinkState.NotInstalled, "no Remote pipe and no Remote installed = not installed");
            var exe = PipeRemote.Exe; Directory.CreateDirectory(Path.GetDirectoryName(exe)); File.WriteAllText(exe, "test");
            Ok(link.Check(out st, out det) == LinkState.NotRunning, "installed but no pipe = not running");
            Func<Action<DemoRemote>, LinkState> with = set => { var d = new DemoRemote(); set(d); using (new FakeRemotePipe(d)) return link.Check(out st, out det); };
            Ok(with(d => d.Version = "1.30") == LinkState.TooOld && det == "1.30", "Remote 1.30 (msg-* unknown) = update Hallow Remote to 1.31 (its version shown)");
            Ok(with(d => d.Paired = false) == LinkState.NotPaired, "no phone paired");
            Ok(with(d => d.MessagesOn = false) == LinkState.MessagesOff, "Messages off on the phone");
            Ok(with(d => d.CanRead = false) == LinkState.NoSmsPermission, "no SMS permission on the phone");
            Ok(with(d => { d.Contacts = false; d.NoticeAccess = false; }) == LinkState.Ready && st.Missing.Count == 2, "some permissions missing: still ready, the missing ones listed");
            Ok(with(d => { }) == LinkState.Ready, "everything there = ready");
            File.Delete(exe);
        }
        static void ControllerBasics()
        {
            var r = new DemoRemote(); var c = Make(r);
            Ok(c.State == LinkState.Checking, "a new window starts with Connecting");
            c.Connect();
            Ok(c.Ready && c.Threads.Count == 6 && c.UnreadTotal == 3 && c.Notices.Count == 3, "connect: ready, 6 conversations, 3 unread, 3 notifications");
            var t1 = c.Threads.First(t => t.Id == "t1");
            c.OpenThread(t1);
            Ok(c.Open == t1 && c.OpenMsgs.Count == 6 && t1.Unread == 0 && c.UnreadTotal == 1, "opening a conversation loads it and marks it read on this PC");
            var lj = File.ReadAllText(Path.Combine(Dir, "local.json"));
            Ok(lj.Contains("t1") && !lj.Contains("Alex") && !lj.Contains("555"), "read marks are saved as ids and times only");
            c.Connect();
            Ok(c.Threads.First(t => t.Id == "t1").Unread == 0 && c.Threads.First(t => t.Id == "t3").Unread == 1, "read here stays read when the list comes again");
            var pm = c.OpenMsgs.First(m => m.Mms.Count > 0); var pic = pm.Mms[0];
            Ok(pic.File == null && pic.Failed, "no picture at Remote = the picture says it didn't come");
            r.MakeImage(Path.Combine(Dir, "work")); pic.Failed = false; c.LoadMms(pm, pic);
            Ok(pic.File != null, "the picture loads (Try again)");
            var t5 = c.Threads.First(t => t.Id == "t5");
            c.TogglePin(t5);
            Ok(c.Shown()[0] == t5 && LocalState.Load().Pinned.Contains("t5"), "pinned conversations come first and stay pinned");
            c.TogglePin(t5); Ok(c.Shown()[0].Id == "t1" && !LocalState.Load().Pinned.Contains("t5"), "unpin");
            c.MarkAllRead(); Ok(c.UnreadTotal == 0, "mark all read");
            FakeShell sh; var c2 = Make(new DemoRemote(), out sh); c2.Connect(); c2.OpenThread(c2.Threads[0]); c2.Copy(c2.OpenMsgs.Last());
            Ok(sh.Copied == "Worth the 6am start 🙂", "Copy text copies the message (the tests' stand-in, never the real clipboard)");
        }
        static void Sending()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            c.OpenThread(c.Threads.First(t => t.Id == "t2"));
            Ok(c.SendText("   ") != null && c.Pending.Count == 0, "an empty text isn't sent");
            Ok(c.SendText("On my way") == null && c.OpenMsgs.Last().State == "sent" && c.Pending.Count == 0 && c.Threads.First(t => t.Id == "t2").Snippet == "On my way", "a text goes out: sent, and the list shows it");
            r.SendMode = "fail";
            c.SendText("Helmet?");
            var f = c.OpenMsgs.Last();
            Ok(f.State == "failed" && f.Error.Contains("no signal") && c.Failed == 1, "a text the phone couldn't send: failed, with Remote's reason");
            r.SendMode = "ok"; c.Retry(f);
            Ok(f.State == "sent" && c.Failed == 0 && c.OpenMsgs.Last() == f && r.Seen.Count(l => l.StartsWith("msg-send ") && l.EndsWith(B64("Helmet?"))) == 2, "Retry sends the same text again");
            r.SendMode = "later"; c.SendText("Later one");
            var l1 = c.OpenMsgs.Last();
            Ok(l1.State == "sending" && c.Sending == 1 && l1.JobId != null, "a text waiting for the phone: Sending...");
            Ok(c.WatchOnce(500) == 1 && l1.State == "sent" && c.Sending == 0, "the phone's 'sent' event (msg-watch) turns it into Sent");
            c.SendText("Never confirmed"); var l2 = c.OpenMsgs.Last();
            c.WatchOnce(100);   // its own "sent" event is dropped here, like a phone that never answered:
            l2.Status = "sending"; c.Pending.Add(l2);
            var old = c.Now; c.Now = () => DateTime.Now.AddMinutes(3); c.CheckPending(); c.Now = old;
            Ok(l2.State == "failed" && l2.Error.Contains("in time"), "no answer from the phone in 2 minutes = failed - retry");
            var c2 = Make(new DemoRemote { Running = false }); c2.Connect();
            Ok(c2.SendText("x") != null, "not connected: nothing is sent, it says why");
            var c3 = Make(new DemoRemote { CanSend = false }); c3.Connect(); c3.OpenThread(c3.Threads[0]);
            Ok(!c3.CanSend && c3.SendText("x").Contains("allow SMS"), "no send permission: says to allow SMS on the phone");
            var r4 = new DemoRemote(); var c4 = Make(r4); c4.Connect(); c4.OpenThread(c4.Threads[0]); r4.Running = false;
            c4.SendText("lost"); Ok(c4.OpenMsgs.Last().State == "failed" && c4.OpenMsgs.Last().Error.Contains("didn't answer"), "Remote gone while sending: failed, says Remote didn't answer");
            var c5 = Make(new DemoRemote { SendMode = "later" }); c5.Connect(); c5.OpenThread(c5.Threads[0]); c5.SendText("busy");
            Ok(c5.Command("quit") == "error busy", "quit is refused while a text is being sent");
        }
        static void NewMessages()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            c.StartNew();
            Ok(c.NewMode && c.Open == null, "New message starts an empty one");
            c.NewTo = "abc"; Ok(c.SendText("hi") != null && c.Pending.Count == 0, "a recipient that is no number and no contact is refused");
            Ok(c.Suggestions("jor").Count == 1 && c.Suggestions("0117").Count == 1 && c.Suggestions("").Count == 0, "contacts are suggested by name or number");
            c.NewTo = "jordan lee"; Ok(c.SendText("Hi Jordan") == null && c.Open != null && c.Open.Id == "t2" && !c.NewMode, "a contact's name sends to their conversation");
            c.StartNew(); c.NewTo = "+1 555-0177";
            Ok(c.SendText("Hello new") == null && c.Open != null && c.Open.Id == "t7" && r.Seen.Any(l => l.StartsWith("msg-send +15550177 ")), "a new number: sent, and the conversation gets the phone's id");
            c.StartNew(); c.NewTo = "555-0142";
            Ok(c.SendText("same person") == null && c.Open.Id == "t1", "a number written differently finds the existing conversation");
        }
        static void IncomingAndNotices()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "Parking is full, use the street")));
            var t2 = c.Threads.First(t => t.Id == "t2");
            Ok(t2.Unread == 1 && t2.Snippet == "Parking is full, use the street" && c.Shown()[0] == t2, "a new text: the conversation moves up with its unread count");
            Ok(c.ToastLog.Count == 1 && c.ToastLog[0][0] == "text" && c.ToastLog[0][1] == "Jordan Lee" && c.ToastLog[0][2].Contains("Parking") && c.ToastLog[0][3] == "t2", "a notice for the new text (a click opens that conversation)");
            c.S.ShowPreview = false; c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "secret")));
            Ok(!c.ToastLog.Last()[2].Contains("secret") && c.ToastLog.Last()[2] == "2 new messages", "text hidden: the pop-up doesn't show the text (just how many)");
            c.S.Notifications = false; var n = c.ToastLog.Count; c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "quiet")));
            Ok(c.ToastLog.Count == n, "notices off: none");
            c.S.Notifications = true; c.S.ShowPreview = true;
            c.SetGame(true); n = c.ToastLog.Count;
            c.ApplyEvents(L(r.IncomingText("t1", DemoRemote.Num(42), "gg"), r.IncomingText("t2", DemoRemote.Num(17), "gg2")));
            Ok(c.ToastLog.Count == n && c.MissedWhileGame == 2, "during a game: no notice, they're counted");
            c.SetGame(false);
            Ok(c.ToastLog.Count == n + 1 && c.ToastLog.Last()[2] == "2 new texts while you played" && c.MissedWhileGame == 0, "after the game: one quiet line");
            c.OpenThread(c.Threads.First(t => t.Id == "t1")); var before = c.OpenMsgs.Count;
            c.ApplyEvents(L(r.IncomingText("t1", DemoRemote.Num(42), "in the open one")));
            Ok(c.OpenMsgs.Count == before + 1 && c.OpenMsgs.Last().Body == "in the open one", "a new text in the open conversation shows at once");
            var e = r.IncomingText("t9", DemoRemote.Num(77), "from someone new"); e["thread"] = D("id", "t9", "addresses", new[] { DemoRemote.Num(77) });
            c.ApplyEvents(L(e));
            Ok(c.Threads.Any(t => t.Id == "t9" && t.Unread == 1), "a text from a new number starts a new conversation");
            c.OpenThread(c.Threads.First(t => t.Id == "t2")); r.SendMode = "later"; c.SendText("echo");
            c.ApplyEvents(L(D("kind", "sms", "message", D("id", "echo1", "threadId", "t2", "body", "echo", "type", "out", "status", "sent", "date", J.UnixMs(DateTime.Now)))));
            Ok(c.OpenMsgs.Count(m => m.Body == "echo") == 1 && c.OpenMsgs.Last().State == "sent", "our own text coming back from the phone isn't shown twice");
        }
        static void PhoneNotifications()
        {
            var d = new DemoRemote();
            using (new FakeRemotePipe(d))
            {
                var c = new Controller(new World { Remote = new PipeRemote(), Games = new FakeGames(), Shell = new FakeShell() }, new MessagesSettings(), new LocalState(), true, false);
                c.Connect();
                Ok(c.Notices.Count == 3 && c.Notices[0].ReplyAction != null && c.Notices[1].ReplyAction == null, "the phone's notifications, newest first; only some can be replied to");
                var n0 = c.Notices[0];
                c.ReplyNotice(n0, "Sure, by the window");
                Ok(d.Seen.Contains("msg-reply " + n0.Key + " 0 " + B64("Sure, by the window")) && n0.Draft == null && c.Message.StartsWith("Replied in ChatApp"), "Reply sends msg-reply with the action and the text (base64)");
                var n1 = c.Notices[1]; c.ReplyNotice(n1, "no"); Ok(!d.Seen.Any(l => l.StartsWith("msg-reply " + n1.Key)), "a notification without a reply action can't be replied to");
                d.Push(D("kind", "notification", "notification", D("key", "new1", "appName", "Weather", "title", "Rain at 16:00", "text", "Take a coat", "time", J.UnixMs(DateTime.Now))));
                Ok(c.WatchOnce(1000) == 1 && c.Notices.Count == 4 && c.Notices[0].Key == "new1", "a new notification arrives live (msg-watch over the pipe)");
                d.Push(D("kind", "notification-removed", "key", "new1"));
                c.WatchOnce(1000); Ok(c.Notices.Count == 3, "removed on the phone = gone here");
                var last = c.Notices.Last(); c.Dismiss(last);
                Ok(d.Seen.Contains("msg-dismiss " + last.Key) && c.Notices.Count == 2, "Dismiss");
                AskSpec asked = null; Ask.Answer = s => { asked = s; return false; };
                c.ClearAll(); Ok(asked != null && c.Notices.Count == 2, "Clear all asks first (No keeps them)");
                Ask.Answer = s => true; c.ClearAll(); Ask.Answer = null;
                Ok(c.Notices.Count == 0, "Clear all dismisses every one");
            }
        }
        static void Calls()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            c.ApplyEvents(L(D("kind", "call", "state", "ringing", "number", "5550142")));
            Ok(c.Call != null && c.Call.Who == "Alex Rivera" && c.ToastLog.Last()[0] == "call", "an incoming call: the caller's name from the conversations, a call notice");
            c.DeclineCall();
            Ok(c.Call == null && r.Seen.Contains("msg-decline-call"), "Decline sends msg-decline-call");
            c.ApplyEvents(L(D("kind", "call", "call", D("state", "ringing", "number", "+1 555-0900"))));
            Ok(c.Call != null && c.Call.Who == "+1 555-0900", "an unknown caller shows the number");
            c.ApplyEvents(L(D("kind", "call", "state", "ended")));
            Ok(c.Call == null, "the call stops ringing = the notice goes");
            c.SetGame(true); var n = c.ToastLog.Count;
            c.ApplyEvents(L(D("kind", "call", "state", "ringing", "number", "1")));
            Ok(c.Call != null && c.ToastLog.Count == n, "during a game: no call notice (only the bar in the window)");
        }
        static void SearchRules()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            c.SetQuery("jor"); Ok(c.Shown().Count == 1 && c.Shown()[0].Title == "Jordan Lee", "search filters the list by name");
            c.SetQuery("0199"); Ok(c.Shown().Count == 1 && c.Shown()[0].Id == "t4", "...and by number");
            c.SetQuery("chalk"); Ok(c.Hits != null && c.Hits.Count == 1 && c.ThreadOf(c.Hits[0]).Id == "t1" && !c.Searching, "...and every text through msg-search");
            c.SetQuery("x"); Ok(c.Hits == null && !r.Seen.Contains("msg-search x"), "one letter doesn't search every text");
            c.SetQuery(""); Ok(c.Shown().Count == 6, "empty search = everything");
        }
        static void ForgetRules()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect(); c.TogglePin(c.Threads[2]); c.OpenThread(c.Threads[0]);
            AskSpec asked = null; Ask.Answer = s => { asked = s; return false; };
            c.Forget(); Ok(asked != null && asked.Tone == AskTone.Danger && asked.Text.Contains("can't be undone") && !r.Seen.Contains("msg-forget") && c.Threads.Count == 6, "Forget asks first (red, says it can't be undone); No forgets nothing");
            Ask.Answer = s => true; c.Forget(); Ask.Answer = null;
            Ok(r.Seen.Contains("msg-forget") && c.Threads.Count == 0 && c.Open == null && c.L.Pinned.Count == 0 && LocalState.Load().ReadUpTo.Count == 0, "Forget clears Remote's copy (msg-forget) and this PC's pins and read marks");
            var r2 = new DemoRemote(); var c2 = Make(r2); c2.Connect(); r2.Running = false; c2.TogglePin(c2.Threads[0]);
            Ask.Answer = s => true; c2.Forget(); Ask.Answer = null;
            Ok(c2.L.Pinned.Count == 1 && c2.Message.Contains("nothing was forgotten"), "Remote not running: nothing is half-forgotten, it says so");
            c2.L.Clear();
        }
        static void StatusPrivacy()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect(); c.OpenThread(c.Threads[0]);
            c.ApplyEvents(L(D("kind", "call", "state", "ringing", "number", "5550142")));
            var j = c.StatusJson();
            Ok(j.Contains("\"conversations\":6") && j.Contains("\"notifications\":3") && j.Contains("\"link\":\"ready\"") && j.Contains("\"callRinging\":true"), "status.json: counts and states");
            Ok(!Regex.IsMatch(j, "Alex|Jordan|555|chalk|ChatApp|Dentist|example|\"t1\""), "status.json: never a name, a number, a text, an app or an id");
            var p = c.Command("status"); Ok(p.StartsWith("ok {") && !p.Contains("555"), "the family pipe's status is the same counts");
        }
        static void PipeCommands()
        {
            var c = Make(new DemoRemote()); c.Connect();
            var ping = c.Command("ping"); var menu = c.Command("menu");
            Ok(ping.StartsWith("ok ") && ping.Contains("\"app\":\"Messages\"") && menu.Contains("\"notifications\"") && menu.Contains("\"new\"") && menu.Contains("Messages (3)"), "pipe: ping / menu (unread as a count)");
            Ok(c.Command("open nowhere") == "error unknown page" && c.Command("frobnicate") == "error unknown command" && c.Command("") == "error no command" && c.Command("invoke nothing") == "error unknown item" && c.Command("open messages") == "error no window", "pipe: unknown things are refused");
            Family.Serve("Messages", line => line == "ping" ? c.Command("ping") : "error test");
            string reply = null; for (int i = 0; i < 20 && reply == null; i++) { reply = Family.Send("Messages", "ping", 3000); if (reply == null) Thread.Sleep(100); }
            Ok(reply != null && reply.StartsWith("ok ") && Family.PipeName("Messages").Contains(".test"), "Hallow Messages' own family pipe answers (a test-only name, so Hub never sees it)");
        }
        static void SettingsDefaults()
        {
            var s = new MessagesSettings();
            Ok(s.Notifications && s.ShowPreview && s.CloseToTray && s.Look == "follow" && !new FakeShell().StartsWithWindows() && !new RealShell().StartsWithWindows(), "defaults: notices on, start with Windows off");
            var f = Path.Combine(Dir, "settings.json");
            File.WriteAllText(f, "{\"Look\":\"weird\"}");
            var l = MessagesSettings.Load(); Ok(l.Look == "follow" && l.Notifications, "an older or odd settings file loads with safe defaults");
            File.WriteAllText(f, "not json");
            Ok(MessagesSettings.Load().Notifications, "a broken settings file = defaults");
            File.WriteAllText(Path.Combine(Dir, "local.json"), "{\"Pinned\":null}");
            Ok(LocalState.Load().Pinned.Count == 0 && LocalState.Load().ReadUpTo.Count == 0, "a broken local.json = nothing pinned");
            new MessagesSettings { Notifications = false }.Save(); Ok(!MessagesSettings.Load().Notifications, "settings are saved");
            new MessagesSettings().Save();
        }
        static void UpdateCheck()
        {
            string tag = "v1.9";
            using (var gh = new StandIn(q => q.Path == "/repos/" + Updater.Repo + "/releases/latest" ? new Resp { Body = Encoding.UTF8.GetBytes("{\"tag_name\":\"" + tag + "\",\"assets\":[{\"name\":\"HallowMessages-" + tag + ".zip\",\"browser_download_url\":\"https://github.com/x.zip\",\"digest\":\"sha256:00\",\"size\":1}]}"), ContentType = "application/json" } : null))
            {
                Environment.SetEnvironmentVariable("HALLOW_MESSAGES_TEST_GITHUB", gh.Url);
                var r = Updater.Latest(new RealNet());
                Ok(Updater.Repo == "Dom428/hallow-messages" && r != null && !Updater.IsNewer(r), "update check (Dom428/hallow-messages): the same version isn't an update");
                tag = "v1.10"; r = Updater.Latest(new RealNet());
                Ok(r != null && Updater.IsNewer(r) && r.Zip != null, "update check: v1.10 with a zip is");
                Environment.SetEnvironmentVariable("HALLOW_MESSAGES_TEST_GITHUB", null);
            }
        }
        static void UiSmoke()
        {
            Ask.Answer = a => false;
            bool okAll = true; string where = null;
            var states = new Action<DemoRemote>[] { d => { }, d => { d.Running = false; d.IsInstalled = false; }, d => d.Running = false, d => d.Version = "1.30", d => d.Paired = false, d => d.MessagesOn = false, d => d.CanRead = false, d => { d.Contacts = false; d.NoticeAccess = false; }, d => d.PhoneOnline = false, d => d.ClearAll() };
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var wide in new[] { 1100, 600 })
                    for (int si = 0; si < states.Length; si++)
                        foreach (var page in new[] { "messages", "thread", "new", "notifications", "settings" })
                        {
                            try
                            {
                                var d = new DemoRemote(); states[si](d); var c = Make(d); c.Connect();
                                var w = new MainWindow(c) { Width = wide }; c.Win = w;
                                if (page == "thread" && c.Threads.Count > 0) c.OpenThread(c.Threads[0]);
                                if (page == "new") c.StartNew();
                                w.Go(page == "thread" || page == "new" ? "messages" : page);
                                w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                            }
                            catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + si + "/" + page + ": " + e.Message; }
                        }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(okAll, "every page builds in light and dark, wide and narrow, in every state" + (where != null ? " - " + where : ""));
            var r = new DemoRemote(); var cc = Make(r); cc.Connect(); var ww = new MainWindow(cc) { Width = 1100 }; cc.Win = ww;
            cc.OpenThread(cc.Threads.First(t => t.Id == "t2")); ww.Rebuild(); ww.SetDraft("half-typed");
            cc.ApplyEvents(L(r.IncomingText("t1", DemoRemote.Num(42), "interrupt"))); ww.Rebuild();
            Ok(ww.Draft == "half-typed", "a new text arriving doesn't wipe what you're typing");
            cc.OpenThread(cc.Threads.First(t => t.Id == "t3")); ww.Rebuild(); var other = ww.Draft;
            cc.OpenThread(cc.Threads.First(t => t.Id == "t2")); ww.Rebuild();
            Ok(other == "" && ww.Draft == "half-typed", "each conversation keeps its own draft");
            ww.ClosingForQuit = true; ww.Close();
            Ok(new MainWindow(cc) { Width = 600 }.Narrow && !new MainWindow(cc) { Width = 1100 }.Narrow, "under 820 px the window shows the list or the conversation");
            Ok(Toasts.CallCard("Alex Rivera", null, null, null) != null && Toasts.TextCard("A", "B", null, null) != null, "the call and text notices build");
            Ask.Answer = null;
        }
    }
}
