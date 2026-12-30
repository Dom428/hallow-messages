// Hallow Messages tests. Strict rules: never the real Hallow Remote, phone, clipboard, browser or registry. HALLOW_MESSAGES_TESTDIR =
// %TEMP%\HallowMessagesTest<pid>, so settings, local.json and status.json go there, and <test dir>\remote-pipe.txt names a test-only
// pipe on which FakeRemotePipe (in this process) answers the msg-* commands from Demo.cs's made-up conversations - so the real pipe
// client (PipeRemote) is tested end to end. A fake GitHub on 127.0.0.1 for the update check. The temp folder is removed file by file.
//   tests\MessagesTests.exe
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;

namespace HallowMessages.Tests
{
    public class Req { public string Method, Path, ContentType; public byte[] Body; }
    public class Resp { public int Status = 200; public byte[] Body = new byte[0]; public string Location, ContentType = "application/octet-stream"; }

    // a tiny HTTP server on 127.0.0.1 (a printer's IPP and eSCL pages, the GitHub API)
    public class StandIn : IDisposable
    {
        readonly TcpListener l; public int Port; public Func<Req, Resp> Handle; public readonly List<Req> Seen = new List<Req>(); volatile bool stop;
        public string Url { get { return "http://127.0.0.1:" + Port; } }
        public StandIn(Func<Req, Resp> h)
        {
            Handle = h; l = new TcpListener(IPAddress.Loopback, 0); l.Start(); Port = ((IPEndPoint)l.LocalEndpoint).Port;
            new Thread(() =>
            {
                while (!stop)
                {
                    TcpClient c; try { c = l.AcceptTcpClient(); } catch { return; }
                    new Thread(() => Serve(c)) { IsBackground = true }.Start();
                }
            }) { IsBackground = true }.Start();
        }
        static string Line(Stream s)
        {
            var b = new List<byte>(); int x;
            while ((x = s.ReadByte()) >= 0 && x != '\n') b.Add((byte)x);
            return Encoding.ASCII.GetString(b.ToArray()).TrimEnd('\r');
        }
        void Serve(TcpClient c)
        {
            try
            {
                using (c) using (var s = c.GetStream())
                {
                    var first = Line(s); var parts = first.Split(' ');
                    var req = new Req { Method = parts[0], Path = parts.Length > 1 ? parts[1] : "/" };
                    int len = 0; string line;
                    while (!string.IsNullOrEmpty(line = Line(s)))
                    {
                        var i = line.IndexOf(':'); if (i < 0) continue;
                        var k = line.Substring(0, i).Trim().ToLowerInvariant(); var v = line.Substring(i + 1).Trim();
                        if (k == "content-length") int.TryParse(v, out len); if (k == "content-type") req.ContentType = v;
                    }
                    req.Body = new byte[len]; int got = 0; while (got < len) { int n = s.Read(req.Body, got, len - got); if (n <= 0) break; got += n; }
                    lock (Seen) Seen.Add(req);
                    var res = Handle(req) ?? new Resp { Status = 404 };
                    var head = "HTTP/1.1 " + res.Status + " X\r\nContent-Length: " + res.Body.Length + "\r\nConnection: close\r\nContent-Type: " + res.ContentType + "\r\n" + (res.Location != null ? "Location: " + res.Location + "\r\n" : "") + "\r\n";
                    var hb = Encoding.ASCII.GetBytes(head); s.Write(hb, 0, hb.Length); s.Write(res.Body, 0, res.Body.Length); s.Flush();
                }
            }
            catch { }
        }
        public void Dispose() { stop = true; try { l.Stop(); } catch { } }
    }


