// Hallow Messages - your phone's texts on the PC, the Phone Link way, but through Hallow Remote: conversations with names and photos, the
// thread with pictures, sending with a character counter and a clear "sent / failed - retry", your phone's notifications with inline
// reply, the incoming-call notice with Decline, (1.2, Calls12.cs) Call from PC - the phone places the call, and (1.5, Picture15.cs / Contacts15.cs) pictures from
// the PC and your phone's contacts in New message. Nothing goes to any server: Hallow Remote 1.31 on this PC holds the phone link, and
// Hallow Messages asks it through its pipe (Remote.cs). RCS chats can't be shown - Android doesn't give other apps access to them.
// Part of the Hallow family: a tray icon, the family pipe "HallowFamily.Messages.<user>" (counts only), status.json, theme.json
// light / dark + accent, notices that stay quiet during games, crash reports that stay on this PC, its own updates that ask first.
//   HallowMessages.exe                    the window (and the tray icon; a second start brings the first one up)
//   HallowMessages.exe --tray             just the tray icon at start (notices for new texts and calls)
//   HallowMessages.exe --cmd <line>       a family-pipe command (ping / status / open / menu / invoke / quit)
//   HallowMessages.exe --snap <folder>    PNGs of every screen, dark and light, from a made-up phone (nothing is asked, nothing sent)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

[assembly: AssemblyTitle("Hallow Messages")]
[assembly: AssemblyProduct("Hallow Messages")]
[assembly: AssemblyCompany("Hallow")]
[assembly: AssemblyDescription("Your phone's texts and notifications on the PC, through Hallow Remote")]
[assembly: AssemblyVersion("1.7.0.0")]
[assembly: AssemblyFileVersion("1.7.0.0")]

