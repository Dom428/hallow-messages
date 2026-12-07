// Hallow Messages tests, 1.2: Call from PC - the number rules (the same table as Hallow Remote 1.32 and Remote for Android 1.9), emergency
// numbers and service codes never sent, the msg-dial / msg-end-call lines, msg-status's dial / dialOn / endCall / sims, the phone's answers
// (calling, refused for each reason, never picked up, ended), what older Remotes and phone apps get (a plain "update" - never a dial), the
// dial pad (keys, Delete, Paste - from the fake clipboard only - and the SIM), status.json, and the window's parts in both looks. Made-up
// names and 555-01xx numbers only; the fake Remote only - nothing is ever dialled.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text.RegularExpressions;
    using System.Windows;
    using System.Windows.Controls;

    public static partial class Run
    {
        static string Rule(string raw) { string n, r; DialRules.Check(raw, out n, out r); return r; }
        static string Cleaned(string raw) { string n, r; return DialRules.Check(raw, out n, out r) == null ? n : null; }
        static void DialRuleTable()
        {
            Ok(Cleaned("+1 (555) 0100") == "+15550100" && Cleaned("555-0100 p 1234#") == "5550100,1234#" && Cleaned("5550100w99") == "5550100;99" && Cleaned("*67 555 0100") == "*675550100",
               "dial rules: spaces, dashes and brackets go; p / w become pauses; a caller-id prefix stays");
            Ok(new[] { "", "  ", "call me", "555O100", "+1+5550100", ",5550100", "12", new string('1', 41), "555\n0100" }.All(b => Rule(b) == "invalid") && Rule(new string('1', 40)) == null,
               "dial rules: letters, a second +, a leading pause, too short or longer than 40 = not a number");
            Ok(new[] { "911", "112", "999", "000", "08", "110", "119", "1-1-2", "+112", "911,1234", "*31#911", "*67 911", "#31#112" }.All(e => Rule(e) == "emergency"),
               "dial rules: emergency numbers are found (with a pause after, behind a caller-id prefix, written with dashes)");
            string n, r; Ok(DialRules.Check("911", out n, out r) == "Call emergency numbers from the phone itself", "dial rules: the words for an emergency number");
            Ok(new[] { "+15550911", "5550112", "9110000000", "1120" }.All(o => Rule(o) == null), "dial rules: a number that only contains 911 / 112 is an ordinary number");
            Ok(new[] { "*#06#", "**21*5550100#", "*#*#4636#*#*", "##002#" }.All(c => Rule(c) == "service-code") && Rule("#31#5550100") == null, "dial rules: service codes are refused (hide caller id for one call is a call)");
            Ok(DialRules.FromText("Call me on +1 555-0142 tonight.") == "+1 555-0142" && DialRules.FromText("See you at the gym") == null && DialRules.FromText(null) == null && DialRules.FromText("ext (555) 0199, thanks") == "(555) 0199",
               "Paste: the first number in the text, nothing else");
        }
        // a stand-in Remote that only writes down the lines it gets
        class LineRemote : IRemote
        {
            public readonly List<string> Lines = new List<string>(); public string Answer = "ok {\"jobId\":\"j1\",\"status\":\"queued\"}";
            public string Call(string line, int ms) { Lines.Add(line); return Answer; }
            public bool PipeThere() { return true; } public bool Installed() { return true; } public bool Start() { return false; }
        }
        static void DialProtocol()
        {
            var lr = new LineRemote(); var link = new RemoteLink(lr);
            link.Dial("+15550142", null, "pc1"); link.Dial("5550199,12#", 1, "pc2"); link.Dial("5550100", null, null); link.EndCall();
            Ok(lr.Lines.SequenceEqual(new[] { "msg-dial +15550142 - pc1", "msg-dial 5550199,12# 1 pc2", "msg-dial 5550100 -", "msg-end-call" }), "msg-dial <number> <sim|-> <requestId> and msg-end-call, one line each");
            var s = Parse.Status(J.Parse("{\"version\":\"1.32\",\"dialV\":1,\"dial\":true,\"dialOn\":true,\"endCall\":true,\"sims\":[{\"slot\":0,\"label\":\"SIM 1\"},{\"slot\":1,\"label\":\"Work\\nphone\"},{\"slot\":1,\"label\":\"twice\"},{\"slot\":9}]}"));
            Ok(s.Dial && s.DialOn && s.EndCall && s.DialV == 1 && s.Sims.Count == 2 && s.Sims[1].Label == "Work phone" && s.Sims[1].Slot == 1, "msg-status: dial, dialOn, endCall and the SIMs (one line, no duplicates, slots 0-7)");
            var old = Parse.Status(J.Parse("{\"version\":\"1.31\",\"paired\":true}"));
            Ok(!old.Dial && !old.DialOn && !old.EndCall && old.Sims.Count == 0, "an older Remote's msg-status: no calling, no SIMs");
            Ok(!Parse.Status(J.Parse("{\"dial\":false,\"dialOn\":true}")).DialOn && Parse.Status(J.Parse("{\"dial\":true,\"sims\":[{\"slot\":0}]}")).Sims.Count == 0, "dialOn needs dial; one SIM = no SIM choice");
        }
        static Controller Dialler(DemoRemote r, out FakeShell sh) { var c = Make(r, out sh); c.Now = () => DemoRemote.Now; c.Connect(); return c; }
        static Controller Dialler(DemoRemote r) { FakeShell sh; return Dialler(r, out sh); }
        static int Dials(DemoRemote r) { lock (r.Seen) return r.Seen.Count(l => l.StartsWith("msg-dial")); }
        static void CallingFlows()
        {
            // a call that works: asked, queued, the phone calls, the phone hangs up
            var r = new DemoRemote(); var c = Dialler(r);
            Ok(c.CallBlocked() == null && c.Status.Dial && c.Status.DialOn && c.Status.EndCall, "Remote 1.32 + a phone that allows it: calls can start");
            Ok(c.StartCall("+1 555-0142", null, null) == null && c.Outgoing.Stage == "waiting" && c.Outgoing.Name == "Alex Rivera" && c.Outgoing.Shown == "+1 555-0142", "Call: queued for the phone (the name from the conversations, the number as typed)");
            string line; lock (r.Seen) line = r.Seen.Last(l => l.StartsWith("msg-dial"));
            Ok(Regex.IsMatch(line, @"^msg-dial \+15550142 - pc[0-9a-f]{16}$") && line.EndsWith(c.Outgoing.RequestId), "...with the cleaned number, the default SIM and a request id");
            Ok(c.CallingNow && c.StatusJson().Contains("\"callingFromPc\":true") && !c.StatusJson().Contains("555"), "status.json says a call is going on - never the number");
            c.WatchOnce(0);
            Ok(c.Outgoing.Stage == "calling", "the phone's dial event: calling");
            c.ApplyEvents(L(D("kind", "call", "state", "offhook")));
            Ok(c.Outgoing.Stage == "calling" && c.Outgoing.OffHook && c.Call == null, "the phone off the hook: still calling (no incoming-call bar)");
            c.ApplyEvents(L(D("kind", "call", "state", "idle")));
            Ok(c.Outgoing.Stage == "ended" && !c.CallingNow && c.StatusJson().Contains("\"callingFromPc\":false"), "the phone hung up: Call ended");
            c.CloseDialPad(); Ok(c.Outgoing == null && !c.DialPadOpen, "closing the dial pad forgets an ended call");
            // End call from here
            c.StartCall("555 0117", null, null); c.WatchOnce(0);
            c.EndCall();
            Ok(c.Outgoing.Stage == "ending" && r.Seen.Contains("msg-end-call"), "End call sends msg-end-call");
            c.WatchOnce(0);
            Ok(c.Outgoing.Stage == "ended", "...and the phone's end-call answer ends it");
            // an end-call the phone says there was no call for: ended too
            c.Outgoing = null; c.StartCall("555 0117", null, null); c.WatchOnce(0); c.EndCall();
            c.ApplyEvents(L(D("kind", "end-call", "jobId", "x", "ok", false, "status", "refused", "reason", "no-call")));
            Ok(c.Outgoing.Stage == "ended", "end-call: no call on the phone = it's over");
            // a second call while one goes on
            c.Outgoing = null; c.StartCall("555 0117", null, null);
            var before = Dials(r);
            Ok(c.StartCall("555 0164", null, null) != null && Dials(r) == before, "one call at a time from here");
            // a SIM: only one the phone has
            r = new DemoRemote(); r.Sims = new object[] { D("slot", 0, "label", "Personal"), D("slot", 1, "label", "Work") }; c = Dialler(r);
            c.StartCall("5550142", null, 1);
            Ok(r.Seen.Any(l => l.StartsWith("msg-dial 5550142 1 pc")) && c.Outgoing.SimLabel == "Work", "two SIMs: the one picked goes with the dial");
            c.Outgoing = null; c.StartCall("5550142", null, 5);
            Ok(r.Seen.Last(l => l.StartsWith("msg-dial")).StartsWith("msg-dial 5550142 - ") && c.Outgoing.SimLabel == null, "a SIM the phone doesn't have: its default one");
        }
        static void CallingRefusals()
        {
            // emergency numbers and codes never leave this PC
            var r = new DemoRemote(); var c = Dialler(r);
            foreach (var e in new[] { "911", "112", "*31#112", "999" })
                Ok(c.StartCall(e, null, null) == "Call emergency numbers from the phone itself." && c.DialNoteKind == "emergency" && c.Outgoing == null && Dials(r) == 0, "emergency: " + e + " is refused here - nothing is sent");
            Ok(c.StartCall("*#06#", null, null) != null && c.DialNoteKind == "service-code" && Dials(r) == 0, "a service code is refused here too");
            Ok(c.StartCall("call me", null, null) != null && c.DialNoteKind == "invalid" && Dials(r) == 0, "words aren't a number");
            // the phone refuses (busy, no permission, its own emergency list, ...)
            foreach (var why in new[] { "busy", "no-permission", "emergency", "off", "too-old", "failed", "something-new" })
            {
                r = new DemoRemote { DialMode = "refuse:" + why }; c = Dialler(r);
                c.OpenDialPad(null); c.StartCall("5550142", null, null); c.WatchOnce(0);
                var want = why == "something-new" ? "failed" : why;
                Ok(c.Outgoing.Stage == "failed" && c.Outgoing.Problem == want && !string.IsNullOrEmpty(c.Outgoing.Error) && !c.CallingNow, "the phone refused (" + why + "): " + c.Outgoing.Error);
            }
            Ok(Controller.ProblemWords("busy", null) == "Your phone is already in a call." && Controller.ProblemWords("emergency", null) == "Call emergency numbers from the phone itself." && Controller.ProblemTitle("off") == "Not allowed on your phone",
               "refusals in plain words");
            // never picked up: after 45 s it's "not connected" (Remote ends it at 30 s too)
            r = new DemoRemote { DialMode = "quiet" }; c = Dialler(r); var t = DemoRemote.Now;
            c.StartCall("5550142", null, null); c.WatchOnce(0);
            c.Now = () => t.AddSeconds(30); c.CheckPending(); var still = c.Outgoing.Stage == "waiting";
            c.Now = () => t.AddSeconds(46); c.CheckPending();
            Ok(still && c.Outgoing.Stage == "failed" && c.Outgoing.Problem == "not-connected", "a dial the phone never picks up: Phone not connected after 45 s");
            // Remote's own expiry event
            r = new DemoRemote { DialMode = "quiet" }; c = Dialler(r); c.StartCall("5550142", null, null);
            c.ApplyEvents(L(D("kind", "dial", "jobId", c.Outgoing.JobId, "requestId", c.Outgoing.RequestId, "ok", false, "status", "refused", "reason", "not-connected", "error", "Your phone didn't pick it up - is it connected?")));
            Ok(c.Outgoing.Stage == "failed" && c.Outgoing.Problem == "not-connected", "Remote's 30 s expiry: Phone not connected");
            // another request's answer isn't ours
            r = new DemoRemote { DialMode = "quiet" }; c = Dialler(r); c.StartCall("5550142", null, null);
            c.ApplyEvents(L(D("kind", "dial", "requestId", "someone-else", "ok", true, "status", "calling")));
            Ok(c.Outgoing.Stage == "waiting", "a dial event for another request is ignored");
            // a pop-up / window message when the dial pad is closed
            r = new DemoRemote { DialMode = "refuse:busy" }; c = Dialler(r); c.StartCall("5550142", null, null); c.CloseDialPad(); c.Outgoing = null;
            c.StartCall("5550142", null, null); c.DialPadOpen = false; c.WatchOnce(0);
            Ok(c.Message != null && c.Message.StartsWith("The call didn't start: Your phone is already in a call."), "with the dial pad closed, a refusal shows in the window's message line");
        }
        static void CallingOlderVersions()
        {
            // Hallow Remote 1.31: no msg-dial - Messages says update Remote and sends nothing
            var r = new DemoRemote { Version = "1.31" }; var c = Dialler(r); string kind;
            Ok(c.Ready && c.CallBlocked(out kind) != null && kind == "remote-old" && c.StartCall("5550142", null, null).Contains("Hallow Remote 1.32") && Dials(r) == 0, "Remote 1.31: Update Hallow Remote to 1.32 - no msg-dial is sent");
            // a Remote that claims a newer version but doesn't know msg-dial: "unknown command" -> update Remote
            var lr = new LineRemote { Answer = "error unknown command" };
            Ok(Reply.From(lr.Call("msg-dial 1 -", 1)).Unknown, "an older Remote answers msg-dial with unknown command");
            r = new DemoRemote(); c = Dialler(r); c.StartCall("5550142", null, null);
            r.Version = "1.31";   // Remote went back to 1.31 after the status
            c.Outgoing = null; c.StartCall("5550142", null, null);
            Ok(c.Outgoing.Stage == "failed" && c.Outgoing.Problem == "remote-old" && c.Outgoing.Error.Contains("Hallow Remote 1.32"), "...the call says: update Hallow Remote to 1.32");
            // the phone app is older than 1.9 (Remote 1.32 says dial:false): update the phone app - never a dial job
            r = new DemoRemote { Dial = false }; c = Dialler(r);
            Ok(c.CallBlocked(out kind) != null && kind == "phone-old" && c.StartCall("5550142", null, null).Contains("Remote for Android 1.9") && Dials(r) == 0, "a phone app older than 1.9: update it on the phone - nothing is sent");
            // the status was from before the phone was rolled back: Remote refuses in its words -> the same plain reason
            r = new DemoRemote(); c = Dialler(r); r.Dial = false; c.StartCall("5550142", null, null);
            Ok(c.Outgoing.Stage == "failed" && c.Outgoing.Problem == "phone-old", "Remote's refusal for an old phone app reads as: update the phone app");
            // "Let my PC start calls" is off on the phone
            r = new DemoRemote { DialOn = false }; c = Dialler(r);
            Ok(c.CallBlocked(out kind) != null && kind == "off" && c.StartCall("5550142", null, null).Contains("Let my PC start calls") && Dials(r) == 0, "not allowed on the phone: where to switch it on");
            r = new DemoRemote(); c = Dialler(r); r.DialOn = false; c.StartCall("5550142", null, null);
            Ok(c.Outgoing.Problem == "off", "Remote's refusal for a switched-off phone reads as: not allowed on your phone");
            // the phone isn't connected / Remote isn't running
            r = new DemoRemote { PhoneOnline = false }; c = Dialler(r);
            Ok(c.CallBlocked(out kind) != null && kind == "not-connected" && c.StartCall("5550142", null, null) != null && Dials(r) == 0, "the phone not connected: no call is queued (it would ring minutes later)");
            r = new DemoRemote { Running = false }; c = Dialler(r);
            Ok(c.CallBlocked(out kind) != null && kind == "not-connected" && c.StartCall("5550142", null, null) != null, "Hallow Remote not running: not connected");
            r = new DemoRemote(); c = Dialler(r); c.StartCall("5550142", null, null); r.Running = false; c.Outgoing = null;
            c.Status.PhoneOnline = true; c.State = LinkState.Ready; c.StartCall("5550142", null, null);
            Ok(c.Outgoing.Stage == "failed" && c.Outgoing.Problem == "not-connected" && c.Outgoing.Error.Contains("Remote didn't answer"), "Remote stopped after the status: Hallow Remote didn't answer");
            // End call with a phone that can't: says so, sends nothing
            r = new DemoRemote { EndCallCap = false }; c = Dialler(r); c.StartCall("5550142", null, null); c.WatchOnce(0); c.EndCall();
            Ok(c.Outgoing.Stage == "calling" && c.Outgoing.EndError != null && !r.Seen.Contains("msg-end-call"), "End call needs Remote for Android 1.9 - end it on the phone");
        }
        static void DialPadRules()
        {
            FakeShell sh; var r = new DemoRemote(); var c = Dialler(r, out sh);
            c.OpenDialPad(null); foreach (var k in "5550142") c.DialKey(k.ToString()); c.DialBack(); c.DialKey("2");
            Ok(c.DialPadOpen && c.DialNumber == "5550142", "the keys and Delete");
            sh.Clip = "Call Jordan on +1 555-0117 after six"; Ok(c.DialPaste() == null && c.DialNumber == "+1 555-0117" && c.ContactFor(DialRules.Clean(c.DialNumber)).Name == "Jordan Lee", "Paste takes the number out of the text (and the pad shows who it is)");
            sh.Clip = "no number here"; Ok(c.DialPaste() != null && c.DialNumber == "+1 555-0117" && c.DialNoteKind == "invalid", "Paste without a number says so and keeps the box");
            sh.Clip = null; Ok(c.DialPaste() != null, "an empty clipboard: nothing pasted");
            Ok(new RealShell().Paste() == null, "test mode: the real clipboard is never read");
            c.SetDialNumber(new string('5', 80)); Ok(c.DialNumber.Length == 60, "the box keeps 60 characters at most");
            c.CloseDialPad(); Ok(!c.DialPadOpen, "Close / Esc");
            var j = c.StatusJson(); Ok(!j.Contains("5555") && !j.Contains("0117"), "the dial pad's number is never in status.json");
        }
        static void CallingUi()
        {
            bool okAll = true; string where = null;
            var two = new object[] { D("slot", 0, "label", "SIM 1"), D("slot", 1, "label", "SIM 2") };
            var setups = new Action<DemoRemote, Controller>[] {
                (d, c) => { }, (d, c) => { c.SetDialNumber("911"); c.StartCall("911", null, null); }, (d, c) => { d.Sims = two; c.Connect(); c.SetDialNumber("5550142"); },
                (d, c) => { d.Version = "1.31"; c.Connect(); }, (d, c) => { d.Dial = false; c.Connect(); }, (d, c) => { d.DialOn = false; c.Connect(); }, (d, c) => { d.PhoneOnline = false; c.Connect(); },
                (d, c) => { c.StartCall("5550142", null, null); }, (d, c) => { c.StartCall("5550142", null, null); c.WatchOnce(0); },
                (d, c) => { d.DialMode = "refuse:busy"; c.StartCall("5550142", null, null); c.WatchOnce(0); }, (d, c) => { c.StartCall("5550142", null, null); c.WatchOnce(0); c.EndCall(); c.WatchOnce(0); },
            };
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                for (int i = 0; i < setups.Length; i++)
                    foreach (var wide in new[] { 1100, 600 })
                        try
                        {
                            var d = new DemoRemote(); var c = Dialler(d); c.OpenDialPad(null); setups[i](d, c);
                            var card = DialPad.Build(c, new TextBox(), null); card.Measure(new Size(DialPad.Width, double.PositiveInfinity));
                            if (card.DesiredSize.Width > DialPad.Width + 1) throw new Exception("the dial pad is wider than its window");
                            var w = new MainWindow(c) { Width = wide }; c.Win = w;
                            c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Go("messages"); w.Go("settings"); w.Go("messages");
                            w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                        }
                        catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + i + ": " + e.Message; }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(okAll, "the dial pad, the calling bar, Call buttons and Settings draw in every state, dark and light, wide and narrow" + (where != null ? " - " + where : ""));
            Ok(Icons.Has("phone") && Icons.Has("phone-end") && Icons.Has("dialpad") && Icons.Has("paste") && Icons.Has("delete-left") && Icons.Get("phone-end") != null && Icons.ForLabel("Call") == "phone" && Icons.ForLabel("End call") == "phone-end",
               "the call icons (the handset, hang up, the dial pad, paste, delete)");
            // a group has no Call button; a person does
            var cc = Dialler(new DemoRemote()); var mw = new MainWindow(cc) { Width = 1100 }; cc.Win = mw;
            cc.OpenThread(cc.Threads.First(t => t.Id == "t3")); mw.Rebuild(); var groupHas = Named(mw.Content as DependencyObject).Any(n => n.StartsWith("Call "));
            cc.OpenThread(cc.Threads.First(t => t.Id == "t1")); mw.Rebuild(); var personHas = Named(mw.Content as DependencyObject).Contains("Call Alex Rivera");
            mw.ClosingForQuit = true; mw.Close();
            Ok(!groupHas && personHas, "Call on a person's conversation, never on a group's");
        }
        static IEnumerable<string> Named(DependencyObject o)
        {
            if (o == null) yield break;
            var n = System.Windows.Automation.AutomationProperties.GetName(o); if (!string.IsNullOrEmpty(n)) yield return n;
            foreach (var ch in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) foreach (var x in Named(ch)) yield return x;
        }
        static void CallingOverThePipe()
        {
            var d = new DemoRemote();
            using (new FakeRemotePipe(d))
            {
                var c = new Controller(new World { Remote = new PipeRemote(), Games = new FakeGames(), Shell = new FakeShell() }, new MessagesSettings(), new LocalState(), true, false);
                c.Now = () => DemoRemote.Now; c.Connect();
                Ok(c.Ready && c.Status.Dial && c.CallBlocked() == null, "over the pipe: msg-status says calls can start");
                Ok(c.StartCall("+1 555-0142", null, null) == null && c.Outgoing.Stage == "waiting" && c.Outgoing.JobId != null, "over the pipe: msg-dial is queued");
                c.WatchOnce(500);
                Ok(c.Outgoing.Stage == "calling", "over the pipe: the phone's answer comes through msg-watch");
                c.EndCall(); c.WatchOnce(500);
                Ok(c.Outgoing.Stage == "ended", "over the pipe: msg-end-call");
                c.Outgoing = null;
                Ok(c.StartCall("112", null, null) != null && !d.Seen.Any(l => l.StartsWith("msg-dial 112")), "over the pipe: an emergency number is never sent");
            }
        }
    }
}
