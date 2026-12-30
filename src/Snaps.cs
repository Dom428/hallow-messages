// Hallow Messages - "--snap <folder>": every screen drawn to PNGs in dark and light, at 1100 and 600 px wide (600 = a narrow window:
// the list or the conversation), from the made-up phone in Demo.cs (an in-process stand-in: nothing is asked, nothing is sent,
// nothing is saved, no pipe, no tray icon, no notice on the screen). The drawn MMS picture goes to <folder>\demo.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static string pic;
        public static void All(Application app, string dir)
        {
            Directory.CreateDirectory(dir);
            pic = new DemoRemote().MakeImage(Path.Combine(dir, "demo"));
            AskSpec asked = null;
            Ask.Answer = s => { asked = s; return false; };   // dialogs are captured and drawn on purpose below, never shown
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Accent.Hex = Accent.Own; Program.LoadTheme(app);
                var look = light ? "light" : "dark";
                foreach (var wide in new[] { 1100, 600 })
                {
                    bool narrow = wide < MainWindow.NarrowBelow;
                    double h = wide == 1100 ? 760 : 700; var tag = look + "-" + wide;
                    Controller c; MainWindow w; DemoRemote r;
                    // the conversation list and a conversation with a picture and a link
                    Make(wide, null, out c, out w, out r);
                    if (narrow) { Save(w, dir, "list-" + tag, wide, h); }
                    c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild();
                    Save(w, dir, "messages-" + tag, wide, h);
                    Done(w);
                    // a group conversation
                    Make(wide, null, out c, out w, out r);
                    c.OpenThread(c.Threads.First(t => t.Id == "t3")); w.Rebuild(); Save(w, dir, "group-" + tag, wide, h); Done(w);
                    // 1.1: the same group with an older phone app (no group replies yet - the box says why)
                    Make(wide, null, out c, out w, out r); r.GroupSend = false; c.Connect();
                    c.OpenThread(c.Threads.First(t => t.Id == "t3")); w.Rebuild(); Save(w, dir, "group-older-phone-" + tag, wide, h); Done(w);
                    // sending and failed (and the counter with a long text in the box)
                    Make(wide, null, out c, out w, out r);
                    c.OpenThread(c.Threads.First(t => t.Id == "t2"));
                    r.SendMode = "later"; c.SendText("On my way, see you in ten minutes");
                    r.SendMode = "fail"; c.SendText("Can you bring the spare helmet?");
                    w.Rebuild(); w.SetDraft("Also, do you still have the pump? Mine broke on the last ride and the shop is closed until Monday, so I'd borrow yours if that's OK."); w.Rebuild();
                    Save(w, dir, "compose-sending-failed-" + tag, wide, h);
                    Done(w);
                    // search across every text
                    Make(wide, null, out c, out w, out r);
                    w.SetSearch("route"); c.SetQuery("route"); w.Rebuild(); Save(w, dir, "search-" + tag, wide, h); Done(w);
                    // a new message
                    Make(wide, null, out c, out w, out r);
                    c.StartNew(); c.NewTo = "jor"; w.Rebuild(); Save(w, dir, "new-message-" + tag, wide, h); Done(w);
                    // phone notifications, one with its reply box open
                    Make(wide, null, out c, out w, out r);
                    w.Go("notifications"); w.OpenReply(c.Notices.First().Key); w.SetReply(c.Notices.First().Key, "Sure, I'm by the window");
                    Save(w, dir, "notifications-reply-" + tag, wide, h);
                    asked = null; c.ClearAll();
                    if (asked != null) { Ask.SnapOver(w, asked); Save(w, dir, "dialog-clear-all-" + tag, wide, h); }
                    Done(w);
                    // an incoming call: the bar in the window, and the corner notice
                    Make(wide, null, out c, out w, out r);
                    c.ApplyEvents(new List<Dictionary<string, object>> { new Dictionary<string, object> { { "kind", "call" }, { "state", "ringing" }, { "number", DemoRemote.Num(42) } } });
                    c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild();
                    Save(w, dir, "call-" + tag, wide, h);
                    Done(w);
                    if (!narrow)
                    {
                        SaveCard(dir, "toast-call-" + look, Toasts.CallCard("Alex Rivera", null, null, null));
                        SaveCard(dir, "toast-text-" + look, Toasts.TextCard("Hallow Messages", "2 new texts while you played", null, null));
                        // 1.1: the pop-ups - a stack (newest on top: a group text, a picture, two texts from one person), text hidden, and a
                        // group whose phone app is too old to reply to everyone
                        foreach (var kind in new[] { "popups", "popup-hidden-text", "popup-group-older-phone" })
                        {
                            Make(wide, null, out c, out w, out r);
                            if (kind == "popup-group-older-phone") { r.GroupSend = false; c.Connect(); }
                            if (kind == "popup-hidden-text") c.S.ShowPreview = false;
                            if (kind == "popups")
                            {
                                c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t2", DemoRemote.Num(17), "Are you still coming tonight?") });
                                c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t2", DemoRemote.Num(17), "I saved you a seat by the window") });
                                c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t1", DemoRemote.Num(42), "Sunrise from the top!", new Dictionary<string, object> { { "partId", "p7" }, { "mime", "image/png" }, { "size", 120000 } }) });
                            }
                            if (kind != "popup-group-older-phone" && kind != "popups") c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t1", DemoRemote.Num(42), "The code for the door is 4417") });
                            c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t3", DemoRemote.Num(31), "Ride moved to 9:30 because of the rain forecast - meet at the bakery") });
                            var stack = new StackPanel();
                            foreach (var p in c.Popups) { var box = new TextBox(); if (kind == "popups" && p == c.Popups[0]) box.Text = "Count me in, see you there"; stack.Children.Add(Toasts.PopupCard(c, p, box)); }
                            SaveCard(dir, kind + "-" + look, stack);
                            Done(w);
                        }
                    }
                    // 1.2: Call from PC - the window while the phone calls (the bar with End call), on a conversation with its Call button
                    Make(wide, null, out c, out w, out r);
                    c.OpenThread(c.Threads.First(t => t.Id == "t1"));
                    c.StartCall(DemoRemote.Num(42), "Alex Rivera", null); c.WatchOnce(0); w.Rebuild();
                    Save(w, dir, "calling-bar-" + tag, wide, h);
                    Done(w);
                    // ...and a contact's Call button under New message
                    Make(wide, null, out c, out w, out r);
                    c.StartNew(); c.NewTo = "a"; w.Rebuild(); Save(w, dir, "new-message-call-" + tag, wide, h); Done(w);
                    if (!narrow)
                    {
                        // the dial pad's small window: empty, a number that's a contact, two SIMs, an emergency number refused, each reason it can't
                        // call, and the call itself (asking, calling, ended, refused, not picked up)
                        foreach (var kind in new[] { "dialpad", "dialpad-contact", "dialpad-two-sims", "dialpad-emergency", "dialpad-service-code", "dialpad-remote-old", "dialpad-phone-old", "dialpad-not-allowed",
                            "dialpad-not-connected", "dialpad-no-clipboard", "call-waiting", "call-calling", "call-calling-sim", "call-ending", "call-ended", "call-refused-busy", "call-refused-permission", "call-not-picked-up", "call-no-end-call" })
                        {
                            Make(wide, null, out c, out w, out r);
                            var two = new object[] { new Dictionary<string, object> { { "slot", 0 }, { "label", "SIM 1 · Personal" } }, new Dictionary<string, object> { { "slot", 1 }, { "label", "SIM 2 · Work" } } };
                            if (kind == "dialpad-two-sims" || kind == "call-calling-sim") { r.Sims = two; c.Connect(); }
                            if (kind == "dialpad-remote-old") { r.Version = "1.31"; c.Connect(); }
                            if (kind == "dialpad-phone-old") { r.Dial = false; c.Connect(); }
                            if (kind == "dialpad-not-allowed") { r.DialOn = false; c.Connect(); }
                            if (kind == "dialpad-not-connected") { r.PhoneOnline = false; c.Connect(); }
                            if (kind == "call-no-end-call") { r.EndCallCap = false; c.Connect(); }
                            c.OpenDialPad(null);
                            if (kind == "dialpad-contact") c.SetDialNumber("+1 555-0142");
                            if (kind == "dialpad-two-sims") { c.SetDialNumber("555 0199"); c.DialSim = 1; }
                            if (kind == "dialpad-emergency") { c.SetDialNumber("911"); c.StartCall(c.DialNumber, null, null); }
                            if (kind == "dialpad-service-code") { c.SetDialNumber("*#06#"); c.StartCall(c.DialNumber, null, null); }
                            if (kind == "dialpad-remote-old" || kind == "dialpad-phone-old" || kind == "dialpad-not-allowed" || kind == "dialpad-not-connected") c.SetDialNumber("+1 555-0142");
                            if (kind == "dialpad-no-clipboard") { ((FakeShell)c.W.Shell).Clip = "See you at the gym"; c.DialPaste(); }
                            if (kind.StartsWith("call-"))
                            {
                                if (kind == "call-waiting") r.DialMode = "quiet";
                                if (kind == "call-refused-busy") r.DialMode = "refuse:busy";
                                if (kind == "call-refused-permission") r.DialMode = "refuse:no-permission";
                                if (kind == "call-not-picked-up") r.DialMode = "quiet";
                                c.StartCall(DemoRemote.Num(42), "Alex Rivera", kind == "call-calling-sim" ? (int?)1 : null); c.WatchOnce(0);
                                if (kind == "call-ending") c.Outgoing.Stage = "ending";   // End call pressed, the phone hasn't said yet
                                if (kind == "call-ended") { c.ApplyEvents(new List<Dictionary<string, object>> { new Dictionary<string, object> { { "kind", "call" }, { "state", "offhook" } }, new Dictionary<string, object> { { "kind", "call" }, { "state", "idle" } } }); }
                                if (kind == "call-not-picked-up") { var t0 = DemoRemote.Now; c.Now = () => t0.AddSeconds(50); c.CheckPending(); }
                            }
                            SaveCard(dir, kind + "-" + look, DialPad.Build(c, new TextBox(), null));
                            Done(w);
                        }
                    }
                    // settings, and Forget everything
                    Make(wide, null, out c, out w, out r);
                    w.Go("settings"); Save(w, dir, "settings-" + tag, wide, h); Save(w, dir, "settings-full-" + tag, wide, 0);
                    asked = null; c.Forget();
                    if (asked != null) { Ask.SnapOver(w, asked); Save(w, dir, "dialog-forget-" + tag, wide, h); }
                    Done(w);
                    All13(dir, look, tag, wide, h, narrow);   // 1.3: full history, scheduled texts, phone backups (Snaps13.cs)
                    All14(dir, look, tag, wide, h, narrow);   // 1.4: Answer calls on your PC (Snaps14.cs)
                    All15(dir, look, tag, wide, h, narrow);   // 1.5: a picture from this PC, your contacts in New message (Snaps15.cs)
                    All16(dir, look, tag, wide, h, narrow);   // 1.6: the phone type, their bubbles, a conversation the phone no longer lists (Snaps16.cs)
                    All17(dir, look, tag, wide, h, narrow);   // 1.7: contact photos from the shared in-memory cache (Snaps17.cs)
                    // 1.9: the smallest window (a call, a message and every page in the bar) and the narrowest one with the list and the conversation
                    if (narrow)
                    {
                        Make(560, null, out c, out w, out r); c.OpenThread(c.Threads.First(t => t.Id == "t2")); c.Say("Copied."); w.Rebuild();
                        Save(w, dir, "look19-smallest-" + look, w.MinWidth - 16, w.MinHeight - 39); w.Go("scheduled"); Save(w, dir, "look19-smallest-scheduled-" + look, w.MinWidth - 16, w.MinHeight - 39); Done(w);
                        Make(MainWindow.NarrowBelow, null, out c, out w, out r); c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild(); Save(w, dir, "look19-two-" + look, MainWindow.NarrowBelow - 16, 620); Done(w);
                    }
                    Ask.Answer = s => { asked = s; return false; };
                    // every state before there's anything to show
                    foreach (var st in new[] { "not-installed", "not-running", "too-old", "not-paired", "messages-off", "no-sms-permission", "checking" })
                    {
                        Make(wide, st, out c, out w, out r);
                        Save(w, dir, "state-" + st + "-" + tag, wide, h);
                        if (st == "not-running") { w.Go("notifications"); Save(w, dir, "state-not-running-notifications-" + tag, wide, h); }
                        Done(w);
                    }
                    // some permissions missing (no names, no notifications), and the phone away
                    Make(wide, "partial", out c, out w, out r);
                    Save(w, dir, "state-partial-permissions-" + tag, wide, h);
                    w.Go("notifications"); Save(w, dir, "state-notification-access-off-" + tag, wide, h); Done(w);
                    Make(wide, "offline", out c, out w, out r); c.OpenThread(c.Threads.First(t => t.Id == "t2")); w.Rebuild();
                    Save(w, dir, "state-phone-offline-" + tag, wide, h); Done(w);
                    Make(wide, "empty", out c, out w, out r); Save(w, dir, "state-no-texts-" + tag, wide, h);
                    w.Go("notifications"); Save(w, dir, "state-no-notifications-" + tag, wide, h); Done(w);
                    Make(wide, "lost", out c, out w, out r); Save(w, dir, "state-remote-stopped-" + tag, wide, h); Done(w);
                }
            }
        }
        static void Save(MainWindow w, string dir, string name, double wide, double h) { Snap.Save(w, Path.Combine(dir, name + ".png"), wide, h); }
        static void SaveCard(string dir, string name, FrameworkElement card)
        {
            var win = new Window { Content = new Border { Child = card, Padding = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, Background = new System.Windows.Media.SolidColorBrush(Look.IsLight ? System.Windows.Media.Color.FromRgb(0xC9, 0xD3, 0xDF) : System.Windows.Media.Color.FromRgb(0x2B, 0x33, 0x40)) } };   // a plain desktop behind
            Ui.Prepare(win);
            Snap.Save(win, Path.Combine(dir, name + ".png"), 420, 0);
            win.Close();
        }
        static void Make(double wide, string state, out Controller c, out MainWindow w, out DemoRemote r)
        {
            r = new DemoRemote { MmsFile = pic };
            switch (state)
            {
                case "not-installed": r.Running = false; r.IsInstalled = false; break;
                case "not-running": r.Running = false; break;
                case "too-old": r.Version = "1.30"; break;
                case "not-paired": r.Paired = false; break;
                case "messages-off": r.MessagesOn = false; break;
                case "no-sms-permission": r.CanRead = false; break;
                case "partial": r.Contacts = false; r.NoticeAccess = false; break;
                case "offline": r.PhoneOnline = false; break;
                case "empty": r.ClearAll(); break;
            }
            c = new Controller(new World { Remote = r, Games = new FakeGames(), Shell = new FakeShell(), Audio = FakeAudio.Pc("Pixel 9", false) }, new MessagesSettings(), new LocalState(), true, true);
            c.Now = () => DemoRemote.Now;
            if (state != "checking") c.Connect();
            if (state == "lost") { r.Running = false; c.Connect(); }
            w = new MainWindow(c) { Width = wide }; c.Win = w; w.Rebuild();
        }
        static void Done(MainWindow w) { w.ClosingForQuit = true; w.Close(); }
    }
}