    // the fake Hallow Remote: a test-only pipe (its name from <test dir>\remote-pipe.txt) answered by a DemoRemote
    public class FakeRemotePipe : IDisposable
    {
        public readonly DemoRemote D; volatile bool stop; readonly string name;
        public FakeRemotePipe(DemoRemote d)
        {
            D = d; name = PipeRemote.PipeName;
            // three listeners, so one is always waiting (with one, a quick next call could find no pipe for a moment)
            for (int k = 0; k < 3; k++) new Thread(() =>
            {
                while (!stop)
                {
                    NamedPipeServerStream p = null;
                    try
                    {
                        p = new NamedPipeServerStream(name, PipeDirection.InOut, 8, PipeTransmissionMode.Byte, PipeOptions.None);
                        p.WaitForConnection();
                        if (stop) { p.Dispose(); break; }
                        var pp = p; p = null;
                        new Thread(() =>
                        {
                            try
                            {
                                var line = PipeRemote.ReadLine(pp, 3000);
                                var reply = line == null ? "error no command" : D.Handle(line);
                                if (reply != null) { var b = new UTF8Encoding(false).GetBytes(reply + "\n"); pp.Write(b, 0, b.Length); pp.Flush(); try { pp.WaitForPipeDrain(); } catch { } }
                                else Thread.Sleep(1500);   // "slow": never answers
                            }
                            catch { }
                            finally { try { pp.Dispose(); } catch { } }
                        }) { IsBackground = true }.Start();
                    }
                    catch { if (p != null) try { p.Dispose(); } catch { } Thread.Sleep(50); }
                }
            }) { IsBackground = true }.Start();
            for (int i = 0; i < 40 && !new PipeRemote().PipeThere(); i++) Thread.Sleep(25);
        }
        public void Dispose()
        {
            stop = true;
            for (int k = 0; k < 3; k++) try { using (var c = new NamedPipeClientStream(".", name, PipeDirection.InOut)) c.Connect(300); } catch { }   // wakes the waiting listeners
            for (int i = 0; i < 40 && new PipeRemote().PipeThere(); i++) Thread.Sleep(25);
        }
    }

    public static partial class Run
    {
        static int pass, fail;
        static void Ok(bool c, string name) { if (c) { pass++; Console.WriteLine("ok   " + name); } else { fail++; Console.WriteLine("FAIL " + name); } }
        static string Dir;

