// Hallow Messages tests, 1.7: contact photos kept in memory across windows - the LRU cache (order, the count cap, the size cap, an entry
// bigger than the cap, replace, remove), the photo book (one decode per photo, shared by owners, a changed photo for an owner lets the
// old one go unless someone else still shows it, no photo = initials, bytes that don't decode aren't tried again, invalidate, clear),
// and the app's shared book in use: the list, the open conversation, a pop-up and New message decode a photo once between them, a redraw
// decodes nothing, a changed photo from the phone shows at once, the round picture's size never changes, Forget everything and the
// phone no longer listing a conversation clear it, conversation pictures decoded once. Drawn photos and made-up people only.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Media;
    using System.Windows.Media.Imaging;
    using System.Windows.Shapes;

    public static partial class Run
    {
        static void LruRules()
        {
            var l = new LruCache<string>(3, 100);
            l.Put("a", "A", 10); l.Put("b", "B", 10); l.Put("c", "C", 10);
            string v; Ok(l.TryGet("a", out v) && v == "A", "LRU: a value put in comes back");
            l.Put("d", "D", 10);
            Ok(l.Count == 3 && !l.Contains("b") && l.Contains("a") && l.Contains("c") && l.Contains("d"), "LRU: past the count cap the least recently used goes (b - a was just used)");
            Ok(string.Join(",", l.Keys()) == "d,a,c", "LRU: newest use first");
            Ok(l.Evictions == 1 && l.Cost == 30, "LRU: one eviction, the cost follows");
            var s = new LruCache<string>(100, 50);
            s.Put("x", "X", 20); s.Put("y", "Y", 20); s.TryGet("x", out v); s.Put("z", "Z", 20);
            Ok(s.Count == 2 && s.Contains("x") && s.Contains("z") && !s.Contains("y") && s.Cost == 40, "LRU: past the size cap the least recently used goes, whichever cap comes first");
            Ok(!s.Put("big", "B", 51) && !s.Contains("big") && s.Count == 2, "LRU: something bigger than the whole cap is never kept (and pushes nothing out)");
            s.Put("x", "X2", 5); Ok(s.TryGet("x", out v) && v == "X2" && s.Cost == 25 && s.Count == 2, "LRU: putting a key again replaces it and its cost");
            Ok(s.Remove("x") && !s.Remove("x") && s.Cost == 20 && s.Count == 1, "LRU: remove once");
            s.Clear(); Ok(s.Count == 0 && s.Cost == 0 && !s.TryGet("z", out v) && v == null, "LRU: clear");
            Ok(!s.Put(null, "N", 1) && !s.Put("n", null, 1) && !s.TryGet(null, out v), "LRU: no null keys or values");
            bool threw = false; try { new LruCache<string>(0, 10); } catch (ArgumentOutOfRangeException) { threw = true; } Ok(threw, "LRU: a cap of nothing is refused");
            Ok(Photos.MaxPhotos == 200 && Photos.MaxBytes == 30L * 1024 * 1024 && Photos.Book.Cache.MaxCount == 200 && Photos.Book.Cache.MaxCost == Photos.MaxBytes, "the app's photo cache: 200 photos or 30 MB, whichever first");
        }

        // a stand-in decoder: counts, "decodes" to a string, and refuses bytes starting with 0xFF
        class FakeDecoder { public int N; public string Decode(byte[] b) { N++; if (b[0] == 0xFF) throw new Exception("not a picture"); return "img" + b[0] + "x" + b.Length; } }
        static PhotoBook<string> Book(FakeDecoder d, int max, long cost) { return new PhotoBook<string>(new LruCache<string>(max, cost), d.Decode, s => 10, b => b[0] + ":" + b.Length); }

        static void PhotoBookRules()
        {
            var d = new FakeDecoder(); var book = Book(d, 10, 1000);
            var p1 = new byte[] { 1, 2, 3 }; var p1again = new byte[] { 1, 2, 3 }; var p2 = new byte[] { 2, 2, 3, 4 };
            var a = book.Get("t:1", p1); var b = book.Get("t:1", p1); var c = book.Get("c:9", p1again); var e = book.Get(null, p1);
            Ok(a == "img1x3" && ReferenceEquals(a, b) && ReferenceEquals(a, c) && ReferenceEquals(a, e) && d.N == 1, "the same photo is decoded once - again, for another owner (a contact, a pop-up) and with no owner");
            Ok(book.Get("t:1", null) == null && book.Get("t:2", new byte[0]) == null, "no photo: nothing (initials)");
            Ok(book.Cache.Contains("1:3"), "...and the photo the contact still shows stays");
            book.Invalidate("c:9"); Ok(!book.Cache.Contains("1:3") && book.Owners == 0, "nobody shows it any more: let go at once");
            book.Get("t:1", p1); book.Get("t:3", p1); var n = d.N;
            var changed = book.Get("t:1", p2);
            Ok(changed == "img2x4" && d.N == n + 1 && book.Cache.Contains("1:3"), "a changed photo for one owner: the new one decoded, the old kept while another owner still shows it");
            book.Get("t:3", p2); Ok(!book.Cache.Contains("1:3") && d.N == n + 1, "...let go once the last owner changes too (the new one shared, not decoded again)");
            var bad = new byte[] { 0xFF, 1 };
            Ok(book.Get("t:4", bad) == null && book.Get("t:4", bad) == null && book.Get("t:5", new byte[] { 0xFF, 1 }) == null && d.N == n + 2, "bytes that don't decode: initials, and not tried again on every redraw");
            book.Clear(); Ok(book.Cache.Count == 0 && book.Owners == 0, "clear: nothing kept");
            book.Get("t:1", p2); Ok(d.N == n + 3, "after clear a photo is decoded again");
            var small = Book(new FakeDecoder(), 2, 1000);
            small.Get("t:1", new byte[] { 1 }); small.Get("t:2", new byte[] { 2 }); small.Get("t:3", new byte[] { 3 });
            Ok(small.Cache.Count == 2 && !small.Cache.Contains("1:1"), "the book is capped (the least recently shown photo goes first)");
            var dd = new FakeDecoder(); var again = Book(dd, 2, 1000);
            again.Get("t:1", new byte[] { 1 }); again.Get("t:2", new byte[] { 2 }); again.Get("t:3", new byte[] { 3 }); again.Get("t:1", new byte[] { 1 });
            Ok(dd.N == 4, "...and a photo pushed out is simply decoded again when it's shown");
            var h1 = Photos.Hash(new byte[] { 9, 8, 7 }); var h2 = Photos.Hash(new byte[] { 9, 8, 7 }); var h3 = Photos.Hash(new byte[] { 9, 8, 6 });
            Ok(h1 == h2 && h1 != h3 && h1.EndsWith(":3"), "photos are keyed by their content (SHA-256 + length): same bytes, same key; one byte different, another");
        }

        static int PhotoEls(DependencyObject o) { return Named(o).Count(x => x == "Photo"); }
        static IEnumerable<FrameworkElement> Rounds(DependencyObject o)
        {
            if (o == null) yield break;
            var g = o as Grid; if (g != null && g.Children.Count > 0 && g.Children[0] is Ellipse && !double.IsNaN(g.Width) && g.Width == g.Height) yield return g;
            foreach (var ch in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) foreach (var x in Rounds(ch)) yield return x;
        }

        static void PhotosShared()
        {
            Photos.Forget();
            var r = new DemoRemote(); r.SetPhoto("t1", DemoRemote.DrawnPhoto(0)); r.SetPhoto("t2", DemoRemote.DrawnPhoto(1));
            var c = Make(r); c.Now = () => DemoRemote.Now; c.Connect();
            var d0 = Photos.Book.Decodes;
            var w = new MainWindow(c) { Width = 1100 }; c.Win = w;
            c.OpenThread(Thr(c, "t1")); w.Rebuild();
            Ok(Photos.Book.Decodes - d0 == 2 && PhotoEls(w.Content as DependencyObject) == 3, "the list and the open conversation: two photos decoded once each (Alex's shows twice)");
            var sizes = Rounds(w.Content as DependencyObject).Select(x => x.Width).ToList();
            w.Rebuild(); w.Rebuild();
            Ok(Photos.Book.Decodes - d0 == 2, "a redraw (a text coming in) decodes nothing again");
            c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "On my way")));
            var card = Toasts.PopupCard(c, c.Popups.First(p => p.ThreadId == "t2"), new TextBox());
            Ok(Photos.Book.Decodes - d0 == 2 && PhotoEls(card) == 1, "a pop-up uses the same cached photo - nothing decoded");
            BitmapSource a1 = Photos.Photo("t:t1", Thr(c, "t1").Photo);
            r.SetPhoto("t1", DemoRemote.DrawnPhoto(3)); r.SetPhoto("t2", null); c.LoadThreads(false); w.Rebuild();
            BitmapSource a2 = Photos.Photo("t:t1", Thr(c, "t1").Photo);
            Ok(Photos.Book.Decodes - d0 == 3 && a2 != null && !ReferenceEquals(a1, a2), "the phone sent a different photo: shown at once (decoded once)");
            Ok(PhotoEls(w.Content as DependencyObject) == 2 && Photos.Book.Cache.Count == 1, "a photo taken away: initials, and the old photos left memory");
            var sizes2 = Rounds(w.Content as DependencyObject).Select(x => x.Width).ToList();
            Ok(sizes.Count > 0 && sizes.SequenceEqual(sizes2), "the round pictures keep their size with or without a photo (nothing moves)");
            Ok(Photos.Book.Cache.Keys().All(k => Photos.Book.Cache.Contains(k)) && Photos.Book.Cache.Cost > 0 && Photos.Book.Cache.Cost <= 128 * 128 * 4 * 2, "photos are kept small: decoded at 128 px");
            BitmapSource bs; Photos.Book.Cache.TryGet(Photos.Hash(Thr(c, "t1").Photo), out bs);
            Ok(bs != null && bs.IsFrozen && bs.PixelWidth == 128, "kept frozen, so any window can use it");
            // the phone stopped listing it: its photo leaves memory too
            r.RemoveThreads("t1"); c.WatchOnce(0);
            Ok(Photos.Book.Cache.Count == 0 && Photos.Book.Owners == 0, "a conversation the phone no longer lists: its photo leaves memory");
            Ask.Answer = x => true; c.Forget(); Ask.Answer = x => false;
            Ok(Photos.Book.Cache.Count == 0 && Photos.Pictures.Count == 0, "Forget everything: no photo or picture left in memory");
            w.ClosingForQuit = true; w.Close();
            Photos.Forget();
        }

        static void PicturesCached()
        {
            var r = new DemoRemote(); r.MakeImage(System.IO.Path.Combine(Dir, "p17"));
            var f = r.MmsFile;
            Photos.Forget();
            var a = Photos.PictureFile(f, 520); var b = Photos.PictureFile(f, 520); var t = Photos.PictureFile(f, 320);
            Ok(ReferenceEquals(a, b) && !ReferenceEquals(a, t) && Photos.Pictures.Count == 2 && a.IsFrozen, "a conversation's picture is decoded once per size and kept in memory");
            System.IO.File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddMinutes(1));
            Ok(!ReferenceEquals(a, Photos.PictureFile(f, 520)), "...and decoded again if the file changed");
            var jpeg = DemoRemote.DrawnPhoto(2);
            var l1 = Photos.PictureBytes(jpeg, 96); var l2 = Photos.PictureBytes(jpeg, 96);
            Ok(l1 != null && ReferenceEquals(l1, l2) && Photos.PictureBytes(new byte[] { 1, 2, 3 }, 96) == null && Photos.PictureBytes(null, 96) == null, "a picture from this PC: decoded once; not a picture: nothing");
            Ok(Photos.MaxPictures == 60 && Photos.Pictures.MaxCost == 48L * 1024 * 1024, "conversation pictures: 60 or 48 MB in memory at most");
            Photos.Forget();
        }

        static void Ui17()
        {
            Ok(Program.Version == "1.7", "version 1.7");
            var r = new DemoRemote(); r.SetPhoto("t1", DemoRemote.DrawnPhoto(0));
            foreach (var light in new[] { true, false })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                var c = Make(r); c.Now = () => DemoRemote.Now; c.Connect();
                var w = new MainWindow(c) { Width = 600 }; c.Win = w; w.Rebuild();
                var names = Named(w.Content as DependencyObject).ToList();
                c.OpenThread(Thr(c, "t1")); w.Rebuild();
                var names2 = Named(w.Content as DependencyObject).ToList();
                w.ClosingForQuit = true; w.Close();
                Ok(names.Contains("Photo") && names2.Contains("Photo"), "narrow window, " + (light ? "light" : "dark") + ": the photo in the list and in the conversation");
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Photos.Forget();
        }
    }
}
