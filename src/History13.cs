// Hallow Messages 1.3 - Full history on this PC (off until you turn it on in Settings): every text from your phone, kept encrypted on this PC so
// search finds anything and a conversation scrolls back as far as you like, with the phone off too.
//  - Fetched in the background, newest first, a page of 200 at a time (2 s apart at least, slower after an error, Pause in Settings), through
//    Hallow Remote 1.33's msg-history (Remote for Android 1.10 reads the pages). It stops where it is and goes on from there next time (the
//    cursor is saved after each page); afterwards new texts are added as they come, and a short pass from the newest catches up after a break.
//  - How far back: 3 months, 1 year (the default) or everything. Making it shorter keeps what's already here (Forget history clears it).
//  - The store: %APPDATA%\HallowMessages\history\ - log.bin (each text or conversation one record: length, a 12-byte random nonce, AES-256-GCM
//    ciphertext and tag), key.bin (the 32-byte key, sealed with Windows DPAPI for your Windows account only), state.json (the sync cursor:
//    times and ids only - never a word, a name or a number). Nothing leaves this PC; other Hallow apps only see counts.
//  - Search: words (each must match the start of a word), "a phrase", from:<name or number> (from:me = yours), has:picture, before:/after:/on:
//    with a date (2026-12-31, 12/31/2026 or today / yesterday). A result opens its conversation at that text.
// Older Hallow Remote (no msg-history) or Remote for Android before 1.10 (no history capability): Settings says which to update; nothing breaks.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace HallowMessages
{
    // ---------------------------------------------------------------- AES-256-GCM (Windows' own BCrypt; no unsafe code)
    public sealed class Gcm : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct AuthInfo
        {
            public int cbSize; public int dwInfoVersion; public IntPtr pbNonce; public int cbNonce; public IntPtr pbAuthData; public int cbAuthData;
            public IntPtr pbTag; public int cbTag; public IntPtr pbMacContext; public int cbMacContext; public int cbAAD; public long cbData; public int dwFlags;
        }
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern uint BCryptOpenAlgorithmProvider(out IntPtr h, string alg, string impl, int flags);
        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode)] static extern uint BCryptSetProperty(IntPtr h, string prop, byte[] val, int len, int flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptGenerateSymmetricKey(IntPtr alg, out IntPtr key, IntPtr obj, int objLen, byte[] secret, int len, int flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptEncrypt(IntPtr key, IntPtr input, int inLen, ref AuthInfo info, IntPtr iv, int ivLen, IntPtr output, int outLen, out int result, int flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptDecrypt(IntPtr key, IntPtr input, int inLen, ref AuthInfo info, IntPtr iv, int ivLen, IntPtr output, int outLen, out int result, int flags);
        [DllImport("bcrypt.dll")] static extern uint BCryptDestroyKey(IntPtr key);

        static readonly IntPtr alg;
        static Gcm()
        {
            if (BCryptOpenAlgorithmProvider(out alg, "AES", null, 0) != 0) throw new CryptographicException("AES isn't available");
            var mode = Encoding.Unicode.GetBytes("ChainingModeGCM\0");
            if (BCryptSetProperty(alg, "ChainingMode", mode, mode.Length, 0) != 0) throw new CryptographicException("AES-GCM isn't available");
        }
        IntPtr key; readonly object gate = new object();
        public Gcm(byte[] k)
        {
            if (k == null || k.Length != 32) throw new ArgumentException("AES-256 needs a 32-byte key");
            if (BCryptGenerateSymmetricKey(alg, out key, IntPtr.Zero, 0, k, k.Length, 0) != 0) throw new CryptographicException("couldn't make the key");
        }
        static readonly byte[] One = new byte[1];
        // ciphertext || 16-byte tag
        public byte[] Seal(byte[] nonce, byte[] plain, byte[] aad)
        {
            var output = new byte[plain.Length + 16];
            var hp = GCHandle.Alloc(plain.Length == 0 ? One : plain, GCHandleType.Pinned); var ho = GCHandle.Alloc(output, GCHandleType.Pinned);
            var hn = GCHandle.Alloc(nonce, GCHandleType.Pinned); var ha = GCHandle.Alloc(aad, GCHandleType.Pinned);
            try
            {
                var o = ho.AddrOfPinnedObject();
                var info = new AuthInfo { cbSize = Marshal.SizeOf(typeof(AuthInfo)), dwInfoVersion = 1, pbNonce = hn.AddrOfPinnedObject(), cbNonce = nonce.Length, pbAuthData = ha.AddrOfPinnedObject(), cbAuthData = aad.Length, pbTag = IntPtr.Add(o, plain.Length), cbTag = 16 };
                int got; uint st;
                lock (gate) st = BCryptEncrypt(key, plain.Length == 0 ? IntPtr.Zero : hp.AddrOfPinnedObject(), plain.Length, ref info, IntPtr.Zero, 0, plain.Length == 0 ? IntPtr.Zero : o, plain.Length, out got, 0);
                if (st != 0) throw new CryptographicException("encrypt failed 0x" + st.ToString("X8"));
            }
            finally { hp.Free(); ho.Free(); hn.Free(); ha.Free(); }
            return output;
        }
        // null when it was changed (the tag doesn't match) or the key is wrong
        public byte[] Open(byte[] nonce, byte[] msg, int off, int len, byte[] aad)
        {
            if (len < 16) return null;
            int cl = len - 16; var output = new byte[Math.Max(1, cl)];
            var hm = GCHandle.Alloc(msg, GCHandleType.Pinned); var ho = GCHandle.Alloc(output, GCHandleType.Pinned);
            var hn = GCHandle.Alloc(nonce, GCHandleType.Pinned); var ha = GCHandle.Alloc(aad, GCHandleType.Pinned);
            try
            {
                var m = IntPtr.Add(hm.AddrOfPinnedObject(), off);
                var info = new AuthInfo { cbSize = Marshal.SizeOf(typeof(AuthInfo)), dwInfoVersion = 1, pbNonce = hn.AddrOfPinnedObject(), cbNonce = nonce.Length, pbAuthData = ha.AddrOfPinnedObject(), cbAuthData = aad.Length, pbTag = IntPtr.Add(m, cl), cbTag = 16 };
                int got; uint st;
                lock (gate) st = BCryptDecrypt(key, cl == 0 ? IntPtr.Zero : m, cl, ref info, IntPtr.Zero, 0, cl == 0 ? IntPtr.Zero : ho.AddrOfPinnedObject(), cl, out got, 0);
                if (st != 0) return null;
            }
            finally { hm.Free(); ho.Free(); hn.Free(); ha.Free(); }
            if (cl == 0) return new byte[0];
            return output;
        }
        public void Dispose() { lock (gate) { if (key != IntPtr.Zero) { BCryptDestroyKey(key); key = IntPtr.Zero; } } }
    }

    // ---------------------------------------------------------------- the encrypted store
    public class HistoryState
    {
        public string Cursor;        // where the backwards pass goes on (null = from the newest)
        public bool Done;            // the backwards pass reached the start (or how far back) once
        public long SinceMs;         // how far back that pass went (0 = everything)
        public long LastPageMs;      // when a page last came (unix ms)
        public int Pages;
    }

    public partial class HistoryStore : IDisposable
    {
        public const string Magic = "HMH1";
        static readonly byte[] Aad = Encoding.ASCII.GetBytes(Magic);
        static readonly byte[] Entropy = Encoding.UTF8.GetBytes("HallowMessages.History.v1");
        readonly string dir; readonly bool memory; Gcm gcm; readonly object gate = new object();
        readonly Dictionary<string, Message> msgs = new Dictionary<string, Message>();
        readonly Dictionary<string, Conversation> threads = new Dictionary<string, Conversation>();
        readonly Dictionary<string, HashSet<string>> words = new Dictionary<string, HashSet<string>>();   // word -> message ids
        long liveBytes, fileBytes;
        public HistoryState State = new HistoryState();
        public string LoadProblem;   // the key or the file couldn't be read (it starts again, empty)

        public static string DirFor(string root) { return System.IO.Path.Combine(root, "history"); }
        string LogFile { get { return System.IO.Path.Combine(dir, "log.bin"); } }
        string KeyFile { get { return System.IO.Path.Combine(dir, "key.bin"); } }
        string StateFile { get { return System.IO.Path.Combine(dir, "state.json"); } }

        /// <summary>dir null = in memory only (--snap)</summary>
        public HistoryStore(string dir)
        {
            this.dir = dir; memory = dir == null;
            var k = new byte[32];
            if (memory) { using (var r = RandomNumberGenerator.Create()) r.GetBytes(k); gcm = new Gcm(k); return; }
            Directory.CreateDirectory(dir);
            k = LoadKey(); gcm = new Gcm(k); Array.Clear(k, 0, k.Length);
            Load();
        }
        byte[] LoadKey()
        {
            if (File.Exists(KeyFile))
            {
                try { var k = ProtectedData.Unprotect(File.ReadAllBytes(KeyFile), Entropy, DataProtectionScope.CurrentUser); if (k.Length == 32) return k; } catch { }
                // a key that can't be opened (another Windows account, a copied folder): the old log can't be read - start again
                LoadProblem = "The history on this PC couldn't be opened with this Windows account - it starts again.";
                try { File.Delete(LogFile); File.Delete(StateFile); } catch { }
            }
            var nk = new byte[32]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(nk);
            File.WriteAllBytes(KeyFile, ProtectedData.Protect(nk, Entropy, DataProtectionScope.CurrentUser));
            return nk;
        }
        static readonly JavaScriptSerializer js = new JavaScriptSerializer { MaxJsonLength = 16 * 1024 * 1024 };
        void Load()
        {
            try { if (File.Exists(StateFile)) State = js.Deserialize<HistoryState>(File.ReadAllText(StateFile)) ?? new HistoryState(); } catch { State = new HistoryState(); }
            if (!File.Exists(LogFile)) return;
            byte[] all; try { all = File.ReadAllBytes(LogFile); } catch { LoadProblem = "The history file couldn't be read."; return; }
            int at = 0, good = 0;
            while (at + 4 + 12 + 16 <= all.Length)
            {
                int len = BitConverter.ToInt32(all, at);
                if (len < 28 || len > 8 * 1024 * 1024 || at + 4 + len > all.Length) break;
                var nonce = new byte[12]; Buffer.BlockCopy(all, at + 4, nonce, 0, 12);
                var plain = gcm.Open(nonce, all, at + 16, len - 12, Aad);
                if (plain == null) { LoadProblem = "Part of the history on this PC was damaged - the rest is kept."; break; }
                Apply(Encoding.UTF8.GetString(plain), plain.Length);
                at += 4 + len; good = at;
            }
            fileBytes = good;
            if (good < all.Length) try { using (var f = new FileStream(LogFile, FileMode.Open, FileAccess.Write)) f.SetLength(good); } catch { }   // a half-written tail (the PC went off)
        }
        void Apply(string json, int bytes)
        {
            Dictionary<string, object> d; try { d = J.Obj(J.Parse(json)); } catch { return; }
            if (d == null) return;
            var m = Parse.Msg(J.Get(d, "m")); if (m != null && m.Id != null) { Put(m); liveBytes += bytes; return; }
            var c = Parse.Thread(J.Get(d, "t")); if (c != null) { threads[c.Id] = c; liveBytes += bytes; }
        }
        void Put(Message m)
        {
            Message old; if (msgs.TryGetValue(m.Id, out old)) Unindex(old);
            msgs[m.Id] = m; Index(m);
        }
        public static IEnumerable<string> Words(string s)
        {
            if (string.IsNullOrEmpty(s)) yield break;
            var sb = new StringBuilder();
            foreach (var ch in s.ToLowerInvariant())
            {
                if (char.IsLetterOrDigit(ch)) { sb.Append(ch); continue; }
                if (sb.Length > 0) { yield return sb.ToString(); sb.Clear(); }
            }
            if (sb.Length > 0) yield return sb.ToString();
        }
        void Index(Message m) { foreach (var w in Words(m.Body).Distinct()) { HashSet<string> s; if (!words.TryGetValue(w, out s)) words[w] = s = new HashSet<string>(); s.Add(m.Id); } }
        void Unindex(Message m) { foreach (var w in Words(m.Body).Distinct()) { HashSet<string> s; if (words.TryGetValue(w, out s)) { s.Remove(m.Id); if (s.Count == 0) words.Remove(w); } } }

        static Dictionary<string, object> MsgJson(Message m)
        {
            var d = new Dictionary<string, object> { { "id", m.Id }, { "threadId", m.ThreadId }, { "from", m.From }, { "body", m.Body ?? "" }, { "date", J.UnixMs(m.Date) }, { "type", m.Out ? "out" : "in" }, { "status", m.Status } };
            if (m.FromName != null) d["fromName"] = m.FromName;
            if (m.Mms.Count > 0) d["mms"] = m.Mms.Select(p => (object)new Dictionary<string, object> { { "partId", p.PartId }, { "mime", p.Mime }, { "size", p.Size } }).ToArray();
            return d;
        }
        static Dictionary<string, object> ThreadJson(Conversation c)
        {
            var d = new Dictionary<string, object> { { "id", c.Id }, { "name", c.Name }, { "addresses", c.Addresses.ToArray() }, { "date", J.UnixMs(c.Date) } };
            if (c.Members.Count > 0) d["members"] = c.Members.Select(x => (object)new Dictionary<string, object> { { "address", x.Address }, { "name", x.Name } }).ToArray();
            if (c.Device != null) d["device"] = c.Device;   // 1.6
            return d;
        }
        byte[] Record(string json)
        {
            var plain = Encoding.UTF8.GetBytes(json);
            var nonce = new byte[12]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(nonce);
            var ct = gcm.Seal(nonce, plain, Aad);
            var rec = new byte[4 + 12 + ct.Length];
            Buffer.BlockCopy(BitConverter.GetBytes(12 + ct.Length), 0, rec, 0, 4); Buffer.BlockCopy(nonce, 0, rec, 4, 12); Buffer.BlockCopy(ct, 0, rec, 16, ct.Length);
            return rec;
        }
        static bool Same(Message a, Message b)
        {
            return a.Body == b.Body && a.Date == b.Date && a.Out == b.Out && a.ThreadId == b.ThreadId && a.Status == b.Status && a.FromName == b.FromName && a.Mms.Count == b.Mms.Count;
        }
        /// <summary>adds or updates texts and conversations; returns how many texts were new</summary>
        public int Add(IEnumerable<Message> ms, IEnumerable<Conversation> ts)
        {
            int added = 0;
            lock (gate)
            {
                var recs = new List<byte[]>();
                foreach (var c in ts ?? Enumerable.Empty<Conversation>())
                {
                    if (c == null || c.Id == null) continue;
                    Conversation old; threads.TryGetValue(c.Id, out old);
                    if (old != null && old.Name == c.Name && old.Addresses.SequenceEqual(c.Addresses) && old.Members.Count == c.Members.Count && old.Device == c.Device && c.Date <= old.Date) continue;
                    var keep = new Conversation { Id = c.Id, Name = c.Name ?? (old != null ? old.Name : null), Addresses = c.Addresses.ToList(), Date = old != null && old.Date > c.Date ? old.Date : c.Date, Members = c.Members.Count > 0 ? c.Members.ToList() : old != null ? old.Members : new List<Member>(), Device = c.Device };   // 1.6: the newest word on the phone type wins
                    threads[c.Id] = keep;
                    var json = js.Serialize(new Dictionary<string, object> { { "t", ThreadJson(keep) } }); recs.Add(Record(json)); liveBytes += Encoding.UTF8.GetByteCount(json);
                }
                foreach (var m in ms ?? Enumerable.Empty<Message>())
                {
                    if (m == null || m.Id == null || m.ThreadId == null || m.Date == DateTime.MinValue) continue;
                    Message old; if (msgs.TryGetValue(m.Id, out old) && Same(old, m)) continue;
                    if (old == null) added++;
                    var copy = new Message { Id = m.Id, ThreadId = m.ThreadId, From = m.From, FromName = m.FromName, Body = m.Body ?? "", Status = m.Status, Date = m.Date, Out = m.Out, Mms = m.Mms.Select(p => new MmsPart { PartId = p.PartId, Mime = p.Mime, Size = p.Size }).ToList() };
                    Put(copy);
                    var json = js.Serialize(new Dictionary<string, object> { { "m", MsgJson(copy) } }); recs.Add(Record(json)); liveBytes += Encoding.UTF8.GetByteCount(json);
                }
                if (recs.Count > 0 && !memory)
                {
                    using (var f = new FileStream(LogFile, FileMode.Append, FileAccess.Write, FileShare.Read))
                        foreach (var r in recs) { f.Write(r, 0, r.Length); fileBytes += r.Length; }
                    if (fileBytes > 4 * 1024 * 1024 && fileBytes > 3 * (liveBytes + msgs.Count * 48L)) Compact();
                }
            }
            return added;
        }
        /// <summary>writes only what's live (each text once) to a new file, then swaps it in</summary>
        public void Compact()
        {
            if (memory) return;
            lock (gate)
            {
                var tmp = LogFile + ".new"; long n = 0, live = 0;
                using (var f = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                {
                    foreach (var c in threads.Values) { var json = js.Serialize(new Dictionary<string, object> { { "t", ThreadJson(c) } }); var r = Record(json); f.Write(r, 0, r.Length); n += r.Length; live += Encoding.UTF8.GetByteCount(json); }
                    foreach (var m in msgs.Values.OrderBy(x => x.Date)) { var json = js.Serialize(new Dictionary<string, object> { { "m", MsgJson(m) } }); var r = Record(json); f.Write(r, 0, r.Length); n += r.Length; live += Encoding.UTF8.GetByteCount(json); }
                    f.Flush(true);
                }
                if (File.Exists(LogFile)) File.Replace(tmp, LogFile, null); else File.Move(tmp, LogFile);
                fileBytes = n; liveBytes = live;
            }
        }
        public void SaveState()
        {
            if (memory) return;
            lock (gate) try { File.WriteAllText(StateFile, js.Serialize(State), new UTF8Encoding(false)); } catch { }
        }
        /// <summary>everything goes: the log, the key and the cursor</summary>
        public void Forget()
        {
            lock (gate)
            {
                msgs.Clear(); threads.Clear(); words.Clear(); liveBytes = fileBytes = 0; State = new HistoryState();
                if (memory) return;
                foreach (var f in new[] { LogFile, LogFile + ".new", StateFile, KeyFile }) try { if (File.Exists(f)) File.Delete(f); } catch { }
                try { if (Directory.Exists(dir) && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir); } catch { }
            }
        }

        // ---- reading
        public int Count { get { lock (gate) return msgs.Count; } }
        public int ThreadCount { get { lock (gate) return threads.Count; } }
        public long Bytes { get { lock (gate) { if (memory) return liveBytes; try { return File.Exists(LogFile) ? new FileInfo(LogFile).Length : 0; } catch { return fileBytes; } } } }
        public DateTime? Oldest { get { lock (gate) return msgs.Count == 0 ? (DateTime?)null : msgs.Values.Min(m => m.Date); } }
        public DateTime? Newest { get { lock (gate) return msgs.Count == 0 ? (DateTime?)null : msgs.Values.Max(m => m.Date); } }
        public bool Has(string id) { lock (gate) return id != null && msgs.ContainsKey(id); }
        public Message Get(string id) { lock (gate) { Message m; return id != null && msgs.TryGetValue(id, out m) ? m : null; } }
        public Conversation Thread(string id) { lock (gate) { Conversation c; return id != null && threads.TryGetValue(id, out c) ? c : null; } }
        /// <summary>the ids of the oldest texts at the oldest time (a cursor to go further back)</summary>
        public string OldestCursor()
        {
            lock (gate)
            {
                if (msgs.Count == 0) return null;
                var o = msgs.Values.Min(m => m.Date); var ms = J.UnixMs(o);
                var ids = msgs.Values.Where(m => m.Date == o).Select(m => m.Id).Where(i => Regex.IsMatch(i, "^[sm][0-9]{1,18}$")).Take(60).ToList();
                return ms.ToString(CultureInfo.InvariantCulture) + (ids.Count > 0 ? ":" + string.Join(",", ids) : "");
            }
        }
        /// <summary>a conversation's texts older than `before` (null = the newest), oldest first, up to n</summary>
        public List<Message> Older(string threadId, DateTime? before, int n)
        {
            lock (gate) return msgs.Values.Where(m => m.ThreadId == threadId && (!before.HasValue || m.Date < before.Value)).OrderByDescending(m => m.Date).ThenByDescending(m => m.Id, StringComparer.Ordinal).Take(n).Reverse().ToList();
        }
        public bool HasOlder(string threadId, DateTime before) { lock (gate) return msgs.Values.Any(m => m.ThreadId == threadId && m.Date < before); }
        /// <summary>the texts around one (before and after), oldest first</summary>
        public List<Message> Around(string id, int each)
        {
            lock (gate)
            {
                Message m; if (!msgs.TryGetValue(id, out m)) return new List<Message>();
                var all = msgs.Values.Where(x => x.ThreadId == m.ThreadId).OrderBy(x => x.Date).ThenBy(x => x.Id, StringComparer.Ordinal).ToList();
                var i = all.IndexOf(m);
                return all.Skip(Math.Max(0, i - each)).Take(each * 2 + 1).ToList();
            }
        }
        public List<Message> Search(HistoryQuery q, Func<Message, string> sender, int max)
        {
            lock (gate)
            {
                IEnumerable<Message> set = null;
                foreach (var w in q.Words)
                {
                    var hit = new HashSet<string>();
                    foreach (var kv in words) if (kv.Key.StartsWith(w, StringComparison.Ordinal)) hit.UnionWith(kv.Value);
                    set = set == null ? hit.Select(i => msgs[i]).ToList() : set.Where(m => hit.Contains(m.Id)).ToList();
                }
                if (set == null) set = msgs.Values;
                foreach (var p in q.Phrases) { var pp = p; set = set.Where(m => (m.Body ?? "").IndexOf(pp, StringComparison.OrdinalIgnoreCase) >= 0); }
                if (q.Picture) set = set.Where(m => m.Mms.Any(p => (p.Mime ?? "").StartsWith("image/")));
                if (q.After.HasValue) set = set.Where(m => m.Date >= q.After.Value);
                if (q.Before.HasValue) set = set.Where(m => m.Date < q.Before.Value);
                if (q.FromMe) set = set.Where(m => m.Out);
                else if (q.From != null)
                {
                    var f = q.From; var digits = new string(f.Where(char.IsDigit).ToArray());
                    set = set.Where(m => !m.Out && ((sender(m) ?? "").IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0 || digits.Length >= 3 && new string((m.From ?? "").Where(char.IsDigit).ToArray()).Contains(digits)));
                }
                return set.OrderByDescending(m => m.Date).Take(max).ToList();
            }
        }
        public void Dispose() { if (gcm != null) gcm.Dispose(); gcm = null; }
    }

    // ---------------------------------------------------------------- the search words
    public class HistoryQuery
    {
        public List<string> Words = new List<string>(), Phrases = new List<string>();
        public string From; public bool FromMe, Picture; public DateTime? After, Before;   // After inclusive, Before exclusive (whole days)
        public bool Empty { get { return Words.Count == 0 && Phrases.Count == 0 && From == null && !FromMe && !Picture && !After.HasValue && !Before.HasValue; } }
        public bool HasFilters { get { return From != null || FromMe || Picture || After.HasValue || Before.HasValue || Phrases.Count > 0; } }
        static DateTime? Day(string s, DateTime today)
        {
            s = (s ?? "").Trim().ToLowerInvariant();
            if (s == "today") return today.Date; if (s == "yesterday") return today.Date.AddDays(-1);
            DateTime d;
            if (DateTime.TryParseExact(s, new[] { "yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return d.Date;
            if (DateTime.TryParse(s, CultureInfo.CurrentCulture, DateTimeStyles.None, out d)) return d.Date;
            return null;
        }
        public static HistoryQuery Parse(string text, DateTime today)
        {
            var q = new HistoryQuery(); var t = text ?? "";
            foreach (Match m in Regex.Matches(t, "\"([^\"]+)\"")) { var p = m.Groups[1].Value.Trim(); if (p.Length > 0) q.Phrases.Add(p); }
            t = Regex.Replace(t, "\"[^\"]*\"?", " ");
            foreach (var raw in t.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries))
            {
                var tok = raw.Trim(); var lo = tok.ToLowerInvariant(); DateTime? d;
                if (lo.StartsWith("from:") && lo.Length > 5) { var f = tok.Substring(5).Replace('_', ' '); if (f.Equals("me", StringComparison.OrdinalIgnoreCase)) q.FromMe = true; else q.From = f; continue; }
                if (lo == "has:picture" || lo == "has:photo" || lo == "has:image" || lo == "has:pictures") { q.Picture = true; continue; }
                if (lo.StartsWith("after:") && (d = Day(tok.Substring(6), today)).HasValue) { q.After = d; continue; }
                if (lo.StartsWith("before:") && (d = Day(tok.Substring(7), today)).HasValue) { q.Before = d; continue; }
                if (lo.StartsWith("on:") && (d = Day(tok.Substring(3), today)).HasValue) { q.After = d; q.Before = d.Value.AddDays(1); continue; }
                foreach (var w in HistoryStore.Words(tok)) q.Words.Add(w);
            }
            return q;
        }
    }

    // ---------------------------------------------------------------- Hallow Remote 1.33's msg-history
    public partial class RemoteLink
    {
        public Reply History(string cursor, int limit, long sinceMs, int waitS) { return Ask("msg-history " + (string.IsNullOrEmpty(cursor) ? "-" : Token(cursor)) + " " + limit + " " + sinceMs + " " + waitS, (waitS + 15) * 1000); }
    }

    public static partial class Parse
    {
        // msg-status (Hallow Remote 1.33): history / schedule / their versions / scheduleCount / backupV - missing (= false, 0) from an older Remote
        public static void Text13(Dictionary<string, object> d, RemoteStatus s)
        {
            s.HistoryV = (int)(J.Long(d, "historyV") ?? 0); s.ScheduleV = (int)(J.Long(d, "scheduleV") ?? 0); s.BackupV = (int)(J.Long(d, "backupV") ?? 0);
            s.History = s.HistoryV > 0 && (J.Bool(d, "history") ?? false);
            s.Schedule = s.ScheduleV > 0 && (J.Bool(d, "schedule") ?? false);
            s.ScheduleCount = (int)Math.Max(0, Math.Min(999, J.Long(d, "scheduleCount") ?? 0));
        }
    }

    public partial class Controller
    {
        public static readonly string[] HistoryRanges = { "3m", "1y", "all" };
        public HistoryStore History;                  // null while full history is off
        public string HistoryNote;                    // what the sync is doing / why it waits, for Settings
        public bool HistorySyncing; public string HistoryError;
        public string JumpId;                         // a search result opened at this text (its bubble is shown and marked)
        public bool HitsFromHistory;
        Thread historyThread; DateTime historyNext = DateTime.MinValue; int historyFails; bool historyToppedUp;
        public int HistoryPage = 200;
        public TimeSpan HistoryGap = TimeSpan.FromSeconds(2);

        public static string RangeWords(string r) { return r == "3m" ? "the last 3 months" : r == "all" ? "everything" : "the last year"; }
        public long HistorySinceMs
        {
            get
            {
                var r = S.HistoryRange;
                if (r == "all") return 0;
                return J.UnixMs(Now().AddDays(r == "3m" ? -92 : -366));
            }
        }
        // why full history can't run now (null = it can)
        public string HistoryBlocked()
        {
            if (State == LinkState.TooOld) return "Full history needs Hallow Remote 1.33 on this PC - update it in Hallow Remote > Settings > About.";
            if (!Ready) return "Not connected to your phone right now - it goes on when it's back.";
            if (Status.HistoryV == 0) return "Full history needs Hallow Remote 1.33 on this PC - update it in Hallow Remote > Settings > About.";
            if (!Status.History) return "Full history needs Remote for Android 1.10 on your phone - update it there.";
            if (!Status.PhoneOnline) return "Your phone isn't connected right now - it goes on when it's back.";
            return null;
        }
        public string HistoryDir { get { return HistoryStore.DirFor(Paths.Dir); } }
        /// <summary>opens the store when full history is on (and starts the background sync outside tests)</summary>
        public void HistoryStart()
        {
            if (!S.HistoryOn) return;
            if (History == null)
            {
                try { History = new HistoryStore(SnapMode ? null : HistoryDir); if (History.LoadProblem != null) HistoryError = History.LoadProblem; }
                catch (Exception e) { HistoryError = "Full history couldn't start: " + Fmt.OneLine(e.Message, 100); History = null; return; }
            }
            if (Inline || historyThread != null) return;
            historyThread = new Thread(HistoryLoop) { IsBackground = true, Name = "history", Priority = ThreadPriority.BelowNormal };
            historyThread.Start();
        }
        public void SetHistoryOn(bool on)
        {
            S.HistoryOn = on; S.Save();
            if (on) { HistoryStart(); HistoryNote = null; }
            Fire();
        }
        public void SetHistoryRange(string r)
        {
            if (!HistoryRanges.Contains(r) || r == S.HistoryRange) return;
            var further = Array.IndexOf(HistoryRanges, r) > Array.IndexOf(HistoryRanges, S.HistoryRange);
            S.HistoryRange = r; S.Save();
            // further back than the pass went: go on from the oldest text kept (a shorter range keeps what's here)
            if (further && History != null && History.State.Done) { History.State.Done = false; History.State.Cursor = History.OldestCursor(); History.SaveState(); historyNext = DateTime.MinValue; }
            Fire();
        }
        public void SetHistoryPaused(bool paused) { S.HistoryPaused = paused; S.Save(); if (!paused) { historyNext = DateTime.MinValue; historyFails = 0; } Fire(); }
        public string ForgetHistory()
        {
            if (!Ask.Confirm(Win, "Forget the history on this PC?", "The encrypted copy of your texts that Hallow Messages keeps on this PC is deleted for good - it can't be undone. Your phone keeps all its texts. While Full history stays on, it's fetched again from the phone.", "Forget history", "Keep it", AskTone.Danger)) return "declined";
            if (History != null) History.Forget(); else try { new HistoryStore(SnapMode ? null : HistoryDir).Forget(); } catch { }
            HistoryError = null; HistoryNote = null; historyNext = DateTime.MinValue; historyFails = 0;
            if (HitsFromHistory) { Hits = null; HitsFromHistory = false; }
            Say("The history on this PC is forgotten. Your phone keeps all its texts.");
            return null;
        }
        void HistoryLoop()
        {
            while (!exiting)
            {
                try
                {
                    var wait = HistoryStep(25);
                    Thread.Sleep(Math.Max(250, wait));
                }
                catch (Exception e) { Crash.Write(e, "history"); Thread.Sleep(30000); }
            }
        }
        /// <summary>one step of the sync: asks for a page (or the same one again). Returns how long to wait before the next step (ms)</summary>
        public int HistoryStep(int waitS)
        {
            var h = History;
            if (h == null || !S.HistoryOn) return 5000;
            if (S.HistoryPaused) { SetNote("Paused"); return 2000; }
            var now = DateTime.UtcNow;
            if (now < historyNext) return (int)Math.Min(5000, (historyNext - now).TotalMilliseconds);
            var why = HistoryBlocked(); if (why != null) { SetNote(why); return 5000; }
            var st = h.State;
            bool topUp = st.Done;   // after the full pass: from the newest down to what's already here
            var since = topUp ? 0 : HistorySinceMs;
            var cursor = st.Cursor;
            if (topUp && st.Cursor == null && st.LastPageMs > 0 && J.UnixMs(DateTime.UtcNow) - st.LastPageMs < 21600000L && historyToppedUp) { SetNote(null); return 30000; }
            SetNote(topUp ? "Catching up with the newest texts" : "Fetching older texts");
            var r = Link.History(cursor, HistoryPage, since, waitS);
            if (r.Unknown) { OnUi(() => { Status.HistoryV = 0; Fire(); }); return 60000; }
            if (!r.Ok)
            {
                var t = r.Text ?? "";
                if (t.StartsWith("busy")) return 3000;
                historyFails++; var back = Math.Min(600, 5 * (1 << Math.Min(7, historyFails)));
                historyNext = DateTime.UtcNow.AddSeconds(back);
                HistoryError = r.NoAnswer ? "Hallow Remote didn't answer - trying again soon." : Fmt.OneLine(t, 160);
                SetNote(null); return 2000;
            }
            var d = J.Obj(r.Json);
            if (J.Bool(d, "pending") ?? false) return 500;   // the phone is reading it - ask again for the same page
            historyFails = 0; HistoryError = null;
            bool more; var page = Link.ParseMessages(r, out more);
            var threads = J.Arr(J.Get(d, "threads")).Select(Parse.Thread).Where(c => c != null).ToList();
            int added = h.Add(page, threads);
            var next = J.Str(d, "next"); var done = (J.Bool(d, "done") ?? false) || next == null;
            st.Pages++; st.LastPageMs = J.UnixMs(DateTime.UtcNow);
            if (topUp)
            {
                // caught up when the page held nothing new (or it reached the end)
                st.Cursor = done || added == 0 ? null : next;
                if (st.Cursor == null) historyToppedUp = true;
            }
            else
            {
                st.Cursor = done ? null : next;
                if (done) { st.Done = true; st.SinceMs = since; }
            }
            h.SaveState();
            historyNext = DateTime.UtcNow + HistoryGap;
            OnUi(() => { HistoryNote = null; if (Open != null && Open.Id != null && !OpenMore && h.HasOlder(Open.Id, OpenMsgs.Where(m => m.Id != null).Select(m => m.Date).DefaultIfEmpty(DateTime.MaxValue).Min())) OpenMore = true; Fire(); });
            return (int)HistoryGap.TotalMilliseconds;
        }
        void SetNote(string n) { if (n == HistoryNote) return; OnUi(() => { HistoryNote = n; Fire(); }); }
        /// <summary>a text that arrived or went out (msg-watch): into the history too</summary>
        void HistoryKeep(Message m, Conversation c)
        {
            var h = History; if (h == null || m == null || m.Id == null || m.ThreadId == null) return;
            try { h.Add(new[] { m }, c != null ? new[] { c } : null); } catch { }
        }
        // ---- search with history: every text on this PC, at once
        public bool SearchHistory(string q)
        {
            var h = History; if (h == null || h.Count == 0) return false;
            var hq = HistoryQuery.Parse(q, Now()); if (hq.Empty) return false;
            Hits = h.Search(hq, SenderOf, 200); HitsFromHistory = true; Searching = false; return true;
        }
        string SenderOf(Message m)
        {
            if (m.FromName != null) return m.FromName;
            var c = Threads.FirstOrDefault(x => x.Id == m.ThreadId) ?? (History != null ? History.Thread(m.ThreadId) : null);
            if (c == null) return m.From;
            if (c.Group) { var mem = c.Members.FirstOrDefault(x => Sms.SameNumber(x.Address, m.From ?? "")); return mem != null ? mem.Name ?? m.From : m.From; }
            return c.Name ?? m.From;
        }
        public Conversation ConversationFor(Message m)
        {
            var c = ThreadOf(m); if (c != null) return c;
            var h = History != null ? History.Thread(m.ThreadId) : null;
            if (h == null) return null;
            var copy = new Conversation { Id = h.Id, Name = h.Name, Addresses = h.Addresses.ToList(), Date = h.Date, Members = h.Members.ToList(), Pinned = L.Pinned.Contains(h.Id) };
            return copy;
        }
        /// <summary>opens a search result's conversation at that text (from the history on this PC; else the conversation as Remote has it)</summary>
        public void JumpTo(Message m)
        {
            if (m == null) return;
            var c = ConversationFor(m); if (c == null) return;
            var h = History;
            if (h == null || !h.Has(m.Id)) { OpenThread(c); JumpId = m.Id; Fire(); return; }
            NewMode = false; Open = c; OpenError = null; LoadingThread = false;
            OpenMsgs = h.Around(m.Id, 40);
            OpenMore = OpenMsgs.Count > 0 && h.HasOlder(c.Id, OpenMsgs[0].Date);
            JumpId = m.Id;
            var newer = h.Older(c.Id, null, 1);
            JumpOlderOnly = newer.Count > 0 && OpenMsgs.Count > 0 && newer[0].Date > OpenMsgs[OpenMsgs.Count - 1].Date;   // newer texts after these: "Show the newest" goes back
            LoadPictures(); Fire();
        }
        public bool JumpOlderOnly;
        public void BackToNewest() { var c = Open; JumpId = null; JumpOlderOnly = false; if (c != null) OpenThread(c); }
        /// <summary>LoadOlder from the history on this PC when Remote has no more (or has nothing older than this)</summary>
        bool LoadOlderFromHistory()
        {
            var h = History; if (h == null || Open == null || Open.Id == null) return false;
            var known = OpenMsgs.Where(m => m.Id != null && m.Date != DateTime.MinValue).ToList(); if (known.Count == 0) return false;
            var before = known.Min(m => m.Date);
            var l = h.Older(Open.Id, before, 50); if (l.Count == 0) return false;
            OpenMsgs.InsertRange(0, l.Where(m => !OpenMsgs.Any(x => x.Id == m.Id)));
            OpenMore = h.HasOlder(Open.Id, l[0].Date) || OpenMore;
            LoadPictures(); Fire(); return true;
        }
        public string HistoryLine()
        {
            var h = History;
            if (!S.HistoryOn) return "Off - texts stay on your phone and in Hallow Remote's own copy (the newest 10,000).";
            if (h == null) return HistoryError ?? "Starting...";
            var n = h.Count; var o = h.Oldest;
            var kept = n == 0 ? "No texts kept yet" : n.ToString("N0") + (n == 1 ? " text" : " texts") + " kept" + (o.HasValue ? ", back to " + o.Value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) : "");
            string doing;
            if (S.HistoryPaused) doing = "paused";
            else if (HistoryBlocked() != null) doing = "waiting";
            else if (h.State.Done && h.State.Cursor == null) doing = "up to date";
            else doing = HistoryNote ?? "fetching";
            return kept + " · " + doing + (n == 0 ? "" : " · " + SizeWords(h.Bytes) + " on this PC");
        }
        public static string SizeWords(long b) { return b < 1024 * 1024 ? Math.Max(1, (b + 1023) / 1024) + " KB" : (b / 1048576.0).ToString(b < 100 * 1048576 ? "0.0" : "0", CultureInfo.CurrentCulture) + " MB"; }
    }

    public partial class MainWindow
    {
        // Settings: Full history on this PC
        UIElement HistoryCard()
        {
            var S = C.S; var sp = new StackPanel(); sp.Children.Add(Ui.Label("Full history on this PC"));
            sp.Children.Add(Ui.Switch("Keep all my texts on this PC (encrypted), so search finds anything and conversations go back as far as they do on the phone", S.HistoryOn, on => C.SetHistoryOn(on)));
            var why = S.HistoryOn ? C.HistoryBlocked() : null;
            var row = new DockPanel { Margin = new Thickness(0, 8, 0, 0) };
            var warn = why != null || C.HistoryError != null;
            var dot = new Ellipse { Width = 7, Height = 7, Fill = warn ? Amber : S.HistoryOn ? Green : Ui.Res("Line"), Margin = new Thickness(0, 5, 8, 0), VerticalAlignment = VerticalAlignment.Top }; DockPanel.SetDock(dot, Dock.Left); row.Children.Add(dot);
            var line = C.HistoryLine(); if (S.HistoryOn && (C.HistoryError ?? why) != null) line = (C.HistoryError ?? why) + "  " + line;
            row.Children.Add(WrapMuted(line));
            sp.Children.Add(row);
            if (S.HistoryOn)
            {
                var range = new ComboBox { Style = Ui.St("Combo"), Width = 230, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 10, 0, 0) };
                foreach (var o in new[] { new[] { "3m", "How far back: 3 months" }, new[] { "1y", "How far back: 1 year" }, new[] { "all", "How far back: everything" } }) range.Items.Add(new ComboBoxItem { Content = o[1], Tag = o[0] });
                range.SelectedIndex = Array.IndexOf(Controller.HistoryRanges, S.HistoryRange) < 0 ? 1 : Array.IndexOf(Controller.HistoryRanges, S.HistoryRange);
                range.SelectionChanged += (s, e) => { var it = range.SelectedItem as ComboBoxItem; if (it != null) C.SetHistoryRange((string)it.Tag); };
                AName(range, "How far back"); sp.Children.Add(range);
                var btns = new WrapPanel { Margin = new Thickness(-10, 8, 0, 0) };
                btns.Children.Add(Ui.Ghost(S.HistoryPaused ? "Resume" : "Pause", S.HistoryPaused ? "Go on fetching older texts" : "Stop fetching for now (new texts are still kept)", () => C.SetHistoryPaused(!S.HistoryPaused)));
                var fg = Ui.Ghost("Forget history on this PC", "Deletes the encrypted copy on this PC - nothing on the phone", () => C.ForgetHistory()); fg.Foreground = Red; btns.Children.Add(fg);
                sp.Children.Add(btns);
            }
            var note = WrapMuted("Fetched quietly in the background, a page at a time, newest first - it goes on where it stopped. Search words, \"a phrase\", from:Alex, from:me, has:picture, before:2026-01-31, after:2025-06-01 or on:yesterday. The key is sealed for your Windows account, so the copy can't be read from another account or PC. Needs Hallow Remote 1.33 and Remote for Android 1.10.");
            note.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(note);
            return sp;
        }
        // a search result's conversation opened at that text: "Show the newest" goes back to the end
        UIElement JumpBar()
        {
            var dp = new DockPanel { Margin = new Thickness(Narrow ? 12 : 20, 0, Narrow ? 12 : 20, 6) };
            var b = Ui.Ghost("Show the newest", "Back to the newest texts in this conversation", C.BackToNewest); DockPanel.SetDock(b, Dock.Right); dp.Children.Add(b);
            var t = WrapMuted("From the history on this PC - the text you searched for is marked."); t.VerticalAlignment = VerticalAlignment.Center; dp.Children.Add(t);
            return dp;
        }
    }
}