        [STAThread]
        public static int Main(string[] args)
        {
            Console.OutputEncoding = new UTF8Encoding(false);
            Dir = Path.Combine(Path.GetTempPath(), "HallowMessagesTest" + Process.GetCurrentProcess().Id);
            Environment.SetEnvironmentVariable("HALLOW_MESSAGES_TESTDIR", Dir);
            Environment.SetEnvironmentVariable("HALLOW_SYSTEM_LIGHT", "0");
            Directory.CreateDirectory(Dir);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            Program.LoadTheme(app);
            try
            {
                Ok(Paths.TestMode && Paths.Dir == Dir, "test mode is on (settings and status are in the temp folder)");
                Ok(typeof(Program).Assembly.GetName().Version.ToString() == "1.9.0.0" && FileVersion() == "1.9.0.0" && Program.Version == "1.9", "version 1.9 / FileVersion 1.9.0.0");
                Safety();
                SmsRules();
                NumberRules();
                LinkRules();
                TimeWords();
                LenientJson();
                Replies();
                PipeEndToEnd();
                LinkStates();
                ControllerBasics();
                Sending();
                NewMessages();
                IncomingAndNotices();
                PhoneNotifications();
                Calls();
                SearchRules();
                ForgetRules();
                StatusPrivacy();
                PipeCommands();
                SettingsDefaults();
                UpdateCheck();
                UiSmoke();
                GroupRules();
                GroupSending();
                Popups();
                DialRuleTable();       // 1.2: Call from PC
                DialProtocol();
                CallingFlows();
                CallingRefusals();
                CallingOlderVersions();
                DialPadRules();
                CallingUi();
                CallingOverThePipe();
                HistoryCrypto();       // 1.3: full history, scheduled texts, phone backups
                HistoryQueries();
                HistorySync();
                HistoryOlderVersions();
                HistorySearchAndJump();
                Scheduling();
                SchedulingOlderVersions();
                Backups();
                OldFilesLoad();
                StatusPrivacy13();
                Ui13();
                HistoryOverThePipe();
                AnswerProtocol();       // 1.4: Answer calls on your PC
                AnswerNeverByItself();
                AnswerFlows();
                AnswerRefusals();
                HandsFreeRules();
                AnswerWithoutBluetooth();
                AnswerSetup();
                Settings14Load();
                AnswerSafety();
                AnswerUi();
                PictureProtocol();      // 1.5: a picture from this PC, your contacts in New message
                PicturePrepare();
                PictureFlows();
                PictureRefusals();
                PictureClipboard();
                ContactsFlows();
                ContactsRefusals();
                NewGroupText();
                Privacy15();
                Ui15();
                DeviceRules();          // 1.6: who is on iPhone or Android, conversations the phone no longer lists, their bubbles
                DeviceInHistory();
                DropThreadsStore();
                ThreadsRemoved();
                BubbleColours();
                Ui16();
                Look19();               // 1.9: the new look - icons for every page, the smallest window, the bubble colours (tests\Messages19Tests.cs)
                LruRules();             // 1.7: contact photos kept in memory across windows (tests\Messages17Tests.cs)
                PhotoBookRules();
                PhotosShared();
                PicturesCached();
                Ui17();
                CloseQuits();   // tests\QuitTests.cs (1.6.1: closing the window no longer crashes) - last: quitting stops the app's pipe
            }
            catch (Exception e) { fail++; Console.WriteLine("FAIL exception: " + e); }
            Family.Stopping = true;
            Cleanup();
            Console.WriteLine();
            Console.WriteLine(pass + " passed, " + fail + " failed");
            return fail == 0 ? 0 : 1;
        }
        static string FileVersion() { var a = (System.Reflection.AssemblyFileVersionAttribute)Attribute.GetCustomAttribute(typeof(Program).Assembly, typeof(System.Reflection.AssemblyFileVersionAttribute)); return a == null ? null : a.Version; }
        static void Cleanup()
        {
            try
            {
                var root = Path.GetFullPath(Dir); var tmp = Path.GetFullPath(Path.GetTempPath());
                if (!Path.GetFileName(root).StartsWith("HallowMessagesTest") || !root.StartsWith(tmp, StringComparison.OrdinalIgnoreCase)) return;
                foreach (var f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)) if (f.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) try { File.SetAttributes(f, FileAttributes.Normal); File.Delete(f); } catch { }
                foreach (var d in Directory.GetDirectories(root, "*", SearchOption.AllDirectories).OrderByDescending(d => d.Length)) if (d.StartsWith(root + "\\", StringComparison.OrdinalIgnoreCase)) try { Directory.Delete(d, false); } catch { }
                Directory.Delete(root, false);
            }
            catch { }
        }
        static string PipeFile { get { return Path.Combine(Dir, "remote-pipe.txt"); } }
        static string Code(string only = "*.cs")
        {
            var srcDir = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(typeof(Run).Assembly.Location), @"..\src"));
            return Directory.Exists(srcDir) ? string.Join("\n", Directory.GetFiles(srcDir, only).Select(File.ReadAllText)) : "";
        }
        // a controller on the made-up phone, work done at once on this thread
        static Controller Make(DemoRemote r, out FakeShell sh)
        {
            sh = new FakeShell();
            return new Controller(new World { Remote = r, Games = new FakeGames(), Shell = sh }, new MessagesSettings(), new LocalState(), true, false);
        }
        static Controller Make(DemoRemote r) { FakeShell sh; return Make(r, out sh); }
        static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s)); }
        static List<Dictionary<string, object>> L(params Dictionary<string, object>[] e) { return e.ToList(); }
        static Dictionary<string, object> D(params object[] kv) { var d = new Dictionary<string, object>(); for (int i = 0; i + 1 < kv.Length; i += 2) d[(string)kv[i]] = kv[i + 1]; return d; }

        static void Safety()
        {
            Ok(Program.Main(new[] { "--snap" }) == 2, "a bare --snap returns at once (never starts the real app)");
            Ok(Program.Main(new[] { "--bogus" }) == 2, "an unknown flag returns at once (never starts the real app)");
            Ok(Program.Main(new[] { "--snap", "--tray" }) == 2, "--snap followed by a flag returns at once");
            Ok(PipeRemote.PipeName.StartsWith("HallowFamily.Remote.") && PipeRemote.PipeName.EndsWith(".test"), "test mode: Hallow Remote's pipe has the family's .test name (never the real Remote)");
            File.WriteAllText(PipeFile, "HallowFamily.Remote.someone-real");
            Ok(PipeRemote.PipeName.EndsWith(".test"), "a remote-pipe.txt without .test is ignored");
            File.WriteAllText(PipeFile, "HallowFamily.Remote." + Environment.UserName + ".test-msg" + Process.GetCurrentProcess().Id);
            Ok(PipeRemote.PipeName.Contains(".test-msg"), "the tests' own fake Remote pipe comes from the test dir");
            Ok(PipeRemote.Exe.StartsWith(Dir) && !new PipeRemote().Installed() && !new PipeRemote().Start(), "test mode: Hallow Remote's exe is looked for in the test dir, and never started");
            var rs = new RealShell();
            Ok(!rs.OpenUrl("https://example.com/") && !rs.Copy("x") && !rs.OpenFile(PipeFile), "test mode: no browser, no clipboard, no viewer");
            rs.SetStartWithWindows(true); var on = rs.StartsWithWindows() && File.Exists(Path.Combine(Dir, "test-autostart.txt"));
            rs.SetStartWithWindows(false);
            Ok(on && !rs.StartsWithWindows(), "test mode: Start with Windows goes to a test file, never the registry");
            Ok(Updater.Api.StartsWith("http://127.0.0.1") && !Net.Permitted("https://api.github.com/repos") && Net.Permitted("http://127.0.0.1:5/x"), "test mode: the network is only this PC");
            var code = Code();
            Ok(code.Length > 0 && !code.Contains("MessageBox.Show"), "the app's dialogs are its own - never MessageBox");
            Ok(code.Length > 0 && Regex.Matches(code, @"Clipboard\.").Count == 7 && Regex.Matches(Code("Shell.cs"), @"Clipboard\.").Count == 7, "the clipboard is only touched in RealShell (Copy, 1.2's Paste of a number, 1.5's Paste of a picture), fenced in test mode");
        }
        static void SmsRules()
        {
            var a = Sms.Count("hello");
            Ok(a.Units == 5 && a.Segments == 1 && a.PerSegment == 160 && !a.Unicode && Sms.CounterText("hello") == "5/160", "SMS: 5 plain characters = 5/160");
            Ok(Sms.Count(new string('a', 160)).Segments == 1 && Sms.Count(new string('a', 161)).Segments == 2 && Sms.Count(new string('a', 306)).Segments == 2 && Sms.Count(new string('a', 307)).Segments == 3, "SMS: 160 fits one text, then 153 per part");
            Ok(Sms.Count("€").Units == 2 && Sms.Count("[x]").Units == 5, "SMS: the GSM extension characters count twice");
            var e = Sms.Count("hi 🙂");
            Ok(e.Unicode && e.PerSegment == 70 && e.Units == 5, "SMS: an emoji makes it Unicode (70 per text, the emoji is 2)");
            Ok(Sms.Count(new string('ж', 71)).Segments == 2 && Sms.Count(new string('ж', 70)).Segments == 1, "SMS: Unicode 70 fits one, then 67 per part");
            Ok(Sms.CounterText(new string('a', 200)) == "2 texts · 106 left", "the counter says how many texts and what's left");
            Ok(Sms.Count("").Segments == 0 && Sms.CounterText("") == "0/160", "an empty box is 0/160");
        }
        static void NumberRules()
        {
            Ok(Sms.CleanNumber("+1 (555) 010-0199") == "+15550100199" && Sms.CleanNumber("555 0142") == "5550142", "numbers are cleaned before sending");
            Ok(Sms.SameNumber("+1 555-0142", "5550142") && Sms.SameNumber("+15550100142", "(555) 010-0142") && !Sms.SameNumber("+1 555-0142", "+1 555-0143") && !Sms.SameNumber("", "1"), "the same number written two ways is the same");
            Ok(Sms.ValidNumber("+1 555-0100") && Sms.ValidNumber("12345") && !Sms.ValidNumber("abc") && !Sms.ValidNumber("12") && !Sms.ValidNumber("jordan@example.com"), "what counts as a number to text");
            Ok(Fmt.Initials("Alex Rivera") == "AR" && Fmt.Initials("Bike club") == "BC" && Fmt.Initials("+1 555") == "#" && Fmt.Initials(null) == "#", "initials for the round pictures");
        }
        static void LinkRules()
        {
            var p = Links.Split("Route list is here: https://example.com/routes. Thanks");
            Ok(p.Count == 3 && p[1].Url == "https://example.com/routes" && p[1].Text == "https://example.com/routes" && p[2].Text == ". Thanks", "a link in a text is found (the full stop after it isn't part of it)");
            var w = Links.Split("see www.example.org");
            Ok(w.Count == 2 && w[1].Url == "https://www.example.org", "www. links open as https");
            Ok(Links.Split("javascript:alert(1) file:///C:/x").All(x => x.Url == null), "javascript: and file: are never links");
            Ok(Links.Safe("https://a.example") && !Links.Safe("file:///c:/x") && !Links.Safe("ms-settings:") && !Links.Safe(null), "only http / https open");
            FakeShell sh; var c = Make(new DemoRemote(), out sh);
            c.OpenLink("javascript:alert(1)"); Ok(sh.Opened.Count == 0, "a bad link is never opened");
            c.OpenLink("https://example.com/routes"); Ok(sh.Opened.Count == 1, "a link opens only when clicked (OpenLink) - nothing is fetched before");
        }
        static void TimeWords()
        {
            var now = new DateTime(2026, 12, 3, 14, 20, 0);
            Ok(Fmt.ListTime(now.AddMinutes(-5), now) == "14:15" && Fmt.ListTime(now.AddDays(-1), now) == "Yesterday" && Fmt.ListTime(new DateTime(2026, 11, 30), now) == "Mon" && Fmt.ListTime(new DateTime(2026, 10, 1), now) == "1 Oct" && Fmt.ListTime(new DateTime(2025, 10, 1), now) == "1 Oct 2025", "list times: today, yesterday, weekday, date");
            Ok(Fmt.Day(now, now) == "Today" && Fmt.Day(now.AddDays(-1), now) == "Yesterday" && Fmt.Day(new DateTime(2026, 11, 1), now) == "Sunday 1 November", "day lines in a conversation");
            Ok(Fmt.OneLine("a\n  b", 10) == "a b" && Fmt.OneLine("abcdefghij", 5).Length == 5, "snippets are one line");
        }
        static void LenientJson()
        {
            var t = Parse.Thread(J.Parse("{\"id\":7,\"address\":\"+1 555-0101\",\"unread\":true,\"date\":1764770000}"));
            Ok(t != null && t.Id == "7" && t.Addresses.Count == 1 && t.Unread == 1 && t.Date.Year == 2025 && t.Title == "+1 555-0101", "a conversation: number id, one address as a string, unread as true, seconds");
            var t2 = Parse.Thread(J.Parse("{\"id\":\"x\",\"addresses\":[\"1\",{\"address\":\"2\"}],\"name\":\"Group\",\"date\":\"2026-12-01T10:00:00\"}"));
            Ok(t2.Addresses.Count == 2 && t2.Group && t2.Date.Day == 1, "a group: addresses as strings or objects, an ISO date");
            Ok(Parse.Thread(J.Parse("{\"name\":\"no id\"}")) == null && Parse.Thread(null) == null, "a conversation without an id is skipped");
            var m = Parse.Msg(J.Parse("{\"id\":\"m\",\"threadId\":\"x\",\"body\":\"hi\",\"type\":2,\"date\":1764770000000,\"status\":\"delivered\",\"mms\":[{\"partId\":\"p\",\"mime\":\"IMAGE/JPEG\",\"size\":10}]}"));
            Ok(m.Out && m.State == "delivered" && m.Mms.Count == 1 && m.Mms[0].Mime == "image/jpeg" && m.Date.Year == 2025, "a message: Android's type 2 = sent, ms dates, MMS parts");
            Ok(Parse.Msg(J.Parse("{\"id\":\"m\",\"type\":\"in\"}")).State == "received" && new Message { Out = true, Status = "pending" }.State == "sending" && new Message { Out = true, Status = "error" }.State == "failed" && new Message { Out = true }.State == "sent", "message states in plain words");
            var s = Parse.Status(J.Parse("{\"paired\":true,\"enabled\":\"true\",\"missing\":[\"android.permission.READ_CONTACTS\",\"notifications\"]}"));
            Ok(s.Paired && s.MessagesOn && s.CanRead && !s.Contacts && !s.NoticeAccess && s.Missing.Count == 2, "Remote's status: other names for on, missing permissions as a list");
            var s2 = Parse.Status(J.Parse("{\"paired\":true,\"messagesOn\":true,\"permissions\":{\"readSms\":false}}"));
            Ok(!s2.CanRead && s2.CanSend, "Remote's status: permissions as an object");
            var n = Parse.Notice(J.Parse("{\"key\":\"k\",\"app\":\"org.x\",\"title\":\"T\",\"actions\":[{\"index\":2,\"title\":\"Reply\",\"reply\":true}]}"));
            Ok(n.AppName == "org.x" && n.ReplyAction != null && n.ReplyAction.Index == 2, "a notification: the reply action is found, the app name falls back to the package");
            Ok(J.Parse("{broken") == null && Parse.Status(null).Paired == false, "broken JSON is ignored, never a crash");
        }
        static void Replies()
        {
            var a = Reply.From("ok {\"a\":1}"); var b = Reply.From("error unknown command"); var c = Reply.From(null); var d = Reply.From("ok"); var e = Reply.From("error not paired");
            Ok(a.Ok && J.Obj(a.Json) != null && b.Unknown && !b.Ok && c.NoAnswer && d.Ok && d.Json == null && !e.Ok && !e.Unknown && e.Text == "not paired", "Remote's answers: ok / error / unknown command / no answer");
            var link = new RemoteLink(new DemoRemote());
            Ok(link.MmsFile(Reply.From("ok relative.png")) == null && link.MmsFile(Reply.From("ok " + Path.Combine(Dir, "nothing.png"))) == null, "an MMS path is used only when it's a full path to a file that exists");
            var exe = Path.Combine(Dir, "x.exe"); File.WriteAllText(exe, "x");
            Ok(link.MmsFile(Reply.From("ok " + exe)) == null, "an MMS 'picture' that is a program is refused");
        }
    }
}