namespace HallowMessages
{
    public static class Program
    {
        public const string Version = "1.7";
        static readonly string[] Known = { "--cmd", "--snap", "--tray" };
        [STAThread]
        public static int Main(string[] args)
        {
            int ci = Array.IndexOf(args, "--cmd");
            if (ci >= 0) return Family.RunCmd(ci + 1 < args.Length ? string.Join(" ", args.Skip(ci + 1)) : "");
            int si = Array.IndexOf(args, "--snap");
            if (si >= 0 && (si + 1 >= args.Length || args[si + 1].StartsWith("--"))) return 2;   // a bare --snap never starts the real app
            if (args.Any(a => a.StartsWith("--") && !Known.Contains(a))) return 2;              // an unknown flag never starts the real app either
            AppDomain.CurrentDomain.UnhandledException += (s, e) => { Crash.Write(e.ExceptionObject as Exception, "app"); Environment.Exit(1); };
            try { Native.SetProcessDpiAwarenessContext(new IntPtr(-4)); } catch { }
            System.Threading.Tasks.TaskScheduler.UnobservedTaskException += (s, e) => { Crash.Write(e.Exception, "background task"); e.SetObserved(); };
            if (si >= 0)
            {
                Snap.On = true; MessagesSettings.Frozen = true; LocalState.Frozen = true;
                var sa = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                Snaps.All(sa, args[si + 1]); return 0;
            }
            bool tray = args.Contains("--tray");
            var startS = MessagesSettings.Load();
            Accent.Hex = Accent.Pick(startS.UseHallowAccent);
            Look.IsLight = Look.Resolve(startS.Look, Accent.FilePath);
            var leaf = Paths.TestMode ? ".Test" + (Paths.TestDir.ToLowerInvariant().GetHashCode() & 0x7FFFFFFF) : "";
            bool created;
            var mutex = new Mutex(true, @"Local\HallowMessages" + leaf, out created);
            if (!created)
            {
                if (tray) return 0;
                for (int i = 0; i < 12; i++) { var r = Family.Send("Messages", "open", 5000); if (r != null) return r.StartsWith("ok") ? 0 : 1; Thread.Sleep(250); }
                return 2;
            }
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown }; LoadTheme(app);
            app.DispatcherUnhandledException += (s, e) => { Crash.Write(e.Exception, "window"); e.Handled = true; Environment.Exit(1); };
            // test mode: the same real parts; Remote is then a test-only pipe, links / pictures / the clipboard are never touched
            var c = new Controller(new World { Remote = new PipeRemote(), Games = new RealGames(), Quiet = new RealQuiet(), Net = new RealNet(), Shell = new RealShell(), Audio = Paths.TestMode ? (IAudio)new FakeAudio() : new WinAudio() }, startS, LocalState.Load(), false, false);
            c.Start(!tray);
            app.Run();
            GC.KeepAlive(mutex);
            return 0;
        }
        public static void LoadTheme(Application app)
        {
            string xaml; using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowMessages.Theme.xaml")) using (var r = new StreamReader(s)) xaml = r.ReadToEnd();
            xaml = xaml.Replace(";assembly=HallowMessages\"", ";assembly=" + Assembly.GetExecutingAssembly().GetName().Name + "\"");   // the tests' exe has its own name
            using (var m = new MemoryStream(System.Text.Encoding.UTF8.GetBytes(Accent.Themed(xaml))))
            {
                var d = (ResourceDictionary)XamlReader.Load(m);
                var fill = (Color)ColorConverter.ConvertFromString(Accent.FillHex); var line = (Color)ColorConverter.ConvertFromString(Accent.TextHex);
                d["SelBg"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x38 : 0x40), fill.R, fill.G, fill.B));
                d["SelLine"] = Frozen(Color.FromArgb(0xB0, line.R, line.G, line.B));
                d["HoverBg"] = Frozen(Look.IsLight ? Color.FromArgb(0x0E, 0, 0, 0) : Color.FromArgb(0x10, 255, 255, 255));
                d["OutBubble"] = Frozen(Color.FromArgb((byte)(Look.IsLight ? 0x2E : 0x3A), fill.R, fill.G, fill.B));
                app.Resources.MergedDictionaries.Clear(); app.Resources.MergedDictionaries.Add(d);
            }
        }
        static SolidColorBrush Frozen(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
        static ImageSource icon;
        public static ImageSource AppIcon()
        {
            if (icon != null) return icon;
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowMessages.hallow.ico"))
            {
                if (s == null) return null;
                var d = new IconBitmapDecoder(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
                icon = d.Frames.OrderByDescending(f => f.PixelWidth).First(); icon.Freeze(); return icon;
            }
        }
    }

    public static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool SetProcessDpiAwarenessContext(IntPtr value);
    }

    // everything outside the app, swappable: the real ones, the made-up phone for --snap (Demo.cs), the tests' stand-ins
    public class World { public IRemote Remote; public IGameCheck Games; public IQuietCheck Quiet; public INet Net; public IShell Shell; public IAudio Audio; }   // Audio: 1.4, Windows' audio devices (HandsFree14.cs)   // Quiet: Do Not Disturb / Focus Assist (1.1)

    public partial class Controller
    {
        public static Controller Current;
        public readonly MessagesSettings S; public readonly LocalState L; public readonly World W; public readonly RemoteLink Link;
        public readonly bool Inline, SnapMode;   // Inline: work happens at once on this thread (tests and --snap)
        public Func<DateTime> Now = () => DateTime.Now;
        public LinkState State = LinkState.Checking; public string StateDetail; public RemoteStatus Status = new RemoteStatus();
        public List<Conversation> Threads = new List<Conversation>(); public bool ThreadsMore, ThreadsLoaded, LoadingThreads;
        public Conversation Open; public List<Message> OpenMsgs = new List<Message>(); public bool OpenMore, LoadingThread; public string OpenError;
        public readonly Dictionary<string, string> Drafts = new Dictionary<string, string>();
        public readonly List<Message> Pending = new List<Message>();   // texts sent from here that the phone hasn't confirmed or that failed
        public string Query = ""; public List<Message> Hits; public bool Searching;
        public List<PhoneNotice> Notices = new List<PhoneNotice>();
        public CallInfo Call;
        public bool NewMode; public string NewTo = "";
        public bool GameNow; public int MissedWhileGame;
        public string Message;
        public readonly List<string[]> ToastLog = new List<string[]>();   // Inline: the notices that would have shown (kind, title, text, thread)
        public Tray TrayIcon; public MainWindow Win; public string LastToastThread;
        public event Action Changed;
        readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
        DispatcherTimer statusSoon; string lastStatus, cursor; volatile bool exiting;
        public int WatchMs = 40000;
        public static readonly TimeSpan SendTimeout = TimeSpan.FromMinutes(2);

        public Controller(World w, MessagesSettings s, LocalState l, bool inline, bool snap)
        {
            Current = this; S = MessagesSettings.Fix(s); L = l ?? new LocalState(); W = w; Inline = inline || snap; SnapMode = snap;
            Link = new RemoteLink(w.Remote);
        }
        public void Start(bool showWindow)
        {
            Family.Serve("Messages", Command);
            Win = new MainWindow(this);
            if (showWindow) Win.Show();
            TrayIcon = new Tray(this);
            var look = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; look.Tick += (s, e) => ApplyLook(false); look.Start();
            var game = new DispatcherTimer { Interval = TimeSpan.FromSeconds(8) }; game.Tick += (s, e) => PollGame(); game.Start();
            var pend = new DispatcherTimer { Interval = TimeSpan.FromSeconds(10) }; pend.Tick += (s, e) => CheckPending(); pend.Start();
            ShowCrashNotice();
            new Thread(WatchLoop) { IsBackground = true, Name = "remote watch" }.Start();
            DateTime lastCheck;
            if (!Paths.TestMode && (!DateTime.TryParse(S.LastUpdateCheck, out lastCheck) || (DateTime.Now - lastCheck).TotalHours > 20)) CheckForUpdate(false);
            WriteStatus(true);
        }
        public void Fire() { var h = Changed; if (h != null) h(); WriteStatus(false); if (!Inline && Popups.Count > 0) Toasts.Sync(this); }
        public void Say(string msg) { Message = msg; Fire(); }
        void OnUi(Action a) { if (Inline || ui.CheckAccess()) a(); else ui.BeginInvoke(a); }
        bool OnUiWait(Action a) { if (Inline || ui.CheckAccess()) { a(); return true; } var op = ui.BeginInvoke(a); return op.Wait(TimeSpan.FromSeconds(10)) == DispatcherOperationStatus.Completed; }
        void Background(Action a, string name) { if (Inline) { a(); return; } new Thread(() => { try { a(); } catch (Exception e) { Crash.Write(e, name); } }) { IsBackground = true, Name = name }.Start(); }
        void PollGame()
        {
            if (Inline) return;
            new Thread(() =>
            {
                bool g = false, q = false; try { g = W.Games.Running(); } catch { }
                try { q = W.Quiet != null && W.Quiet.Quiet(); } catch { }
                ui.BeginInvoke(new Action(() => { SetGame(g); SetQuiet(q); }));
            }) { IsBackground = true }.Start();
        }
        // notices wait while a game runs; afterwards one quiet "N new texts while you played"
        public void SetGame(bool g)
        {
            if (g == GameNow) return;
            GameNow = g;
            if (!g && MissedWhileGame > 0) { var n = MissedWhileGame; MissedWhileGame = 0; if (S.Notifications) Note("Hallow Messages", Fmt.Count(n, "new text") + " while you played"); }
            Fire();
        }

        // ================================================================ the link to Hallow Remote
        public bool Ready { get { return State == LinkState.Ready; } }
        public void Connect()
        {
            if (State != LinkState.Ready) { State = ThreadsLoaded ? State : LinkState.Checking; Fire(); }
            Background(() => { var res = CheckNow(); OnUi(() => ApplyCheck(res)); }, "connect");
        }
        class CheckResult { public LinkState State; public RemoteStatus Status; public string Detail; public List<Conversation> Threads; public bool More; }
        CheckResult CheckNow()
        {
            var r = new CheckResult(); RemoteStatus st; string detail;
            r.State = Link.Check(out st, out detail); r.Status = st; r.Detail = detail;
            if (r.State == LinkState.Ready) { bool more; r.Threads = Link.ParseThreads(Link.Threads(0, 50), out more); r.More = more; }
            return r;
        }
        void ApplyCheck(CheckResult r)
        {
            State = r.State; StateDetail = r.Detail;
            if (r.Status != null)
            {
                Status = r.Status;
                if (r.Status.Notices != null) { var drafts = Notices.ToDictionary(n => n.Key, n => n); Notices = r.Status.Notices.OrderByDescending(n => n.Time).ToList(); foreach (var n in Notices) { PhoneNotice old; if (drafts.TryGetValue(n.Key, out old)) { n.Draft = old.Draft; } } }
            }
            if (r.Threads != null) ApplyThreads(r.Threads, r.More, false);
            Text13Ready();   // 1.3: full history, scheduled texts, phone backups (History13.cs, Schedule13.cs)
            Fire();
        }
        public void LoadThreads(bool more)
        {
            if (!Ready || LoadingThreads) return;
            LoadingThreads = true; Fire();
            int off = more ? Threads.Count : 0;
            Background(() => { bool m; var l = Link.ParseThreads(Link.Threads(off, 50), out m); OnUi(() => { LoadingThreads = false; if (l != null) ApplyThreads(l, m, more); Fire(); }); }, "threads");
        }
        void ApplyThreads(List<Conversation> l, bool more, bool append)
        {
            foreach (var c in l)
            {
                c.Pinned = L.Pinned.Contains(c.Id);
                long read; if (L.ReadUpTo.TryGetValue(c.Id, out read) && read >= J.UnixMs(c.Date)) c.Unread = 0;
            }
            if (append) Threads.AddRange(l.Where(c => !Threads.Any(x => x.Id == c.Id))); else Threads = l;
            foreach (var c in Threads.Where(x => x.Group)) Groups.Fill(c, Threads);   // 1.1: names for a group's people from older Remotes too
            ThreadsMore = more; ThreadsLoaded = true;
            if (Open != null && Open.Id != null) { var same = Threads.FirstOrDefault(c => c.Id == Open.Id); if (same != null) { same.Unread = 0; Open = same; } }
        }
        public int UnreadTotal { get { return Threads.Sum(c => c.Unread); } }
        // the list as shown: pinned first, then newest; with a search, the conversations whose name, number or last text match
        public List<Conversation> Shown()
        {
            var q = (Query ?? "").Trim();
            IEnumerable<Conversation> l = Threads;
            if (q.Length > 0) l = l.Where(c => c.Title.IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || (c.Snippet ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) >= 0 || c.Addresses.Any(a => Sms.CleanNumber(a).Contains(Sms.CleanNumber(q)) && Sms.CleanNumber(q).Length >= 3));
            return l.OrderByDescending(c => c.Pinned).ThenByDescending(c => c.Date).ToList();
        }

        // ================================================================ a conversation
        public void OpenThread(Conversation c)
        {
            if (c == null) return;
            NewMode = false; Open = c; OpenMsgs = new List<Message>(); OpenMore = false; OpenError = null; JumpId = null; JumpOlderOnly = false;
            MarkRead(c);
            if (c.Id == null) { Fire(); return; }
            LoadingThread = true; Fire();
            var id = c.Id;
            Background(() =>
            {
                bool more; var r = Link.Thread(id, null); var l = Link.ParseMessages(r, out more);
                OnUi(() =>
                {
                    if (Open == null || Open.Id != id) return;
                    LoadingThread = false;
                    if (l == null) OpenError = r.NoAnswer ? "Hallow Remote didn't answer." : "Hallow Remote couldn't open this conversation: " + Fmt.OneLine(r.Text, 100);
                    else { OpenMsgs = l.OrderBy(m => m.Date).ToList(); OpenMore = more || HistoryHasOlder(id, OpenMsgs); OpenMsgs.AddRange(Pending.Where(p => p.ThreadId == id && !OpenMsgs.Any(m => m.Id != null && m.Id == p.Id))); LoadPictures(); }
                    Fire();
                });
            }, "thread");
        }
        public void LoadOlder()
        {
            if (Open == null || Open.Id == null || LoadingThread) return;
            if (LoadOlderFromHistory()) return;   // 1.3: the history on this PC first (at once)
            if (!OpenMore) return;
            var known = OpenMsgs.Where(m => m.Id != null && m.Date != DateTime.MinValue).ToList(); if (known.Count == 0) return;
            long before = J.UnixMs(known.Min(m => m.Date)); var id = Open.Id;
            LoadingThread = true; Fire();
            Background(() =>
            {
                bool more; var l = Link.ParseMessages(Link.Thread(id, before), out more);
                OnUi(() => { if (Open == null || Open.Id != id) return; LoadingThread = false; if (l != null) { OpenMsgs.InsertRange(0, l.Where(m => !OpenMsgs.Any(x => x.Id == m.Id)).OrderBy(m => m.Date)); OpenMore = more; LoadPictures(); } Fire(); });
            }, "older");
        }
        public void CloseThread() { Open = null; NewMode = false; OpenMsgs = new List<Message>(); Fire(); }
        public void MarkRead(Conversation c)
        {
            if (c == null || c.Id == null) return;
            long t = J.UnixMs(c.Date == DateTime.MinValue ? Now() : c.Date); long old;
            if (!L.ReadUpTo.TryGetValue(c.Id, out old) || old < t) { L.ReadUpTo[c.Id] = t; L.Save(); }
            if (c.Unread != 0) { c.Unread = 0; Fire(); }
            PopupRead(c.Id);
        }
        public void MarkAllRead() { foreach (var c in Threads.Where(x => x.Unread > 0).ToList()) MarkRead(c); }
        public void TogglePin(Conversation c)
        {
            if (c == null || c.Id == null) return;
            c.Pinned = !c.Pinned;
            if (c.Pinned) { if (!L.Pinned.Contains(c.Id)) L.Pinned.Add(c.Id); } else L.Pinned.Remove(c.Id);
            L.Save(); Fire();
        }
        // pictures of an MMS: Remote fetches them from the phone (each up to 2 MB) and hands over a temp file
        void LoadPictures() { foreach (var m in OpenMsgs) foreach (var p in m.Mms.Where(x => x.Mime.StartsWith("image/") && x.File == null && x.Bytes == null && !x.Loading && !x.Failed)) LoadMms(m, p); }
        public void LoadMms(Message m, MmsPart p)
        {
            if (m.Id == null || p.File != null || p.Bytes != null || p.Loading) return;
            p.Loading = true; p.Failed = false;
            Background(() => { var f = Link.MmsFile(Link.Mms(m.Id, p.PartId)); OnUi(() => { p.Loading = false; p.File = f; p.Failed = f == null; Fire(); }); }, "mms");
        }
        public void OpenPicture(MmsPart p) { if (p != null && p.File != null) W.Shell.OpenFile(p.File); }
        public void OpenLink(string url) { if (Links.Safe(url)) W.Shell.OpenUrl(url); }
        public void Copy(Message m) { if (m != null && W.Shell.Copy(m.Body ?? "")) Say("Copied."); }

        // ================================================================ sending
        public bool CanSend { get { return Ready && Status.CanSend; } }
        public int Sending { get { return Pending.Count(m => m.State == "sending"); } }
        public int Failed { get { return Pending.Count(m => m.State == "failed"); } }
        // the recipient of a new message: a contact's name from the list, or a number
        public string ResolveTo(string typed, out Conversation existing)
        {
            existing = null; var t = (typed ?? "").Trim(); if (t.Length == 0) return null;
            existing = Threads.FirstOrDefault(c => !c.Group && !string.IsNullOrEmpty(c.Name) && string.Equals(c.Name.Trim(), t, StringComparison.OrdinalIgnoreCase));
            if (existing != null) return existing.To;
            if (!Sms.ValidNumber(t)) return null;
            existing = Threads.FirstOrDefault(c => !c.Group && c.Addresses.Any(a => Sms.SameNumber(a, t)));
            return Sms.CleanNumber(t);
        }
        public List<Conversation> Suggestions(string typed)
        {
            var t = (typed ?? "").Trim(); if (t.Length == 0) return new List<Conversation>();
            return Threads.Where(c => !c.Group && (c.Name != null && c.Name.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0 || Sms.CleanNumber(t).Length >= 3 && c.Addresses.Any(a => Sms.CleanNumber(a).Contains(Sms.CleanNumber(t))))).Take(6).ToList();
        }
        public void StartNew() { NewMode = true; Open = null; NewTo = ""; NewPeople.Clear(); Choosing = null; OpenMsgs = new List<Message>(); Fire(); LoadContacts(false); }   // 1.5: the phone's contacts (Contacts15.cs)
        // null = on its way; else why not (shown under the box)
        public string SendText(string text)
        {
            if (Attached != null || Preparing || AttachError != null) return SendPicture(text);   // 1.5: a picture (Picture15.cs)
            text = (text ?? "").TrimEnd();
            if (text.Trim().Length == 0) return "Type a message first.";
            if (!Ready) return "Not connected to your phone right now.";
            if (!Status.CanSend) return "Remote for Android isn't allowed to send texts - allow SMS on the phone.";
            string to; string threadId = null;
            if (NewMode)
            {
                Conversation ex; var why = NewTarget(out to, out ex); if (why != null) return why;   // 1.5: the people picked (Contacts15.cs), else the typed name / number
                if (ex != null) { OpenThread(ex); threadId = ex.Id; }
                else { NewMode = false; Open = new Conversation { Id = null, Addresses = to.Split(',').ToList(), Date = Now() }; OpenMsgs = new List<Message>(); }
            }
            else { Message sent; return SendTo(Open, text, out sent); }   // 1.1: the same way a pop-up's reply goes (groups: to everyone)
            var m = new Message { Out = true, Status = "sending", Body = text, Date = Now(), ThreadId = threadId, ClientId = Guid.NewGuid().ToString("N").Substring(0, 12), To = to };
            OpenMsgs.Add(m); Pending.Add(m);
            if (Open != null && Open.Id != null) { Open.Snippet = text; Open.Date = m.Date; }
            if (threadId != null) Drafts.Remove(threadId);
            Fire();
            DoSend(m);
            return null;
        }
        void DoSend(Message m)
        {
            Background(() =>
            {
                var r = Link.Send(m.To, m.Body);
                OnUi(() =>
                {
                    if (r.NoAnswer) { m.Status = "failed"; m.Error = "Hallow Remote didn't answer - is it still running?"; }
                    else if (!r.Ok) { m.Status = "failed"; m.Error = Fmt.OneLine(r.Text, 140); }
                    else
                    {
                        var d = J.Obj(r.Json);
                        var st = (J.Str(d, "status") ?? "").ToLowerInvariant(); var ok = J.Bool(d, "ok");
                        m.JobId = J.Str(d, "jobId", "clientId", "id");
                        if (ok == false || st == "failed" || st == "error") { m.Status = "failed"; m.Error = J.Str(d, "error") ?? "The phone couldn't send it."; }
                        else if (st == "sending" || st == "queued" || st == "pending") m.Status = "sending";
                        else { m.Status = st.Length > 0 ? st : "sent"; Confirmed(m, J.Str(d, "messageId"), J.Str(d, "threadId")); }
                    }
                    Fire();
                });
            }, "send");
        }
        // the phone said it's sent: the text keeps its place; a new conversation gets its id (and the list its new line)
        void Confirmed(Message m, string messageId, string threadId)
        {
            if (messageId != null) m.Id = messageId;
            if (m.State != "failed") Pending.Remove(m);
            if (m.ThreadId == null && threadId != null)
            {
                m.ThreadId = threadId;
                if (Open != null && Open.Id == null && (Open.To == m.To || Open.Addresses.Any(a => Sms.SameNumber(a, m.To)))) Open.Id = threadId;   // 1.5: a new group (several numbers) too
            }
            var c = Threads.FirstOrDefault(x => x.Id == m.ThreadId);
            if (c != null) { c.Snippet = string.IsNullOrEmpty(m.Body) && IsPicture(m) ? "Picture" : m.Body; c.Date = m.Date; } else if (Ready) LoadThreads(false);
        }
        public void Retry(Message m)
        {
            if (m == null || m.State != "failed" || m.To == null) return;
            if (!CanSend) { Say("Not connected to your phone right now."); return; }
            m.Status = "sending"; m.Error = null; m.Date = Now();
            if (!Pending.Contains(m)) Pending.Add(m);
            OpenMsgs.Remove(m); OpenMsgs.Add(m); Fire();
            if (IsPicture(m)) DoSendPicture(m); else DoSend(m);   // 1.5: a picture goes again as a picture
        }
        // texts the phone never confirmed turn into "failed - retry" after two minutes
        public void CheckPending()
        {
            var now = Now(); bool changed = false;
            foreach (var m in Pending.Where(x => x.State == "sending" && now - x.Date > (IsPicture(x) ? PictureTimeout : SendTimeout))) { m.Status = "failed"; m.Error = "The phone didn't confirm it in time."; changed = true; }
            if (changed) Fire();
            CheckDial();   // 1.2: a call the phone never started
            CheckAnswer();   // 1.4: an answer the phone never confirmed
        }

        // ================================================================ search (the list filters at once; Remote searches every text)
        int searchSeq;
        public void SetQuery(string q)
        {
            Query = q ?? ""; Hits = null; HitsFromHistory = false; var t = Query.Trim(); var n = ++searchSeq;
            if (t.Length >= 2 && SearchHistory(t)) { Fire(); return; }   // 1.3: every text kept on this PC, with from:/has:/dates
            if (t.Length < 2 || !Ready) { Searching = false; Fire(); return; }
            Searching = true; Fire();
            Background(() => { bool more; var l = Link.ParseMessages(Link.Search(t), out more); OnUi(() => { if (n != searchSeq) return; Searching = false; Hits = l ?? new List<Message>(); Fire(); }); }, "search");
        }
        public Conversation ThreadOf(Message m) { return m == null ? null : Threads.FirstOrDefault(c => c.Id == m.ThreadId); }

        // ================================================================ phone notifications
        public void ReplyNotice(PhoneNotice n, string text)
        {
            var a = n == null ? null : n.ReplyAction; text = (text ?? "").Trim();
            if (a == null || text.Length == 0 || n.Sending) return;
            n.Sending = true; n.Error = null; n.Draft = text; Fire();
            Background(() =>
            {
                var r = Link.ReplyNotice(n.Key, a.Index, text);
                OnUi(() => { n.Sending = false; if (r.Ok) { n.Draft = null; Say("Replied in " + n.AppName + "."); } else { n.Error = r.NoAnswer ? "Hallow Remote didn't answer." : Fmt.OneLine(r.Text, 120); Fire(); } });
            }, "reply");
        }
        public void Dismiss(PhoneNotice n)
        {
            if (n == null) return;
            Background(() =>
            {
                var r = Link.Dismiss(n.Key);
                OnUi(() => { if (r.Ok) Notices.Remove(n); else Message = "The phone didn't dismiss it: " + (r.NoAnswer ? "Hallow Remote didn't answer." : Fmt.OneLine(r.Text, 100)); Fire(); });
            }, "dismiss");
        }
        public string ClearAll()
        {
            if (Notices.Count == 0) return "nothing";
            if (!Ask.Confirm(Win, "Clear all notifications?", Fmt.Count(Notices.Count, "notification") + " " + (Notices.Count == 1 ? "is" : "are") + " dismissed on your phone too, like swiping them away there. The apps and their messages stay.", "Clear all", "Keep them", AskTone.Careful)) return "declined";
            foreach (var n in Notices.ToList()) Dismiss(n);
            return null;
        }

        // ================================================================ calls
        public void DeclineCall()
        {
            if (Call == null) return;
            var c = Call;
            Background(() =>
            {
                var r = Link.DeclineCall();
                OnUi(() => { if (r.Ok) { if (Call == c) Call = null; Toasts.CloseCall(); } else Message = "The phone didn't decline the call: " + (r.NoAnswer ? "Hallow Remote didn't answer." : Fmt.OneLine(r.Text, 100)); Fire(); });
            }, "decline");
        }

        // ================================================================ what the phone says (msg-watch)
        void WatchLoop()
        {
            var first = CheckNow(); OnUi(() => ApplyCheck(first));
            while (!exiting)
            {
                try
                {
                    if (State != LinkState.Ready) { Thread.Sleep(8000); if (exiting) break; var res = CheckNow(); OnUiWait(() => ApplyCheck(res)); continue; }
                    var n = WatchOnce(WatchMs);
                    if (n == -1) { Thread.Sleep(2000); var res = CheckNow(); OnUiWait(() => ApplyCheck(res)); }
                    else if (n < 0) Thread.Sleep(5000);
                }
                catch (Exception e) { Crash.Write(e, "watch"); Thread.Sleep(5000); }
            }
        }
        // one long poll: the number of events, -1 = Remote is gone, -2 = Remote refused
        public int WatchOnce(int ms)
        {
            var r = Link.Watch(cursor, ms + 5000);
            if (r.NoAnswer) return -1;
            if (!r.Ok) { if (r.Unknown) OnUi(() => { State = LinkState.TooOld; Fire(); }); return -2; }
            string cur; var evs = Link.Events(r, out cur);
            if (cur != null) cursor = cur;
            if (evs.Count > 0) OnUiWait(() => ApplyEvents(evs));
            return evs.Count;
        }
        public void ApplyEvents(List<Dictionary<string, object>> evs)
        {
            bool reload = false;
            // 1.6: a text in a conversation the phone no longer lists, in the same batch, is never shown or announced
            var removed = new HashSet<string>(evs.Where(x => (J.Str(x, "kind", "type", "event") ?? "").ToLowerInvariant() == "threads-removed").SelectMany(RemovedIds));
            foreach (var e in evs)
            {
                var kind = (J.Str(e, "kind", "type", "event") ?? "").ToLowerInvariant();
                if (kind == "sms" || kind == "mms" || kind == "message" || kind == "text") { if (removed.Count > 0) { var rm = Parse.Msg(J.Get(e, "message") ?? e); var rt = Parse.Thread(J.Get(e, "thread")); var tid = rm != null && rm.ThreadId != null ? rm.ThreadId : rt != null ? rt.Id : null; if (tid != null && removed.Contains(tid)) continue; } reload |= OnText(e); }
                else if (kind == "sent" || kind == "send-result" || kind == "result" || kind == "sms-sent") OnSendResult(e);
                else if (kind == "delivered") { var id = J.Str(e, "messageId", "id"); foreach (var m in OpenMsgs.Where(x => x.Id != null && x.Id == id)) m.Status = "delivered"; }
                else if (kind == "notification" || kind == "notification-posted")
                {
                    var n = Parse.Notice(J.Get(e, "notification") ?? e); if (n == null) continue;
                    var old = Notices.FirstOrDefault(x => x.Key == n.Key); if (old != null) { n.Draft = old.Draft; Notices.Remove(old); }
                    Notices.Insert(0, n);
                    if (Notices.Count > 200) Notices.RemoveRange(200, Notices.Count - 200);
                }
                else if (kind == "notification-removed") { var k = J.Str(e, "key", "id"); Notices.RemoveAll(x => x.Key == k); }
                else if (kind == "call") OnCall(Parse.Call(J.Obj(J.Get(e, "call")) ?? e));
                else if (kind == "dial" || kind == "end-call") { OnDialEvent(kind, e); if (kind == "end-call") OnInCallEnd(e); }   // 1.2: the phone's answer to Call from PC (1.4: and End call on a call answered here)
                else if (kind == "answer-call" || kind == "call-audio") OnAnswerEvent(kind, e);   // 1.4: the phone's answer to Answer / Move audio
                else if (kind == "schedule" || kind == "schedule-cancel" || kind == "schedules") OnScheduleEvent(kind, e);   // 1.3: scheduled texts
                else if (kind == "backup") LoadBackups();   // 1.3: a phone backup arrived in Hallow Remote
                else if (kind == "contacts") OnContactsEvent(e);   // 1.5: the phone sent its contacts (Contacts15.cs)
                else if (kind == "status" || kind == "sync" || kind == "threads" || kind == "reload") reload = true;
                else if (kind == "threads-removed") { OnThreadsRemoved(RemovedIds(e)); reload = true; }   // 1.6: conversations the phone no longer lists (Folder16.cs)
            }
            Fire();
            if (reload && !exiting) Connect();
        }
        bool OnText(Dictionary<string, object> e)
        {
            var m = Parse.Msg(J.Get(e, "message") ?? e); if (m == null) return false;
            var tc = Parse.Thread(J.Get(e, "thread"));
            if (m.ThreadId == null && tc != null) m.ThreadId = tc.Id;
            if (m.Date == DateTime.MinValue) m.Date = Now();
            HistoryKeep(m, tc ?? Threads.FirstOrDefault(x => x.Id == m.ThreadId));   // 1.3
            // our own text coming back from the phone: the pending one gets its id instead of a second bubble
            if (m.Out)
            {
                var mine = Pending.FirstOrDefault(p => IsPicture(p) == (m.Mms.Count > 0) && (p.Body ?? "") == (m.Body ?? "") && (p.ThreadId == null || p.ThreadId == m.ThreadId));   // 1.5: a picture sent from here comes back as an MMS
                if (mine != null) { mine.Status = m.Status ?? "sent"; Confirmed(mine, m.Id, m.ThreadId); return false; }
            }
            bool viewing = Open != null && Open.Id != null && Open.Id == m.ThreadId;
            bool looking = viewing && Win != null && Win.IsActive && Win.Page == "messages";
            if (viewing && !OpenMsgs.Any(x => x.Id != null && x.Id == m.Id)) { OpenMsgs.Add(m); foreach (var p in m.Mms.Where(x => x.Mime.StartsWith("image/"))) LoadMms(m, p); }
            var c = Threads.FirstOrDefault(x => x.Id == m.ThreadId);
            bool reload = false;
            if (c == null && tc != null) { c = tc; c.Pinned = L.Pinned.Contains(c.Id); c.Unread = 0; Threads.Add(c); Groups.Fill(c, Threads); }
            else if (c != null && tc != null) { if (tc.Members.Count > 0) c.Members = tc.Members; c.Device = tc.Device; }   // 1.6: the newest word on the phone type wins
            if (c != null)
            {
                c.Snippet = m.Body.Length > 0 ? m.Body : m.Mms.Count > 0 ? "Picture" : c.Snippet; if (m.Date > c.Date) c.Date = m.Date;
                if (!m.Out) { if (looking) MarkRead(c); else c.Unread++; }
            }
            else reload = true;
            if (!m.Out && !looking) NotifyText(c, m);
            return reload;
        }
        void OnSendResult(Dictionary<string, object> e)
        {
            var job = J.Str(e, "jobId", "clientId", "id");
            var m = Pending.FirstOrDefault(p => p.JobId != null && p.JobId == job || p.ClientId == job); if (m == null) return;
            if (J.Bool(e, "ok") == false || (J.Str(e, "status") ?? "").ToLowerInvariant() == "failed") { m.Status = "failed"; m.Error = J.Str(e, "error") ?? "The phone couldn't send it."; }
            else { m.Status = J.Str(e, "status") ?? "sent"; if (m.Status == "sending") m.Status = "sent"; Confirmed(m, J.Str(e, "messageId"), J.Str(e, "threadId")); }
        }
        void OnCall(CallInfo c)
        {
            if (c == null) return;
            OnDialCallState(c);   // 1.2: a call started from here ends when the phone hangs up
            OnAnswerCallState(c);   // 1.4: a call answered here goes on / ends
            if (c.State == "ringing" || c.State == "incoming")
            {
                if (string.IsNullOrWhiteSpace(c.Name)) { var t = Threads.FirstOrDefault(x => !x.Group && x.Addresses.Any(a => Sms.SameNumber(a, c.Number))); if (t != null) c.Name = t.Name; }
                Call = c;
                if (S.Notifications && !GameNow) Toast("call", c.Who, "Incoming call", null);
            }
            else { Call = null; Toasts.CloseCall(); }
        }
        // the incoming-call notice (texts: NotifyText, Controller11.cs)
        void Toast(string kind, string title, string text, string threadId)
        {
            Log(kind, title, text, threadId);
            if (Inline) return;
            LastToastThread = threadId;
            Toasts.ShowCall(this, title);
        }
        // a notice was clicked: the window on that conversation
        public void OpenFromToast(string threadId)
        {
            if (Win == null) return;
            Win.Go("messages");
            var c = threadId == null ? null : Threads.FirstOrDefault(x => x.Id == threadId);
            if (c != null) OpenThread(c);
            if (!Inline) Win.Bring();
        }

        // ================================================================ forget
        public string Forget()
        {
            if (!Ask.Confirm(Win, "Forget everything on this PC?", "Hallow Remote's copy of your texts on this PC (its encrypted cache) and Hallow Messages' pins and read marks are cleared, and so is the full history this app keeps on this PC (if it is on). Nothing is deleted on your phone - your texts stay there.\n\nThis can't be undone here. While Messages on your PC stays on in Remote for Android, Hallow Remote fetches your conversations again; turn it off on the phone to stop that.", "Forget everything", "Keep it", AskTone.Danger)) return "declined";
            Background(() =>
            {
                var r = Link.Forget();
                OnUi(() =>
                {
                    if (!r.Ok) { Say(r.NoAnswer ? "Hallow Remote isn't running, so its copy couldn't be cleared - nothing was forgotten." : r.Unknown ? "Update Hallow Remote to 1.31 to forget its copy." : "Hallow Remote said: " + Fmt.OneLine(r.Text, 120)); return; }
                    if (History != null) History.Forget(); HitsFromHistory = false; JumpId = null; JumpOlderOnly = false;   // 1.3
                    Photos.Forget();   // 1.7: no contact photo or picture stays in memory
                    L.Clear(); Threads = new List<Conversation>(); ThreadsLoaded = false; Open = null; OpenMsgs = new List<Message>(); Pending.Clear(); Notices.Clear(); Hits = null; Query = ""; Drafts.Clear(); Call = null; DialNumber = ""; Contacts = null; ContactsAt = null; NewPeople.Clear(); DropAttachment();
                    Say("Forgotten: this PC no longer holds your texts.");
                });
            }, "forget");
            return null;
        }

        // ================================================================ look
        public void ApplyLook(bool force)
        {
            var light = Look.Resolve(S.Look, Accent.FilePath); var acc = Accent.Pick(S.UseHallowAccent);
            if (!force && light == Look.IsLight && acc == Accent.Hex) return;
            Look.IsLight = light; Accent.Hex = acc; Program.LoadTheme(Application.Current); Look.TitleBars();
            if (Win != null) Win.Rebuild();
            WriteStatus(false);
        }
        void ShowCrashNotice()
        {
            var f = Crash.Files().FirstOrDefault(); if (f == null || f.Name == S.LastCrashShown) return;
            S.LastCrashShown = f.Name; S.Save();
            if (f.LastWriteTime < DateTime.Now.AddDays(-30)) return;
            Message = "Hallow Messages closed unexpectedly last time. A crash report was saved on this PC (Settings > About). Nothing was sent anywhere.";
        }
        public void OpenFolder(string dir) { if (Inline || Paths.TestMode) return; try { Directory.CreateDirectory(dir); Process.Start("explorer.exe", "\"" + dir + "\""); } catch { } }
        public void StartRemote() { if (W.Remote.Start()) { Say("Starting Hallow Remote..."); var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; t.Tick += (s, e) => { t.Stop(); Connect(); }; t.Start(); } else Connect(); }

        // ================================================================ the family pipe (counts only)
        static string Ok(Dictionary<string, object> d) { return "ok " + Family.Json(d); }
        public static readonly string[] Pages = { "messages", "notifications", "scheduled", "settings" };
        public string Command(string line)
        {
            var l = (line ?? "").Trim(); if (l.Length == 0) return "error no command";
            int sp = l.IndexOf(' '); var cmd = (sp < 0 ? l : l.Substring(0, sp)).ToLowerInvariant(); var arg = sp < 0 ? "" : l.Substring(sp + 1).Trim().ToLowerInvariant();
            if (cmd == "ping") return Ok(new Dictionary<string, object> { { "app", "Messages" }, { "version", Program.Version }, { "look", Look.IsLight ? "light" : "dark" } });
            if (cmd == "status") { string json = null; return OnUiWait(() => json = StatusJson()) && json != null ? "ok " + json : "error busy"; }
            if (cmd == "open") { string err = null; if (!OnUiWait(() => err = OpenPage(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "menu") { List<object> items = null; return OnUiWait(() => items = MenuItems()) ? Ok(new Dictionary<string, object> { { "app", "Messages" }, { "items", items } }) : "error busy"; }
            if (cmd == "invoke") { string err = null; if (!OnUiWait(() => err = Invoke(arg))) return "error busy"; return err == null ? "ok" : "error " + err; }
            if (cmd == "quit") { if (Sending > 0) return "error busy"; new Timer(_ => ui.BeginInvoke(new Action(Quit)), null, 300, Timeout.Infinite); return "ok"; }
            return "error unknown command";
        }
        public string OpenPage(string page)
        {
            var p = string.IsNullOrEmpty(page) ? "messages" : page;
            if (!Pages.Contains(p)) return "unknown page";
            if (Win == null) return "no window";
            Win.Go(p); Win.Bring(); return null;
        }
        public List<object> MenuItems()
        {
            Func<string, string, Dictionary<string, object>> it = (id, label) => new Dictionary<string, object> { { "id", id }, { "label", label } };
            var n = UnreadTotal;
            return new List<object> { it("messages", "Messages" + (n > 0 ? " (" + n + ")" : "")), it("new", "New message"), it("notifications", "Phone notifications" + (Notices.Count > 0 ? " (" + Notices.Count + ")" : "")), new Dictionary<string, object> { { "id", "-" } }, it("settings", "Settings") };
        }
        public string Invoke(string id)
        {
            if (Pages.Contains(id)) return OpenPage(id);
            if (id == "new") { if (Win == null) return "no window"; Win.Go("messages"); StartNew(); Win.Bring(); return null; }
            return "unknown item";
        }
        // status.json: counts and states only - never a message, a name, a number, a notification's words or an app's name
        public string StatusJson()
        {
            return Family.Json(new Dictionary<string, object> {
                { "app", "Messages" }, { "version", Program.Version }, { "updated", Family.Time(DateTime.Now) }, { "running", !exiting },
                { "link", State.ToString().ToLowerInvariant() }, { "remoteInstalled", State != LinkState.NotInstalled }, { "paired", Status.Paired && State != LinkState.NotPaired },
                { "conversations", Threads.Count }, { "unread", UnreadTotal }, { "notifications", Notices.Count }, { "scheduled", ScheduledOpen }, { "historyOn", S.HistoryOn }, { "historyTexts", History != null ? History.Count : 0 }, { "sending", Sending }, { "failed", Failed },
                { "callRinging", Call != null }, { "callingFromPc", CallingNow }, { "callOnPc", InCallNow }, { "callSoundOnPc", InCallNow && InCall.Audio == "pc" },{ "notificationsOn", S.Notifications }, { "gameRunning", GameNow }, { "quietNow", QuietNow }, { "popups", Popups.Count }, { "trayMode", TrayIcon != null },
                { "look", Look.IsLight ? "light" : "dark" }, { "lastCrash", Crash.Last().HasValue ? Family.Time(Crash.Last().Value) : null } });
        }
        public void WriteStatus(bool force)
        {
            if (Inline) return;
            if (statusSoon == null) { statusSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) }; statusSoon.Tick += (s, e) => { statusSoon.Stop(); var json = StatusJson(); var key = System.Text.RegularExpressions.Regex.Replace(json, "\"updated\":\"[^\"]*\"", ""); if (key == lastStatus && !force) return; lastStatus = key; new Thread(() => Family.WriteStatus(json)) { IsBackground = true }.Start(); }; }
            if (force) lastStatus = null;
            statusSoon.Stop(); statusSoon.Start();
        }
        public Action ShutdownApp; public bool Exiting { get { return exiting; } }   // 1.6.1: tests (closing the window without ending the test run)
        public void Quit()
        {
            if (exiting) return; exiting = true;
            try { Family.WriteStatus(StatusJson()); } catch { }
            try { if (InCall != null && InCall.Session != null) InCall.Session.Restore(Audio); } catch { }   // 1.4: the audio devices back as they were
            Family.Stopping = true;
            Toasts.CloseAll();
            if (TrayIcon != null) TrayIcon.Dispose();
            if (Win != null) { Win.ClosingForQuit = true; Win.Close(); }
            if (ShutdownApp != null) ShutdownApp(); else Application.Current.Shutdown();
        }

        // ================================================================ Hallow Messages' own updates
        GhRelease pending; public string UpdateText;
        public void CheckForUpdate(bool manual)
        {
            if (Paths.TestMode || Inline) return;
            if (manual) UpdateText = "Checking the update server for a newer Hallow Messages...";
            new Thread(() =>
            {
                var r = Updater.Latest(W.Net);
                ui.BeginInvoke(new Action(() =>
                {
                    S.LastUpdateCheck = DateTime.Now.ToString("s"); S.Save();
                    if (r == null) { if (manual) UpdateText = "Couldn't reach the update server - try again later."; }
                    else if (!Updater.IsNewer(r)) { if (manual) UpdateText = "You have the newest version (v" + Program.Version + ")."; }
                    else { pending = r; UpdateText = "Hallow Messages v" + Updater.Ver(r.Version) + " is available."; if (!manual) Message = UpdateText + " Settings > About installs it."; }
                    Fire();
                }));
            }) { IsBackground = true }.Start();
        }
        public bool HasUpdate { get { return pending != null; } }
        public void InstallUpdate(Window owner)
        {
            if (pending == null) return;
            if (Sending > 0) { Ask.Tell(owner, "Update Hallow Messages", "A text is still being sent - update when it's done."); return; }
            if (!Ask.Confirm(owner, "Update Hallow Messages", "Install Hallow Messages v" + Updater.Ver(pending.Version) + " now?\n\nIt downloads from Hallow's release page, checks the file, and reopens by itself.", "Install now", "Not now", AskTone.Plain)) return;
            var r = pending; UpdateText = "Updating..."; Fire();
            new Thread(() => { var err = Updater.Install(W.Net, r); ui.BeginInvoke(new Action(() => { UpdateText = err ?? "Installing - Hallow Messages reopens by itself."; Fire(); })); }) { IsBackground = true }.Start();
        }
    }
}
