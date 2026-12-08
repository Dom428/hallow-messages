// Hallow Messages tests, 1.4: Answer calls on your PC - the pipe lines (msg-answer-call / msg-call-audio) and msg-status's new fields,
// nothing answered or routed without Answer, the whole call (answer, mute, move the sound, end) against made-up audio devices (FakeAudio:
// the hands-free link found / not found / connect fails / Windows refuses the communications device / everything put back), the phone's
// refusals and older Remotes and phone apps (a plain "update" - nothing sent), the setup checker's states and fixes, 1.3's settings loading,
// status.json without names or numbers, and the new parts of the window in both looks. Windows' real audio devices are never touched.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Windows;

    public static partial class Run
    {
        static Controller Answerer(DemoRemote r, FakeAudio a)
        {
            HandsFreeSession.ConnectWaitMs = 0;
            var c = new Controller(new World { Remote = r, Games = new FakeGames(), Shell = new FakeShell(), Audio = a }, new MessagesSettings(), new LocalState(), true, false);
            c.Now = () => DemoRemote.Now; c.Connect(); return c;
        }
        static void RingAt(Controller c, DemoRemote r) { r.Ringing = true; c.ApplyEvents(new List<Dictionary<string, object>> { new Dictionary<string, object> { { "kind", "call" }, { "call", new Dictionary<string, object> { { "state", "ringing" }, { "number", DemoRemote.Num(42) } } } } }); }
        static int Sent(DemoRemote r, string cmd) { lock (r.Seen) return r.Seen.Count(l => l.StartsWith(cmd)); }
        static string LastSent(DemoRemote r, string cmd) { lock (r.Seen) return r.Seen.LastOrDefault(l => l.StartsWith(cmd)); }

        static void AnswerProtocol()
        {
            var s = Parse.Status(J.Parse("{\"version\":\"1.35\",\"paired\":true,\"messagesOn\":true,\"answerV\":1,\"answer\":true,\"answerSwitch\":true,\"answerOn\":true,\"callAudio\":true,\"pcName\":\"DESK-PC\",\"phone\":{\"name\":\"Pixel 9\"}}"));
            Ok(s.AnswerV == 1 && s.Answer && s.AnswerSwitch && s.AnswerOn && s.CallAudio && s.PcName == "DESK-PC" && s.PhoneName == "Pixel 9", "msg-status 1.35: answer, answerSwitch, answerOn, callAudio, pcName, the phone's name");
            var old = Parse.Status(J.Parse("{\"version\":\"1.34\",\"paired\":true,\"messagesOn\":true,\"dial\":true}"));
            Ok(old.AnswerV == 0 && !old.Answer && !old.AnswerOn && !old.CallAudio && old.PcName == null && old.PhoneName == null, "msg-status from 1.34 and older: no answering");
            var odd = Parse.Status(J.Parse("{\"answer\":false,\"answerOn\":true,\"answerSwitch\":true}"));
            Ok(!odd.AnswerOn && !odd.AnswerSwitch, "answerOn without answer counts as off");
            var call = Parse.Call(new Dictionary<string, object> { { "state", "offhook" }, { "audio", "PC" } });
            Ok(call.State == "offhook" && call.Audio == "pc" && Parse.Call(new Dictionary<string, object> { { "state", "ringing" } }).Audio == "", "the call's audio (pc / phone; missing from older phones)");
            var r = new DemoRemote(); var c = Answerer(r, FakeAudio.Pc("Pixel 9", false)); RingAt(c, r);
            c.AnswerCall();
            var line = LastSent(r, "msg-answer-call");
            Ok(line != null && line == "msg-answer-call " + c.InCall.RequestId + " pc" && c.InCall.RequestId.Length == 12, "Answer sends msg-answer-call <requestId> pc");
            c.WatchOnce(0); c.MoveAudio("phone");
            Ok(LastSent(r, "msg-call-audio") == "msg-call-audio phone " + c.InCall.AudioRequestId, "Move audio sends msg-call-audio phone <requestId>");
            var link = new RemoteLink(r);
            link.AnswerCall(null, "phone"); link.CallAudio("pc", null);
            Ok(LastSent(r, "msg-answer-call") == "msg-answer-call - phone" && LastSent(r, "msg-call-audio") == "msg-call-audio pc -", "no requestId: \"-\"");
        }

        static void AnswerNeverByItself()
        {
            var r = new DemoRemote(); var a = FakeAudio.Pc("Pixel 9", false); var c = Answerer(r, a);
            RingAt(c, r); c.WatchOnce(0); c.CheckPending();
            for (int i = 0; i < 3; i++) { c.Fire(); c.SetupSteps(); }
            Ok(c.Call != null && c.InCall == null && Sent(r, "msg-answer-call") == 0 && Sent(r, "msg-call-audio") == 0, "a ringing call is never answered without Answer");
            Ok(!a.Did.Any(d => d.StartsWith("connect") || d.StartsWith("default") || d.StartsWith("mute")), "...and no audio device is connected or changed (the setup check only looks)");
            Ok(c.CanAnswer && c.Status.Answer, "Answer is offered while it rings");
        }

        static void AnswerFlows()
        {
            var r = new DemoRemote(); var a = FakeAudio.Pc("Pixel 9", false); var c = Answerer(r, a);
            RingAt(c, r);
            Ok(c.AnswerCall() == null && c.InCall != null && c.InCall.Stage == "answering" && c.InCall.Who == "Alex Rivera", "Answer: answering");
            Ok(a.Did.Contains("connect hf-r-pixel9") && a.Did.Contains("default hf-r-pixel9") && a.Did.Contains("default hf-c-pixel9"), "this PC connects the phone's hands-free link and makes it the communications device first");
            Ok(a.Did.IndexOf("connect hf-r-pixel9") < a.Did.IndexOf("default hf-r-pixel9"), "...connect, then the communications device");
            c.WatchOnce(0);
            Ok(c.InCall.Stage == "active" && c.InCall.Audio == "pc" && c.InCall.Route == "pc" && c.Call == null, "the phone answered: on the call, the sound on this PC");
            Ok(c.InCallTimer() == "0:00" && Controller.InCallWords(c.InCall).Contains("Pixel 9 Hands-Free"), "the timer and the device in use");
            c.Now = () => DemoRemote.Now.AddSeconds(75);
            Ok(c.InCallTimer() == "1:15" && Controller.Clock(TimeSpan.FromSeconds(3725)) == "1:02:05", "the timer counts");
            var json = c.StatusJson();
            Ok(json.Contains("\"callOnPc\":true") && json.Contains("\"callSoundOnPc\":true") && !json.Contains("Alex") && !json.Contains("555") && !json.Contains("Pixel"), "status.json: a call on this PC - no name, number or device");
            c.ToggleMute();
            Ok(c.InCall.Muted && a.MutedIds.Contains("mic"), "Mute mutes this PC's microphone");
            c.ToggleMute(); c.ToggleMute();
            c.MoveAudio("phone"); Ok(c.InCall.Moving == "phone", "Move audio to phone: on its way"); c.WatchOnce(0);
            Ok(c.InCall.Audio == "phone" && c.InCall.Moving == null && !c.InCall.Muted && !a.MutedIds.Contains("mic"), "the sound on the phone; this PC's microphone unmuted");
            Ok(a.DefaultId("render", "comms") == "spk" && a.DefaultId("capture", "comms") == "mic", "...and the communications devices back as they were");
            c.MoveAudio("pc"); c.WatchOnce(0);
            Ok(c.InCall.Audio == "pc" && a.DefaultId("render", "comms") == "hf-r-pixel9", "Move audio to PC: back on this PC, the hands-free device again");
            c.ToggleMute();
            c.EndInCall(); Ok(Sent(r, "msg-end-call") == 1, "End call sends msg-end-call");
            c.WatchOnce(0);
            Ok(c.InCall.Stage == "ended" && !c.InCall.Live && c.InCall.Lasted == TimeSpan.FromSeconds(75), "the phone ended it: ended, how long it lasted");
            Ok(a.DefaultId("render", "comms") == "spk" && a.DefaultId("capture", "comms") == "mic" && !a.MutedIds.Contains("mic") && a.Did.Contains("disconnect hf-r-pixel9"), "everything back: communications devices, the mute, the link this PC connected");
            Ok(a.List.First(e => e.Id == "hf-r-pixel9").State != "active", "the link is disconnected again");
            c.CloseInCall(); Ok(c.InCall == null, "Close clears it");
            // the phone hangs up (the other side ended): idle ends it here too
            r = new DemoRemote(); a = FakeAudio.Pc("Pixel 9", true); c = Answerer(r, a); RingAt(c, r); c.AnswerCall(); c.WatchOnce(0);
            Ok(!a.Did.Any(d => d.StartsWith("connect")), "already connected: no connect");
            r.PushCall("idle", null); c.WatchOnce(0);
            Ok(c.InCall.Stage == "ended" && a.DefaultId("render", "comms") == "spk" && !a.Did.Any(d => d.StartsWith("disconnect")), "hung up on the phone: ended, defaults back, a link this PC didn't connect stays");
            // Stop while answering: nothing answered, it keeps ringing on the phone
            r = new DemoRemote { AnswerMode = "quiet" }; a = FakeAudio.Pc("Pixel 9", false); c = Answerer(r, a); RingAt(c, r); c.AnswerCall(); c.EndInCall();
            Ok(c.InCall.Stage == "failed" && Sent(r, "msg-end-call") == 0 && a.DefaultId("render", "comms") == "spk" && a.Did.Contains("disconnect hf-r-pixel9"), "Stop while answering: no End call sent, everything put back");
            // the phone answered on its own screen while answering here: off the hook = on
            r = new DemoRemote { AnswerMode = "quiet" }; c = Answerer(r, FakeAudio.Pc("Pixel 9", true)); RingAt(c, r); c.AnswerCall(); r.PushCall("offhook", "phone"); c.WatchOnce(0);
            Ok(c.InCall.Stage == "active" && c.InCall.Audio == "phone", "off the hook while answering: on the call (the sound where the phone says)");
            // Android 11 and older: the phone decides
            r = new DemoRemote { AnswerRoute = "phone-decides" }; c = Answerer(r, FakeAudio.Pc("Pixel 9", false)); RingAt(c, r); c.AnswerCall(); c.WatchOnce(0);
            Ok(c.InCall.Stage == "active" && c.InCall.Route == "phone-decides" && c.InCall.Note != null && c.InCall.Note.Contains("Android 11"), "an older Android: answered, the phone picks where the sound goes");
            // the phone found no Bluetooth audio route to this PC
            r = new DemoRemote { AnswerRoute = "phone" }; a = FakeAudio.Pc("Pixel 9", false); c = Answerer(r, a); RingAt(c, r); c.AnswerCall(); c.WatchOnce(0);
            Ok(c.InCall.Stage == "active" && c.InCall.Audio == "phone" && c.InCall.Note.Contains("Bluetooth"), "the phone kept the sound: said plainly");
            // Restore (also what Quit does)
            r = new DemoRemote(); a = FakeAudio.Pc("Pixel 9", false); c = Answerer(r, a); RingAt(c, r); c.AnswerCall(); c.WatchOnce(0); c.ToggleMute();
            c.InCall.Session.Restore(a);
            Ok(a.DefaultId("render", "comms") == "spk" && !a.MutedIds.Contains("mic") && a.Did.Count(d => d == "disconnect hf-r-pixel9") == 1, "Restore puts everything back");
            c.InCall.Session.Restore(a); Ok(a.Did.Count(d => d == "disconnect hf-r-pixel9") == 1, "...only once");
        }

        static void AnswerRefusals()
        {
            Func<DemoRemote, FakeAudio, Controller> ringing = (r, a) => { var c = Answerer(r, a); RingAt(c, r); return c; };
            string kind;
            var r1 = new DemoRemote { Version = "1.34" }; var c1 = ringing(r1, FakeAudio.Pc("Pixel 9", false));
            Ok(c1.AnswerBlocked(out kind) != null && kind == "remote-old" && !c1.CanAnswer && c1.AnswerCall() == "remote-old" && Sent(r1, "msg-answer-call") == 0 && c1.Message.Contains("1.35"), "Hallow Remote 1.34: no Answer, \"update Hallow Remote\", nothing sent");
            var r2 = new DemoRemote { AnswerCap = false }; var c2 = ringing(r2, FakeAudio.Pc("Pixel 9", false));
            Ok(c2.AnswerBlocked(out kind) != null && kind == "phone-old" && c2.AnswerCall() == "phone-old" && Sent(r2, "msg-answer-call") == 0 && c2.Message.Contains("1.12"), "a 1.11 phone app: \"update it\", nothing sent");
            var r3 = new DemoRemote { AnswerSwitch = false }; var c3 = ringing(r3, FakeAudio.Pc("Pixel 9", false));
            Ok(c3.AnswerBlocked(out kind) != null && kind == "off" && c3.AnswerCall() == "off" && Sent(r3, "msg-answer-call") == 0, "the phone's switch off: not offered");
            var r4 = new DemoRemote { AnswerPerm = false }; var c4 = ringing(r4, FakeAudio.Pc("Pixel 9", false));
            Ok(c4.AnswerBlocked(out kind) != null && kind == "no-permission", "the switch on, no Answer phone calls permission: says so");
            var r5 = new DemoRemote(); var c5 = Answerer(r5, FakeAudio.Pc("Pixel 9", false));
            Ok(c5.AnswerBlocked(out kind) != null && kind == "no-call" && c5.AnswerCall() == "no-call", "nothing ringing: nothing to answer");
            var r6 = new DemoRemote { PhoneOnline = false }; var c6 = ringing(r6, FakeAudio.Pc("Pixel 9", false));
            Ok(c6.AnswerBlocked(out kind) != null && kind == "not-connected", "the phone away: answer on the phone");
            // the phone says no
            var r7 = new DemoRemote { AnswerMode = "refuse:no-call" }; var a7 = FakeAudio.Pc("Pixel 9", false); var c7 = ringing(r7, a7); c7.AnswerCall(); c7.WatchOnce(0);
            Ok(c7.InCall.Stage == "failed" && c7.InCall.Problem == "no-call" && a7.DefaultId("render", "comms") == "spk" && a7.Did.Contains("disconnect hf-r-pixel9"), "the phone refused (stopped ringing): failed, everything put back");
            // Remote says no call is ringing (it already stopped)
            var r8 = new DemoRemote(); var a8 = FakeAudio.Pc("Pixel 9", false); var c8 = ringing(r8, a8); r8.Ringing = false; c8.AnswerCall();
            Ok(c8.InCall.Stage == "failed" && c8.InCall.Problem == "no-call" && a8.DefaultId("render", "comms") == "spk", "Remote: no call ringing - failed, put back");
            // the phone never picks it up: 30 seconds, then not connected (never answered late)
            var r9 = new DemoRemote { AnswerMode = "quiet" }; var a9 = FakeAudio.Pc("Pixel 9", false); var c9 = ringing(r9, a9); c9.AnswerCall(); c9.CheckPending();
            Ok(c9.InCall.Stage == "answering", "waiting for the phone...");
            c9.Now = () => DemoRemote.Now.AddSeconds(31); c9.CheckPending();
            Ok(c9.InCall.Stage == "failed" && c9.InCall.Problem == "not-connected" && a9.DefaultId("render", "comms") == "spk", "...30 seconds: not connected, put back");
            r9.PushCall("offhook", "pc"); c9.WatchOnce(0); Ok(c9.InCall.Stage == "failed", "a late off-hook doesn't bring it back");
            // the call stops ringing while answering
            var r10 = new DemoRemote { AnswerMode = "quiet" }; var c10 = ringing(r10, FakeAudio.Pc("Pixel 9", false)); c10.AnswerCall(); r10.PushCall("idle", null); c10.WatchOnce(0);
            Ok(c10.InCall.Stage == "failed" && c10.InCall.Error.Contains("stopped ringing"), "it stopped ringing before the phone answered");
            // Move audio without callAudio, and the phone refusing a move
            var r11 = new DemoRemote { CallAudioCap = false }; var c11 = ringing(r11, FakeAudio.Pc("Pixel 9", false)); c11.AnswerCall(); c11.WatchOnce(0); c11.MoveAudio("phone");
            Ok(c11.InCall.Moving == null && c11.InCall.Audio == "pc" && Sent(r11, "msg-call-audio") == 0 && c11.InCall.Note.Contains("1.12"), "no callAudio: Move audio says update, nothing sent");
            var r12 = new DemoRemote { AudioMode = "refuse:no-bluetooth" }; var c12 = ringing(r12, FakeAudio.Pc("Pixel 9", false)); c12.AnswerCall(); c12.WatchOnce(0); c12.MoveAudio("phone"); c12.WatchOnce(0);
            Ok(c12.InCall.Audio == "pc" && c12.InCall.Moving == null && c12.InCall.Note.StartsWith("The sound didn't move"), "the phone refused the move: the sound stays, said plainly");
            // events for someone else's request are ignored
            var r13 = new DemoRemote { AnswerMode = "quiet" }; var c13 = ringing(r13, FakeAudio.Pc("Pixel 9", false)); c13.AnswerCall();
            c13.ApplyEvents(new List<Dictionary<string, object>> { new Dictionary<string, object> { { "kind", "answer-call" }, { "requestId", "other" }, { "ok", true }, { "status", "answered" } } });
            Ok(c13.InCall.Stage == "answering", "an answer for another request changes nothing");
            // an older Remote's "unknown command" (status said 1.35, then it was rolled back)
            var r14 = new DemoRemote(); var c14 = ringing(r14, FakeAudio.Pc("Pixel 9", false)); r14.Version = "1.34"; c14.AnswerCall();
            Ok(c14.InCall.Stage == "failed" && c14.InCall.Problem == "remote-old", "Remote answers unknown command: update Hallow Remote");
        }

        static void HandsFreeRules()
        {
            HandsFreeSession.ConnectWaitMs = 0;
            var a = FakeAudio.Pc("Pixel 9", false);
            var l = HandsFree.Devices(a);
            Ok(l.Count == 1 && l[0].Name == "Pixel 9" && l[0].Render.Id == "hf-r-pixel9" && l[0].Capture.Id == "hf-c-pixel9" && l[0].Present && !l[0].Connected, "found: the phone's hands-free render + capture (not connected)");
            Ok(HandsFree.Short("Pixel 9 Hands-Free AG Audio") == "Pixel 9" && new AudioEndpoint { Name = "Headset (Pixel 9 Hands-Free AG Audio)" }.Device == "Pixel 9 Hands-Free AG Audio", "names: the device's part");
            Ok(new AudioEndpoint { Name = "Speakers", TopoId = "{2}.\\\\?\\BTHHFENUM#x" }.HandsFree && !new AudioEndpoint { Name = "Headphones (Buds Stereo)", TopoId = "{2}.\\\\?\\bthenum#a2dp" }.HandsFree, "hands-free: BTHHFENUM or the name - a stereo (A2DP) headset isn't");
            string why;
            var two = FakeAudio.Pc("Galaxy S23", false); two.AddPhone("Work Phone", false); var tl = HandsFree.Devices(two);
            Ok(HandsFree.Pick(tl, "Galaxy S23", null, out why).Name == "Galaxy S23" && HandsFree.Pick(tl, "galaxy-s23", null, out why).Name == "Galaxy S23", "two paired: the one named like the phone");
            Ok(HandsFree.Pick(tl, null, "Work Phone", out why).Name == "Work Phone", "...or the one picked in Settings");
            Ok(HandsFree.Pick(tl, "Pixel 9", null, out why) == null && why.Contains("Several"), "...neither: asks which");
            Ok(HandsFree.Pick(l, "Some Other Name", null, out why).Name == "Pixel 9", "one paired: that one");
            // not found
            var none = FakeAudio.Pc(null, false); var s = HandsFreeSession.Start(none, "Pixel 9", null);
            Ok(!s.Ok && s.Problem.Contains("Bluetooth settings") && s.Problem.Contains("Pixel 9 Hands-Free") && none.Did.Count == 0, "not found: the plain guide, nothing changed");
            // connect fails (Windows refuses), and connect asked but never connects
            var f1 = FakeAudio.Pc("Pixel 9", false); f1.ConnectWorks = false; s = HandsFreeSession.Start(f1, "Pixel 9", null);
            Ok(!s.Ok && s.Problem.Contains("Couldn't connect") && !s.ConnectedByUs && f1.DefaultId("render", "comms") == "spk" && !f1.Did.Any(d => d.StartsWith("default")), "connect fails: not used, the defaults untouched");
            var f2 = FakeAudio.Pc("Pixel 9", false); f2.ConnectTakes = false; s = HandsFreeSession.Start(f2, "Pixel 9", null);
            Ok(!s.Ok && f2.Did.Contains("disconnect hf-r-pixel9") && !f2.Did.Any(d => d.StartsWith("default")), "connect never happens: undone, the defaults untouched");
            // switched off in Sound settings
            var f3 = FakeAudio.Pc("Pixel 9", false); foreach (var e in f3.List.Where(x => x.Id.StartsWith("hf"))) e.State = "disabled"; s = HandsFreeSession.Start(f3, "Pixel 9", null);
            Ok(!s.Ok && s.Problem.Contains("off") && f3.Did.Count == 0, "the hands-free device turned off in Windows: said, nothing changed");
            // Windows won't take it as the communications device
            var f4 = FakeAudio.Pc("Pixel 9", false); f4.SetDefaultWorks = false; s = HandsFreeSession.Start(f4, "Pixel 9", null);
            Ok(s.Ok && s.Problem != null && s.Problem.Contains("Sound settings") && s.ConnectedByUs, "Windows refuses the communications device: connected, said");
            s.Restore(f4); Ok(f4.Did.Contains("disconnect hf-r-pixel9"), "...and still disconnected afterwards");
            // the restore: earlier communications devices that weren't the console ones
            var f5 = FakeAudio.Pc("Pixel 9", false); f5.Defaults["render:comms"] = "spk2"; f5.List.Add(new AudioEndpoint { Id = "spk2", Name = "Headphones (USB)", Flow = "render", State = "active" });
            s = HandsFreeSession.Start(f5, "Pixel 9", null); Ok(f5.DefaultId("render", "comms") == "hf-r-pixel9", "during the call: hands-free");
            s.Restore(f5); Ok(f5.DefaultId("render", "comms") == "spk2" && f5.DefaultId("capture", "comms") == "mic", "restore: the earlier communications devices exactly");
            // Windows' audio failing
            Ok(HandsFree.Devices(new ThrowingAudio()).Count == 0 && !HandsFreeSession.Start(new ThrowingAudio(), "Pixel 9", null).Ok, "Windows' audio failing: no devices, not used");
        }
        class ThrowingAudio : IAudio
        {
            public List<AudioEndpoint> Endpoints() { throw new InvalidOperationException("no audio"); }
            public string DefaultId(string flow, string role) { throw new InvalidOperationException(); }
            public bool SetDefaultComms(string id) { throw new InvalidOperationException(); }
            public bool Connect(string id) { throw new InvalidOperationException(); }
            public bool Disconnect(string id) { throw new InvalidOperationException(); }
            public bool? Muted(string id) { throw new InvalidOperationException(); }
            public bool SetMute(string id, bool mute) { throw new InvalidOperationException(); }
            public bool OpenSettings(string page) { throw new InvalidOperationException(); }
        }

        static void AnswerWithoutBluetooth()
        {
            var r = new DemoRemote(); var a = FakeAudio.Pc(null, false); var c = Answerer(r, a); RingAt(c, r); c.AnswerCall();
            Ok(LastSent(r, "msg-answer-call").EndsWith(" phone") && c.InCall.Audio == "phone" && c.InCall.Note.Contains("Bluetooth settings"), "no hands-free link on this PC: answered with the sound on the phone, the guide shown");
            c.WatchOnce(0);
            Ok(c.InCall.Stage == "active" && c.InCall.Audio == "phone", "...on the call");
            c.ToggleMute(); Ok(!c.InCall.Muted && c.InCall.Note.Contains("Mute works"), "Mute only while the sound is on this PC");
            c.MoveAudio("pc"); Ok(c.InCall.Moving == null && Sent(r, "msg-call-audio") == 0 && c.InCall.Note.Contains("Bluetooth"), "Move audio to PC without a link: the guide, nothing sent");
        }

        static void AnswerSetup()
        {
            Func<DemoRemote, FakeAudio, List<Controller.SetupStep>> steps = (r, a) => Answerer(r, a).SetupSteps();
            Func<List<Controller.SetupStep>, string, Controller.SetupStep> st = (l, k) => l.First(x => x.Key == k);
            var ok = steps(new DemoRemote(), FakeAudio.Pc("Pixel 9", false));
            Ok(ok.Count == 6 && ok.All(x => x.Ok) && st(ok, "handsfree").Fix == "Connect now" && st(ok, "handsfree").Detail.Contains("connects when you press Answer"), "set up: every step done (the link connects on Answer)");
            var con = steps(new DemoRemote(), FakeAudio.Pc("Pixel 9", true));
            Ok(st(con, "handsfree").Ok && st(con, "handsfree").Fix == null && st(con, "handsfree").Detail.Contains("connected now"), "connected now: nothing to fix");
            var np = steps(new DemoRemote(), FakeAudio.Pc(null, false));
            Ok(!st(np, "paired").Ok && st(np, "paired").Fix == "Open Bluetooth settings" && st(np, "paired").Detail.Contains("Pixel 9") && st(np, "handsfree").Waiting, "not paired: Open Bluetooth settings (and the next step waits)");
            var sw = steps(new DemoRemote { AnswerSwitch = false }, FakeAudio.Pc("Pixel 9", false));
            Ok(!st(sw, "switch").Ok && st(sw, "switch").Detail.Contains("Answer calls on my PC") && st(sw, "permission").Waiting && st(sw, "remote").Ok && st(sw, "phone-app").Ok, "the phone's switch off: says where");
            var pm = steps(new DemoRemote { AnswerPerm = false }, FakeAudio.Pc("Pixel 9", false));
            Ok(st(pm, "switch").Ok && !st(pm, "permission").Ok && !st(pm, "permission").Waiting, "no permission: that step");
            var po = steps(new DemoRemote { AnswerCap = false }, FakeAudio.Pc("Pixel 9", false));
            Ok(!st(po, "phone-app").Ok && st(po, "switch").Waiting, "a 1.11 phone app: update it");
            var ro = steps(new DemoRemote { Version = "1.34" }, FakeAudio.Pc("Pixel 9", false));
            Ok(!st(ro, "remote").Ok && st(ro, "remote").Detail.Contains("Settings > About") && st(ro, "phone-app").Waiting, "Hallow Remote 1.34: update it");
            var off = FakeAudio.Pc("Pixel 9", false); foreach (var e in off.List.Where(x => x.Id.StartsWith("hf"))) e.State = "disabled";
            var ds = steps(new DemoRemote(), off);
            Ok(!st(ds, "handsfree").Ok && st(ds, "handsfree").Fix == "Open Sound settings", "the hands-free device off in Windows: Open Sound settings");
            var two = FakeAudio.Pc("Galaxy S23", false); two.AddPhone("Work Phone", false);
            var c = Answerer(new DemoRemote(), two); var sv = c.SetupSteps();
            Ok(!st(sv, "handsfree").Ok && st(sv, "handsfree").Detail.Contains("Several"), "two hands-free devices, neither named like the phone: asks which");
            c.ChooseHandsFree("Work Phone"); c.CheckHandsFree(); sv = c.SetupSteps();
            Ok(st(sv, "handsfree").Ok && c.S.HandsFreeDevice == "Work Phone", "picked: that one");
            // the fixes
            var a2 = FakeAudio.Pc(null, false); var c2 = Answerer(new DemoRemote(), a2); st(c2.SetupSteps(), "paired").Do();
            Ok(a2.Did.Contains("settings bluetooth"), "Open Bluetooth settings opens it (through IAudio)");
            var a3 = FakeAudio.Pc("Pixel 9", false); var c3 = Answerer(new DemoRemote(), a3); st(c3.SetupSteps(), "handsfree").Do();
            Ok(a3.Did.Contains("connect hf-r-pixel9") && c3.HfNote.Contains("connected") && st(c3.SetupSteps(), "handsfree").Fix == null, "Connect now connects it");
            new MessagesSettings().Save();
        }

        static void Settings14Load()
        {
            // settings.json exactly as Hallow Messages 1.3 wrote it
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"Look\":\"light\",\"UseHallowAccent\":true,\"Notifications\":true,\"ShowPreview\":false,\"CloseToTray\":true,\"LastUpdateCheck\":\"2026-12-05T10:00:00\",\"LastCrashShown\":null,\"HistoryOn\":true,\"HistoryRange\":\"all\",\"HistoryPaused\":false}");
            var s = MessagesSettings.Load();
            Ok(s.Look == "light" && !s.ShowPreview && s.HistoryOn && s.HistoryRange == "all" && s.HandsFreeDevice == null, "1.3's settings.json loads: its choices kept, no hands-free device picked");
            s.HandsFreeDevice = "Pixel 9"; s.Save();
            Ok(MessagesSettings.Load().HandsFreeDevice == "Pixel 9", "the picked device is kept");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"HandsFreeDevice\":\"   \"}");
            Ok(MessagesSettings.Load().HandsFreeDevice == null, "a blank device name: none");
            File.WriteAllText(Path.Combine(Paths.Dir, "settings.json"), "{\"HandsFreeDevice\":{\"x\":1}}");
            Ok(MessagesSettings.Load().Look == "follow", "a wrong type: the defaults");
            new MessagesSettings().Save();
        }

        static void AnswerSafety()
        {
            var all = Code();
            Ok(Code("App.cs").Contains("Paths.TestMode ? (IAudio)new FakeAudio() : new WinAudio()") && System.Text.RegularExpressions.Regex.Matches(all, @"new WinAudio\(\)").Count == 1, "the real audio only in the app itself - test mode gets the stand-in");
            Ok(!Code("Snaps*.cs").Contains("WinAudio") && !Code("Demo*.cs").Contains("WinAudio"), "--snap and the made-up phone never use the real audio");
            var srcDir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), @"..\src"));
            var app = string.Join("\n", Directory.GetFiles(srcDir, "*.cs").Where(f => !Path.GetFileName(f).StartsWith("Snaps")).Select(File.ReadAllText));
            Ok(System.Text.RegularExpressions.Regex.Matches(app, @"\.AnswerCall\(\)").Count == 2, "AnswerCall is only called from the Answer buttons (the bar and the notice)");
            Ok(Code("HandsFree14.cs").Contains("ms-settings:bluetooth") && !Code("HandsFree14.cs").Contains("SetEndpointVisibility(\""), "Windows settings opened only as pages; no device hidden");
        }

        static void AnswerUi()
        {
            Ask.Answer = x => false; HandsFreeSession.ConnectWaitMs = 0;
            bool okAll = true; string where = null;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var wide in new[] { 1100, 600 })
                    foreach (var stage in new[] { "ringing", "answering", "active", "muted", "phone", "ended", "failed", "settings", "settings-old" })
                        try
                        {
                            var r = new DemoRemote(); if (stage == "answering") r.AnswerMode = "quiet"; if (stage == "failed") r.AnswerMode = "refuse:busy"; if (stage == "settings-old") r.Version = "1.34";
                            var c = Answerer(r, FakeAudio.Pc("Pixel 9", false));
                            var w = new MainWindow(c) { Width = wide }; c.Win = w;
                            if (stage != "settings" && stage != "settings-old") { RingAt(c, r); if (stage != "ringing") { c.AnswerCall(); c.WatchOnce(0); } }
                            if (stage == "muted") c.ToggleMute();
                            if (stage == "phone") { c.MoveAudio("phone"); c.WatchOnce(0); }
                            if (stage == "ended") { r.PushCall("idle", null); c.WatchOnce(0); }
                            w.Go(stage.StartsWith("settings") ? "settings" : "messages"); w.Rebuild();
                            w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                        }
                        catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + stage + ": " + e.Message; }
                try { Toasts.CallCard("Alex Rivera", () => { }, null, null, null).ToString(); } catch (Exception e) { okAll = false; where = "toast: " + e.Message; }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(okAll, "the call bars, the in-call bar and Settings > Calls on this PC build in both looks, wide and narrow" + (where != null ? " (" + where + ")" : ""));
        }
    }
}
