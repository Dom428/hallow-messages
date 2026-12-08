// Hallow Messages - the only way to the phone: Hallow Remote's family pipe ("HallowFamily.Remote.<user>", this Windows user only,
// never over the network). Hallow Remote 1.31 holds the phone link (pairing, link code, encryption, its own encrypted cache);
// Hallow Messages only asks it, one line per connection, and gets "ok <json>" / "error <text>" back:
//   msg-status                     is the phone paired, Messages on the phone on, which permissions it has (+ the current notifications)
//   msg-threads [offset count]     conversations, newest first
//   msg-thread <id> [before]       one conversation's messages (older pages with before = the oldest time shown, unix ms)
//   msg-search <text>              messages with that text, on the whole cache
//   msg-send <to> <base64 body>    a text to a number (several: comma-separated); the answer or a later event says sent / failed
//   msg-reply <key> <idx> <base64 text>   the inline reply of a phone notification
//   msg-dismiss <key> / msg-decline-call / msg-forget
//   msg-mms <messageId> <partId>   a picture of an MMS -> a temp file path
//   msg-watch [cursor]             waits for new things (texts, notifications, calls, send results) - a long poll
//   msg-dial <number> <sim|-> <id> / msg-end-call   1.2: Call from PC (Hallow Remote 1.32, Calls12.cs) - an older Remote: "unknown command"
//   msg-send-picture <to[,to]> <base64 JPEG> <base64 text|-> [clientId] / msg-contacts [refresh|-] [offset] [count]   1.5 (Hallow Remote 1.36, Picture15.cs, Contacts15.cs)
// A Remote older than 1.31 answers "error unknown command" -> "Update Hallow Remote to 1.31".
// Test mode: the pipe gets ".test" like the family's test copies (Hallow Remote's HALLOW_REMOTE_TESTDIR), or the name in
// <test dir>\remote-pipe.txt (the tests' fake Remote) - never the real Remote.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace HallowMessages
{
    public interface IRemote
    {
        string Call(string line, int replyMs);   // the raw reply line, or null when Remote isn't there / didn't answer
        bool PipeThere();
        bool Installed();
        bool Start();                            // opens the installed Hallow Remote (never in test mode)
    }

    public class Reply
    {
        public bool Ok, NoAnswer, Unknown; public string Text; public object Json;
        public static Reply From(string line)
        {
            if (line == null) return new Reply { NoAnswer = true, Text = "no answer" };
            var l = line.Trim();
            if (l == "ok" || l.StartsWith("ok ")) { var t = l.Length > 2 ? l.Substring(3).Trim() : ""; return new Reply { Ok = true, Text = t, Json = t.StartsWith("{") || t.StartsWith("[") ? J.Parse(t) : null }; }
            var e = l.StartsWith("error") ? l.Substring(5).Trim() : l;
            return new Reply { Text = e, Unknown = e.StartsWith("unknown command", StringComparison.OrdinalIgnoreCase) || e.StartsWith("unknown msg", StringComparison.OrdinalIgnoreCase) };
        }
    }

    public class PipeRemote : IRemote
    {
        public static readonly Version Needed = new Version(1, 31);
        public static string PipeName
        {
            get
            {
                var n = "HallowFamily.Remote." + Environment.UserName;
                if (!Paths.TestMode) return n;
                try
                {
                    var f = Path.Combine(Paths.TestDir, "remote-pipe.txt");
                    if (File.Exists(f)) { var t = File.ReadAllText(f).Trim(); if (t.StartsWith("HallowFamily.Remote.") && t.Contains(".test") && t.Length < 200) return t; }
                }
                catch { }
                return n + ".test";
            }
        }
        public static string Exe
        {
            get
            {
                var root = Paths.TestMode ? Path.Combine(Paths.TestDir, "Programs") : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
                return Path.Combine(root, "Hallow Remote", "HallowRemote.exe");
            }
        }
        public bool Installed() { try { return File.Exists(Exe); } catch { return false; } }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool WaitNamedPipe(string name, int timeout);
        public bool PipeThere()
        {
            try { if (WaitNamedPipe(@"\\.\pipe\" + PipeName, 1)) return true; return Marshal.GetLastWin32Error() != 2; } catch { return false; }
        }
        public bool Start()
        {
            if (Paths.TestMode || Snap.On || !Installed()) return false;
            try { Process.Start(new ProcessStartInfo(Exe) { UseShellExecute = true }); return true; } catch { return false; }
        }
        public string Call(string line, int replyMs)
        {
            try
            {
                if (!PipeThere()) return null;
                using (var c = new NamedPipeClientStream(".", PipeName, PipeDirection.InOut))
                {
                    c.Connect(2000);
                    var b = new UTF8Encoding(false).GetBytes(Family.OneLine(line) + "\n"); c.Write(b, 0, b.Length); c.Flush();
                    return ReadLine(c, replyMs);
                }
            }
            catch { return null; }
        }
        // one line, up to 32 MB (a page of conversations with contact photos), within ms; null on timeout
        public static string ReadLine(Stream s, int ms)
        {
            string result = null;
            var t = new Thread(() =>
            {
                try
                {
                    var buf = new MemoryStream(); var chunk = new byte[65536];
                    while (buf.Length < 32 * 1024 * 1024)
                    {
                        int n = s.Read(chunk, 0, chunk.Length); if (n <= 0) break;
                        int nl = Array.IndexOf(chunk, (byte)'\n', 0, n);
                        if (nl >= 0) { buf.Write(chunk, 0, nl); break; }
                        buf.Write(chunk, 0, n);
                    }
                    if (buf.Length > 0) result = Encoding.UTF8.GetString(buf.ToArray()).TrimEnd('\r');
                }
                catch { }
            }) { IsBackground = true, Name = "remote read" };
            t.Start();
            if (!t.Join(ms)) { try { s.Dispose(); } catch { } return null; }
            return result;
        }
    }

    // the msg-* commands, typed
    public partial class RemoteLink
    {
        public readonly IRemote R;
        public RemoteLink(IRemote r) { R = r; }
        public static string B64(string s) { return Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); }
        Reply Ask(string line, int ms) { return Reply.From(R.Call(line, ms)); }

        public Reply Status() { return Ask("msg-status", 6000); }
        public Reply Ping() { return Ask("ping", 3000); }
        public Reply Threads(int offset, int count) { return Ask("msg-threads " + offset + " " + count, 20000); }
        public Reply Thread(string id, long? before) { return Ask("msg-thread " + Token(id) + (before.HasValue ? " " + before.Value : ""), 20000); }
        public Reply Search(string text) { return Ask("msg-search " + Family.OneLine(text), 20000); }
        public Reply Send(string to, string body) { return Ask("msg-send " + Token(to) + " " + B64(body), 30000); }
        public Reply ReplyNotice(string key, int idx, string text) { return Ask("msg-reply " + Token(key) + " " + idx + " " + B64(text), 30000); }
        public Reply Dismiss(string key) { return Ask("msg-dismiss " + Token(key), 10000); }
        public Reply DeclineCall() { return Ask("msg-decline-call", 10000); }
        public Reply Mms(string messageId, string partId) { return Ask("msg-mms " + Token(messageId) + " " + Token(partId), 60000); }
        public Reply Watch(string cursor, int ms) { return Ask("msg-watch" + (string.IsNullOrEmpty(cursor) ? "" : " " + Token(cursor)), ms); }
        public Reply Forget() { return Ask("msg-forget", 15000); }
        // ids and keys as they came (never a newline: one line per command)
        static string Token(string s) { return (s ?? "").Replace("\r", "").Replace("\n", ""); }

        // what the window shows first: is Remote there, new enough, paired, with Messages on?
        public LinkState Check(out RemoteStatus status, out string detail)
        {
            status = null; detail = null;
            var r = Status();
            if (r.NoAnswer)
            {
                if (R.PipeThere()) { detail = "Hallow Remote is running but didn't answer."; return LinkState.NotRunning; }
                return R.Installed() ? LinkState.NotRunning : LinkState.NotInstalled;
            }
            if (r.Unknown) { var p = Ping(); if (p.Ok) { var v = J.Str(J.Obj(p.Json), "version"); if (v != null) detail = v; } return LinkState.TooOld; }
            if (!r.Ok)
            {
                var t = (r.Text ?? "").ToLowerInvariant();
                if (t.Contains("pair")) return LinkState.NotPaired;
                if (t.Contains("off") || t.Contains("disabled")) return LinkState.MessagesOff;
                detail = "Hallow Remote said: " + Fmt.OneLine(r.Text, 120); return LinkState.NotRunning;
            }
            status = Parse.Status(r.Json);
            Version v2; if (status.Version != null && Version.TryParse(status.Version, out v2) && v2 < PipeRemote.Needed) { detail = status.Version; return LinkState.TooOld; }
            if (!status.Paired) return LinkState.NotPaired;
            if (!status.MessagesOn) return LinkState.MessagesOff;
            if (!status.CanRead) return LinkState.NoSmsPermission;
            return LinkState.Ready;
        }

        public List<Conversation> ParseThreads(Reply r, out bool more)
        {
            more = false; if (!r.Ok) return null;
            var d = J.Obj(r.Json); more = J.Bool(d, "more") ?? false;
            var arr = d != null ? J.Get(d, "threads", "conversations", "items") : r.Json;
            return J.Arr(arr).Select(Parse.Thread).Where(c => c != null).ToList();
        }
        public List<Message> ParseMessages(Reply r, out bool more)
        {
            more = false; if (!r.Ok) return null;
            var d = J.Obj(r.Json); more = J.Bool(d, "more") ?? false;
            var arr = d != null ? J.Get(d, "messages", "results", "items") : r.Json;
            return J.Arr(arr).Select(Parse.Msg).Where(m => m != null).ToList();
        }
        // msg-mms: "ok <path>" or "ok {"path": ...}" - only an existing file with an image's extension and under 25 MB is used
        public string MmsFile(Reply r)
        {
            if (!r.Ok) return null;
            var p = J.Str(J.Obj(r.Json), "path", "file") ?? r.Text;
            if (string.IsNullOrWhiteSpace(p)) return null;
            p = p.Trim().Trim('"');
            try
            {
                if (!Path.IsPathRooted(p) || !File.Exists(p)) return null;
                var ext = Path.GetExtension(p).ToLowerInvariant();
                if (!new[] { ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".webp", ".heic", ".tmp", ".bin", "" }.Contains(ext)) return null;
                if (new FileInfo(p).Length > 25L * 1024 * 1024) return null;
                return p;
            }
            catch { return null; }
        }
        // msg-watch: {"events":[...], "cursor":...} or one event, or "ok" (nothing new in time)
        public List<Dictionary<string, object>> Events(Reply r, out string cursor)
        {
            cursor = null; var l = new List<Dictionary<string, object>>(); if (!r.Ok) return l;
            var d = J.Obj(r.Json);
            if (d != null)
            {
                cursor = J.Str(d, "cursor", "seq", "next");
                if (J.Str(d, "kind", "type") != null && J.Get(d, "events") == null) { l.Add(d); return l; }
                foreach (var e in J.Arr(J.Get(d, "events"))) { var x = J.Obj(e); if (x != null) l.Add(x); }
            }
            else foreach (var e in J.Arr(r.Json)) { var x = J.Obj(e); if (x != null) l.Add(x); }
            return l;
        }
    }
}
