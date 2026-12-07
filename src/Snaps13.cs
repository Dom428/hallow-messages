// Hallow Messages 1.3 - the new screens for --snap: Settings with full history (fetching, up to date, waiting for an update) and phone
// backups, search with operators over the history and a conversation opened at a result, the Scheduled page (waiting, late, sent, failed,
// cancelled; empty; an older Remote), the Schedule button by Send, the Schedule window, and the asks (cancel, send a late one, forget history).
// From the made-up phone only (Demo13.cs); the history store is memory only here.
using System;
using System.Linq;
using System.Windows;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static void History(Controller c, DemoRemote r, int pages)
        {
            r.OldTexts("t5", 120, DemoRemote.Num(64));
            c.HistoryGap = TimeSpan.Zero; c.HistoryPage = 25; c.S.HistoryRange = "all"; c.SetHistoryOn(true);
            for (int i = 0; i < pages; i++) c.HistoryStep(0);
        }
        static void Schedules(DemoRemote r)
        {
            var n = DemoRemote.Now;
            r.AddScheduled(DemoRemote.Num(42), "Alex Rivera", "Happy birthday! Have the best day - see you at the gym tonight", n.Date.AddDays(1).AddHours(8), "waiting");
            var s = r.AddScheduled(DemoRemote.Num(17), "Jordan Lee", "Reminder: the bins go out tonight", n.Date.AddHours(19).AddMinutes(30), "waiting"); s["exact"] = false;
            r.AddScheduled(DemoRemote.Num(64), "Priya Natarajan", "Don't forget the keys for Saturday", n.AddDays(-2), "late");
            r.AddScheduled(DemoRemote.Num(80), "Sam Okafor", "Thanks again for the book!", n.AddHours(-3), "sent");
            r.AddScheduled(DemoRemote.Num(17), "Jordan Lee", "Running 10 minutes late", n.AddDays(-1), "failed");
            r.AddScheduled(DemoRemote.Num(42), "Alex Rivera", "Climbing on Thursday?", n.AddDays(-3), "cancelled");
        }
        static void All13(string dir, string look, string tag, double wide, double h, bool narrow)
        {
            Controller c; MainWindow w; DemoRemote r; AskSpec asked = null;
            Ask.Answer = s => { asked = s; return false; };
            // Settings: full history fetching, with phone backups
            Make(wide, null, out c, out w, out r);
            r.AddBackup("Messages 2026-11-26 0300.hmbackup", 3300000, DemoRemote.Now.AddDays(-7)); r.AddBackup("Messages 2026-12-02 0300.hmbackup", 3400000, DemoRemote.Now.AddDays(-1).AddHours(-11)); r.AddBackup("Messages 2026-12-03 0300.hmbackup", 3500000, DemoRemote.Now.AddHours(-11));
            History(c, r, 2); c.LoadBackups();
            w.Go("settings"); Save(w, dir, "settings-history-" + tag, wide, 0);
            asked = null; c.ForgetHistory();
            if (asked != null) { Ask.SnapOver(w, asked); Save(w, dir, "dialog-forget-history-" + tag, wide, h); }
            Done(w);
            // ...up to date and paused
            Make(wide, null, out c, out w, out r); History(c, r, 20); c.SetHistoryPaused(true); c.LoadBackups();
            w.Go("settings"); Save(w, dir, "settings-history-done-" + tag, wide, 0); Done(w);
            // ...waiting for Hallow Remote 1.33 (and backups need it too)
            Make(wide, null, out c, out w, out r); r.Version = "1.32"; c.Connect(); c.SetHistoryOn(true); c.LoadBackups();
            w.Go("settings"); Save(w, dir, "settings-history-remote-old-" + tag, wide, 0); Done(w);
            // search with operators over the history, then a conversation opened at a result
            Make(wide, null, out c, out w, out r); History(c, r, 20);
            w.SetSearch("ferry from:Priya"); c.SetQuery("ferry from:Priya"); w.Rebuild(); Save(w, dir, "search-history-" + tag, wide, h);
            if (c.Hits != null && c.Hits.Count > 3) { c.JumpTo(c.Hits[3]); w.Rebuild(); Save(w, dir, "jump-to-text-" + tag, wide, h); }
            Done(w);
            // the Schedule button by Send
            Make(wide, null, out c, out w, out r);
            c.OpenThread(c.Threads.First(t => t.Id == "t1")); w.Rebuild(); w.SetDraft("Happy birthday! Have the best day"); w.Rebuild();
            Save(w, dir, "compose-schedule-" + tag, wide, h); Done(w);
            // the Scheduled page
            Make(wide, null, out c, out w, out r); Schedules(r); c.LoadSchedules(false);
            w.Go("scheduled"); Save(w, dir, "scheduled-" + tag, wide, h); Save(w, dir, "scheduled-full-" + tag, wide, 0);
            asked = null; c.CancelSchedule(c.Schedules.First(s => s.Open && !s.Late), true);
            if (asked != null) { Ask.SnapOver(w, asked); Save(w, dir, "dialog-cancel-scheduled-" + tag, wide, h); }
            Done(w);
            Make(wide, null, out c, out w, out r); Schedules(r); c.LoadSchedules(false); w.Go("scheduled");
            asked = null; c.SendLateNow(c.Schedules.First(s => s.Late));
            if (asked != null) { Ask.SnapOver(w, asked); Save(w, dir, "dialog-send-late-" + tag, wide, h); }
            Done(w);
            Make(wide, null, out c, out w, out r); w.Go("scheduled"); Save(w, dir, "scheduled-empty-" + tag, wide, h); Done(w);
            Make(wide, null, out c, out w, out r); r.Version = "1.32"; c.Connect(); w.Go("scheduled"); Save(w, dir, "scheduled-remote-old-" + tag, wide, h); Done(w);
            Make(wide, null, out c, out w, out r); r.ScheduleCap = false; c.Connect(); w.Go("scheduled"); Save(w, dir, "scheduled-phone-old-" + tag, wide, h); Done(w);
            if (!narrow)
            {
                // the Schedule window: new, and a change of one (with a time that has passed)
                Make(wide, null, out c, out w, out r);
                var sw = new ScheduleWindow(c, null, DemoRemote.Num(42), "Alex Rivera", "Happy birthday! Have the best day - see you at the gym tonight", null, null);
                SaveCard(dir, "schedule-window-" + look, sw.Card); sw.Close();
                var sw2 = new ScheduleWindow(c, null, DemoRemote.Num(17), "Jordan Lee", "Reminder: the bins go out tonight", DemoRemote.Now.Date.AddDays(1).AddHours(19).AddMinutes(30), "s2");
                SaveCard(dir, "schedule-window-change-" + look, sw2.Card); sw2.Close();
                var sw3 = new ScheduleWindow(c, null, DemoRemote.Num(17), "Jordan Lee", "Reminder", null, null); sw3.SetTime("8:00 AM");
                SaveCard(dir, "schedule-window-passed-" + look, sw3.Card); sw3.Close();
                Done(w);
            }
        }
    }
}
