// Hallow Messages 1.2 - Call from PC: your phone places the call (the way Phone Link does), and the call runs in the phone's own phone app -
// you talk on the phone or its headset. Hallow Messages only asks; Hallow Remote 1.32 passes the job on; Remote for Android 1.9 places it.
//  - A Call button in a conversation's header (one person, never a group), Call in a conversation's right-click menu and on the contacts
//    under New message, and a small dial pad (Ctrl+D): a number box, the keys, Delete, Paste, the SIM when the phone has two.
//  - "Calling ... on your phone" while it goes, with End call (Remote for Android 1.9 ends the call that's going on - never a ringing one).
//  - Plain reasons when it can't: Hallow Remote too old (1.32), the phone app too old (1.9), not allowed on the phone ("Let my PC start
//    calls" is off, or no Phone permission), the phone not connected, the phone refused (busy, ...).
//  - Emergency numbers are NEVER dialled from the PC ("Call emergency numbers from the phone itself"), and nor are service codes like
//    *#06#; the same rules as Hallow Remote and the phone (DialRules - the three copies are tested to agree), checked here first.
// Old versions keep working both ways: an older Remote answers "unknown command" (-> update Remote), a phone without the dial capability
// is never sent a dial (Remote refuses, Messages says update the phone app), and older Messages never send msg-dial.
// Pipe: msg-dial <number> <sim|-> <requestId>, msg-end-call; msg-status's dial / dialOn / endCall / sims; msg-watch's kind "dial" / "end-call"
// events, and the phone's "call" events (offhook / idle) to see the call end. A number is never written to disk, status.json or a log.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowMessages
{
    // the same rules as Hallow Remote 1.32 (Dial132.cs) and Remote for Android 1.9 (Dial19.kt)
    public static class DialRules
    {
        public const int Max = 40;
        // numbers that reach emergency services somewhere (112 / 911 everywhere on GSM; the rest by country). The phone also asks Android.
        public static readonly HashSet<string> Emergency = new HashSet<string> { "000", "08", "100", "101", "102", "103", "106", "108", "110", "111", "112", "113", "117", "118", "119",
            "120", "122", "123", "15", "17", "18", "190", "192", "193", "197", "199", "911", "999", "1122" };
        // as it goes to the phone: digits, a leading +, *, #, "," (pause) and ";" (wait); spaces, dashes, dots and brackets dropped; p / w -> , / ;
        public static string Clean(string s)
        {
            if (s == null) return "";
            var sb = new StringBuilder();
            foreach (var ch in s.Trim())
            {
                if (char.IsDigit(ch) && ch < 128) sb.Append(ch);
                else if (ch == '+' && sb.Length == 0) sb.Append(ch);
                else if (ch == '*' || ch == '#' || ch == ',' || ch == ';') sb.Append(ch);
                else if (ch == 'p' || ch == 'P') sb.Append(',');
                else if (ch == 'w' || ch == 'W') sb.Append(';');
                else if (ch == ' ' || ch == '-' || ch == '.' || ch == '(' || ch == ')' || ch == '/') continue;
                else return null;   // a letter or anything else: not a phone number
            }
            return sb.ToString();
        }
        static string Head(string n) { var i = n.IndexOfAny(new[] { ',', ';' }); return i < 0 ? n : n.Substring(0, i); }
        static string Digits(string s) { return new string(s.Where(char.IsDigit).ToArray()); }
        public static bool IsEmergency(string cleaned)
        {
            var m = Head(cleaned ?? "");
            var cands = new List<string> { Digits(m) };
            var h = m.LastIndexOf('#'); if (h >= 0) cands.Add(Digits(m.Substring(h + 1)));                                  // "*31#911"
            foreach (var p in new[] { "*67", "*82", "*31#", "#31#" }) if (m.StartsWith(p)) cands.Add(Digits(m.Substring(p.Length)));   // caller-id prefixes
            return cands.Any(c => Emergency.Contains(c));
        }
        // a code for the phone itself (*#06#, **21*...#, *#*#4636#*#*): starts with * or # and ends with # or *
        public static bool IsServiceCode(string cleaned) { var m = Head(cleaned ?? ""); return m.Length > 1 && (m[0] == '*' || m[0] == '#') && (m[m.Length - 1] == '#' || m[m.Length - 1] == '*'); }
        // null = fine to send to the phone; else why not, in plain words (reason: invalid / emergency / service-code)
        public static string Check(string raw, out string cleaned, out string reason)
        {
            cleaned = Clean(raw); reason = null;
            if (string.IsNullOrEmpty(cleaned)) { reason = "invalid"; return "That isn't a phone number - digits, +, *, # and pauses only"; }
            if (cleaned.Length > Max) { reason = "invalid"; return "That number is too long (" + Max + " characters at most)"; }
            if (cleaned[0] == ',' || cleaned[0] == ';' || cleaned.IndexOf('+', 1) > 0) { reason = "invalid"; return "That isn't a phone number"; }
            if (IsEmergency(cleaned)) { reason = "emergency"; return "Call emergency numbers from the phone itself"; }
            if (IsServiceCode(cleaned)) { reason = "service-code"; return "Service codes (like *#06#) can't be dialled from the PC - use the phone"; }
            if (Digits(Head(cleaned)).Length < 3 && !Emergency.Contains(Digits(Head(cleaned)))) { reason = "invalid"; return "That number is too short"; }
            return null;
        }
        // Paste: the first thing in the text that looks like a phone number ("Call me on +1 555-0142 tonight" -> "+1 555-0142")
        static readonly Regex NumberRx = new Regex(@"[+*#(\d][\d\s\-().,;*#/]{1,60}");
        public static string FromText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            foreach (Match m in NumberRx.Matches(text.Length > 2000 ? text.Substring(0, 2000) : text))
            {
                var v = m.Value.Trim().TrimEnd('.', ',', '-', '(', '/').Trim();
                if (v.Count(char.IsDigit) >= 3) return v.Length > 60 ? v.Substring(0, 60) : v;
            }
            return null;
        }
    }

    public class SimChoice { public int Slot; public string Label; }

    // a call started from this PC
    public class PcCall
    {
        public string Number, Shown, Name, RequestId, JobId, EndJobId;   // Number: as it goes to the phone; Shown: as it was typed
        public int? Sim; public string SimLabel;
        // asking (Hallow Remote has it) / waiting (queued for the phone) / calling (the phone placed it) / ending / ended / failed
        public string Stage = "asking";
        public string Problem, Error, EndError;   // Problem: remote-old / phone-old / off / no-permission / not-connected / busy / refused / emergency / invalid / service-code / failed
        public DateTime At, EndAt; public bool OffHook;
        public bool Live { get { return Stage == "asking" || Stage == "waiting" || Stage == "calling" || Stage == "ending"; } }
        public string Who { get { return !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : Shown ?? Number; } }
    }

    public partial class RemoteLink
    {
        public Reply Dial(string number, int? sim, string requestId) { return Ask("msg-dial " + Token(number) + " " + (sim.HasValue ? sim.Value.ToString(CultureInfo.InvariantCulture) : "-") + (string.IsNullOrEmpty(requestId) ? "" : " " + Token(requestId)), 15000); }
        public Reply EndCall() { return Ask("msg-end-call", 10000); }
    }

    public static partial class Parse
    {
        // msg-status (Hallow Remote 1.32): dial / dialOn / endCall / sims - all missing (= false, no SIMs) from an older Remote
        public static void Calls(Dictionary<string, object> d, RemoteStatus s)
        {
            s.Dial = J.Bool(d, "dial") ?? false;
            s.DialOn = s.Dial && (J.Bool(d, "dialOn") ?? false);
            s.EndCall = J.Bool(d, "endCall") ?? false;
            s.DialV = (int)(J.Long(d, "dialV") ?? 0);
            var sims = new List<SimChoice>();
            foreach (var x in J.Arr(J.Get(d, "sims")).Take(4))
            {
                var o = J.Obj(x); if (o == null) continue;
                var slot = J.Long(o, "slot"); if (slot == null || slot < 0 || slot > 7 || sims.Any(z => z.Slot == slot)) continue;
                var label = Fmt.OneLine(J.Str(o, "label") ?? "", 30);
                sims.Add(new SimChoice { Slot = (int)slot.Value, Label = label.Length > 0 ? label : "SIM " + (slot.Value + 1) });
            }
            s.Sims = sims.Count >= 2 ? sims : new List<SimChoice>();
        }
    }

    public partial class Controller
    {
        public static readonly Version DialNeeds = new Version(1, 32);
        public static readonly TimeSpan DialTimeout = TimeSpan.FromSeconds(45), EndTimeout = TimeSpan.FromSeconds(30);
        public PcCall Outgoing;                                     // the call started from here (null = none)
        public bool DialPadOpen; public string DialNumber = ""; public int? DialSim; public string DialNote, DialNoteKind;   // the dial pad

        public bool RemoteDials { get { Version v; return Status.Version == null || !Version.TryParse(Status.Version, out v) ? Status.DialV > 0 : v >= DialNeeds; } }
        // why no call can start from here now (null = it can); kind: not-connected / remote-old / phone-old / off
        public string CallBlocked(out string kind)
        {
            kind = "not-connected";
            if (State == LinkState.TooOld) { kind = "remote-old"; return "Calling from your PC needs Hallow Remote 1.32 on this PC - update it in Hallow Remote > Settings > About."; }
            if (!Ready) return "Not connected to your phone right now.";
            if (!RemoteDials) { kind = "remote-old"; return "Calling from your PC needs Hallow Remote 1.32 on this PC - update it in Hallow Remote > Settings > About."; }
            if (!Status.PhoneOnline) return "Your phone isn't connected right now, so it can't start a call. Calls work again when it's back.";
            if (!Status.Dial) { kind = "phone-old"; return "Calling from your PC needs Remote for Android 1.9 on your phone - update it there."; }
            if (!Status.DialOn) { kind = "off"; return "Calls from your PC aren't allowed on your phone. In Remote for Android: Settings > Messages on your PC > Let my PC start calls (it asks for the Phone permission)."; }
            kind = null; return null;
        }
        public string CallBlocked() { string k; return CallBlocked(out k); }
        public Conversation ContactFor(string number) { return string.IsNullOrEmpty(number) ? null : Threads.FirstOrDefault(c => !c.Group && c.Addresses.Any(a => Sms.SameNumber(a, number))); }

        // ---- the dial pad
        public void OpenDialPad(string number)
        {
            if (Outgoing != null && !Outgoing.Live) Outgoing = null;
            if (number != null) DialNumber = number;
            DialPadOpen = true; DialNote = null; DialNoteKind = null; Fire();
        }
        public void CloseDialPad() { DialPadOpen = false; DialNote = null; if (Outgoing != null && !Outgoing.Live) Outgoing = null; Fire(); }
        public void SetDialNumber(string n) { n = n ?? ""; if (n.Length > 60) n = n.Substring(0, 60); if (n == DialNumber) return; DialNumber = n; if (DialNote != null) { DialNote = null; DialNoteKind = null; } Fire(); }
        public void DialKey(string k) { SetDialNumber(DialNumber + k); }
        public void DialBack() { if (DialNumber.Length > 0) SetDialNumber(DialNumber.Substring(0, DialNumber.Length - 1)); }
        // Paste: a number from the clipboard (the first one in the text); never anything else
        public string DialPaste()
        {
            string t = null; try { t = W.Shell.Paste(); } catch { }
            var n = DialRules.FromText(t);
            if (n == null) { DialNote = "There's no phone number on the clipboard."; DialNoteKind = "invalid"; Fire(); return DialNote; }
            SetDialNumber(n); return null;
        }
        public string SimName(int? slot) { var s = slot.HasValue ? Status.Sims.FirstOrDefault(x => x.Slot == slot.Value) : null; return s == null ? null : s.Label; }

        // ---- starting and ending
        // null = asked; else why not (shown on the dial pad, or in the window's message line)
        public string StartCall(string raw, string name, int? sim)
        {
            if (Outgoing != null && Outgoing.Live) return DialSays("A call from this PC is still going on - end it first.", "busy");
            string number, reason; var why = DialRules.Check(raw, out number, out reason);
            if (why != null) return DialSays(why + ".", reason);
            string kind; var blocked = CallBlocked(out kind);
            if (blocked != null) return DialSays(blocked, kind);
            if (sim.HasValue && !Status.Sims.Any(x => x.Slot == sim.Value)) sim = null;   // a SIM the phone doesn't report: its default one
            if (string.IsNullOrWhiteSpace(name)) { var c = ContactFor(number); if (c != null && !string.IsNullOrWhiteSpace(c.Name)) name = c.Name; }
            var call = new PcCall { Number = number, Shown = Fmt.OneLine(raw, 40), Name = name, Sim = sim, SimLabel = SimName(sim), RequestId = "pc" + Guid.NewGuid().ToString("N").Substring(0, 16), At = Now() };
            Outgoing = call; DialNote = null; DialNoteKind = null; DialPadOpen = true;
            Fire();
            Background(() => { var r = Link.Dial(number, sim, call.RequestId); OnUi(() => DialAnswer(call, r)); }, "dial");
            return null;
        }
        string DialSays(string why, string kind) { DialNote = why; DialNoteKind = kind; if (!DialPadOpen) Message = why; Fire(); return why; }
        void DialAnswer(PcCall call, Reply r)
        {
            if (Outgoing != call || call.Stage != "asking") return;
            if (r.NoAnswer) Fail(call, "not-connected", "Hallow Remote didn't answer - is it still running?");
            else if (r.Unknown) { Fail(call, "remote-old", null); Status.DialV = 0; }
            else if (!r.Ok) Fail(call, Problem(r.Text), r.Text);
            else
            {
                var d = J.Obj(r.Json);
                call.JobId = J.Str(d, "jobId", "id");
                var st = (J.Str(d, "status") ?? "queued").ToLowerInvariant();
                call.Stage = st == "calling" ? "calling" : "waiting";
            }
            Fire();
        }
        // Hallow Remote's refusals in its words -> what kind of problem it is
        static string Problem(string text)
        {
            var t = (text ?? "").ToLowerInvariant();
            if (t.Contains("for android 1.9") || t.Contains("update it there")) return "phone-old";
            if (t.Contains("aren't allowed") || t.Contains("let my pc start calls")) return "off";
            if (t.Contains("emergency")) return "emergency";
            if (t.Contains("service code")) return "service-code";
            if (t.Contains("isn't a phone number") || t.Contains("too long") || t.Contains("too short") || t.Contains("bad request")) return "invalid";
            if (t.Contains("no phone") || t.Contains("messages are off") || t.Contains("paused") || t.Contains("not paired")) return "not-connected";
            return "refused";
        }
        static readonly string[] Problems = { "remote-old", "phone-old", "too-old", "off", "no-permission", "not-connected", "busy", "refused", "emergency", "invalid", "service-code", "failed", "no-call" };
        public static string ProblemWords(string kind, string said)
        {
            switch (kind)
            {
                case "remote-old": return "Calling from your PC needs Hallow Remote 1.32 on this PC - update it in Hallow Remote > Settings > About.";
                case "phone-old": case "too-old": return "Calling from your PC needs Remote for Android 1.9 on your phone - update it there.";
                case "off": return "Calls from your PC aren't allowed on your phone. In Remote for Android: Settings > Messages on your PC > Let my PC start calls.";
                case "no-permission": return "Remote for Android doesn't have the Phone permission to start calls. Allow it in Remote for Android: Settings > Messages on your PC > Start phone calls.";
                case "not-connected": return said != null && said.Contains("Remote didn't answer") ? said : "Your phone didn't pick it up - is it connected? Nothing was dialled.";
                case "busy": return "Your phone is already in a call.";
                case "emergency": return "Call emergency numbers from the phone itself.";
                case "service-code": return "Service codes (like *#06#) can't be dialled from the PC - use the phone.";
                case "invalid": return "That isn't a number the phone can call" + (said != null ? " (" + Fmt.OneLine(said, 80).TrimEnd('.') + ")" : "") + ".";
                case "no-call": return "No call is going on on the phone.";
                default: return "The phone didn't start the call" + (said != null ? ": " + Fmt.OneLine(said, 100).TrimEnd('.') : "") + ".";
            }
        }
        public static string ProblemTitle(string kind)
        {
            switch (kind)
            {
                case "remote-old": return "Update Hallow Remote";
                case "phone-old": case "too-old": return "Update the phone app";
                case "off": case "no-permission": return "Not allowed on your phone";
                case "not-connected": return "Phone not connected";
                case "emergency": return "Not from the PC";
                case "service-code": return "Not from the PC";
                case "invalid": return "Not a phone number";
                case "busy": return "Your phone is busy";
                default: return "The phone refused";
            }
        }
        void Fail(PcCall call, string kind, string said)
        {
            call.Stage = "failed"; call.Problem = Problems.Contains(kind) ? kind : "failed"; call.Error = ProblemWords(call.Problem, said);
            if (!DialPadOpen) Message = "The call didn't start: " + call.Error;
        }
        public void EndCall()
        {
            var call = Outgoing; if (call == null || !call.Live || call.Stage == "ending") return;
            if (!Status.EndCall) { call.EndError = "Ending a call from your PC needs Remote for Android 1.9 - end it on the phone."; Fire(); return; }
            var before = call.Stage; call.Stage = "ending"; call.EndAt = Now(); call.EndError = null; Fire();
            Background(() =>
            {
                var r = Link.EndCall();
                OnUi(() =>
                {
                    if (Outgoing != call || call.Stage != "ending") return;
                    if (r.Ok) call.EndJobId = J.Str(J.Obj(r.Json), "jobId", "id");
                    else { call.Stage = before; call.EndError = r.NoAnswer ? "Hallow Remote didn't answer - end the call on the phone." : r.Unknown ? "Ending a call from here needs Hallow Remote 1.32 - end it on the phone." : "Not ended: " + Fmt.OneLine(r.Text, 120); }
                    Fire();
                });
            }, "end call");
        }
        // msg-watch: the phone's answer to our dial / end-call
        void OnDialEvent(string kind, Dictionary<string, object> e)
        {
            var call = Outgoing; if (call == null) return;
            var rid = J.Str(e, "requestId"); var job = J.Str(e, "jobId", "id");
            var ok = J.Bool(e, "ok") ?? ((J.Str(e, "status") ?? "").ToLowerInvariant() != "refused");
            var reason = (J.Str(e, "reason") ?? "").ToLowerInvariant(); var said = J.Str(e, "error");
            if (kind == "dial")
            {
                if (!(rid != null && rid == call.RequestId || rid == null && job != null && job == call.JobId)) return;
                if (ok) { if (call.Stage == "asking" || call.Stage == "waiting") call.Stage = "calling"; }
                else if (call.Live) Fail(call, reason.Length > 0 ? reason : "failed", said);
                return;
            }
            // end-call
            if (call.EndJobId != null && job != null && job != call.EndJobId && call.Stage != "ending") return;
            if (!call.Live) return;
            if (ok || reason == "no-call") { call.Stage = "ended"; call.EndError = null; }
            else { call.Stage = call.OffHook || call.Stage == "ending" ? "calling" : call.Stage; call.EndError = "Not ended: " + ProblemWords(reason, said); }
        }
        // the phone's own call state: off the hook = the call is on; idle afterwards = it ended (on the phone or the other side)
        void OnDialCallState(CallInfo c)
        {
            var call = Outgoing; if (call == null || c == null || !call.Live) return;
            if (c.State == "offhook" || c.State == "active" || c.State == "dialing") { call.OffHook = true; if (call.Stage == "waiting" || call.Stage == "asking") call.Stage = "calling"; }
            else if ((c.State == "idle" || c.State == "ended" || c.State == "disconnected") && (call.OffHook || call.Stage == "ending")) call.Stage = "ended";
        }
        // a dial the phone never answered, or an End call it never confirmed
        void CheckDial()
        {
            var call = Outgoing; if (call == null) return;
            var now = Now();
            if ((call.Stage == "asking" || call.Stage == "waiting") && now - call.At > DialTimeout) { Fail(call, "not-connected", null); Fire(); }
            else if (call.Stage == "ending" && now - call.EndAt > EndTimeout) { call.Stage = "calling"; call.EndError = "The phone didn't confirm it - end the call on the phone."; Fire(); }
        }
        public bool CallingNow { get { return Outgoing != null && Outgoing.Live; } }
        // the words under "Calling ..." for each stage
        public static string StageWords(PcCall c)
        {
            switch (c.Stage)
            {
                case "asking": return "Asking your phone...";
                case "waiting": return "Waiting for your phone to start it...";
                case "calling": return "On your phone - talk there or on its headset.";
                case "ending": return "Ending the call...";
                case "ended": return "Call ended.";
                default: return c.Error ?? "The call didn't start.";
            }
        }
    }

    // ================================================================ icons: the handset (Hallow Phone's own, drawn on 24 x 24), the dial pad,
    // and Font Awesome Free 7.3.1's delete-left and paste (the same data the family's Android apps ship - CC BY 4.0)
    public static partial class Icons
    {
        const string Box24 = "M0 0L0 0M24 24L24 24";
        const string Handset = "M7 3h-2.5a1.5 1.5 0 0 0-1.5 1.5C3 13.6 10.4 21 19.5 21a1.5 1.5 0 0 0 1.5-1.5V17a1.5 1.5 0 0 0-1.2-1.47l-3.2-.64a1.5 1.5 0 0 0-1.36.41l-1.6 1.6a13 13 0 0 1-5.84-5.84l1.6-1.6a1.5 1.5 0 0 0 .41-1.36L8.47 4.2A1.5 1.5 0 0 0 7 3z";
        static string Dot(double x, double y) { const double r = 1.9; return string.Format(CultureInfo.InvariantCulture, "M{0} {1}a{2} {2} 0 1 0 {3} 0a{2} {2} 0 1 0 {4} 0z", x - r, y, r, 2 * r, -2 * r); }
        static Icons()
        {
            Data["phone"] = Box24 + Handset;
            Data["dialpad"] = Box24 + string.Concat(new[] { 6.0, 12, 18 }.SelectMany(x => new[] { 3.5, 9, 14.5 }.Select(y => Dot(x, y)))) + Dot(12, 20);
            Data["delete-left"] = "M0 0L0 0M640 512L640 512M576 128c0-35.3-28.7-64-64-64L205.3 64c-17 0-33.3 6.7-45.3 18.7L9.4 233.4c-6 6-9.4 14.1-9.4 22.6s3.4 16.6 9.4 22.6L160 429.3c12 12 28.3 18.7 45.3 18.7L512 448c35.3 0 64-28.7 64-64l0-256zM284.1 188.1c9.4-9.4 24.6-9.4 33.9 0l33.9 33.9 33.9-33.9c9.4-9.4 24.6-9.4 33.9 0s9.4 24.6 0 33.9l-33.9 33.9 33.9 33.9c9.4 9.4 9.4 24.6 0 33.9s-24.6 9.4-33.9 0l-33.9-33.9-33.9 33.9c-9.4 9.4-24.6 9.4-33.9 0s-9.4-24.6 0-33.9l33.9-33.9-33.9-33.9c-9.4-9.4-9.4-24.6 0-33.9z";
            Data["paste"] = "M0 0L0 0M512 512L512 512M64 0C28.7 0 0 28.7 0 64L0 384c0 35.3 28.7 64 64 64l112 0 0-224c0-61.9 50.1-112 112-112l64 0 0-48c0-35.3-28.7-64-64-64L64 0zM248 112l-144 0c-13.3 0-24-10.7-24-24s10.7-24 24-24l144 0c13.3 0 24 10.7 24 24s-10.7 24-24 24zm40 48c-35.3 0-64 28.7-64 64l0 224c0 35.3 28.7 64 64 64l160 0c35.3 0 64-28.7 64-64l0-165.5c0-17-6.7-33.3-18.7-45.3l-58.5-58.5c-12-12-28.3-18.7-45.3-18.7L288 160z";
            // hang up: the handset lying down (turned 135 degrees), in the same 24 x 24 box
            Data["phone-end"] = Data["phone"];
            var turned = Geometry.Parse(Handset).Clone(); turned.Transform = new RotateTransform(135, 12, 12);
            var end = new GeometryGroup(); end.Children.Add(turned); end.Children.Add(Geometry.Parse(Box24)); end.Freeze();
            cache["phone-end"] = end;
            Labels["Call"] = "phone"; Labels["Call again"] = "phone"; Labels["End call"] = "phone-end"; Labels["Paste"] = "paste"; Labels["Delete"] = "delete-left"; Labels["Dial pad"] = "dialpad";
            Add13();   // 1.3 (Schedule13.cs)
            Add14();   // 1.4 (Answer14.cs)
            Add15();   // 1.5 (Picture15.cs)
        }
    }

    // ================================================================ the dial pad's card (its small window is DialWindow; --snap draws the card)
    public static class DialPad
    {
        static readonly string[][] Keys = { new[] { "1", "" }, new[] { "2", "ABC" }, new[] { "3", "DEF" }, new[] { "4", "GHI" }, new[] { "5", "JKL" }, new[] { "6", "MNO" },
            new[] { "7", "PQRS" }, new[] { "8", "TUV" }, new[] { "9", "WXYZ" }, new[] { "*", "" }, new[] { "0", "+" }, new[] { "#", "" } };
        public const double Width = 320;
        static Brush Red { get { return Pal.B(Look.IsLight ? Look.LRed : "#C8414B"); } }
        static Brush Amber { get { return Pal.B("#FFB060"); } }
        static Brush Green { get { return Pal.B(Look.IsLight ? "#1B7A44" : "#6ED28C"); } }
        static TextBlock T(string text, double size, string brush, FontWeight w) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brush), FontWeight = w, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap }; }
        static TextBlock W(string text, string brush, double size) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brush), TextWrapping = TextWrapping.Wrap }; }
        static void AName(UIElement e, string n) { System.Windows.Automation.AutomationProperties.SetName(e, n); }
        public static Button RedButton(string label, string tip, Action click)
        {
            var b = new Button { Content = label, Style = Ui.St("Btn"), Padding = new Thickness(16, 8, 16, 8), Background = Red, BorderBrush = Red, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, ToolTip = tip };
            b.Click += (s, e) => { if (click != null) click(); }; AName(b, label); return b;
        }
        public static Button GreenButton(string label, string tip, Action click)
        {
            var g = Look.IsLight ? "#1B7A44" : "#2E8B57";
            var b = new Button { Content = label, Style = Ui.St("Btn"), Padding = new Thickness(18, 8, 18, 8), Background = Pal.B(g), BorderBrush = Pal.B(g), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, ToolTip = tip };
            b.Click += (s, e) => { if (click != null) click(); }; AName(b, label); return b;
        }

        // box: the number box (kept by the window across redraws); close: the window's Close
        public static FrameworkElement Build(Controller c, TextBox box, Action close)
        {
            var sp = new StackPanel { Width = Width - 32 };
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12) };
            var x = Ui.IconBtn("x", "Close (Esc)", close); x.Padding = new Thickness(7, 5, 7, 5); AName(x, "Close"); DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
            var hi = Icons.Make("phone", 15, Ui.Res("Muted")); hi.VerticalAlignment = VerticalAlignment.Center; hi.Margin = new Thickness(0, 0, 9, 0); DockPanel.SetDock(hi, Dock.Left); head.Children.Add(hi);
            var ht = T("Call from your phone", 14, "Text", FontWeights.SemiBold); ht.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ht);
            sp.Children.Add(head);
            if (c.Outgoing != null) Calling(c, sp); else Pad(c, sp, box);
            return new Border { Child = sp, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(16), Padding = new Thickness(16, 12, 16, 16), Width = Width, BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1) };
        }
        static void Pad(Controller c, StackPanel sp, TextBox box)
        {
            string kind; var blocked = c.CallBlocked(out kind);
            if (blocked != null) sp.Children.Add(Problem(Controller.ProblemTitle(kind), blocked, kind == "not-connected" ? "mobile-screen" : kind == "off" ? "lock" : "download"));
            // the number
            box.Style = Ui.St("Field"); box.FontSize = 18; box.HorizontalContentAlignment = HorizontalAlignment.Center; box.MaxLength = 60; AName(box, "Phone number");
            if (box.Text != c.DialNumber) box.Text = c.DialNumber;
            var row = new DockPanel();
            var del = Ui.IconBtn("Delete", "Delete the last digit", c.DialBack); del.Margin = new Thickness(6, 0, 0, 0); AName(del, "Delete"); DockPanel.SetDock(del, Dock.Right); row.Children.Add(del);
            var g = new Grid(); g.Children.Add(box);
            var ph = T("Number", 14, "Muted", FontWeights.Normal); ph.HorizontalAlignment = HorizontalAlignment.Center; ph.VerticalAlignment = VerticalAlignment.Center; ph.IsHitTestVisible = false;
            ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; box.TextChanged += (s, e) => ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            g.Children.Add(ph); row.Children.Add(g);
            sp.Children.Add(row);
            // who it is (a conversation with that number), or why not
            string cleaned, reason; var why = c.DialNumber.Trim().Length == 0 ? null : DialRules.Check(c.DialNumber, out cleaned, out reason);
            var who = c.DialNumber.Trim().Length >= 3 ? c.ContactFor(DialRules.Clean(c.DialNumber)) : null;
            TextBlock line;
            if (c.DialNote != null) { line = W(c.DialNote, "Text", 11.5); line.Foreground = c.DialNoteKind == "emergency" || c.DialNoteKind == "service-code" || c.DialNoteKind == "invalid" ? Red : Amber; }
            else if (why != null && (c.DialNumber.Trim().Length >= 3 || DialRules.Clean(c.DialNumber) == null)) { line = W(why + ".", "Muted", 11.5); if (DialRules.IsEmergency(DialRules.Clean(c.DialNumber) ?? "")) line.Foreground = Red; }
            else if (who != null) line = W(who.Title, "Text", 12);
            else line = W(" ", "Muted", 11.5);
            line.TextAlignment = TextAlignment.Center; line.Margin = new Thickness(0, 6, 0, 8); line.MinHeight = 16;
            sp.Children.Add(line);
            // the keys
            var keys = new UniformGridish(3);
            foreach (var k in Keys)
            {
                var kk = k[0];
                var kb = new Button { Style = Ui.St("Ghost"), Height = 48, Margin = new Thickness(3), Padding = new Thickness(0), ToolTip = null, Focusable = false };
                var ks = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var big = T(kk, 19, "Text", FontWeights.SemiBold); big.HorizontalAlignment = HorizontalAlignment.Center; ks.Children.Add(big);
                var small = T(k[1].Length > 0 ? k[1] : " ", 8.5, "Muted", FontWeights.SemiBold); small.HorizontalAlignment = HorizontalAlignment.Center; small.Margin = new Thickness(0, -2, 0, 0); ks.Children.Add(small);
                kb.Content = ks; AName(kb, kk);
                kb.Click += (s, e) => c.DialKey(kk);
                if (kk == "0") kb.MouseRightButtonUp += (s, e) => c.DialKey("+");
                keys.Add(kb);
            }
            sp.Children.Add(keys.Panel);
            // the SIM, when the phone has two
            if (c.Status.Sims.Count >= 2)
            {
                var sr = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                var sl = T("SIM", 11.5, "Muted", FontWeights.SemiBold); sl.VerticalAlignment = VerticalAlignment.Center; sl.Margin = new Thickness(2, 0, 10, 0); DockPanel.SetDock(sl, Dock.Left); sr.Children.Add(sl);
                var cb = new ComboBox { Style = Ui.St("Combo") }; AName(cb, "SIM");
                cb.Items.Add(new ComboBoxItem { Content = "The phone's default", Tag = -1 });
                foreach (var s in c.Status.Sims) cb.Items.Add(new ComboBoxItem { Content = s.Label, Tag = s.Slot });
                cb.SelectedIndex = c.DialSim.HasValue ? Math.Max(0, c.Status.Sims.FindIndex(s => s.Slot == c.DialSim.Value) + 1) : 0;
                cb.SelectionChanged += (s, e) => { var it = cb.SelectedItem as ComboBoxItem; c.DialSim = it == null || (int)it.Tag < 0 ? (int?)null : (int)it.Tag; };
                sr.Children.Add(cb);
                sp.Children.Add(sr);
            }
            // Paste and Call
            var act = new DockPanel { Margin = new Thickness(0, 14, 0, 0) };
            var paste = Ui.Ghost("Paste", "Paste a number from the clipboard", () => c.DialPaste()); DockPanel.SetDock(paste, Dock.Left); act.Children.Add(paste);
            var call = GreenButton("Call", "Your phone calls this number (Enter)", () => c.StartCall(c.DialNumber, who != null ? who.Name : null, c.DialSim));
            call.HorizontalAlignment = HorizontalAlignment.Right; call.IsEnabled = blocked == null && c.DialNumber.Trim().Length > 0 && !(DialRules.IsEmergency(DialRules.Clean(c.DialNumber) ?? "") || DialRules.IsServiceCode(DialRules.Clean(c.DialNumber) ?? ""));   // never offered for an emergency number or a code
            act.Children.Add(call);
            sp.Children.Add(act);
            var note = W("The call runs on your phone: you talk there or on its headset. Emergency numbers: call them from the phone itself.", "Muted", 10.5); note.Margin = new Thickness(0, 12, 0, 0);
            sp.Children.Add(note);
        }
        static Border Problem(string title, string text, string icon)
        {
            var dp = new DockPanel();
            var ic = Icons.Make(icon, 13, Amber); ic.VerticalAlignment = VerticalAlignment.Top; ic.Margin = new Thickness(0, 2, 9, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            var st = new StackPanel(); st.Children.Add(T(title, 12, "Text", FontWeights.SemiBold));
            var t = W(text, "Muted", 11); t.Margin = new Thickness(0, 2, 0, 0); st.Children.Add(t);
            dp.Children.Add(st);
            return new Border { Child = dp, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(12), Padding = new Thickness(10, 8, 10, 9), Margin = new Thickness(0, 0, 0, 10) };
        }
        static void Calling(Controller c, StackPanel sp)
        {
            var call = c.Outgoing; var conv = c.ContactFor(call.Number);
            var av = MainWindow.Avatar(call.Name ?? "#", conv != null ? conv.Photo : null, 64, Photos.ConvOwner(conv)); av.HorizontalAlignment = HorizontalAlignment.Center; av.Margin = new Thickness(0, 6, 0, 12); sp.Children.Add(av);
            var title = call.Live ? "Calling " + call.Who + "..." : call.Stage == "ended" ? call.Who : "Didn't call " + call.Who;
            var tt = T(title, 16, "Text", FontWeights.SemiBold); tt.HorizontalAlignment = HorizontalAlignment.Center; tt.ToolTip = title; sp.Children.Add(tt);
            var sub = (call.Live ? "on your phone" : "") + (call.Name != null ? (call.Live ? " · " : "") + (call.Shown ?? call.Number) : "") + (call.SimLabel != null ? " · " + call.SimLabel : "");
            if (sub.Length > 0) { var s = T(sub, 11.5, "Muted", FontWeights.Normal); s.HorizontalAlignment = HorizontalAlignment.Center; s.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(s); }
            var stage = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 0) };
            if (call.Stage == "failed") sp.Children.Add(new Border { Height = 4 });
            else
            {
                var dot = new Ellipse { Width = 7, Height = 7, Fill = call.Stage == "calling" ? Green : call.Stage == "ended" ? Ui.Res("Muted") : Amber, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
                stage.Children.Add(dot);
                var sw = T(Controller.StageWords(call), 11.5, "Text", FontWeights.Normal); stage.Children.Add(sw);
                sp.Children.Add(stage);
            }
            if (call.Stage == "failed") sp.Children.Add(Problem(Controller.ProblemTitle(call.Problem), call.Error, call.Problem == "emergency" || call.Problem == "service-code" ? "circle-xmark" : call.Problem == "not-connected" ? "mobile-screen" : call.Problem == "off" || call.Problem == "no-permission" ? "lock" : call.Problem == "remote-old" || call.Problem == "phone-old" ? "download" : "triangle-exclamation"));
            if (call.EndError != null) { var ee = W(call.EndError, "Text", 11.5); ee.Foreground = Amber; ee.TextAlignment = TextAlignment.Center; ee.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(ee); }
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 4) };
            if (call.Live)
            {
                var end = RedButton("End call", c.Status.EndCall ? "Ends the call on your phone" : "End it on the phone (needs Remote for Android 1.9 to end it from here)", c.EndCall);
                end.IsEnabled = call.Stage != "ending" && c.Status.EndCall; row.Children.Add(end);
            }
            else
            {
                var again = Ui.Btn("Call again", null, () => { var n = call.Shown ?? call.Number; var nm = call.Name; var sim = call.Sim; c.Outgoing = null; c.StartCall(n, nm, sim); }); again.Margin = new Thickness(0, 0, 8, 0);
                again.IsEnabled = call.Problem != "emergency" && call.Problem != "service-code" && call.Problem != "invalid"; row.Children.Add(again);
                row.Children.Add(Ui.Ghost("Dial pad", "Back to the dial pad", () => { c.Outgoing = null; c.OpenDialPad(null); }));
            }
            sp.Children.Add(row);
            if (call.Live && !c.Status.EndCall) { var h = W("End it on the phone.", "Muted", 11); h.TextAlignment = TextAlignment.Center; sp.Children.Add(h); }
        }
        // three columns of equal width (UniformGrid without the extra assembly reference)
        class UniformGridish
        {
            public readonly Grid Panel = new Grid(); readonly int cols; int n;
            public UniformGridish(int c) { cols = c; for (int i = 0; i < c; i++) Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); }
            public void Add(UIElement e)
            {
                int r = n / cols, col = n % cols; n++;
                while (Panel.RowDefinitions.Count <= r) Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Grid.SetRow(e, r); Grid.SetColumn(e, col); Panel.Children.Add(e);
            }
        }
    }

    // the dial pad's small window, beside the main one (never in --snap or the tests: they draw DialPad.Build)
    public class DialWindow : Window
    {
        readonly Controller C; readonly TextBox box = new TextBox(); public bool Closing2;
        public DialWindow(Controller c, Window owner)
        {
            C = c; Title = "Call from your phone - Hallow Messages"; SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false;
            if (owner != null && owner.IsVisible) { Owner = owner; WindowStartupLocation = WindowStartupLocation.CenterOwner; } else WindowStartupLocation = WindowStartupLocation.CenterScreen;
            box.TextChanged += (s, e) => { if (box.Text != C.DialNumber) C.SetDialNumber(box.Text); };
            box.PreviewKeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; C.StartCall(C.DialNumber, null, C.DialSim); } };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { e.Handled = true; Close(); }
                else if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && !box.IsKeyboardFocusWithin) { e.Handled = true; C.DialPaste(); }
            };
            Closed += (s, e) => { if (!Closing2) C.CloseDialPad(); };
            Refresh();
            Loaded += (s, e) => { if (C.Outgoing == null) { box.Focus(); box.CaretIndex = box.Text.Length; } };
        }
        public void Refresh()
        {
            Ui.Prepare(this);
            var focus = box.IsKeyboardFocusWithin; var caret = box.CaretIndex;
            if (box.Parent is Panel) ((Panel)box.Parent).Children.Remove(box);
            Content = new Border { Padding = new Thickness(0), Child = DialPad.Build(C, box, Close) };
            if (focus && box.Parent != null) Dispatcher.BeginInvoke(new Action(() => { box.Focus(); box.CaretIndex = Math.Min(caret, box.Text.Length); }), System.Windows.Threading.DispatcherPriority.Input);
        }
    }

    public partial class MainWindow
    {
        DialWindow dialWin;
        // the dial pad's window follows the controller (opened by Call / Dial pad, closed by its Close or Esc)
        void SyncDialWindow()
        {
            if (C.Inline) return;
            if (C.DialPadOpen && dialWin == null) { dialWin = new DialWindow(C, IsVisible ? this : null); dialWin.Closed += (s, e) => dialWin = null; dialWin.Show(); }
            else if (!C.DialPadOpen && dialWin != null) { var w = dialWin; dialWin = null; w.Closing2 = true; w.Close(); }
            else if (dialWin != null) dialWin.Refresh();
        }
        // a conversation's Call button: one person only (a group can't be called)
        Button CallButton(Conversation c, string tipName)
        {
            var b = Ui.IconBtn("Call", "Call " + tipName + " from your phone", () => CallTo(c)); AName(b, "Call " + tipName);
            return b;
        }
        void CallTo(Conversation c)
        {
            if (c == null || c.Group || c.Addresses.Count != 1) return;
            var n = c.Addresses[0];
            C.OpenDialPad(n);
            C.StartCall(n, !string.IsNullOrWhiteSpace(c.Name) ? c.Name : null, C.DialSim);
        }
        // Settings: what Call from PC is, and whether it works now
        UIElement CallsCard()
        {
            var sp = new StackPanel(); sp.Children.Add(Ui.Label("Calls from your PC"));
            sp.Children.Add(Wrap("Call a number from your phone: Call on a conversation (or on a contact under New message), or the dial pad (Ctrl+D). Your phone places the call in its own phone app - you talk on the phone or its headset, and End call here ends it.", "Text"));
            string kind; var why = C.CallBlocked(out kind);
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var dot = new Ellipse { Width = 7, Height = 7, Fill = why == null ? Green : Amber, Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
            row.Children.Add(WrapMuted(why ?? "Ready - your phone allows calls from this PC" + (C.Status.Sims.Count >= 2 ? " (" + C.Status.Sims.Count + " SIMs: pick one on the dial pad)." : ".")));
            sp.Children.Add(row);
            var em = WrapMuted("Emergency numbers are never dialled from the PC - call them from the phone itself. Service codes (like *#06#) aren't either."); em.Margin = new Thickness(0, 8, 0, 0); sp.Children.Add(em);
            var b = Ui.Ghost("Dial pad", "Call a number from your phone (Ctrl+D)", () => C.OpenDialPad(null)); b.HorizontalAlignment = HorizontalAlignment.Left; b.Margin = new Thickness(-10, 8, 0, 0); sp.Children.Add(b);
            return sp;
        }
        // the bar while a call from here goes on (whichever page is shown)
        Border CallingBar()
        {
            var call = C.Outgoing;
            var g = new DockPanel();
            var right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var show = Ui.Ghost("Dial pad", "Show the call's window", () => C.OpenDialPad(null)); show.Margin = new Thickness(0, 0, 8, 0); right.Children.Add(show);
            var end = DialPad.RedButton("End call", C.Status.EndCall ? "Ends the call on your phone" : "End it on the phone", C.EndCall); end.Padding = new Thickness(14, 6, 14, 6); end.IsEnabled = call.Stage != "ending" && C.Status.EndCall; right.Children.Add(end);
            DockPanel.SetDock(right, Dock.Right); g.Children.Add(right);
            var ic = Ic("phone", 15, Green); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(T("Calling " + call.Who + "... on your phone", 13, "Text", FontWeights.SemiBold));
            sp.Children.Add(Muted(call.EndError ?? Controller.StageWords(call)));
            g.Children.Add(sp);
            return new Border { Child = g, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(16), Margin = new Thickness(12, 12, 12, 0), Padding = new Thickness(16, 8, 12, 8) };
        }
    }
}
