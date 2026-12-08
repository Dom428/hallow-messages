// Hallow Messages 1.4 - the made-up phone's side of Hallow Remote 1.35's Answer calls on your PC (for --snap and the tests): msg-status's
// answerV / answer / answerSwitch / answerOn / callAudio / pcName / phone.name, msg-answer-call and msg-call-audio, and the phone's answers
// (an "answer-call" / "call-audio" event, then the call off the hook with where its sound is). Shaped like Hallow Remote 1.35's
// (src\Answer135.cs there). Nothing here answers, routes or reads anything real.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowMessages
{
    public partial class DemoRemote
    {
        // the phone's 1.12 capabilities: answer (it knows the job), its "Answer calls on my PC" switch, its Answer phone calls permission, callAudio
        public bool AnswerCap = true, AnswerSwitch = true, AnswerPerm = true, CallAudioCap = true;
        public bool Ringing = true;               // whether a call rings on the made-up phone now
        public string AnswerMode = "ok";          // ok (answered: an event, then off the hook) / refuse:<reason> / quiet (never answers)
        public string AnswerRoute = "pc";         // where the phone says the sound went: pc / phone / phone-decides
        public string AudioMode = "ok";           // Move audio: ok / refuse:<reason> / quiet
        public string PhoneName = "Pixel 9";
        int answerJobs;

        bool At135(Version v) { return v != null && v >= new Version(1, 35); }
        void Status14(Dictionary<string, object> st, Version v)
        {
            if (!At135(v)) return;
            st["answerV"] = 1; st["answer"] = AnswerCap; st["answerSwitch"] = AnswerCap && AnswerSwitch; st["answerOn"] = AnswerCap && AnswerSwitch && AnswerPerm;
            st["callAudio"] = CallAudioCap; st["pcName"] = "DESK-PC";
            st["phone"] = new Dictionary<string, object> { { "name", PhoneName }, { "connected", PhoneOnline } };
        }
        public void PushCall(string state, string audio)
        {
            var c = new Dictionary<string, object> { { "state", state }, { "number", state == "ringing" ? Num(42) : null } };
            if (audio != null) c["audio"] = audio;
            Push(new Dictionary<string, object> { { "kind", "call" }, { "call", c } });
        }
        string Handle14(string cmd, string[] parts, Version v)
        {
            if (cmd != "msg-answer-call" && cmd != "msg-call-audio") return null;
            if (!At135(v)) return "error unknown command";
            if (!MessagesOn) return "error Messages are off in Hallow Remote - turn on Messages on its Phone app tab";
            var a = parts.Skip(1).Where(x => x.Length > 0).ToArray();
            var job = "a" + (++answerJobs);
            if (cmd == "msg-call-audio")
            {
                if (a.Length < 1 || a.Length > 2 || (a[0] != "pc" && a[0] != "phone")) return "error bad request";
                var rid2 = a.Length > 1 && a[1] != "-" ? a[1] : null;
                if (!CallAudioCap) return "error Moving a call's sound needs Hallow Remote for Android 1.12 or newer on your phone - update it there";
                if (AudioMode == "ok")
                {
                    var route = a[0] == "phone" ? "phone" : AnswerRoute == "phone-decides" ? "phone-decides" : "pc";
                    Push(new Dictionary<string, object> { { "kind", "call-audio" }, { "jobId", job }, { "requestId", rid2 }, { "ok", true }, { "status", "moved" }, { "to", a[0] }, { "route", route } });
                }
                else if (AudioMode.StartsWith("refuse:")) Push(new Dictionary<string, object> { { "kind", "call-audio" }, { "jobId", job }, { "requestId", rid2 }, { "ok", false }, { "status", "refused" }, { "to", a[0] }, { "reason", AudioMode.Substring(7) } });
                return Ok(new Dictionary<string, object> { { "jobId", job }, { "requestId", rid2 }, { "status", "queued" }, { "queued", true }, { "phoneConnected", PhoneOnline } });
            }
            if (a.Length > 2) return "error bad request";
            var rid = a.Length > 0 && a[0] != "-" ? a[0] : null;
            var audio = a.Length > 1 ? a[1] : "pc"; if (audio != "pc" && audio != "phone") return "error bad request";
            if (!AnswerCap) return "error Answering calls on your PC needs Hallow Remote for Android 1.12 or newer on your phone - update it there";
            if (!AnswerSwitch || !AnswerPerm) return "error Answering calls on your PC isn't allowed on your phone - in Hallow Remote for Android, Settings > Messages on your PC > Answer calls on my PC";
            if (!Ringing) return "error No call is ringing on your phone";
            if (AnswerMode == "ok")
            {
                var route = audio == "phone" ? "phone" : AnswerRoute;
                Push(new Dictionary<string, object> { { "kind", "answer-call" }, { "jobId", job }, { "requestId", rid }, { "ok", true }, { "status", "answered" }, { "route", route } });
                Ringing = false; PushCall("offhook", route == "pc" ? "pc" : route == "phone" ? "phone" : null);
            }
            else if (AnswerMode.StartsWith("refuse:")) Push(new Dictionary<string, object> { { "kind", "answer-call" }, { "jobId", job }, { "requestId", rid }, { "ok", false }, { "status", "refused" }, { "reason", AnswerMode.Substring(7) }, { "error", "The phone said no (" + AnswerMode.Substring(7) + ")" } });
            return Ok(new Dictionary<string, object> { { "jobId", job }, { "requestId", rid }, { "status", "queued" }, { "queued", true }, { "phoneConnected", PhoneOnline } });
        }
    }
}
