// Hallow Messages 1.4 - the new screens for --snap: the incoming-call bar and corner notice with Answer, a call answered here (answering,
// the sound on this PC, muted, moved to the phone, no Bluetooth link so the sound stays on the phone, the phone refusing, ended), and
// Settings > Calls on this PC (ready, steps to do, an older Remote, two hands-free devices). The made-up phone (Demo14.cs) and made-up
// audio devices (FakeAudio) only - Windows' real audio devices are never touched.
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static void Ring(Controller c, DemoRemote r) { r.Ringing = true; c.ApplyEvents(new List<Dictionary<string, object>> { new Dictionary<string, object> { { "kind", "call" }, { "state", "ringing" }, { "number", DemoRemote.Num(42) } } }); }
        static void Answered(Controller c, DemoRemote r) { Ring(c, r); c.AnswerCall(); c.WatchOnce(0); if (c.InCall != null && c.InCall.Stage == "active") c.InCall.ActiveAt = c.Now().AddSeconds(-192); }
        static void All14(string dir, string look, string tag, double wide, double h, bool narrow)
        {
            Controller c; MainWindow w; DemoRemote r;
            HandsFreeSession.ConnectWaitMs = 0;
            if (!narrow) SaveCard(dir, "toast-call-answer-" + look, Toasts.CallCard("Alex Rivera", () => { }, null, null, null));
            // ringing, with Answer
            Make(wide, null, out c, out w, out r); Ring(c, r); c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild();
            Save(w, dir, "call-answer-" + tag, wide, h); Done(w);
            // answering (the phone hasn't said yet)
            Make(wide, null, out c, out w, out r); r.AnswerMode = "quiet"; Ring(c, r); c.AnswerCall(); c.WatchOnce(0); w.Rebuild();
            Save(w, dir, "incall-answering-" + tag, wide, h); Done(w);
            // on the call, the sound on this PC; muted; moved to the phone; ended
            Make(wide, null, out c, out w, out r); Answered(c, r); c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild();
            Save(w, dir, "incall-pc-" + tag, wide, h);
            c.ToggleMute(); w.Rebuild(); Save(w, dir, "incall-muted-" + tag, wide, h);
            c.MoveAudio("phone"); c.WatchOnce(0); w.Rebuild(); Save(w, dir, "incall-phone-" + tag, wide, h);
            r.PushCall("idle", null); c.WatchOnce(0); w.Rebuild(); Save(w, dir, "incall-ended-" + tag, wide, h); Done(w);
            // no hands-free link on this PC: answered, the sound stays on the phone
            Make(wide, null, out c, out w, out r); c.W.Audio = FakeAudio.Pc(null, false); Answered(c, r); w.Rebuild();
            Save(w, dir, "incall-no-bluetooth-" + tag, wide, h); Done(w);
            // the phone said no
            Make(wide, null, out c, out w, out r); r.AnswerMode = "refuse:no-permission"; Answered(c, r); w.Rebuild();
            Save(w, dir, "incall-refused-" + tag, wide, h); Done(w);
            // Settings > Calls on this PC
            Make(wide, null, out c, out w, out r); c.W.Audio = FakeAudio.Pc("Pixel 9", true); w.Go("settings");
            Save(w, dir, "settings-calls-ready-" + tag, wide, 0); Done(w);
            Make(wide, null, out c, out w, out r); c.W.Audio = FakeAudio.Pc(null, false); r.AnswerSwitch = false; c.Connect(); w.Go("settings");
            Save(w, dir, "settings-calls-setup-" + tag, wide, 0); Done(w);
            Make(wide, null, out c, out w, out r); r.Version = "1.34"; c.Connect(); w.Go("settings");
            Save(w, dir, "settings-calls-remote-old-" + tag, wide, 0); Done(w);
            Make(wide, null, out c, out w, out r); var two = FakeAudio.Pc("Galaxy S23", false); two.AddPhone("Work Phone", false); c.W.Audio = two; w.Go("settings");
            Save(w, dir, "settings-calls-several-" + tag, wide, 0); Done(w);
        }
    }
}
