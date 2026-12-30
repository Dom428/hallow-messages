// Hallow Messages tests, 1.9: the Graphite look - every page has an icon in the bar on the left, they all fit in the smallest window with
// their counts, and the bubbles stay as they were: yours, iPhone, Android and not known clearly different from each other and readable
// (4.5:1 or more), in dark and light, on the round card and in a narrow window. Made-up people only; drawn into the test folder.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;
    using System.Windows.Media;

    public static partial class Run
    {
        static IEnumerable<T> Drawn19<T>(DependencyObject d) where T : DependencyObject
        {
            if (d is T) yield return (T)d;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(d); i++) foreach (var x in Drawn19<T>(VisualTreeHelper.GetChild(d, i))) yield return x;
        }
        static Color Res19(string key) { return ((SolidColorBrush)Application.Current.FindResource(key)).Color; }
        static Color Over19(Color top, Color under) { Func<byte, byte, byte> f = (a, b) => (byte)Math.Round(b + (a - b) * (top.A / 255.0)); return Color.FromRgb(f(top.R, under.R), f(top.G, under.G), f(top.B, under.B)); }
        static double Far19(Color a, Color b) { return Math.Sqrt(Math.Pow(a.R - b.R, 2) + Math.Pow(a.G - b.G, 2) + Math.Pow(a.B - b.B, 2)); }
        static void Look19()
        {
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current); var look = light ? "light" : "dark";
                var c = Make(new DemoRemote()); c.Now = () => DemoRemote.Now; c.Connect();
                var w = new MainWindow(c) { Width = 560 }; c.Win = w;
                foreach (var page in new[] { "messages", "notifications", "scheduled", "settings" })
                {
                    w.Go(page); int n = 0, icons = 0; double last = 0, room = 0; string on = null, badge = null;
                    Snap.Save(w, Path.Combine(Dir, "look19-" + look + ".png"), w.MinWidth - 16, w.MinHeight - 39, v =>
                    {
                        var rail = Drawn19<Rail>(v).First(); rail.Fit(); rail.UpdateLayout();
                        var pages = rail.Pages.Children.OfType<RailButton>().ToList(); var all = pages.Concat(rail.End.Children.OfType<RailButton>()).ToList();
                        n = all.Count; icons = all.Count(b => b.Icon != null && (string)b.Content != "" && b.ToolTip != null); on = string.Join(",", all.Where(b => b.IsChecked == true).Select(b => (string)b.Tag));
                        last = pages.Last().TranslatePoint(new Point(0, pages.Last().ActualHeight), rail).Y; room = rail.ActualHeight - rail.End.ActualHeight; badge = pages[0].Badge;
                    });
                    Ok(n == 4 && icons == 4 && on == page && last > 100 && last <= room && badge == RailButton.Count(c.UnreadTotal) && badge != "", "1.9 " + look + ", " + page + ": 4 icons in the bar, all in the smallest window (" + Math.Round(last) + " of " + Math.Round(room) + "), this page's is on, " + badge + " unread on Messages");
                }
                w.ClosingForQuit = true; w.Close();
                foreach (var under in new[] { "Panel", "Bg" })   // the round card, and a narrow window
                {
                    var mine = Over19(Res19("OutBubble"), Res19(under)); var text = Res19("Text");
                    var all = new Dictionary<string, Color> { { "yours", mine }, { "iPhone", BubbleTint.For("iphone", light, Accent.FillHex) }, { "Android", BubbleTint.For("android", light, Accent.FillHex) }, { "not known", BubbleTint.For(null, light, Accent.FillHex) } };
                    var worst = all.Values.Min(x => BubbleTint.Contrast(x, text)); double near = 999; string which = null; var l = all.ToList();
                    for (int i = 0; i < l.Count; i++) for (int j = i + 1; j < l.Count; j++) { var d = Far19(l[i].Value, l[j].Value); if (d < near) { near = d; which = l[i].Key + " / " + l[j].Key; } }
                    Ok(worst >= 4.5 && near >= 12, "1.9 " + look + " on " + under + ": the four bubble colours read (" + Math.Round(worst, 1) + ":1) and differ (closest: " + which + ", " + Math.Round(near) + ")");
                    var grey = Res19("GreyBubble");
                    Ok(BubbleTint.Contrast(grey, text) >= 4.5 && Far19(grey, mine) >= 12 && Far19(grey, Res19(under)) >= 12, "1.9 " + look + " on " + under + ": the grey choice reads and differs from yours and from the page");
                    Ok(BubbleTint.Contrast(Res19("Muted"), Res19(under)) >= 4.5, "1.9 " + look + " on " + under + ": times and hints read");
                }
            }
            var dark = new[] { "iphone", "android", null }.Select(d => BubbleTint.For(d, false, Accent.Own).ToString()); var lite = new[] { "iphone", "android", null }.Select(d => BubbleTint.For(d, true, Accent.Own).ToString());
            Ok(string.Join(" ", dark) == "#FF1F3352 #FF33284D #FF262F3D" && string.Join(" ", lite) == "#FFD6E5FA #FFE2D7F5 #FFDFE5EE", "1.9: the other person's bubble colours are the ones from before");
            Look.IsLight = false; Program.LoadTheme(Application.Current);
        }
    }
}
