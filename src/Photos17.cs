// Hallow Messages 1.7 - contact photos kept in memory across windows. Every round picture (the conversation list, a conversation's
// header, New message's contacts, the pop-ups, the Calling card) used to decode the phone's photo bytes again on every redraw - and the
// window redraws on every text that comes in, which made fast back-and-forth texting feel jumpy. Now:
//  - LruCache<T>: a plain least-recently-used cache, capped by count AND by size (whichever is reached first); pure, tested.
//  - PhotoBook<T>: decoded photos keyed by the photo's content (SHA-256 of the bytes), with each owner (a conversation "t:<id>" or a
//    phone contact "c:<id>") remembering which photo it showed: when the phone sends a different photo for that owner (or none), the
//    old one is let go at once unless another owner still shows it. Keying by content means a changed photo can never show the old
//    picture, and the same person's photo in the list, a pop-up and New message is decoded once. Pure (the decoder is passed in), tested.
//  - Photos: the one shared book for the whole app - 200 photos or 30 MB, decoded once at 128 px (enough for the largest, 64 px at
//    200 %), frozen, so every window and pop-up can use the same BitmapSource. Memory only: nothing is written to disk (the app never
//    had a photo cache on disk). Forget everything and conversations the phone stops listing clear it. Pictures in a conversation (MMS
//    files Hallow Remote fetched, pictures sent from this PC) get their own smaller in-memory cache, so a redraw doesn't read and decode
//    them from disk again either.
// The round picture keeps its fixed size whether the photo is there or not (initials in its place), so nothing moves when one arrives.
using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Windows.Media.Imaging;

namespace HallowMessages
{
    /// <summary>least recently used, capped by entries and by total cost (bytes); an entry costing more than the whole cap is never kept</summary>
    public class LruCache<T> where T : class
    {
        class Entry { public string Key; public T Value; public long Cost; }
        readonly LinkedList<Entry> order = new LinkedList<Entry>();   // first = most recently used
        readonly Dictionary<string, LinkedListNode<Entry>> map = new Dictionary<string, LinkedListNode<Entry>>();
        public readonly int MaxCount; public readonly long MaxCost;
        public long Cost { get; private set; }
        public int Count { get { return map.Count; } }
        public int Hits, Misses, Evictions;

        public LruCache(int maxCount, long maxCost)
        {
            if (maxCount < 1) throw new ArgumentOutOfRangeException("maxCount");
            if (maxCost < 1) throw new ArgumentOutOfRangeException("maxCost");
            MaxCount = maxCount; MaxCost = maxCost;
        }
        public bool TryGet(string key, out T value)
        {
            LinkedListNode<Entry> n;
            if (key != null && map.TryGetValue(key, out n)) { order.Remove(n); order.AddFirst(n); value = n.Value.Value; Hits++; return true; }
            value = null; Misses++; return false;
        }
        public bool Contains(string key) { return key != null && map.ContainsKey(key); }
        /// <summary>adds or replaces; returns false when the value is too big to keep at all</summary>
        public bool Put(string key, T value, long cost)
        {
            if (key == null || value == null) return false;
            if (cost < 0) cost = 0;
            Remove(key);
            if (cost > MaxCost) return false;
            var n = order.AddFirst(new Entry { Key = key, Value = value, Cost = cost });
            map[key] = n; Cost += cost;
            while (map.Count > MaxCount || Cost > MaxCost)
            {
                var last = order.Last; if (last == null || last == n) break;
                order.RemoveLast(); map.Remove(last.Value.Key); Cost -= last.Value.Cost; Evictions++;
            }
            return true;
        }
        public bool Remove(string key)
        {
            LinkedListNode<Entry> n;
            if (key == null || !map.TryGetValue(key, out n)) return false;
            order.Remove(n); map.Remove(key); Cost -= n.Value.Cost; return true;
        }
        public void Clear() { order.Clear(); map.Clear(); Cost = 0; }
        /// <summary>the keys, most recently used first (tests)</summary>
        public List<string> Keys() { var l = new List<string>(); foreach (var e in order) l.Add(e.Key); return l; }
    }

    /// <summary>decoded photos by content, shared by everyone who shows them; owners say which photo they show now</summary>
    public class PhotoBook<T> where T : class
    {
        public readonly LruCache<T> Cache;
        readonly Func<byte[], T> decode; readonly Func<T, long> cost; readonly Func<byte[], string> hash;
        readonly Dictionary<string, string> owners = new Dictionary<string, string>();   // owner -> the photo (hash) it shows
        readonly Dictionary<string, int> refs = new Dictionary<string, int>();            // photo -> how many owners show it
        readonly HashSet<string> broken = new HashSet<string>();                            // bytes that didn't decode - not tried again
        readonly object gate = new object();
        public const int MaxOwners = 20000;   // past this the owner list starts again (photos stay; only prompt letting-go is lost)
        public int Decodes;

        public PhotoBook(LruCache<T> cache, Func<byte[], T> decode, Func<T, long> cost, Func<byte[], string> hash)
        {
            Cache = cache; this.decode = decode; this.cost = cost; this.hash = hash;
        }
        public int Owners { get { lock (gate) return owners.Count; } }

