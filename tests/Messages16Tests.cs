// Hallow Messages tests, 1.6: the phone type (Hallow Remote 1.38's optional `device`: parsed, kept in the full history, the newest word wins,
// shown in a one-to-one header only, never guessed), conversations the phone no longer lists (`threads-removed`: gone from the list, the
// history on disk and in memory, pins, read marks, drafts, unsent texts, search results, pop-ups and the open view; no pop-up for a text in
// the same batch; Remote 1.37 never sends it), and the other person's bubbles (a tint by phone type, AA contrast in both looks, never on the
// accent's hue, Settings' Default / Grey, older settings files). Made-up people and 555-01xx numbers only; never the real Remote or phone.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Web.Script.Serialization;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Media;

    public static partial class Run
    {
        static Controller Folder(DemoRemote r) { var c = Make(r); c.Now = () => DemoRemote.Now; c.Connect(); return c; }

        static void DeviceRules()
        {
            Func<string, Conversation> th = dev => Parse.Thread(D("id", "9", "addresses", new[] { DemoRemote.Num(42) }, "device", dev));
            Ok(th("iphone").Device == "iphone" && th("android").Device == "android" && th(" iPhone ").Device == "iphone", "device: iphone / android (any case) are read");
            Ok(th(null).Device == null && th("blackberry").Device == null && th("").Device == null && Parse.Thread(D("id", "9", "device", 3)).Device == null, "absent, empty or anything else: not known (nothing is guessed)");
            Ok(PhoneKind.Label(th("iphone")) == "iPhone" && PhoneKind.Label(th("android")) == "Android" && PhoneKind.Label(th(null)) == null, "the header's label: iPhone / Android / nothing");
            var g = Parse.Thread(D("id", "3", "addresses", new[] { DemoRemote.Num(23), DemoRemote.Num(31) }, "device", "iphone"));
            Ok(PhoneKind.Label(g) == null, "a group never shows a phone type");

            var c = Folder(new DemoRemote());
            Ok(Thr(c, "t1").Device == "iphone" && Thr(c, "t2").Device == "android" && Thr(c, "t5").Device == null, "msg-threads: each conversation's phone type, when the phone knows");
            var w = new MainWindow(c) { Width = 1100 }; c.Win = w;
            c.OpenThread(Thr(c, "t1")); w.Rebuild(); var a = Named(w.Content as DependencyObject).ToList();
            c.OpenThread(Thr(c, "t2")); w.Rebuild(); var b = Named(w.Content as DependencyObject).ToList();
            c.OpenThread(Thr(c, "t5")); w.Rebuild(); var n = Named(w.Content as DependencyObject).ToList();
            c.OpenThread(Thr(c, "t3")); w.Rebuild(); var gr = Named(w.Content as DependencyObject).ToList();
            w.ClosingForQuit = true; w.Close();
            Ok(a.Contains("On iPhone") && b.Contains("On Android"), "the open conversation's header says iPhone / Android");
            Ok(!n.Any(x => x == "On iPhone" || x == "On Android") && !gr.Any(x => x == "On iPhone" || x == "On Android"), "nothing when it isn't known, or for a group");

            // the newest thread object wins: a text's thread without it clears the label, with it sets it
            var c2 = Folder(new DemoRemote());
            c2.ApplyEvents(L(D("kind", "sms", "message", D("id", "m900", "threadId", "t1", "from", DemoRemote.Num(42), "body", "Made-up hello", "date", J.UnixMs(DemoRemote.Now), "type", "in"), "thread", D("id", "t1", "name", "Alex Rivera", "addresses", new[] { DemoRemote.Num(42) }))));
            var cleared = Thr(c2, "t1").Device;
            c2.ApplyEvents(L(D("kind", "sms", "message", D("id", "m901", "threadId", "t5", "from", DemoRemote.Num(64), "body", "Made-up hi", "date", J.UnixMs(DemoRemote.Now), "type", "in"), "thread", D("id", "t5", "name", "Priya Natarajan", "addresses", new[] { DemoRemote.Num(64) }, "device", "android"))));
            Ok(cleared == null && Thr(c2, "t5").Device == "android", "a newer thread without device clears the label; one with it sets it");
        }

        static void DeviceInHistory()
        {
            var dir = Path.Combine(Dir, "hist16a"); var hd = HistoryStore.DirFor(dir);
            var h = new HistoryStore(hd);
            var t = Parse.Thread(D("id", "t1", "addresses", new[] { DemoRemote.Num(42) }, "device", "iphone", "date", 1000));
            h.Add(new Message[0], new[] { t }); h.Dispose();
            var h2 = new HistoryStore(hd); var back = h2.Thread("t1");
            Ok(back != null && back.Device == "iphone", "the full history keeps the phone type (and reads it again)");
            var t2 = Parse.Thread(D("id", "t1", "addresses", new[] { DemoRemote.Num(42) }, "date", 1000));
            h2.Add(new Message[0], new[] { t2 }); h2.Dispose();
            var h3 = new HistoryStore(hd); Ok(h3.Thread("t1").Device == null, "...and the newest word on it wins there too"); h3.Forget(); h3.Dispose();
        }

        static List<Message> Texts(string thread, int n, int from)
        {
            return Enumerable.Range(from, n).Select(i => new Message { Id = "s" + i, ThreadId = thread, From = DemoRemote.Num(i % 90), Body = "Made-up parcel code " + i + " blueberry", Date = DemoRemote.Now.AddMinutes(-i), Status = "received" }).ToList();
        }
        static void DropThreadsStore()
        {
            var dir = Path.Combine(Dir, "hist16b"); var hd = HistoryStore.DirFor(dir);
            var h = new HistoryStore(hd);
            var keep = Parse.Thread(D("id", "t2", "addresses", new[] { DemoRemote.Num(17) })); var spam = Parse.Thread(D("id", "t9", "addresses", new[] { DemoRemote.Num(77) }));
            h.Add(Texts("t2", 5, 1).Concat(Texts("t9", 7, 100)), new[] { keep, spam });
            var before = new FileInfo(Path.Combine(hd, "log.bin")).Length;
            Ok(h.DropThreads(new[] { "t9", "nope" }) == 7 && h.Count == 5 && h.Thread("t9") == null && h.Thread("t2") != null, "DropThreads: the conversation and its texts leave, the rest stays");
            var q = HistoryQuery.Parse("blueberry", DemoRemote.Now);
            Ok(h.Search(q, m => null, 100).All(m => m.ThreadId == "t2") && h.Search(q, m => null, 100).Count == 5, "search no longer finds its texts");
            Ok(new FileInfo(Path.Combine(hd, "log.bin")).Length < before, "the file is rewritten without them");
            Ok(h.DropThreads(new[] { "t9" }) == 0 && h.DropThreads(null) == 0, "nothing to drop: nothing changes");
            h.Dispose();
            var h2 = new HistoryStore(hd);
            Ok(h2.Count == 5 && h2.Thread("t9") == null && h2.Get("s100") == null && h2.Thread("t2") != null, "after a restart they're still gone (not on disk)");
            h2.Forget(); h2.Dispose();
            var mem = new HistoryStore(null); mem.Add(Texts("t2", 3, 1).Concat(Texts("t9", 4, 100)), new[] { keep, spam }); var mb = mem.Bytes;
            Ok(mem.DropThreads(new[] { "t9" }) == 4 && mem.Count == 3 && mem.Bytes < mb, "in memory too (--snap)");
            mem.Dispose();
        }

        static void ThreadsRemoved()
        {
            var r = new DemoRemote(); var c = Folder(r);
            c.History = new HistoryStore(null);
            c.History.Add(Texts("t4", 3, 200), new[] { Thr(c, "t4") });
            c.TogglePin(Thr(c, "t4")); c.MarkRead(Thr(c, "t4")); c.Drafts["t4"] = "Made-up draft";
            c.OpenThread(Thr(c, "t4"));
            c.Pending.Add(new Message { Out = true, Status = "failed", ThreadId = "t4", Body = "Made-up unsent", Date = DemoRemote.Now, To = DemoRemote.Num(99) });
            c.Hits = new List<Message> { new Message { Id = "s1", ThreadId = "t4", Body = "x" }, new Message { Id = "s2", ThreadId = "t2", Body = "y" } };
            var toasts = c.Popups.Count;
            r.Push(r.IncomingText("t4", DemoRemote.Num(99), "Made-up prize, click now"));
            r.RemoveThreads("t4");
            c.WatchOnce(0);
            Ok(!c.Threads.Any(t => t.Id == "t4") && c.Threads.Any(t => t.Id == "t1"), "threads-removed: the conversation leaves the list (the rest stays)");
            Ok(c.Open == null && c.OpenMsgs.Count == 0, "it was open: the view closes");
            Ok(c.History.Thread("t4") == null && c.History.Count == 0, "the full history drops it and its texts");
            Ok(!c.L.Pinned.Contains("t4") && !c.L.ReadUpTo.ContainsKey("t4") && !c.Drafts.ContainsKey("t4"), "its pin, read mark and draft go");
            Ok(!c.Pending.Any(p => p.ThreadId == "t4") && c.Hits.Count == 1 && c.Hits[0].ThreadId == "t2", "its unsent texts and search results go");
            Ok(c.Popups.Count == toasts && !c.Popups.Any(p => p.ThreadId == "t4"), "a text from it in the same batch never pops up");
            c.History.Dispose();

            // Hallow Remote 1.37 never sends it: a sync alone drops nothing
            var c2 = Folder(new DemoRemote()); c2.History = new HistoryStore(null); c2.History.Add(Texts("t6", 2, 300), new[] { Thr(c2, "t6") });
            c2.ApplyEvents(L(D("kind", "sync", "threads", 3)));
            Ok(c2.History.Thread("t6") != null && c2.History.Count == 2, "no threads-removed (Hallow Remote 1.37): nothing is dropped from the history");
            c2.History.Dispose();
            Ok(Controller.RemovedIds(D("threadIds", new object[] { "12", 40, null, "", "12" })).SequenceEqual(new[] { "12", "40" }) && Controller.RemovedIds(D("x", 1)).Count == 0, "threadIds: strings or numbers, empty ones skipped, once each");
            Ok(Make(new DemoRemote()).OnThreadsRemoved(new List<string>()) == 0, "an empty list changes nothing");
        }

        static void BubbleColours()
        {
            Color dt = BubbleTint.Parse(BubbleTint.DarkText), lt = BubbleTint.Parse(BubbleTint.LightText);
            double worst = 99;
            foreach (var hex in BubbleTint.All(false)) worst = Math.Min(worst, BubbleTint.Contrast(BubbleTint.Parse(hex), dt));
            foreach (var hex in BubbleTint.All(true)) worst = Math.Min(worst, BubbleTint.Contrast(BubbleTint.Parse(hex), lt));
            Ok(worst >= 4.5, "every tint keeps the bubble text at 4.5:1 or more (WCAG AA) in dark and light (worst " + worst.ToString("0.0") + ":1)");
            Ok(BubbleTint.Contrast(Colors.Black, Colors.White) > 20.9 && Math.Abs(BubbleTint.Contrast(Colors.White, Colors.White) - 1) < 1e-9, "the contrast sum itself (black on white 21:1)");
            var light = Look.IsLight;
            Look.IsLight = true; Program.LoadTheme(Application.Current); var lightText = Ui.Res("Text") as SolidColorBrush;
            Look.IsLight = false; Program.LoadTheme(Application.Current); var darkText = Ui.Res("Text") as SolidColorBrush;
            Ok(darkText != null && lightText != null && darkText.Color == dt && lightText.Color == lt, "those are the theme's own text colours in both looks");
            Look.IsLight = light;
            var tints = new[] { "iphone", "android", null }.Select(d => BubbleTint.Name(d, Accent.Own)).ToList();
            Ok(tints.Distinct().Count() == 3 && tints[0] == "blue" && tints[1] == "lilac" && tints[2] == "slate", "by phone type: blue for iPhone, lilac for Android, slate when not known");
            // never on the accent's hue (yours are the accent): a blue or violet accent moves theirs off it
            Ok(BubbleTint.Name("iphone", "#3B82F6") == "sand" && BubbleTint.Name("android", "#7C4DFF") == "rose" && BubbleTint.Name("iphone", "#5CC8A0") == "blue" && BubbleTint.Name("android", "#808080") == "lilac", "a tint too close to the accent's hue gives way to another (a grey accent changes nothing)");

            var s = MessagesSettings.Fix(new JavaScriptSerializer().Deserialize<MessagesSettings>("{\"Look\":\"dark\",\"Notifications\":true}"));
            Ok(s.Bubbles == BubbleTint.Default && MessagesSettings.Fix(new MessagesSettings { Bubbles = "purple" }).Bubbles == BubbleTint.Default && MessagesSettings.Fix(new MessagesSettings { Bubbles = "grey" }).Bubbles == BubbleTint.Grey, "Bubbles: default from older settings files and odd values; grey kept");
            var c = Folder(new DemoRemote());
            Ok(c.InBubble(Thr(c, "t1")) == BubbleTint.For("iphone", Look.IsLight, Accent.FillHex) && c.InBubble(Thr(c, "t3")) == BubbleTint.For(null, Look.IsLight, Accent.FillHex), "a person's conversation by their phone type; a group the not-known tint");
            c.SetBubbles("grey"); Ok(c.InBubble(Thr(c, "t1")) == null && c.S.Bubbles == "grey", "Grey (the old look): no tint");
        }

        static IEnumerable<Border> Borders(DependencyObject o)
        {
            if (o == null) yield break;
            var b = o as Border; if (b != null) yield return b;
            foreach (var ch in LogicalTreeHelper.GetChildren(o).OfType<DependencyObject>()) foreach (var x in Borders(ch)) yield return x;
        }
        static void Ui16()
        {
            bool okAll = true; string where = null; bool tinted = false, grey = false, setting = false;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var wide in new[] { 1100, 600 })
                    foreach (var stage in new[] { "t1", "t2", "t5", "t3", "grey", "settings", "removed" })
                        try
                        {
                            var r = new DemoRemote(); var c = Folder(r); var w = new MainWindow(c) { Width = wide }; c.Win = w;
                            if (stage == "settings") { w.Go("settings"); setting |= Named(w.Content as DependencyObject).Contains("Their bubbles"); }
                            else if (stage == "removed") { c.OpenThread(Thr(c, "t6")); r.RemoveThreads("t6"); c.WatchOnce(0); w.Rebuild(); }
                            else
                            {
                                if (stage == "grey") c.SetBubbles("grey");
                                c.OpenThread(Thr(c, stage == "grey" ? "t1" : stage)); w.Rebuild();
                                var want = c.InBubble(c.Open);
                                var bgs = Borders(w.Content as DependencyObject).Select(x => x.Background as SolidColorBrush).Where(x => x != null).Select(x => x.Color).ToList();
                                if (want != null && bgs.Contains(want.Value)) tinted = true;
                                if (stage == "grey" && want == null && bgs.Contains(((SolidColorBrush)Ui.Res("PanelHi")).Color)) grey = true;
                            }
                            w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                        }
                        catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + stage + ": " + e.Message; }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(tinted && grey, "their bubbles are drawn in the tint (and in grey with the old look)");
            Ok(setting, "Settings > Window and look has the bubbles choice");
            Ok(okAll, "the phone type label, the tinted bubbles, the bubbles choice and a removed open conversation build in both looks, wide and narrow" + (where != null ? " (" + where + ")" : ""));
        }
    }
}
