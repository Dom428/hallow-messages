// Hallow Messages 1.3 - Scheduled texts and phone backups.
// Scheduled texts: write a text now, and your phone sends it at the time you pick - with this PC off too (Remote for Android 1.10 keeps it and
// sets an alarm). Schedule from the compose box (the clock button next to Send), see them all on the Scheduled tab, change the words or the
// time, or cancel one. A text more than a day late (the phone was off) is never sent by itself: the phone holds it as "late", and Send now
// here asks first. Pipe (Hallow Remote 1.33): msg-schedule <to[,to]> <atMs> <base64> <clientId|-> [scheduleId], msg-schedule-cancel <id>,
// msg-schedules [refresh]; msg-watch's kind "schedule" / "schedule-cancel" / "schedules". An older Remote ("unknown command") or phone app
// (no schedule capability) gets a plain "update" line - nothing is ever queued for it.
// Phone backups: Hallow Messages for Android makes a backup, Remote for Android 1.10 sends it to Hallow Remote 1.33, which keeps the newest
// few in the folder you pick there. Settings > Phone backups shows that folder and what's in it (msg-backups: names, sizes and dates only).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowMessages
{
    public class ScheduledText
    {
        public string Id, Name, Body, State, Error, ClientId; public List<string> To = new List<string>();
        public DateTime At, Made, SentAt; public bool Exact;
        public bool Open { get { return State == "waiting" || State == "late"; } }
        public bool Late { get { return State == "late"; } }
        public string Who { get { return !string.IsNullOrWhiteSpace(Name) ? Name.Trim() : string.Join(", ", To.Select(Fmt.Number)); } }
    }
    public class PhoneBackup { public string Name; public long Size; public DateTime Date; }
    public class BackupInfo
    {
        public bool Known, On, Network, FolderOk; public string Folder; public int Keep; public List<PhoneBackup> Files = new List<PhoneBackup>(); public PhoneBackup Last; public long ReceivingGot, ReceivingSize; public bool Receiving;
    }

    public partial class RemoteLink
    {
        public Reply Schedule(string to, long atMs, string body, string clientId, string scheduleId)
        {
            return Ask("msg-schedule " + Token(to) + " " + atMs.ToString(CultureInfo.InvariantCulture) + " " + B64(body) + " " + (string.IsNullOrEmpty(clientId) ? "-" : Token(clientId)) + (string.IsNullOrEmpty(scheduleId) ? "" : " " + Token(scheduleId)), 15000);
        }
        public Reply ScheduleCancel(string scheduleId) { return Ask("msg-schedule-cancel " + Token(scheduleId), 10000); }
        public Reply Schedules(bool refresh) { return Ask("msg-schedules" + (refresh ? " refresh" : ""), 10000); }
        public Reply Backups() { return Ask("msg-backups", 6000); }
    }

    public static partial class Parse
    {
        public static ScheduledText Scheduled(object o)
        {
            var d = J.Obj(o); if (d == null) return null;
            var s = new ScheduledText { Id = J.Str(d, "id"), Name = Fmt.Clean(J.Str(d, "name")), Body = J.Str(d, "body") ?? "", State = (J.Str(d, "state") ?? "waiting").ToLowerInvariant(), Error = J.Str(d, "error"), ClientId = J.Str(d, "clientId"), Exact = J.Bool(d, "exact") ?? false };
            if (s.Id == null) return null;
            var to = J.Get(d, "to");
            if (to is string) s.To.Add((string)to); else foreach (var x in J.Arr(to)) { var t = x as string; if (!string.IsNullOrWhiteSpace(t)) s.To.Add(t.Trim()); }
            if (s.To.Count == 0) return null;
            s.At = J.Time(d, "at") ?? DateTime.MinValue; s.Made = J.Time(d, "made") ?? DateTime.MinValue;
            var sent = J.Long(d, "sentAt"); s.SentAt = sent.HasValue && sent.Value > 0 ? (J.Time(d, "sentAt") ?? DateTime.MinValue) : DateTime.MinValue;
            return s;
        }
        public static BackupInfo Backups(object o)
        {
            var d = J.Obj(o); var b = new BackupInfo(); if (d == null) return b;
            b.Known = true; b.On = J.Bool(d, "on") ?? false; b.Folder = J.Str(d, "folder"); b.Keep = (int)(J.Long(d, "keep") ?? 10); b.Network = J.Bool(d, "network") ?? false; b.FolderOk = J.Bool(d, "folderOk") ?? true;
            foreach (var x in J.Arr(J.Get(d, "backups")).Take(50)) { var f = J.Obj(x); if (f == null || J.Str(f, "name") == null) continue; b.Files.Add(new PhoneBackup { Name = Fmt.OneLine(J.Str(f, "name"), 140), Size = J.Long(f, "size") ?? 0, Date = J.Time(f, "date") ?? DateTime.MinValue }); }
            var last = J.Obj(J.Get(d, "last")); if (last != null && J.Str(last, "name") != null) b.Last = new PhoneBackup { Name = Fmt.OneLine(J.Str(last, "name"), 140), Size = J.Long(last, "size") ?? 0, Date = J.Time(last, "at") ?? DateTime.MinValue };
            var rec = J.Obj(J.Get(d, "receiving")); if (rec != null) { b.Receiving = true; b.ReceivingGot = J.Long(rec, "got") ?? 0; b.ReceivingSize = J.Long(rec, "size") ?? 0; }
            return b;
        }
    }

    public partial class Controller
    {
        public static readonly Version ScheduleNeeds = new Version(1, 33);
        public static readonly TimeSpan LateAfter = TimeSpan.FromDays(1);
        public List<ScheduledText> Schedules = new List<ScheduledText>(); public bool SchedulesKnown, LoadingSchedules; public string SchedulesError;
        public BackupInfo Backups = new BackupInfo(); public string BackupsError;
        bool schedulesAsked, backupsAsked;

        // connected (or the status changed): history starts, and the scheduled list and the backups are asked for once
        void Text13Ready()
        {
            if (!Ready) return;
            HistoryStart();
            if (Status.ScheduleV > 0 && Status.Schedule && !schedulesAsked) { schedulesAsked = true; LoadSchedules(false); }
            if (Status.BackupV > 0 && !backupsAsked) { backupsAsked = true; LoadBackups(); }
        }
        bool HistoryHasOlder(string threadId, List<Message> msgs)
        {
            var h = History; if (h == null || threadId == null || msgs.Count == 0) return false;
            var known = msgs.Where(m => m.Id != null && m.Date != DateTime.MinValue).ToList(); if (known.Count == 0) return false;
            return h.HasOlder(threadId, known.Min(m => m.Date));
        }

        // why texts can't be scheduled now (null = they can)
        public string ScheduleBlocked()
        {
            if (State == LinkState.TooOld) return "Scheduled texts need Hallow Remote 1.33 on this PC - update it in Hallow Remote > Settings > About.";
            if (!Ready) return "Not connected to your phone right now.";
            if (Status.ScheduleV == 0) return "Scheduled texts need Hallow Remote 1.33 on this PC - update it in Hallow Remote > Settings > About.";
            if (!Status.Schedule) return "Scheduled texts need Remote for Android 1.10 on your phone - update it there.";
            if (!Status.CanSend) return "Sending needs the SMS permission for Remote for Android on the phone.";
            return null;
        }
        public int ScheduledOpen { get { return SchedulesKnown ? Schedules.Count(s => s.Open) : Status.ScheduleCount; } }
        public int ScheduledLate { get { return Schedules.Count(s => s.Late); } }
        public void LoadSchedules(bool refresh)
        {
            if (!Ready || Status.ScheduleV == 0) return;
            LoadingSchedules = true; Fire();
            Background(() =>
            {
                var r = Link.Schedules(refresh);
                OnUi(() =>
                {
                    LoadingSchedules = false;
                    if (r.Ok) { var d = J.Obj(r.Json); SchedulesKnown = J.Bool(d, "known") ?? false; Schedules = J.Arr(J.Get(d, "schedules")).Select(Parse.Scheduled).Where(x => x != null).OrderBy(x => x.Open ? 0 : 1).ThenBy(x => x.At).ToList(); SchedulesError = null; }
                    else SchedulesError = r.NoAnswer ? "Hallow Remote didn't answer." : r.Unknown ? "Scheduled texts need Hallow Remote 1.33 on this PC." : Fmt.OneLine(r.Text, 140);
                    Fire();
                });
            }, "schedules");
        }
        /// <summary>schedules a text (scheduleId: changes that one). Returns null when it went to the phone, else why not</summary>
        public string ScheduleText(string to, string body, DateTime at, string scheduleId)
        {
            var why = ScheduleBlocked(); if (why != null) return why;
            body = (body ?? "").Trim();
            if (body.Length == 0) return "Write the text first.";
            if (body.Length > 5000) return "A text is 5000 characters at most.";
            to = string.Join(",", (to ?? "").Split(',').Select(Sms.CleanNumber).Where(x => x.Length > 0));
            if (string.IsNullOrWhiteSpace(to)) return "Who is it for?";
            if (to.Contains(",") && !Status.GroupSend) return "Group texts need Remote for Android 1.8.1 on your phone.";
            if (at < Now().AddMinutes(-1)) return "That time has passed - pick a time from now on.";
            if (at > Now().AddDays(365)) return "Pick a time within a year.";
            var cid = "pc" + Guid.NewGuid().ToString("N").Substring(0, 12);
            var r = Link.Schedule(to, J.UnixMs(at), body, cid, scheduleId);
            if (!r.Ok) return r.NoAnswer ? "Hallow Remote didn't answer - nothing was scheduled." : r.Unknown ? "Scheduled texts need Hallow Remote 1.33 on this PC - update it in Hallow Remote > Settings > About." : Fmt.OneLine(r.Text, 160);
            Message = scheduleId == null ? "Scheduled for " + WhenWords(at) + " - your phone sends it then, even with this PC off." : "Changed - it goes out " + WhenWords(at) + ".";
            Fire(); return null;
        }
        public string CancelSchedule(ScheduledText s, bool ask)
        {
            if (s == null) return "gone";
            if (ask && !Ask.Confirm(Win, "Cancel this scheduled text?", "To " + s.Who + ", " + WhenWords(s.At) + ". It won't be sent.", "Cancel it", "Keep it", AskTone.Danger)) return "declined";
            var r = Link.ScheduleCancel(s.Id);
            if (!r.Ok) { Say(r.NoAnswer ? "Hallow Remote didn't answer - it's still scheduled." : Fmt.OneLine(r.Text, 160)); return r.Text ?? "no"; }
            s.State = "cancelled"; Say("Cancelled - it won't be sent."); return null;
        }
        /// <summary>a late one (more than a day): asks first, then the phone sends it now</summary>
        public string SendLateNow(ScheduledText s)
        {
            if (s == null) return "gone";
            if (!Ask.Confirm(Win, "Send it now?", "This text to " + s.Who + " was due " + WhenWords(s.At) + " - more than a day ago, so your phone held it. Send it now anyway?", "Send now", "Keep it", AskTone.Careful)) return "declined";
            return ScheduleText(string.Join(",", s.To.Select(Sms.CleanNumber)), s.Body, Now(), s.Id);
        }
        void OnScheduleEvent(string kind, Dictionary<string, object> e)
        {
            if (kind == "schedules") { LoadSchedules(false); return; }
            var ok = J.Bool(e, "ok") ?? false;
            if (!ok) Message = (kind == "schedule" ? "Your phone couldn't schedule it: " : "Your phone couldn't cancel it: ") + Fmt.OneLine(J.Str(e, "error") ?? "it said no", 140);
            else if (kind == "schedule" && !(J.Bool(e, "exact") ?? true)) Message = "Scheduled. Your phone only allows inexact alarms, so it may go a few minutes late - in Remote for Android, allow Alarms & reminders.";
            LoadSchedules(false);
        }
        public string WhenWords(DateTime t)
        {
            var now = Now(); var time = t.ToString("t", CultureInfo.CurrentCulture);
            if (t.Date == now.Date) return "today at " + time;
            if (t.Date == now.Date.AddDays(1)) return "tomorrow at " + time;
            if (t.Date == now.Date.AddDays(-1)) return "yesterday at " + time;
            return t.ToString(t.Year == now.Year ? "ddd MMM d" : "ddd MMM d, yyyy", CultureInfo.CurrentCulture) + " at " + time;
        }
        public void LoadBackups()
        {
            if (State == LinkState.NotInstalled || State == LinkState.NotRunning) return;
            Background(() =>
            {
                var r = Link.Backups();
                OnUi(() => { if (r.Ok) { Backups = Parse.Backups(r.Json); BackupsError = null; } else { Backups = new BackupInfo(); BackupsError = r.Unknown ? "Phone backups need Hallow Remote 1.33 on this PC." : r.NoAnswer ? "Hallow Remote didn't answer." : Fmt.OneLine(r.Text, 140); } Fire(); });
            }, "backups");
        }
        public void OpenBackups() { if (Backups.Folder != null && !Backups.Network) OpenFolder(Backups.Folder); }
    }

    public static partial class Icons
    {
        // 1.3's labels (called from the static constructor in Calls12.cs)
        static void Add13()
        {
            Labels["Schedule"] = "clock"; Labels["Schedule it"] = "clock"; Labels["Change it"] = "check"; Labels["Edit"] = "pen-to-square"; Labels["Cancel it"] = "trash-can";
            Labels["Send now"] = "paper-plane"; Labels["Forget history on this PC"] = "trash-can"; Labels["Forget history"] = "trash-can"; Labels["Pause"] = "eye-slash";
            Labels["Resume"] = "arrows-rotate"; Labels["Show the newest"] = "arrow-up-right-from-square"; Labels["Refresh"] = "arrows-rotate"; Labels["Open the backups folder"] = "folder-open";
        }
    }

    // ---------------------------------------------------------------- the Schedule window (new, or a change of one)
    public class ScheduleWindow : Window
    {
        readonly Controller C; readonly string to, title, scheduleId;
        readonly TextBox body = new TextBox(), time = new TextBox(); readonly ComboBox day = new ComboBox(); TextBlock note;
        public string Result;   // null until it went to the phone
        public static Func<ScheduleWindow, bool> ShowHook;   // tests and --snap: never shown
        public ScheduleWindow(Controller c, Window owner, string to, string who, string text, DateTime? at, string scheduleId)
        {
            C = c; this.to = to; title = who; this.scheduleId = scheduleId;
            Title = scheduleId == null ? "Schedule a text" : "Change a scheduled text"; Width = 440; SizeToContent = SizeToContent.Height; ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = owner != null ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen; if (owner != null && owner.IsVisible) Owner = owner;
            ShowInTaskbar = false; Background = Ui.Res("Bg"); Foreground = Ui.Res("Text"); FontFamily = new FontFamily("Segoe UI"); Icon = Program.AppIcon();
            body.Text = text ?? "";
            var start = at ?? DefaultTime(c.Now());
            Fill(start);
            Content = Build();
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) { e.Handled = true; Close(); } };
            Loaded += (s, e) => { Look.TitleBar(this); body.Focus(); body.CaretIndex = body.Text.Length; };
        }
        public static DateTime DefaultTime(DateTime now) { var t = now.AddHours(1); return new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0); }
        void Fill(DateTime start)
        {
            var now = C.Now();
            day.Items.Clear();
            for (int i = 0; i < 31; i++)
            {
                var d = now.Date.AddDays(i);
                day.Items.Add(new ComboBoxItem { Content = i == 0 ? "Today" : i == 1 ? "Tomorrow" : d.ToString("dddd, MMM d", CultureInfo.CurrentCulture), Tag = d });
            }
            var idx = (int)(start.Date - now.Date).TotalDays;
            if (idx < 0 || idx >= 31) { day.Items.Add(new ComboBoxItem { Content = start.ToString("dddd, MMM d, yyyy", CultureInfo.CurrentCulture), Tag = start.Date }); idx = day.Items.Count - 1; }
            day.SelectedIndex = idx;
            time.Text = start.ToString("t", CultureInfo.CurrentCulture);
        }
        public DateTime? Picked
        {
            get
            {
                var it = day.SelectedItem as ComboBoxItem; if (it == null) return null;
                DateTime t;
                if (!DateTime.TryParse(time.Text.Trim(), CultureInfo.CurrentCulture, DateTimeStyles.NoCurrentDateDefault, out t) && !DateTime.TryParse(time.Text.Trim(), CultureInfo.InvariantCulture, DateTimeStyles.NoCurrentDateDefault, out t)) return null;
                return ((DateTime)it.Tag).Add(t.TimeOfDay);
            }
        }
        public void SetText(string t) { body.Text = t; }
        public void SetWhen(DateTime t) { Fill(t); }
        public void SetTime(string t) { time.Text = t; }
        FrameworkElement Build()
        {
            var sp = new StackPanel { Margin = new Thickness(22, 18, 22, 18) };
            sp.Children.Add(new TextBlock { Text = (scheduleId == null ? "Schedule a text to " : "Change the text to ") + title, FontSize = 15, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap });
            var sub = new TextBlock { Text = "Your phone sends it at that time - with this PC off too.", FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 12) }; sp.Children.Add(sub);
            body.Style = Ui.St("Compose"); body.MinHeight = 70; body.MaxHeight = 160; body.AcceptsReturn = true; body.TextWrapping = TextWrapping.Wrap; body.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            System.Windows.Automation.AutomationProperties.SetName(body, "Text message"); sp.Children.Add(body);
            var quick = new WrapPanel { Margin = new Thickness(-10, 10, 0, 0) };
            var now = C.Now();
            foreach (var q in new[] { new object[] { "In 1 hour", now.AddHours(1) }, new object[] { "Tonight 8 PM", now.Date.AddHours(now.Hour >= 20 ? 44 : 20) }, new object[] { "Tomorrow 9 AM", now.Date.AddDays(1).AddHours(9) } })
            {
                var when = (DateTime)q[1]; var b = Ui.Ghost((string)q[0], "Pick " + C.WhenWords(when), () => { Fill(when); Show(null); }); quick.Children.Add(b);
            }
            sp.Children.Add(quick);
            var row = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(10) }); row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(120) });
            day.Style = Ui.St("Combo"); System.Windows.Automation.AutomationProperties.SetName(day, "Day"); row.Children.Add(day);
            time.Style = Ui.St("Field"); System.Windows.Automation.AutomationProperties.SetName(time, "Time"); time.ToolTip = "The time, like 9:30 AM or 21:30"; Grid.SetColumn(time, 2); row.Children.Add(time);
            sp.Children.Add(row);
            note = new TextBlock { FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) };
            sp.Children.Add(note); Show(null);
            day.SelectionChanged += (s, e) => Show(null); time.TextChanged += (s, e) => Show(null);
            var btns = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = Ui.Ghost("Close", "Close without scheduling (Esc)", Close); cancel.Margin = new Thickness(0, 0, 8, 0); btns.Children.Add(cancel);
            var ok = Ui.Btn(scheduleId == null ? "Schedule it" : "Change it", null, Go2); ok.Style = Ui.St("Accent"); ok.Padding = new Thickness(16, 7, 16, 7); btns.Children.Add(ok);
            sp.Children.Add(btns);
            return sp;
        }
        void Show(string err)
        {
            if (note == null) return;
            var p = Picked;
            if (err != null) { note.Text = err; note.Foreground = Pal.B("#FFB060"); return; }
            note.Foreground = p != null && p.Value < C.Now() ? Pal.B("#FFB060") : Ui.Res("Muted");
            note.Text = p == null ? "Pick a day and type a time (like 9:30 AM)." : p.Value < C.Now() ? "That time has passed - pick a time from now on." : "Goes out " + C.WhenWords(p.Value) + ".";
        }
        public string Go()
        {
            var p = Picked; if (p == null) { Show("Type a time like 9:30 AM."); return "time"; }
            var err = C.ScheduleText(to, body.Text, p.Value, scheduleId);
            if (err != null) { Show(err); return err; }
            Result = "ok"; if (IsVisible) Close(); return null;
        }
        void Go2() { Go(); }
        public FrameworkElement Card { get { var c = (FrameworkElement)Content; Content = null; return new Border { Child = c, Background = Ui.Res("Bg"), Width = 404, CornerRadius = new CornerRadius(12) }; } }   // --snap: the window's face (in a 420 px card)
        public new bool? ShowDialog() { if (ShowHook != null) return ShowHook(this); return base.ShowDialog(); }
    }

    public partial class MainWindow
    {
        public ScheduleWindow LastScheduleWindow;   // tests and --snap
        // the clock button next to Send: the text in the box, to this conversation
        void ScheduleFromCompose()
        {
            var c = C.Open; if (C.NewMode || c == null || c.Addresses.Count == 0) return;
            var why = C.ScheduleBlocked(); if (why != null) { ComposeNote = why; Rebuild(); return; }
            var w = new ScheduleWindow(C, this, c.To, c.Title, compose.Text, null, null); LastScheduleWindow = w;
            w.ShowDialog();
            if (w.Result != null) { compose.Text = ""; if (composeFor != null) C.Drafts.Remove(composeFor); C.LoadSchedules(false); Rebuild(); }
        }
        void EditSchedule(ScheduledText s)
        {
            var w = new ScheduleWindow(C, this, string.Join(",", s.To.Select(Sms.CleanNumber)), s.Who, s.Body, s.At < C.Now() ? (DateTime?)null : s.At, s.Id); LastScheduleWindow = w;
            w.ShowDialog();
            if (w.Result != null) C.LoadSchedules(false);
        }
        UIElement ScheduledPage()
        {
            var sp = PageStack();
            var refresh = Ui.Ghost("Refresh", "Ask your phone for its list again", () => C.LoadSchedules(true));
            sp.Children.Add(Header("Scheduled texts", "Your phone sends each one at its time - with this PC off too.", refresh));
            var why = C.ScheduleBlocked();
            if (why != null && C.Schedules.Count == 0) { sp.Children.Add(Card(WrapMuted(why))); return Scroller(sp); }
            if (C.SchedulesError != null) sp.Children.Add(Banner("triangle-exclamation", Amber, C.SchedulesError, null));
            var open = C.Schedules.Where(s => s.Open).ToList(); var done = C.Schedules.Where(s => !s.Open).Take(20).ToList();
            if (C.LoadingSchedules && C.Schedules.Count == 0) sp.Children.Add(Card(Muted("Asking your phone...")));
            else if (open.Count == 0) sp.Children.Add(Card(WrapMuted("Nothing scheduled. In a conversation, write a text and press the clock next to Send to pick when it goes.")));
            foreach (var s in open) sp.Children.Add(ScheduleRow(s));
            if (done.Count > 0) { var l = Ui.Label("Sent, failed and cancelled"); l.Margin = new Thickness(4, 10, 0, 8); sp.Children.Add(l); foreach (var s in done) sp.Children.Add(ScheduleRow(s)); }
            return Scroller(sp);
        }
        UIElement ScheduleRow(ScheduledText s)
        {
            var dp = new DockPanel();
            var ic = Ic(s.Late || s.State == "failed" ? "triangle-exclamation" : s.State == "sent" ? "circle-check" : s.State == "cancelled" ? "circle-xmark" : "clock", 16, s.Late || s.State == "failed" ? Amber : s.State == "sent" ? Green : Ui.Res("Muted"));
            ic.Margin = new Thickness(0, 2, 14, 0); ic.VerticalAlignment = VerticalAlignment.Top; DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
            if (s.Open)
            {
                var btns = new StackPanel { Orientation = Narrow ? Orientation.Vertical : Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(8, -4, -8, 0) };
                if (s.Late) { var now = Ui.Btn("Send now", "It's more than a day late - asks first", () => { var e = C.SendLateNow(s); if (e == null) C.LoadSchedules(false); else if (e != "declined") C.Say(e); }); now.Margin = new Thickness(0, 0, 6, 0); btns.Children.Add(now); }
                else btns.Children.Add(Ui.Ghost("Edit", "Change the words or the time", () => EditSchedule(s)));
                btns.Children.Add(Ui.Ghost("Cancel it", "It won't be sent (asks first)", () => { if (C.CancelSchedule(s, true) == null) C.LoadSchedules(false); }));
                if (Narrow) foreach (FrameworkElement x in btns.Children) { x.HorizontalAlignment = HorizontalAlignment.Right; x.Margin = new Thickness(0, 0, 0, 4); }
                DockPanel.SetDock(btns, Dock.Right); dp.Children.Add(btns);
            }
            var mid = new StackPanel();
            mid.Children.Add(T(s.Who, 13, "Text", FontWeights.SemiBold));
            var when = s.Late ? "Late - it was due " + C.WhenWords(s.At) + ". Your phone held it: send it now or cancel it."
                : s.State == "sent" ? "Sent " + C.WhenWords(s.SentAt != DateTime.MinValue ? s.SentAt : s.At)
                : s.State == "failed" ? "Didn't go out" + (s.Error != null ? ": " + Fmt.OneLine(s.Error, 120) : "")
                : s.State == "cancelled" ? "Cancelled" : s.State == "sending" ? "Sending now..." : "Goes out " + C.WhenWords(s.At) + (s.Exact ? "" : " (within a few minutes)");
            var wt = WrapMuted(when); wt.Margin = new Thickness(0, 2, 0, 4); if (s.Late || s.State == "failed") wt.Foreground = Amber; mid.Children.Add(wt);
            var body = new TextBlock { Text = Fmt.OneLine(s.Body, 400), FontSize = 12.5, Foreground = Ui.Res(s.Open ? "Text" : "Muted"), TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis };
            mid.Children.Add(body);
            dp.Children.Add(mid);
            var b = Card(dp); b.Margin = new Thickness(0, 0, 0, 8); AName(b, s.Who + ", " + when);
            return b;
        }
        // Settings: Phone backups
        UIElement BackupsCard()
        {
            var b = C.Backups; var sp = new StackPanel(); sp.Children.Add(Ui.Label("Phone backups"));
            sp.Children.Add(Wrap("Backups you make in Hallow Messages on your phone come to this PC through Remote for Android 1.10 and Hallow Remote 1.33, which keeps the newest few in a folder you pick there (Phone app tab > Phone backups) - a OneDrive or NAS folder keeps a copy off this PC too.", "Text"));
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            string line; bool warn = false;
            if (C.BackupsError != null) { line = C.BackupsError; warn = true; }
            else if (!b.Known) line = "Asking Hallow Remote...";
            else if (!b.On) { line = "Off in Hallow Remote - turn on Phone backups on its Phone app tab."; warn = true; }
            else if (b.Receiving) line = "Receiving one now" + (b.ReceivingSize > 0 ? " - " + (int)(100.0 * b.ReceivingGot / b.ReceivingSize) + "%" : "") + ".";
            else line = b.Files.Count == 0 ? "On - no backups from your phone yet." : (b.Files.Count == 1 ? "1 backup" : b.Files.Count + " backups") + " on this PC (the newest " + b.Keep + " are kept" + (b.Network ? "; nothing is removed from a network folder" : "; older ones go to the Recycle Bin") + ").";
            var dot = new Ellipse { Width = 7, Height = 7, Fill = warn ? Amber : b.On ? Green : Ui.Res("Line"), Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
            row.Children.Add(WrapMuted(line)); sp.Children.Add(row);
            if (b.Known && b.Folder != null) { var f = WrapMuted("Folder: " + b.Folder); f.Margin = new Thickness(15, 4, 0, 0); sp.Children.Add(f); }
            foreach (var x in b.Files.Take(5))
            {
                var r = new DockPanel { Margin = new Thickness(15, 6, 0, 0) };
                var when = T(x.Date == DateTime.MinValue ? "" : C.WhenWords(x.Date) + " · " + Controller.SizeWords(x.Size), 11.5, "Muted", FontWeights.Normal); DockPanel.SetDock(when, Dock.Right); r.Children.Add(when);
                r.Children.Add(T(x.Name, 12, "Text", FontWeights.Normal));
                sp.Children.Add(r);
            }
            var btns = new WrapPanel { Margin = new Thickness(-10, 8, 0, 0) };
            if (b.Known && b.Folder != null && !b.Network) btns.Children.Add(Ui.Ghost("Open the backups folder", "Opens it in File Explorer", C.OpenBackups));
            btns.Children.Add(Ui.Ghost("Refresh", "Ask Hallow Remote again", C.LoadBackups));
            sp.Children.Add(btns);
            return sp;
        }
    }
}