        /// <summary>the decoded photo for these bytes (null = none: show initials); owner (may be null) = who shows it</summary>
        public T Get(string owner, byte[] photo)
        {
            lock (gate)
            {
                if (photo == null || photo.Length == 0) { if (owner != null) ForgetOwner(owner); return null; }
                var key = hash(photo);
                if (owner != null) Note(owner, key);
                T v;
                if (Cache.TryGet(key, out v)) return v;
                if (broken.Contains(key)) return null;
                v = null; try { v = decode(photo); } catch { v = null; }
                Decodes++;
                if (v == null) { if (broken.Count > 1000) broken.Clear(); broken.Add(key); return null; }
                Cache.Put(key, v, Math.Max(0, cost(v)));
                return v;
            }
        }
        /// <summary>the owner (a conversation the phone stopped listing, a contact gone) shows nothing any more</summary>
        public void Invalidate(string owner) { lock (gate) ForgetOwner(owner); }
        public void Clear() { lock (gate) { Cache.Clear(); owners.Clear(); refs.Clear(); broken.Clear(); } }

        void Note(string owner, string key)
        {
            string old;
            if (owners.TryGetValue(owner, out old)) { if (old == key) return; Release(old); }
            else if (owners.Count >= MaxOwners) { owners.Clear(); refs.Clear(); }
            owners[owner] = key;
            int r; refs.TryGetValue(key, out r); refs[key] = r + 1;
        }
        void ForgetOwner(string owner)
        {
            string old; if (owner == null || !owners.TryGetValue(owner, out old)) return;
            owners.Remove(owner); Release(old);
        }
        void Release(string key)
        {
            int r; refs.TryGetValue(key, out r);
            if (r <= 1) { refs.Remove(key); Cache.Remove(key); broken.Remove(key); }   // nobody shows that photo any more: let it go now
            else refs[key] = r - 1;
        }
    }

    public static class Photos
    {
        public const int MaxPhotos = 200; public const long MaxBytes = 30L * 1024 * 1024; public const int DecodePx = 128;
        public const int MaxPictures = 60; public const long MaxPictureBytes = 48L * 1024 * 1024;
        static readonly ConditionalWeakTable<byte[], string> hashes = new ConditionalWeakTable<byte[], string>();   // the same array is hashed once

        /// <summary>the app's one book of contact photos: every window, pop-up and card uses it</summary>
        public static readonly PhotoBook<BitmapSource> Book = new PhotoBook<BitmapSource>(new LruCache<BitmapSource>(MaxPhotos, MaxBytes), b => Decode(b, DecodePx), Cost, Hash);
        /// <summary>pictures in a conversation, decoded for their bubble (memory only)</summary>
        public static readonly LruCache<BitmapSource> Pictures = new LruCache<BitmapSource>(MaxPictures, MaxPictureBytes);

        public static string Hash(byte[] b)
        {
            if (b == null) return null;
            string h; if (hashes.TryGetValue(b, out h)) return h;
            using (var s = new SHA256Cng()) h = BitConverter.ToString(s.ComputeHash(b), 0, 16).Replace("-", "") + ":" + b.Length;
            try { hashes.Add(b, h); } catch (ArgumentException) { }
            return h;
        }
        public static long Cost(BitmapSource b) { return b == null ? 0 : (long)b.PixelWidth * b.PixelHeight * 4; }
        public static BitmapSource Decode(byte[] b, int width)
        {
            var i = new BitmapImage(); i.BeginInit(); i.StreamSource = new MemoryStream(b); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = width; i.EndInit(); i.Freeze(); return i;
        }
        /// <summary>a contact photo for a round picture (null: initials)</summary>
        public static BitmapSource Photo(string owner, byte[] photo) { return Book.Get(owner, photo); }
        public static string ConvOwner(Conversation c) { return c == null || c.Id == null ? null : "t:" + c.Id; }

        /// <summary>a picture file Hallow Remote fetched (an MMS part), decoded once for as long as the file is the same</summary>
        public static BitmapSource PictureFile(string path, int width)
        {
            var key = "f:" + width + ":" + path + ":" + File.GetLastWriteTimeUtc(path).Ticks;
            BitmapSource b;
            lock (Pictures) if (Pictures.TryGet(key, out b)) return b;
            var i = new BitmapImage(); i.BeginInit(); i.UriSource = new Uri(path); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = width; i.CreateOptions = BitmapCreateOptions.IgnoreImageCache; i.EndInit(); i.Freeze();
            lock (Pictures) Pictures.Put(key, i, Cost(i));
            return i;
        }
        /// <summary>a picture held in memory (sent from this PC), decoded once</summary>
        public static BitmapSource PictureBytes(byte[] bytes, int width)
        {
            if (bytes == null) return null;
            var key = "b:" + width + ":" + Hash(bytes);
            BitmapSource b;
            lock (Pictures) if (Pictures.TryGet(key, out b)) return b;
            try { b = Decode(bytes, width); } catch { return null; }
            lock (Pictures) Pictures.Put(key, b, Cost(b));
            return b;
        }
        /// <summary>Forget everything: no photo or picture stays in memory</summary>
        public static void Forget() { Book.Clear(); lock (Pictures) Pictures.Clear(); }
    }
}
