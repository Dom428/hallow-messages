// Hallow Messages 1.4 - Answer calls on your PC: an incoming call's notice and bar get Answer; pressing it connects this PC to the phone's
// Bluetooth hands-free link (HandsFree14.cs), then asks the phone to answer (Hallow Remote 1.35 passes "msg-answer-call" on; Hallow Remote
// for Android 1.12 answers with TelecomManager.acceptRingingCall and sends the call's sound to this PC). While the call goes on: who, a
// timer, Mute (this PC's microphone), the speaker and microphone in use, Move audio to phone / to PC, and End call.
//  - Nothing is ever answered or routed by itself - only Answer / Move audio pressed here does it. The phone keeps ringing as well (an
//    emergency callback can always be answered there).
//  - Capability-flagged both ways: Answer shows only when Hallow Remote is 1.35+ and the phone says answer + answerOn; an older Remote
//    answers "unknown command" (-> update Remote); older Messages never send msg-answer-call; an older phone is never sent an answer job.
//  - Settings > Calls on this PC checks each step (Remote 1.35, the phone app 1.12, its switch and Phone calls permission, the phone paired
//    with this PC, its hands-free audio) and fixes what it can (Bluetooth / Sound settings, Connect now, which device is the phone).
//  - Everything this PC changed for the call (the communications device, the mute, a link it connected) is put back when the call ends.
// Pipe: msg-answer-call <requestId> <pc|phone>, msg-call-audio <pc|phone> <requestId>, msg-end-call; msg-status's answerV / answer /
// answerSwitch / answerOn / callAudio / pcName / phone.name; msg-watch's "answer-call" / "call-audio" events and the call's audio.
// A number or a name is never written to disk, status.json or a log.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowMessages
{
    // a call answered on this PC
    public class PcInCall
    {
        public string Who, RequestId, AudioRequestId;
        // answering (asked the phone) / active (the call is on) / ending / ended / failed
        public string Stage = "answering";
        public string Audio = "pc";                 // where the call's sound is: pc / phone
        public string Moving;                       // a Move audio on its way: pc / phone (null = none)
        public string Route, Problem, Error, Note;  // Route: the phone's answer (pc / phone / phone-decides); Note: a plain line under the call
        public DateTime At, ActiveAt, EndAt; public TimeSpan Lasted;
        public HandsFreeSession Session; public bool Muted;
        public bool Live { get { return Stage == "answering" || Stage == "active" || Stage == "ending"; } }
    }

    public partial class RemoteLink
    {
        public Reply AnswerCall(string requestId, string audio) { return Ask("msg-answer-call " + (string.IsNullOrEmpty(requestId) ? "-" : Token(requestId)) + " " + (audio == "phone" ? "phone" : "pc"), 10000); }
        public Reply CallAudio(string to, string requestId) { return Ask("msg-call-audio " + (to == "phone" ? "phone" : "pc") + " " + (string.IsNullOrEmpty(requestId) ? "-" : Token(requestId)), 10000); }
    }

    public static partial class Parse
    {
        // msg-status (Hallow Remote 1.35): all missing (= false) from an older Remote
        public static void Answer14(Dictionary<string, object> d, RemoteStatus s)
        {
            s.AnswerV = (int)(J.Long(d, "answerV") ?? 0);
            s.Answer = J.Bool(d, "answer") ?? false;
            s.AnswerSwitch = s.Answer && (J.Bool(d, "answerSwitch") ?? false);
            s.AnswerOn = s.Answer && (J.Bool(d, "answerOn") ?? false);
            s.CallAudio = J.Bool(d, "callAudio") ?? false;
            s.PcName = Fmt.OneLine(J.Str(d, "pcName") ?? "", 40); if (s.PcName.Length == 0) s.PcName = null;
            var ph = J.Obj(J.Get(d, "phone")); var pn = ph == null ? null : Fmt.OneLine(J.Str(ph, "name") ?? "", 40);
            s.PhoneName = string.IsNullOrEmpty(pn) ? null : pn;
        }
    }

    public partial class Controller
    {
        public static readonly Version AnswerNeeds = new Version(1, 35);
        public static readonly TimeSpan AnswerTimeout = TimeSpan.FromSeconds(30), EndInCallTimeout = TimeSpan.FromSeconds(30);
        public PcInCall InCall;                                   // the call answered here (null = none)
        public List<HandsFreeDevice> HfDevices; public string HfNote;   // Settings > Calls on this PC: what Windows has

        public IAudio Audio { get { if (W.Audio == null) W.Audio = new FakeAudio(); return W.Audio; } }
        public bool RemoteAnswers { get { Version v; return Status.Version == null || !Version.TryParse(Status.Version, out v) ? Status.AnswerV > 0 : v >= AnswerNeeds; } }
        public bool InCallNow { get { return InCall != null && InCall.Live; } }

        // why Answer can't be pressed now (null = it can); kind: remote-old / not-connected / phone-old / off / no-call
        public string AnswerBlocked(out string kind)
        {
            kind = "not-connected";
            if (State == LinkState.TooOld) { kind = "remote-old"; return ProblemAnswer("remote-old", null); }
            if (!Ready) return "Not connected to your phone right now.";
            if (!RemoteAnswers) { kind = "remote-old"; return ProblemAnswer("remote-old", null); }
            if (!Status.PhoneOnline) return "Your phone isn't connected right now - answer on the phone.";
            if (!Status.Answer) { kind = "phone-old"; return ProblemAnswer("phone-old", null); }
            if (!Status.AnswerOn) { kind = Status.AnswerSwitch ? "no-permission" : "off"; return ProblemAnswer(kind, null); }
            if (Call == null || InCallNow) { kind = "no-call"; return ProblemAnswer("no-call", null); }
            kind = null; return null;
        }
        public string AnswerBlocked() { string k; return AnswerBlocked(out k); }
        public bool CanAnswer { get { return AnswerBlocked() == null; } }

        public static readonly string[] AnswerProblems = { "remote-old", "phone-old", "off", "no-permission", "no-call", "not-connected", "busy", "no-bluetooth", "failed" };
        public static string ProblemAnswer(string kind, string said)
        {
            switch (kind)
            {
                case "remote-old": return "Answering calls on your PC needs Hallow Remote 1.35 on this PC - update it in Hallow Remote > Settings > About.";
                case "phone-old": return "Answering calls on your PC needs Remote for Android 1.12 on your phone - update it there.";
                case "off": return "Answering calls on your PC is off on your phone. In Remote for Android: Settings > Messages on your PC > Answer calls on my PC.";
                case "no-permission": return "Your phone hasn't allowed Remote for Android to answer calls - in Settings > Messages on your PC, allow Answer phone calls.";
                case "no-call": return "No call is ringing on your phone.";
                case "not-connected": return "Your phone didn't answer in time - is it connected? Answer on the phone.";
                case "busy": return "Your phone is busy with another call - answer on the phone.";
                case "no-bluetooth": return "Your phone couldn't find this PC as a Bluetooth audio device, so the sound stays on the phone.";
                default: return !string.IsNullOrWhiteSpace(said) ? Fmt.OneLine(said, 140) : "Your phone couldn't answer it - answer on the phone.";
            }
        }
        static string NewRequest() { return "a" + Guid.NewGuid().ToString("N").Substring(0, 11); }

        // ---- Answer (only ever from the Answer button)
        public string AnswerCall()
        {
            string kind; var why = AnswerBlocked(out kind);
            if (why != null) { Message = why; Fire(); return kind; }
            var c = Call;
            var call = new PcInCall { Who = c.Who, RequestId = NewRequest(), At = Now() };
            InCall = call; Toasts.CloseCall(); Fire();
            var phone = Status.PhoneName; var chosen = S.HandsFreeDevice; var a = Audio;
            Background(() =>
            {
                var session = HandsFreeSession.Start(a, phone, chosen);   // this PC's side first, so the phone finds it
                var audio = session.Ok ? "pc" : "phone";
                var r = Link.AnswerCall(call.RequestId, audio);
                OnUi(() =>
                {
                    call.Session = session; call.Audio = audio;
                    if (!session.Ok) call.Note = session.Problem;
                    else if (session.Problem != null) call.Note = session.Problem;
                    if (InCall != call || call.Stage != "answering") { if (!call.Live) EndSession(call); Fire(); return; }
                    if (!r.Ok) AnswerFailed(call, r.NoAnswer ? "failed" : r.Unknown ? "remote-old" : KindFrom(r.Text), r.NoAnswer ? "Hallow Remote didn't answer - answer on the phone." : r.Text);
                    Fire();
                });
            }, "answer");
            return null;
        }
        static string KindFrom(string said)
        {
            var s = (said ?? "").ToLowerInvariant();
            if (s.Contains("no call is ringing")) return "no-call";
            if (s.Contains("isn't allowed")) return "off";
            if (s.Contains("1.12")) return "phone-old";
            return "failed";
        }
        void AnswerFailed(PcInCall call, string kind, string said)
        {
            call.Stage = "failed"; call.Problem = AnswerProblems.Contains(kind) ? kind : "failed"; call.Error = ProblemAnswer(call.Problem, said); call.EndAt = Now();
            EndSession(call);
        }
        // everything this PC changed goes back (once)
        void EndSession(PcInCall call)
        {
            var s = call.Session; if (s == null || s.Restored) return;
            var a = Audio; call.Muted = false;
            if (Inline) s.Restore(a); else Background(() => s.Restore(a), "restore audio");
        }

        // ---- the phone's answers (msg-watch)
        void OnAnswerEvent(string kind, Dictionary<string, object> e)
        {
            var call = InCall; if (call == null) return;
            var rid = J.Str(e, "requestId");
            var ok = J.Bool(e, "ok") ?? ((J.Str(e, "status") ?? "").ToLowerInvariant() != "refused");
            var reason = (J.Str(e, "reason") ?? "").ToLowerInvariant(); var said = J.Str(e, "error");
            var route = (J.Str(e, "route") ?? "").ToLowerInvariant();
            if (kind == "answer-call")
            {
                if (rid == null || rid != call.RequestId || call.Stage != "answering") return;
                if (!ok) { AnswerFailed(call, reason.Length > 0 ? reason : "failed", said); return; }
                Active(call); call.Route = route;
                if (route == "phone") { call.Audio = "phone"; if (call.Session != null && call.Session.Ok) call.Note = ProblemAnswer("no-bluetooth", null); }
                else if (route == "phone-decides" && call.Audio == "pc") call.Note = "Your phone picks where the sound goes (Android 11 and older) - if it stays on the phone, choose this PC in the phone's call screen.";
                return;
            }
            // call-audio
            if (rid == null || rid != call.AudioRequestId || call.Moving == null) return;
            var to = call.Moving; call.Moving = null;
            if (!ok) { call.Note = "The sound didn't move: " + (reason == "no-bluetooth" ? ProblemAnswer("no-bluetooth", null) : reason == "no-call" ? "the call has ended." : ProblemAnswer(reason, said)); if (to == "pc" && call.Audio == "phone" && call.Session != null) call.Session.GiveBackComms(Audio); return; }
            if (route == "phone" && to == "pc") { call.Note = ProblemAnswer("no-bluetooth", null); return; }
            call.Audio = to; call.Note = route == "phone-decides" ? "Your phone picks where the sound goes (Android 11 and older)." : null;
            if (to == "phone") { if (call.Muted && call.Session != null) { call.Session.SetMute(Audio, false); call.Muted = false; } if (call.Session != null) call.Session.GiveBackComms(Audio); }
        }
        void Active(PcInCall call) { if (call.Stage == "answering") { call.Stage = "active"; call.ActiveAt = Now(); } }
        // the phone's own call state: off the hook = the call is on (answered here or on the phone); idle = it ended
        void OnAnswerCallState(CallInfo c)
        {
            var call = InCall; if (call == null || c == null || !call.Live) return;
            if (c.State == "offhook" || c.State == "active")
            {
                Active(call);
                if ((c.Audio == "pc" || c.Audio == "phone") && call.Moving == null) call.Audio = c.Audio;
            }
            else if (c.State == "idle" || c.State == "ended" || c.State == "disconnected")
            {
                if (call.Stage == "answering") { AnswerFailed(call, "no-call", null); call.Error = "The call stopped ringing before your phone answered it."; return; }
                Ended(call);
            }
        }
        void Ended(PcInCall call)
        {
            if (!call.Live) return;
            call.Lasted = call.ActiveAt == default(DateTime) ? TimeSpan.Zero : Now() - call.ActiveAt; call.Stage = "ended"; call.EndAt = Now(); call.Moving = null; call.Note = null;
            EndSession(call);
        }
        // msg-end-call's answer: the phone ended the call (it also says idle)
        void OnInCallEnd(Dictionary<string, object> e)
        {
            var call = InCall; if (call == null || call.Stage != "ending") return;
            var ok = J.Bool(e, "ok") ?? ((J.Str(e, "status") ?? "").ToLowerInvariant() != "refused");
            var reason = (J.Str(e, "reason") ?? "").ToLowerInvariant();
            if (ok || reason == "no-call") Ended(call);
            else { call.Stage = "active"; call.Note = "Not ended: " + ProblemAnswer(reason, J.Str(e, "error")) + " End it on the phone."; }
        }

        // ---- during the call
        public void MoveAudio(string to)
        {
            var call = InCall; if (call == null || call.Stage != "active" || call.Moving != null || (to != "pc" && to != "phone") || call.Audio == to) return;
            if (!Status.CallAudio) { call.Note = "Moving the sound needs Remote for Android 1.12 on your phone - use the phone's call screen."; Fire(); return; }
            call.Moving = to; call.AudioRequestId = NewRequest(); call.Note = null; Fire();
            var phone = Status.PhoneName; var chosen = S.HandsFreeDevice; var a = Audio;
            Background(() =>
            {
                HandsFreeSession fresh = null;
                if (to == "pc" && (call.Session == null || !call.Session.Ok || call.Session.Restored)) fresh = HandsFreeSession.Start(a, phone, chosen);
                else if (to == "pc" && call.Session != null) { var s = call.Session; if (!s.CommsSet && s.Device != null) { s.CommsSet = a.SetDefaultComms(s.Device.Render.Id) | (s.Device.Capture != null && a.SetDefaultComms(s.Device.Capture.Id)); } }
                if (fresh != null && !fresh.Ok) { OnUi(() => { if (InCall != call) return; call.Moving = null; call.Note = fresh.Problem; Fire(); }); return; }
                var r = Link.CallAudio(to, call.AudioRequestId);
                OnUi(() =>
                {
                    if (fresh != null) call.Session = fresh;
                    if (InCall != call) { Fire(); return; }
                    if (!r.Ok && call.Moving == to) { call.Moving = null; call.Note = "The sound didn't move: " + (r.NoAnswer ? "Hallow Remote didn't answer." : r.Unknown ? ProblemAnswer("remote-old", null) : Fmt.OneLine(r.Text, 120)); }
                    Fire();
                });
            }, "move audio");
        }
        public void ToggleMute()
        {
            var call = InCall; if (call == null || call.Stage != "active") return;
            if (call.Audio != "pc" || call.Session == null || !call.Session.Ok) { call.Note = "Mute works while the sound is on this PC - on the phone, use its call screen."; Fire(); return; }
            var want = !call.Muted;
            if (call.Session.SetMute(Audio, want)) { call.Muted = want; call.Note = null; } else call.Note = "Windows didn't " + (want ? "mute" : "unmute") + " the microphone.";
            Fire();
        }
        public void EndInCall()
        {
            var call = InCall; if (call == null || !call.Live || call.Stage == "ending") return;
            if (call.Stage == "answering") { AnswerFailed(call, "failed", null); call.Error = "Stopped - the call keeps ringing on your phone."; Fire(); return; }
            if (!Status.EndCall) { call.Note = "Ending a call from your PC needs Remote for Android 1.9 - end it on the phone."; Fire(); return; }
            call.Stage = "ending"; call.EndAt = Now(); call.Note = null; Fire();
            Background(() =>
            {
                var r = Link.EndCall();
                OnUi(() =>
                {
                    if (InCall != call || call.Stage != "ending") return;
                    if (!r.Ok) { call.Stage = "active"; call.Note = r.NoAnswer ? "Hallow Remote didn't answer - end the call on the phone." : "Not ended: " + Fmt.OneLine(r.Text, 120); }
                    Fire();
                });
            }, "end call");
        }
        public void CloseInCall() { if (InCall != null && !InCall.Live) { InCall = null; Fire(); } }
        // an answer the phone never confirmed, an End call it never did
        void CheckAnswer()
        {
            var call = InCall; if (call == null) return;
            var now = Now();
            if (call.Stage == "answering" && now - call.At > AnswerTimeout) { AnswerFailed(call, "not-connected", null); Fire(); }
            else if (call.Stage == "ending" && now - call.EndAt > EndInCallTimeout) { call.Stage = "active"; call.Note = "The phone didn't confirm it - end the call on the phone."; Fire(); }
        }
        public string InCallTimer() { var call = InCall; if (call == null) return ""; var t = call.Stage == "ended" ? call.Lasted : call.Stage == "answering" || call.ActiveAt == default(DateTime) ? TimeSpan.Zero : Now() - call.ActiveAt; return Clock(t); }
        public static string Clock(TimeSpan t) { if (t < TimeSpan.Zero) t = TimeSpan.Zero; return t.TotalHours >= 1 ? ((int)t.TotalHours) + ":" + t.Minutes.ToString("00") + ":" + t.Seconds.ToString("00") : ((int)t.TotalMinutes) + ":" + t.Seconds.ToString("00"); }
        public static string InCallWords(PcInCall c)
        {
            switch (c.Stage)
            {
                case "answering": return "Connecting this PC and answering on your phone...";
                case "ending": return "Ending the call...";
                case "ended": return "Call ended - everything on this PC is back as it was.";
                case "failed": return c.Error ?? "Not answered - answer on the phone.";
                default:
                    if (c.Moving == "phone") return "Moving the sound to your phone...";
                    if (c.Moving == "pc") return "Moving the sound to this PC...";
                    if (c.Audio == "phone") return "The sound is on your phone.";
                    var s = c.Session; if (s == null || s.Device == null) return "The sound is on this PC.";
                    return "Speaker and mic: " + s.Device.Name + " Hands-Free (this PC)" + (c.Muted ? " - your microphone is muted" : "");
            }
        }

        // ---- Settings > Calls on this PC
        public class SetupStep { public string Key, Title, Detail, Fix; public bool Ok, Waiting; public Action Do; }
        public void CheckHandsFree() { HfDevices = HandsFree.Devices(Audio); HfNote = null; }
        public void ConnectNow()
        {
            if (HfDevices == null) CheckHandsFree();
            string why; var d = HandsFree.Pick(HfDevices, Status.PhoneName, S.HandsFreeDevice, out why);
            if (d == null) { HfNote = why; Fire(); return; }
            var a = Audio; HfNote = "Connecting " + d.Name + "..."; Fire();
            Background(() =>
            {
                bool ok = false; try { ok = a.Connect(d.Render.Id); } catch { }
                OnUi(() => { CheckHandsFree(); var now = HfDevices.FirstOrDefault(x => x.Render != null && x.Render.Id == d.Render.Id); HfNote = now != null && now.Connected ? d.Name + "'s hands-free audio is connected." : ok ? "Windows is connecting " + d.Name + " - Check again in a moment." : "Windows didn't connect " + d.Name + ". " + HandsFree.GuideFor(d.Name); Fire(); });
            }, "connect");
        }
        public void ChooseHandsFree(string name) { S.HandsFreeDevice = string.IsNullOrWhiteSpace(name) ? null : name.Trim(); S.Save(); HfNote = null; Fire(); }
        public List<SetupStep> SetupSteps()
        {
            if (HfDevices == null) CheckHandsFree();
            var l = new List<SetupStep>();
            bool remote = Ready && RemoteAnswers;
            l.Add(new SetupStep { Key = "remote", Title = "Hallow Remote 1.35 on this PC", Ok = remote, Detail = remote ? null : State == LinkState.Ready || State == LinkState.TooOld ? "Update it in Hallow Remote > Settings > About." : "Not connected to your phone right now." });
            bool app = remote && Status.Answer;
            l.Add(new SetupStep { Key = "phone-app", Title = "Remote for Android 1.12 on your phone", Ok = app, Waiting = !remote, Detail = app || !remote ? null : "Update it on your phone (Hallow Hub there, or the Remote for Android download)." });
            l.Add(new SetupStep { Key = "switch", Title = "\"Answer calls on my PC\" on in Remote for Android", Ok = app && Status.AnswerSwitch, Waiting = !app, Detail = app && !Status.AnswerSwitch ? "On your phone: Settings > Messages on your PC > Answer calls on my PC." : null });
            l.Add(new SetupStep { Key = "permission", Title = "Your phone lets it answer calls", Ok = app && Status.AnswerOn, Waiting = !app || !Status.AnswerSwitch, Detail = app && Status.AnswerSwitch && !Status.AnswerOn ? "On your phone: allow Answer phone calls under that switch." : null });
            var phone = Status.PhoneName;
            bool paired = HfDevices.Count > 0;
            l.Add(new SetupStep { Key = "paired", Title = "Your phone is paired with this PC over Bluetooth", Ok = paired, Detail = paired ? null : "Open Bluetooth settings > Add device > Bluetooth, pick " + (phone ?? "your phone") + ", and on the phone allow Phone calls for this PC.", Fix = paired ? null : "Open Bluetooth settings", Do = () => Audio.OpenSettings("bluetooth") });
            string why = null; var dev = paired ? HandsFree.Pick(HfDevices, phone, S.HandsFreeDevice, out why) : null;
            var hf = new SetupStep { Key = "handsfree", Title = "Its hands-free audio on this PC", Waiting = !paired };
            if (paired && dev == null) { hf.Detail = why; }
            else if (dev != null && !dev.Present) { hf.Detail = "Windows has " + dev.Name + " but its hands-free audio is off. In Sound settings, turn on \"" + dev.Name + " Hands-Free\" (or on the phone, allow Phone calls for this PC)."; hf.Fix = "Open Sound settings"; hf.Do = () => Audio.OpenSettings("sound"); }
            else if (dev != null) { hf.Ok = true; hf.Detail = dev.Name + " Hands-Free - " + (dev.Connected ? "connected now." : "connects when you press Answer."); if (!dev.Connected) { hf.Fix = "Connect now"; hf.Do = ConnectNow; } }
            l.Add(hf);
            return l;
        }
        public bool AnswerReady { get { return SetupSteps().All(s => s.Ok); } }
    }

    public static partial class Icons
    {
        static void Add14() { Labels["Answer"] = "phone"; Labels["Move audio to phone"] = "mobile-screen"; Labels["Check again"] = "arrows-rotate"; }
    }

    // ================================================================ the bars and Settings' card
    public partial class MainWindow
    {
        // an incoming call: Answer (when it can) and Decline
        Border CallBar14()
        {
            var g = new DockPanel();
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.CanAnswer) { var a = DialPad.GreenButton("Answer", "Answers on your phone and talks through this PC", () => C.AnswerCall()); a.Padding = new Thickness(14, 6, 14, 6); a.Margin = new Thickness(0, 0, 8, 0); right.Children.Add(a); }
            right.Children.Add(Toasts.DeclineButton(() => C.DeclineCall()));
            DockPanel.SetDock(right, Dock.Right); g.Children.Add(right);
            var ic = Ic("mobile-screen", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(T("Incoming call - " + C.Call.Who, 13, "Text", FontWeights.SemiBold));
            sp.Children.Add(Muted(C.CanAnswer ? "Answer here to talk through this PC - it rings on your phone too." : "Answer on the phone, or decline it here."));
            g.Children.Add(sp);
            return new Border { Child = g, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(16), Margin = new Thickness(12, 12, 12, 0), Padding = new Thickness(16, 8, 12, 8) };
        }
        // the call answered here: who, the timer, where the sound is, Mute, Move audio, End call
        Border InCallBar()
        {
            var call = C.InCall;
            var outer = new StackPanel();
            var top = new DockPanel();
            var clock = T(C.InCallTimer(), 13, "Text", FontWeights.SemiBold); clock.Margin = new Thickness(12, 0, 0, 0); AName(clock, "Call time");
            if (call.Live && !C.Inline)
            {
                var tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
                tick.Tick += (s, e) => clock.Text = C.InCallTimer();
                clock.Loaded += (s, e) => tick.Start(); clock.Unloaded += (s, e) => tick.Stop();
            }
            if (call.Stage != "failed") { DockPanel.SetDock(clock, Dock.Right); top.Children.Add(clock); }
            var ok = call.Stage != "failed";
            var ic = Ic(ok ? "phone" : "triangle-exclamation", 15, ok ? Green : Amber); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); top.Children.Add(ic);
            var head = call.Stage == "answering" ? "Answering " + call.Who + "..." : call.Stage == "ended" ? "Call with " + call.Who + " ended" : call.Stage == "failed" ? "Not answered here - " + call.Who : "On a call with " + call.Who;
            top.Children.Add(T(head, 13, "Text", FontWeights.SemiBold));
            outer.Children.Add(top);
            var words = WrapMuted(Controller.InCallWords(call)); words.Margin = new Thickness(25, 2, 0, 0); outer.Children.Add(words);
            if (!string.IsNullOrEmpty(call.Note) && call.Stage != "ended") { var n = WrapMuted(call.Note); n.Foreground = Amber; n.Margin = new Thickness(25, 4, 0, 0); outer.Children.Add(n); }
            var row = new WrapPanel { Margin = new Thickness(25, 8, 0, 0) };
            Action<Button> add = b => { b.Margin = new Thickness(0, 0, 8, 4); row.Children.Add(b); };
            if (call.Stage == "active")
            {
                if (call.Audio == "pc" && call.Moving == null) { var m = Ui.Ghost(call.Muted ? "Unmute" : "Mute", call.Muted ? "Turns this PC's microphone back on" : "Mutes this PC's microphone", C.ToggleMute); AName(m, call.Muted ? "Unmute" : "Mute"); add(m); }
                var to = call.Audio == "pc" ? "phone" : "pc";
                var mv = Ui.Ghost(to == "phone" ? "Move audio to phone" : "Move audio to PC", to == "phone" ? "Talk on the phone instead" : "Talk through this PC again", () => C.MoveAudio(to)); mv.IsEnabled = call.Moving == null; add(mv);
            }
            if (call.Live) { var end = DialPad.RedButton(call.Stage == "answering" ? "Stop" : "End call", call.Stage == "answering" ? "Stops answering here - it keeps ringing on your phone" : "Ends the call on your phone", C.EndInCall); end.Padding = new Thickness(14, 6, 14, 6); end.IsEnabled = call.Stage != "ending"; add(end); }
            else
            {
                if (call.Stage == "failed" && call.Problem != null && call.Problem != "no-call") { var st = Ui.Ghost("Set up", "Settings > Calls on this PC", () => Go("settings")); add(st); }
                add(Ui.Ghost("Close", null, C.CloseInCall));
            }
            outer.Children.Add(row);
            return new Border { Child = outer, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(16), Margin = new Thickness(12, 12, 12, 0), Padding = new Thickness(16, 8, 12, 6) };
        }
        // Settings: each step, done or not, with what fixes it
        UIElement AnswerCard()
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("Calls on this PC"));
            sp.Children.Add(Wrap("Answer an incoming call here and talk through this PC's speakers and microphone - like a Bluetooth headset for your phone. It only happens when you press Answer, and the phone keeps ringing too (answer emergency callbacks wherever you like).", "Text"));
            var steps = C.SetupSteps();
            foreach (var s in steps)
            {
                var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                var dot = new Ellipse { Width = 7, Height = 7, Fill = s.Ok ? Green : s.Waiting ? Ui.Res("Muted") : Amber, Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
                if (s.Fix != null && !s.Waiting) { var f = Ui.Ghost(s.Fix, null, () => { if (s.Do != null) s.Do(); }); f.VerticalAlignment = VerticalAlignment.Top; f.Margin = new Thickness(8, -4, -10, 0); DockPanel.SetDock(f, Dock.Right); row.Children.Add(f); }
                var col = new StackPanel();
                col.Children.Add(new TextBlock { Text = s.Title + (s.Ok ? " - done" : s.Waiting ? " - after the step above" : ""), FontSize = 12.5, Foreground = Ui.Res(s.Waiting ? "Muted" : "Text"), TextWrapping = TextWrapping.Wrap });
                if (s.Detail != null && !s.Waiting) { var d = WrapMuted(s.Detail); d.Margin = new Thickness(0, 2, 0, 0); col.Children.Add(d); }
                row.Children.Add(col);
                sp.Children.Add(row);
            }
            if (C.HfDevices != null && C.HfDevices.Count > 1)
            {
                var pick = new WrapPanel { Margin = new Thickness(15, 8, 0, 0) };
                pick.Children.Add(new TextBlock { Text = "Your phone is:", FontSize = 12, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 4, 0) });
                foreach (var d in C.HfDevices)
                {
                    var name = d.Name; var on = string.Equals(C.S.HandsFreeDevice, name, StringComparison.OrdinalIgnoreCase);
                    var b = Ui.Ghost((on ? "✓ " : "") + name, "Use " + name + " for calls on this PC", () => C.ChooseHandsFree(name)); b.FontWeight = on ? FontWeights.SemiBold : FontWeights.Normal; pick.Children.Add(b);
                }
                sp.Children.Add(pick);
            }
            if (!string.IsNullOrEmpty(C.HfNote)) { var n = WrapMuted(C.HfNote); n.Margin = new Thickness(15, 8, 0, 0); sp.Children.Add(n); }
            var all = steps.All(x => x.Ok);
            var sum = WrapMuted(all ? "Ready - Answer shows on incoming calls." : "If Answer doesn't work: " + HandsFree.GuideFor(C.Status.PhoneName)); sum.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(sum);
            var again = Ui.Ghost("Check again", "Looks at Hallow Remote, your phone and Windows' audio devices again", () => { C.CheckHandsFree(); C.Connect(); }); again.HorizontalAlignment = HorizontalAlignment.Left; again.Margin = new Thickness(-10, 8, 0, 0); sp.Children.Add(again);
            return sp;
        }
    }
}
