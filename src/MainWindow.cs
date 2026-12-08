// Hallow Messages - the window: Messages (the conversation list on the left - names, photos, last text, time, unread, pinned, search
// across every text - and the conversation on the right: bubbles in and out, days, sent / delivered / failed - retry, pictures inline,
// links you open by clicking, copy; the compose box with Enter to send and the character / text counter; New message), Phone
// notifications (live, with inline reply where the app allows it, Dismiss, Clear all), Settings. Narrow windows show the list or the
// conversation, with a Back button. Built in code; colours come from Theme.xaml. The compose, search and reply boxes are kept across
// redraws, so typing is never interrupted by a new text arriving.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace HallowMessages
{
    public partial class MainWindow : Window
    {
        readonly Controller C; public bool ClosingForQuit;
        public string Page = "messages";
        public const double NarrowBelow = 820;
        ScrollViewer scroll, thread; double keepScroll; bool threadAtBottom = true; string threadShown;
        readonly DispatcherTimer soon, searchSoon;
        // kept across redraws
        readonly TextBox compose, search, toBox; TextBlock counter, composeHint;
        readonly Dictionary<string, TextBox> replies = new Dictionary<string, TextBox>();
        readonly HashSet<string> replyOpen = new HashSet<string>();
        string composeFor;   // the conversation the compose box's text belongs to
        public string ComposeNote;   // why the last Send didn't go (under the box)
        bool narrowNow;

        public MainWindow(Controller c)
        {
            C = c; Title = "Hallow Messages"; Width = 1100; Height = 760; MinWidth = 560; MinHeight = 520;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) }; soon.Tick += (s, e) => { soon.Stop(); Refresh(); };
            searchSoon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) }; searchSoon.Tick += (s, e) => { searchSoon.Stop(); C.SetQuery(search.Text); };
            compose = new TextBox { Style = null }; search = new TextBox(); toBox = new TextBox();
            compose.PreviewKeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; Send(); }
            };
            compose.TextChanged += (s, e) => { if (composeFor != null) C.Drafts[composeFor] = compose.Text; if (counter != null) counter.Text = Sms.CounterText(compose.Text); if (ComposeNote != null && composeHint != null) { ComposeNote = null; composeHint.Text = HintText(); composeHint.Foreground = Ui.Res("Muted"); } };
            foreach (var b in new[] { compose, search, toBox }) { var bb = b; bb.TextChanged += (s, e) => UpdateHint(bb); }
            search.TextChanged += (s, e) => { if (search.Text == C.Query) return; C.Query = search.Text; searchSoon.Stop(); searchSoon.Start(); Later(); };
            search.KeyDown += (s, e) => { if (e.Key == Key.Escape) search.Text = ""; };
            toBox.TextChanged += (s, e) => { if (toBox.Text == C.NewTo) return; C.NewTo = toBox.Text; Later(); };
            toBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; compose.Focus(); } };
            Rebuild();
            c.Changed += () => { if (!c.Inline) Dispatcher.BeginInvoke(new Action(Later)); };
            SizeChanged += (s, e) => { if (Narrow != narrowNow) Rebuild(); };
            Activated += (s, e) => { if (Page == "messages" && C.Open != null) C.MarkRead(C.Open); };
            Closing += (s, e) =>
            {
                if (ClosingForQuit) return;
                e.Cancel = true;
                if (C.S.CloseToTray) { Hide(); return; }
                if (C.Sending > 0) { Ask.Tell(this, "A text is on its way", "Hallow Messages is still sending a text. Close it when that's done."); return; }
                C.Quit();
            };
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.F5) C.Connect();
                else if (e.Key == Key.N && Keyboard.Modifiers == ModifierKeys.Control) { Go("messages"); C.StartNew(); }
                else if (e.Key == Key.D && Keyboard.Modifiers == ModifierKeys.Control) C.OpenDialPad(null);   // 1.2: the dial pad
                else if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control && Page == "messages") { search.Focus(); search.SelectAll(); }
                else if (e.Key == Key.Escape && Narrow && Page == "messages" && (C.Open != null || C.NewMode)) C.CloseThread();
            };
        }
        // placeholder words inside an empty box
        readonly Dictionary<TextBox, TextBlock> hints = new Dictionary<TextBox, TextBlock>();
        void Hint(Grid g, TextBox box, string text, double left)
        {
            var ph = T(text, box == compose ? 13 : 12.5, "Muted", FontWeights.Normal); ph.Margin = new Thickness(left, 0, 0, 0); ph.IsHitTestVisible = false;
            hints[box] = ph; g.Children.Add(ph); UpdateHint(box);
        }
        void UpdateHint(TextBox box) { TextBlock ph; if (hints.TryGetValue(box, out ph)) ph.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; }
        void Later() { if (C.Inline) Refresh(); else if (!soon.IsEnabled) soon.Start(); }
        public bool Narrow { get { var w = ActualWidth > 0 && IsLoaded ? ActualWidth : Width; return w < NarrowBelow; } }
        public void Bring() { if (WindowState == System.Windows.WindowState.Minimized) WindowState = System.Windows.WindowState.Normal; Show(); Activate(); }
        public void Go(string page) { Page = page; Rebuild(); }
        void Refresh() { if (scroll != null) keepScroll = scroll.VerticalOffset; Rebuild(); }

        static void Detach(FrameworkElement e)
        {
            var p = e.Parent;
            if (p is Panel) ((Panel)p).Children.Remove(e);
            else if (p is Decorator) ((Decorator)p).Child = null;
            else if (p is ContentControl) ((ContentControl)p).Content = null;
        }
        public void Rebuild()
        {
            Ui.Prepare(this);
            var focused = Keyboard.FocusedElement as TextBox;
            Detach(compose); Detach(search); Detach(toBox); foreach (var r in replies.Values) Detach(r);
            narrowNow = Narrow; scroll = null; thread = null; counter = null; composeHint = null;
            var root = new DockPanel { LastChildFill = true };
            var top = Nav(); DockPanel.SetDock(top, Dock.Top); root.Children.Add(top);
            var bar = StatusBar(); DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            if (!string.IsNullOrEmpty(C.Message)) { var m = MessageBar(C.Message, () => C.Say(null)); DockPanel.SetDock(m, Dock.Top); root.Children.Add(m); }
            if (C.InCall != null) { var ib = InCallBar(); DockPanel.SetDock(ib, Dock.Top); root.Children.Add(ib); }   // 1.4: a call answered here (Answer14.cs)
            else if (C.Call != null) { var cb = CallBar14(); DockPanel.SetDock(cb, Dock.Top); root.Children.Add(cb); }
            if (C.CallingNow) { var ob = CallingBar(); DockPanel.SetDock(ob, Dock.Top); root.Children.Add(ob); }   // 1.2: a call from here
            UIElement body;
            switch (Page)
            {
                case "notifications": body = NotificationsPage(); break;
                case "settings": body = SettingsPage(); break;
                case "scheduled": body = ScheduledPage(); break;   // 1.3 (Schedule13.cs)
                default: body = MessagesPage(); break;
            }
            root.Children.Add(body);
            Content = root;
            if (scroll != null && keepScroll > 0) { var k = keepScroll; scroll.Loaded += (s, e) => scroll.ScrollToVerticalOffset(k); scroll.ScrollToVerticalOffset(k); }
            keepScroll = 0;
            if (focused != null && (focused == compose || focused == search || focused == toBox || replies.ContainsValue(focused)) && focused.Parent != null)
                Dispatcher.BeginInvoke(new Action(() => { focused.Focus(); }), DispatcherPriority.Input);
            SyncDialWindow();
        }
        // --snap and tests: what typing would do
        public void SetDraft(string t) { compose.Text = t; }
        public void SetSearch(string t) { search.Text = t; }
        public void SetReply(string key, string t) { TextBox b; if (replies.TryGetValue(key, out b)) b.Text = t; Rebuild(); }
        public string Draft { get { return compose.Text; } }
        // --snap: the conversation scrolled to its newest text, like the window does once it's shown
        public void SnapScroll() { if (thread == null) return; if (jumpEl != null && C.JumpId != null) ScrollToJump(thread, jumpEl); else thread.ScrollToEnd(); }
        FrameworkElement jumpEl;   // 1.3: the text a search result opened at
        static void ScrollToJump(ScrollViewer sv, FrameworkElement el)
        {
            try { var top = el.TransformToAncestor((Visual)sv.Content).Transform(new Point(0, 0)).Y; sv.ScrollToVerticalOffset(Math.Max(0, top - Math.Max(40, (sv.ViewportHeight - el.ActualHeight) / 2))); } catch { el.BringIntoView(); }
        }

        // ================================================================ parts
        static TextBlock T(string text, double size, string brushKey, FontWeight w) { return new TextBlock { Text = text, FontSize = size, Foreground = Ui.Res(brushKey), FontWeight = w, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center }; }
        static TextBlock Muted(string text) { return T(text, 11.5, "Muted", FontWeights.Normal); }
        static TextBlock Wrap(string text, string brushKey) { return new TextBlock { Text = text, FontSize = 12.5, Foreground = Ui.Res(brushKey), TextWrapping = TextWrapping.Wrap }; }
        static TextBlock WrapMuted(string text) { var t = Wrap(text, "Muted"); t.FontSize = 11.5; return t; }
        static FrameworkElement Ic(string name, double size, Brush b) { var i = Icons.Make(name, size, b); i.VerticalAlignment = VerticalAlignment.Center; return i; }
        static void AName(UIElement e, string name) { System.Windows.Automation.AutomationProperties.SetName(e, name); }
        static Brush Red { get { return Pal.B("#E05A64"); } }
        static Brush Amber { get { return Pal.B("#FFB060"); } }
        static Brush Green { get { return Pal.B(Look.IsLight ? "#1B7A44" : "#6ED28C"); } }
        Border MessageBar(string text, Action close)
        {
            var g = new DockPanel();
            var x = Ui.IconBtn("x", "Dismiss", close); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x);
            var ic = Ic("circle-info", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var tb = Wrap(text, "Text"); tb.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(tb);
            return new Border { Child = g, Background = Ui.Res("Panel"), Padding = new Thickness(20, 8, 12, 8) };
        }
        Border Banner(string icon, Brush iconBrush, string text, UIElement button)
        {
            var g = new DockPanel();
            if (button != null) { var fe = button as FrameworkElement; if (fe != null) { fe.Margin = new Thickness(12, 0, 0, 0); fe.VerticalAlignment = VerticalAlignment.Center; } DockPanel.SetDock(button, Dock.Right); g.Children.Add(button); }
            var ic = Ic(icon, 14, iconBrush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var tb = WrapMuted(text); tb.VerticalAlignment = VerticalAlignment.Center; tb.Foreground = Ui.Res("Text"); tb.FontSize = 12; g.Children.Add(tb);
            return new Border { Child = g, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(8), Padding = new Thickness(14, 8, 10, 8), Margin = new Thickness(0, 0, 0, 8) };
        }
        UIElement Header(string title, string sub, params UIElement[] right)
        {
            var dp = new DockPanel { Margin = new Thickness(0, 0, 0, 16) };
            var sp = new WrapPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top, HorizontalAlignment = HorizontalAlignment.Right };
            foreach (var r in right) { if (r == null) continue; var fe = r as FrameworkElement; if (fe != null) fe.Margin = new Thickness(8, 0, 0, 4); sp.Children.Add(r); }
            DockPanel.SetDock(sp, Dock.Right); dp.Children.Add(sp);
            var left = new StackPanel();
            left.Children.Add(new TextBlock { Text = title, FontSize = 22, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            if (sub != null) { var s = WrapMuted(sub); s.FontSize = 12; s.Margin = new Thickness(0, 4, 12, 0); left.Children.Add(s); }
            dp.Children.Add(left);
            return dp;
        }
        static Border Card(UIElement child) { return new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(20, 14, 20, 16), Margin = new Thickness(0, 0, 0, 14), Child = child }; }
        ScrollViewer Scroller(UIElement child) { var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = child, Focusable = false }; scroll = sv; return sv; }
        static StackPanel PageStack() { return new StackPanel { Margin = new Thickness(24, 20, 24, 24), MaxWidth = 860, HorizontalAlignment = HorizontalAlignment.Stretch }; }
        static Button Primary(string label, string tip, Action click)
        {
            var b = new Button { Content = label, Style = Ui.St("Accent"), Padding = new Thickness(16, 7, 16, 7), ToolTip = tip };
            if (click != null) b.Click += (s, e) => click(); return b;
        }
        static Button Quiet(string label, string tip, Action click) { var b = Ui.Ghost(label, tip, click); b.Margin = new Thickness(0, 0, 6, 0); return b; }
        // a round picture: the contact's photo, or their initials on a calm colour picked from the name
        static readonly string[] AvatarColors = { "#6C5CA8", "#3E7CB1", "#2E8B7A", "#B0673A", "#A04E79", "#5A7A3A", "#7A6A4E", "#4E6A9A" };
        public static FrameworkElement Avatar(string name, byte[] photo, double size)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            ImageSource img = null;
            if (photo != null) try { var b = new BitmapImage(); b.BeginInit(); b.StreamSource = new System.IO.MemoryStream(photo); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = (int)(size * 2); b.EndInit(); b.Freeze(); img = b; } catch { img = null; }
            if (img != null) { g.Children.Add(new Ellipse { Fill = new ImageBrush(img) { Stretch = Stretch.UniformToFill } }); return g; }
            int h = 0; foreach (var ch in name ?? "") h = (h * 31 + ch) & 0x7FFFFFFF;
            var col = (Color)ColorConverter.ConvertFromString(AvatarColors[h % AvatarColors.Length]);
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(col) });
            var ini = Fmt.Initials(name);
            if (ini == "#") { var ic = Icons.Make("user", size * 0.42, Brushes.White); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(ic); }
            else g.Children.Add(new TextBlock { Text = ini, Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, FontSize = size * 0.38, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
            return g;
        }
        static Border Badge(int n)
        {
            return new Border { Background = Accent.FillBrush, CornerRadius = new CornerRadius(9), MinWidth = 18, Height = 18, Padding = new Thickness(5, 0, 5, 0), HorizontalAlignment = HorizontalAlignment.Right,
                Child = new TextBlock { Text = n > 99 ? "99+" : n.ToString(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Foreground = Accent.FillTextBrush, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
        }

        // ================================================================ navigation
        UIElement Nav()
        {
            var g = new Grid { Height = 52 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var brand = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(20, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(new Image { Source = Program.AppIcon(), Width = 22, Height = 22, Margin = new Thickness(0, 0, 9, 0) });
            if (!Narrow) brand.Children.Add(T("Hallow Messages", 14, "Text", FontWeights.SemiBold));
            g.Children.Add(brand);
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true };
            tabs.Children.Add(NavItem("messages", "Messages", C.UnreadTotal > 0 ? C.UnreadTotal.ToString() : null));
            tabs.Children.Add(NavItem("notifications", "Notifications", C.Notices.Count > 0 ? C.Notices.Count.ToString() : null));
            if (C.Status.ScheduleV > 0 || C.Schedules.Count > 0 || Page == "scheduled") tabs.Children.Add(NavItem("scheduled", "Scheduled", C.ScheduledOpen > 0 ? C.ScheduledOpen.ToString() : null));   // 1.3
            Grid.SetColumn(tabs, 1); g.Children.Add(tabs);
            var gear = new ToggleButton { Content = "Settings", Tag = "icon", Style = Ui.St("Ghost"), Padding = new Thickness(9, 8, 9, 8), ToolTip = "Settings", IsChecked = Page == "settings", Margin = new Thickness(0, 0, 14, 0), VerticalAlignment = VerticalAlignment.Center };
            gear.Click += (s, e) => Go("settings"); AName(gear, "Settings");
            Grid.SetColumn(gear, 2); g.Children.Add(gear);
            return new Border { Background = Ui.Res("Bg"), Child = g };
        }
        UIElement NavItem(string page, string label, string count)
        {
            var tb = new TextBlock(); tb.Inlines.Add(new Run(label));
            if (count != null) tb.Inlines.Add(new Run("  " + count) { FontWeight = FontWeights.Normal, Foreground = Ui.Res("Muted") });
            var b = new ToggleButton { Content = tb, Style = Ui.St("Tab"), IsChecked = Page == page };
            b.Click += (s, e) => Go(page); AName(b, label);
            return b;
        }
        UIElement StatusBar()
        {
            var dp = new DockPanel { Margin = new Thickness(20, 0, 20, 0) };
            var v = Muted("v" + Program.Version); v.FontSize = 11; DockPanel.SetDock(v, Dock.Right); dp.Children.Add(v);
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            if (C.GameNow)
            {
                var gi = Ic("gamepad", 12, Amber); gi.Margin = new Thickness(0, 0, 6, 0); left.Children.Add(gi);
                var gt = T("A game is running - pop-ups wait", 11, "Text", FontWeights.Normal); gt.Foreground = Amber; gt.Margin = new Thickness(0, 0, 14, 0); left.Children.Add(gt);
            }
            else if (C.QuietNow)
            {
                var qi = Ic("bell", 12, Ui.Res("Muted")); qi.Margin = new Thickness(0, 0, 6, 0); left.Children.Add(qi);
                var qt = T("Do Not Disturb is on - pop-ups wait", 11, "Muted", FontWeights.Normal); qt.Margin = new Thickness(0, 0, 14, 0); left.Children.Add(qt);
            }
            bool on = C.Ready && C.Status.PhoneOnline;
            left.Children.Add(new Ellipse { Width = 7, Height = 7, Fill = on ? Green : C.Ready ? Amber : Ui.Res("Muted"), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            var st = C.State == LinkState.Checking ? "Connecting to Hallow Remote..." : C.Ready ? (C.Status.PhoneOnline ? "Your phone is connected through Hallow Remote" : "Your phone isn't connected right now") : "Not connected";
            if (C.Sending > 0) st += "  ·  sending " + Fmt.Count(C.Sending, "text");
            var t = T(st, 11, "Muted", FontWeights.Normal); left.Children.Add(t);
            dp.Children.Add(left);
            return new Border { Height = 28, Background = Ui.Res("Bg"), Child = dp };
        }
        Border CallBar()
        {
            var g = new DockPanel();
            var d = Toasts.DeclineButton(() => C.DeclineCall()); DockPanel.SetDock(d, Dock.Right); g.Children.Add(d);
            var ic = Ic("mobile-screen", 15, Accent.Brush); ic.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); g.Children.Add(ic);
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(T("Incoming call - " + C.Call.Who, 13, "Text", FontWeights.SemiBold));
            sp.Children.Add(Muted("Answer on the phone, or decline it here."));
            g.Children.Add(sp);
            return new Border { Child = g, Background = Ui.Res("PanelHi"), Padding = new Thickness(20, 8, 16, 8) };
        }

        // ================================================================ Messages
        UIElement MessagesPage()
        {
            if (!C.Ready && !C.ThreadsLoaded) return StatePanel();
            var banners = Banners();
            UIElement main;
            if (Narrow) main = C.Open != null || C.NewMode ? RightSide() : LeftSide();
            else
            {
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(330) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var l = LeftSide(); g.Children.Add(l);
                var r = new Border { Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10, 0, 0, 0), Child = RightSide() };
                Grid.SetColumn(r, 1); g.Children.Add(r);
                main = g;
            }
            if (banners.Children.Count == 0) return main;
            var dp = new DockPanel(); DockPanel.SetDock(banners, Dock.Top); dp.Children.Add(banners); dp.Children.Add(main); return dp;
        }
        StackPanel Banners()
        {
            var sp = new StackPanel { Margin = new Thickness(16, 0, 16, 0) };
            if (!C.Ready && C.ThreadsLoaded) sp.Children.Add(Banner("triangle-exclamation", Amber, StateWords(C.State)[0] + " - you see what was loaded before. Hallow Messages reconnects by itself.", Ui.Ghost("Check again", null, C.Connect)));
            else if (C.Ready && !C.Status.PhoneOnline) sp.Children.Add(Banner("mobile-screen", Amber, "Your phone isn't connected right now" + (C.Status.LastSeen.HasValue ? " (last seen " + Fmt.ListTime(C.Status.LastSeen.Value, C.Now()) + ")" : "") + ". You see what Hallow Remote has; new texts arrive when it's back.", null));
            else if (C.Ready && (C.Status.Missing.Count > 0)) sp.Children.Add(Banner("lock", Ui.Res("Muted"), "Remote for Android isn't allowed: " + string.Join(", ", C.Status.Missing) + ". " + MissingWhat() + " Allow it on the phone: Settings > Apps > Remote for Android > Permissions.", null));
            if (sp.Children.Count > 0) sp.Margin = new Thickness(16, 0, 16, 4);
            return sp;
        }
        string MissingWhat()
        {
            var s = C.Status; var l = new List<string>();
            if (!s.CanSend) l.Add("sending is off");
            if (!s.Contacts) l.Add("names and photos don't show");
            if (!s.NoticeAccess) l.Add("phone notifications don't show");
            if (!s.Calls) l.Add("calls don't show");
            if (l.Count == 0) return "";
            var t = string.Join(", ", l); return char.ToUpperInvariant(t[0]) + t.Substring(1) + ".";
        }

        // ---- the list
        UIElement LeftSide()
        {
            var dp = new DockPanel { Margin = new Thickness(12, 4, 8, 0) };
            var top = new DockPanel { Margin = new Thickness(4, 4, 0, 10) };
            var nb = Ui.IconBtn("New message", "New message (Ctrl+N)", C.StartNew); nb.Margin = new Thickness(6, 0, 0, 0); AName(nb, "New message");
            DockPanel.SetDock(nb, Dock.Right); top.Children.Add(nb);
            var dpb = Ui.IconBtn("Dial pad", "Call a number from your phone (Ctrl+D)", () => C.OpenDialPad(null)); dpb.Margin = new Thickness(6, 0, 0, 0); AName(dpb, "Dial pad");   // 1.2
            DockPanel.SetDock(dpb, Dock.Right); top.Children.Add(dpb);
            top.Children.Add(SearchBox());
            DockPanel.SetDock(top, Dock.Top); dp.Children.Add(top);
            var rcs = new DockPanel { Margin = new Thickness(6, 6, 6, 10) };
            var li = Ic("lock", 11, Ui.Res("Muted")); li.VerticalAlignment = VerticalAlignment.Top; li.Margin = new Thickness(0, 2, 8, 0); DockPanel.SetDock(li, Dock.Left); rcs.Children.Add(li);
            var rt = WrapMuted("RCS chats can't be shown here - Android doesn't let other apps read them. SMS and MMS only."); rt.FontSize = 11; rcs.Children.Add(rt);
            DockPanel.SetDock(rcs, Dock.Bottom); dp.Children.Add(rcs);
            var list = new StackPanel();
            var shown = C.Shown();
            if (C.LoadingThreads && C.Threads.Count == 0) list.Children.Add(Pad(Muted("Loading your conversations...")));
            else if (shown.Count == 0 && !(C.Hits != null && C.Hits.Count > 0)) list.Children.Add(Pad(WrapMuted(C.Query.Trim().Length > 0 ? "No conversation matches \"" + C.Query.Trim() + "\"." : C.ThreadsLoaded ? "No texts yet. New message starts one." : "")));
            foreach (var c in shown) list.Children.Add(ConvRow(c));
            if (C.ThreadsMore && C.Query.Trim().Length == 0) { var more = Ui.Ghost(C.LoadingThreads ? "Loading..." : "Load more conversations", null, () => C.LoadThreads(true)); more.HorizontalAlignment = HorizontalAlignment.Center; more.Margin = new Thickness(0, 6, 0, 6); list.Children.Add(more); }
            if (C.Query.Trim().Length >= 2)
            {
                var lab = Ui.Label(C.HitsFromHistory ? "In messages (the history on this PC)" : "In messages"); lab.Margin = new Thickness(8, 14, 0, 6); list.Children.Add(lab);
                if (C.Searching) list.Children.Add(Pad(Muted("Searching every text...")));
                else if (C.Hits != null && C.Hits.Count == 0) list.Children.Add(Pad(Muted(C.HitsFromHistory ? "No text on this PC matches." : "No text has \"" + C.Query.Trim() + "\".")));
                else if (C.Hits != null) foreach (var m in C.Hits.Take(40)) list.Children.Add(HitRow(m));
            }
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = list, Focusable = false };
            scroll = sv;
            dp.Children.Add(sv);
            return dp;
        }
        static Border Pad(UIElement e) { return new Border { Padding = new Thickness(10, 8, 10, 8), Child = e }; }
        UIElement SearchBox()
        {
            search.Style = Ui.St("Search"); search.ToolTip = C.History != null && C.History.Count > 0 ? "Search names, numbers and every text on this PC (Ctrl+F) - also \"a phrase\", from:Alex, from:me, has:picture, before:2026-01-31, after:2025-06-01, on:yesterday" : "Search names, numbers and every text (Ctrl+F)"; AName(search, "Search");
            if (search.Text != C.Query) search.Text = C.Query;
            var g = new Grid();
            g.Children.Add(search);
            var ic = Ic("magnifying-glass", 13, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Left; ic.Margin = new Thickness(12, 0, 0, 0); ic.IsHitTestVisible = false; g.Children.Add(ic);
            Hint(g, search, "Search", 35);
            return g;
        }
        Border RowShell(UIElement content, bool selected, Action click, ContextMenu menu)
        {
            var b = new Border { Child = content, CornerRadius = new CornerRadius(8), Padding = new Thickness(10, 9, 10, 9), Margin = new Thickness(0, 0, 0, 2), Background = selected ? Ui.Res("SelBg") : Brushes.Transparent, Cursor = Cursors.Hand, ContextMenu = menu };
            if (!selected) { b.MouseEnter += (s, e) => b.Background = Ui.Res("HoverBg"); b.MouseLeave += (s, e) => b.Background = Brushes.Transparent; }
            b.MouseLeftButtonUp += (s, e) => { if (click != null) click(); };
            return b;
        }
        UIElement ConvRow(Conversation c)
        {
            var g = new Grid();
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var av = Avatar(c.Group ? "#" : c.Title, c.Photo, 40); av.Margin = new Thickness(0, 0, 12, 0);
            if (c.Group) { var gg = (Grid)av; gg.Children.Clear(); gg.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x6A, 0x60, 0x86)) }); var gi = Icons.Make("comments", 16, Brushes.White); gi.HorizontalAlignment = HorizontalAlignment.Center; gi.VerticalAlignment = VerticalAlignment.Center; gg.Children.Add(gi); }
            g.Children.Add(av);
            var mid = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var name = T(c.Title, 13, "Text", c.Unread > 0 ? FontWeights.Bold : FontWeights.SemiBold);
            mid.Children.Add(name);
            var sn = T(Fmt.OneLine(c.Snippet, 120), 11.5, c.Unread > 0 ? "Text" : "Muted", FontWeights.Normal); sn.Margin = new Thickness(0, 2, 0, 0); mid.Children.Add(sn);
            Grid.SetColumn(mid, 1); g.Children.Add(mid);
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0) };
            var tr = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            if (c.Pinned) { var pi = Ic("thumbtack", 10, Ui.Res("Muted")); pi.Margin = new Thickness(0, 0, 6, 0); pi.ToolTip = "Pinned"; tr.Children.Add(pi); }
            tr.Children.Add(T(Fmt.ListTime(c.Date, C.Now()), 11, c.Unread > 0 ? "Text" : "Muted", FontWeights.Normal));
            right.Children.Add(tr);
            if (c.Unread > 0) { var bd = Badge(c.Unread); bd.Margin = new Thickness(0, 4, 0, 0); right.Children.Add(bd); } else right.Children.Add(new Border { Height = 22 });
            Grid.SetColumn(right, 2); g.Children.Add(right);
            var menu = new ContextMenu();
            menu.Items.Add(MenuItem(c.Pinned ? "Unpin" : "Pin", "thumbtack", () => C.TogglePin(c)));
            if (c.Unread > 0) menu.Items.Add(MenuItem("Mark as read", "check-double", () => C.MarkRead(c)));
            if (!c.Group && c.Addresses.Count == 1) menu.Items.Add(MenuItem("Call", "phone", () => CallTo(c)));   // 1.2
            var sel =C.Open != null && (C.Open == c || C.Open.Id != null && C.Open.Id == c.Id);
            var row = RowShell(g, sel && !Narrow, () => C.OpenThread(c), menu);
            AName(row, c.Title + (c.Unread > 0 ? ", " + c.Unread + " unread" : ""));
            return row;
        }
        UIElement HitRow(Message m)
        {
            var c = C.ConversationFor(m);   // 1.3: a conversation only in the history on this PC too
            var sp = new StackPanel();
            var top = new DockPanel();
            var tm = T(Fmt.ListTime(m.Date, C.Now()), 11, "Muted", FontWeights.Normal); DockPanel.SetDock(tm, Dock.Right); top.Children.Add(tm);
            top.Children.Add(T(c != null ? c.Title : Fmt.Number(m.From) ?? "Conversation", 12.5, "Text", FontWeights.SemiBold));
            sp.Children.Add(top);
            var body = new TextBlock { FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, MaxHeight = 34, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) };
            var q = C.Query.Trim();
            if (C.HitsFromHistory) { var hq = HistoryQuery.Parse(q, C.Now()); q = hq.Phrases.FirstOrDefault() ?? hq.Words.FirstOrDefault() ?? ""; }
            Highlight(body, Fmt.OneLine((m.Out ? "You: " : "") + (m.Body.Length == 0 && m.Mms.Count > 0 ? "Picture" : m.Body), 160), q);
            sp.Children.Add(body);
            var row = RowShell(sp, false, () => C.JumpTo(m), null);   // 1.3: opens the conversation at this text
            AName(row, (c != null ? c.Title : "Conversation") + ", " + Fmt.OneLine(m.Body, 80));
            return row;
        }
        static void Highlight(TextBlock tb, string text, string q)
        {
            int at = q.Length == 0 ? -1 : text.IndexOf(q, StringComparison.OrdinalIgnoreCase);
            if (at < 0) { tb.Text = text; return; }
            tb.Inlines.Add(new Run(text.Substring(0, at)));
            tb.Inlines.Add(new Run(text.Substring(at, q.Length)) { FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text") });
            tb.Inlines.Add(new Run(text.Substring(at + q.Length)));
        }
        static MenuItem MenuItem(string label, string icon, Action click)
        {
            var mi = new MenuItem { Header = label, Icon = icon != null ? Icons.Make(icon, 12, Ui.Res("Text")) : null };
            mi.Click += (s, e) => click(); return mi;
        }

        // ---- the right side: a conversation, a new message, or nothing picked yet
        UIElement RightSide()
        {
            if (C.NewMode) return NewMessage();
            if (C.Open == null) return Nothing();
            return Conversation();
        }
        UIElement Nothing()
        {
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, MaxWidth = 360 };
            var ic = Ic("comments", 34, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.Margin = new Thickness(0, 0, 0, 14); sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = "Pick a conversation", FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), HorizontalAlignment = HorizontalAlignment.Center });
            var t = WrapMuted("Or start a new one - Ctrl+N. Texts go out from your phone, with your number."); t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 6, 0, 14); sp.Children.Add(t);
            var b = Primary("New message", null, C.StartNew); b.HorizontalAlignment = HorizontalAlignment.Center; sp.Children.Add(b);
            return sp;
        }
        UIElement ThreadHeader(string title, string sub, FrameworkElement avatar, UIElement right)
        {
            var dp = new DockPanel { Margin = new Thickness(Narrow ? 12 : 20, 12, 16, 10) };
            if (Narrow) { var back = Ui.IconBtn("Back", "Back to the conversations (Esc)", C.CloseThread); back.Margin = new Thickness(0, 0, 6, 0); AName(back, "Back"); DockPanel.SetDock(back, Dock.Left); dp.Children.Add(back); }
            if (right != null) { DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right); }
            if (avatar != null) { avatar.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(avatar, Dock.Left); dp.Children.Add(avatar); }
            var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            sp.Children.Add(T(title, 15, "Text", FontWeights.SemiBold));
            if (!string.IsNullOrEmpty(sub)) { var s = Muted(sub); s.Margin = new Thickness(0, 1, 0, 0); sp.Children.Add(s); }
            dp.Children.Add(sp);
            return dp;
        }
        UIElement Conversation()
        {
            var c = C.Open;
            var dp = new DockPanel();
            var more = Ui.IconBtn("More", "More", null); AName(more, "More");
            var menu = new ContextMenu { PlacementTarget = more, Placement = PlacementMode.Bottom };
            if (c.Id != null) { menu.Items.Add(MenuItem(c.Pinned ? "Unpin" : "Pin", "thumbtack", () => C.TogglePin(c))); menu.Items.Add(MenuItem("Mark as read", "check-double", () => C.MarkRead(c))); }
            if (c.Addresses.Count > 0) menu.Items.Add(MenuItem(c.Group ? "Copy the numbers" : "Copy the number", "copy", () => { if (C.W.Shell.Copy(string.Join(", ", c.Addresses))) C.Say("Copied."); }));
            more.Click += (s, e) => { menu.IsOpen = true; };
            var sub = c.Group ? Groups.Subtitle(c) : (!string.IsNullOrWhiteSpace(c.Name) ? string.Join(", ", c.Addresses) : null);
            var av = c.Group ? GroupAvatar(34) : Avatar(c.Title, c.Photo, 34);
            UIElement right = menu.Items.Count > 0 ? more : null;
            if (!c.Group && c.Addresses.Count == 1)   // 1.2: Call - one person only
            {
                var rs = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
                var cb = CallButton(c, c.Title); cb.Margin = new Thickness(0, 0, 4, 0); rs.Children.Add(cb);
                if (right != null) rs.Children.Add(right);
                right = rs;
            }
            var head = ThreadHeader(c.Title, sub, av, right); DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            var comp = ComposeArea(c.Id ?? ("new:" + c.To)); DockPanel.SetDock(comp, Dock.Bottom); dp.Children.Add(comp);
            if (C.JumpOlderOnly) { var jb = JumpBar(); DockPanel.SetDock(jb, Dock.Bottom); dp.Children.Add(jb); }   // 1.3
            dp.Children.Add(Bubbles(c));
            return dp;
        }
        UIElement Bubbles(Conversation c)
        {
            var sp = new StackPanel { Margin = new Thickness(Narrow ? 12 : 20, 4, Narrow ? 12 : 20, 12) };
            if (C.OpenMore) { var o = Ui.Ghost(C.LoadingThread ? "Loading..." : "Load older messages", null, C.LoadOlder); o.HorizontalAlignment = HorizontalAlignment.Center; o.Margin = new Thickness(0, 0, 0, 8); sp.Children.Add(o); }
            if (C.LoadingThread && C.OpenMsgs.Count == 0) sp.Children.Add(Pad(Muted("Loading the conversation...")));
            if (C.OpenError != null) sp.Children.Add(Banner("triangle-exclamation", Amber, C.OpenError, Ui.Ghost("Try again", null, () => C.OpenThread(c))));
            if (!C.LoadingThread && C.OpenError == null && C.OpenMsgs.Count == 0) sp.Children.Add(Pad(WrapMuted(c.Id == null ? "A new conversation - your first text goes out from your phone." : "No texts here yet.")));
            var msgs = C.OpenMsgs; FrameworkElement jumpTo = null;
            DateTime lastDay = DateTime.MinValue;
            for (int i = 0; i < msgs.Count; i++)
            {
                var m = msgs[i];
                if (m.Date.Date != lastDay) { lastDay = m.Date.Date; sp.Children.Add(DayLine(Fmt.Day(m.Date, C.Now()))); }
                var next = i + 1 < msgs.Count ? msgs[i + 1] : null;
                bool lastOfRun = next == null || next.Out != m.Out || (next.Date - m.Date).TotalMinutes > 10 || next.Date.Date != m.Date.Date || c.Group && !m.Out && next.From != m.From;
                var prev = i > 0 ? msgs[i - 1] : null;
                bool firstOfRun = prev == null || prev.Out != m.Out || (m.Date - prev.Date).TotalMinutes > 10 || prev.Date.Date != m.Date.Date || c.Group && !m.Out && prev.From != m.From;
                var bu = Bubble(c, m, firstOfRun, lastOfRun || m.State == "sending" || m.State == "failed");
                if (m.Id != null && m.Id == C.JumpId) jumpTo = bu as FrameworkElement;
                sp.Children.Add(bu);
            }
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Content = sp, Focusable = false };
            var key = c.Id ?? c.To;
            if (threadShown != key) { threadAtBottom = true; threadShown = key; }
            var jump = jumpTo != null && jumpShown != C.JumpId ? jumpTo : null;   // 1.3: a search result opened here - scrolled to it once
            if (jump != null) { jumpShown = C.JumpId; threadAtBottom = false; }
            var keep = threadAtBottom; double offset = 0;
            if (!keep && thread == null) offset = lastThreadOffset;
            jumpEl = jumpTo;
            sv.Loaded += (s, e) => { if (jump != null) { Dispatcher.BeginInvoke(new Action(() => ScrollToJump(sv, jump)), DispatcherPriority.Loaded); return; } if (keep) sv.ScrollToEnd(); else sv.ScrollToVerticalOffset(offset); };
            sv.ScrollChanged += (s, e) => { if (e.ExtentHeightChange != 0 && threadAtBottom) { sv.ScrollToEnd(); return; } threadAtBottom = sv.VerticalOffset >= sv.ScrollableHeight - 24; lastThreadOffset = sv.VerticalOffset; };
            thread = sv;
            return sv;
        }
        double lastThreadOffset; string jumpShown;
        static UIElement DayLine(string text)
        {
            var t = new TextBlock { Text = text, FontSize = 11, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Muted"), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 14, 0, 8) };
            return t;
        }
        UIElement Bubble(Conversation c, Message m, bool first, bool showMeta)
        {
            var outer = new StackPanel { HorizontalAlignment = m.Out ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(m.Out ? 48 : 0, first ? 6 : 1, m.Out ? 0 : 48, 0) };
            if (c.Group && !m.Out && first)
            {
                var who = Groups.Who(c, m, C.Threads);   // 1.1: the phone's name for the sender, the group's members, a one-to-one name, the number
                var w = T(who, 11, "Muted", FontWeights.SemiBold); w.Foreground = SenderBrush(who); w.Margin = new Thickness(12, 0, 0, 3); outer.Children.Add(w);
            }
            var inner = new StackPanel();
            foreach (var p in m.Mms.Where(x => x.Mime.StartsWith("image/"))) inner.Children.Add(Picture(m, p));
            foreach (var p in m.Mms.Where(x => !x.Mime.StartsWith("image/") && !x.Mime.StartsWith("text/"))) inner.Children.Add(Muted("An attachment (" + (p.Mime.Length > 0 ? p.Mime : "file") + ") - open it on the phone"));
            if (!string.IsNullOrEmpty(m.Body))
            {
                var tb = new TextBlock { FontSize = 13, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap, LineHeight = 18.5 };
                foreach (var piece in Links.Split(m.Body))
                {
                    if (piece.Url == null) { tb.Inlines.Add(new Run(piece.Text)); continue; }
                    var url = piece.Url;
                    var h = new Hyperlink(new Run(piece.Text)) { Foreground = Accent.Brush, ToolTip = "Opens in your browser: " + url, Cursor = Cursors.Hand };
                    h.Click += (s, e) => C.OpenLink(url);
                    tb.Inlines.Add(h);
                }
                if (m.Mms.Count > 0) tb.Margin = new Thickness(0, 6, 0, 0);
                inner.Children.Add(tb);
            }
            var r = 16.0; var small = 5.0;
            var bubble = new Border
            {
                Child = inner, Padding = m.Mms.Count > 0 && string.IsNullOrEmpty(m.Body) ? new Thickness(4) : new Thickness(13, 8, 13, 9), MaxWidth = Narrow ? 380 : 480,
                Background = m.Out ? Ui.Res("OutBubble") : Ui.Res(Narrow ? "PanelHi" : "PanelHi"),
                CornerRadius = m.Out ? new CornerRadius(r, r, small, r) : new CornerRadius(r, r, r, small), HorizontalAlignment = m.Out ? HorizontalAlignment.Right : HorizontalAlignment.Left,
            };
            if (m.State == "failed") { bubble.BorderBrush = Red; bubble.BorderThickness = new Thickness(1); }
            else if (m.Id != null && m.Id == C.JumpId) { bubble.BorderBrush = Accent.Brush; bubble.BorderThickness = new Thickness(2); AName(bubble, "The text you searched for"); }   // 1.3
            var menu = new ContextMenu();
            if (!string.IsNullOrEmpty(m.Body)) menu.Items.Add(MenuItem("Copy text", "copy", () => C.Copy(m)));
            foreach (var p in m.Mms.Where(x => x.File != null)) { var pp = p; menu.Items.Add(MenuItem("Open image", "image", () => C.OpenPicture(pp))); }
            if (m.State == "failed") menu.Items.Add(MenuItem("Retry", "rotate-left", () => C.Retry(m)));
            if (menu.Items.Count > 0) bubble.ContextMenu = menu;
            bubble.ToolTip = m.Date == DateTime.MinValue ? null : Fmt.When(m.Date);
            outer.Children.Add(bubble);
            if (showMeta)
            {
                var meta = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = m.Out ? HorizontalAlignment.Right : HorizontalAlignment.Left, Margin = new Thickness(m.Out ? 0 : 6, 3, m.Out ? 6 : 0, 4) };
                var time = m.Date == DateTime.MinValue ? "" : Fmt.Time(m.Date);
                if (!m.Out) meta.Children.Add(T(time, 10.5, "Muted", FontWeights.Normal));
                else
                {
                    var st = m.State;
                    if (st == "failed")
                    {
                        var ic = Ic("circle-xmark", 11, Red); ic.Margin = new Thickness(0, 0, 5, 0); meta.Children.Add(ic);
                        var ft = T("Not sent" + (m.Error != null ? " - " + m.Error : ""), 10.5, "Text", FontWeights.Normal); ft.Foreground = Red; ft.MaxWidth = 300; ft.ToolTip = m.Error; meta.Children.Add(ft);
                        var rb = Ui.Ghost("Retry", "Send it again", () => C.Retry(m)); rb.Padding = new Thickness(8, 2, 8, 2); rb.Margin = new Thickness(8, -2, 0, 0); rb.FontSize = 11; meta.Children.Add(rb);
                    }
                    else if (st == "sending") { var ic = Ic("spinner", 10, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 5, 0); meta.Children.Add(ic); meta.Children.Add(T("Sending...", 10.5, "Muted", FontWeights.Normal)); }
                    else
                    {
                        meta.Children.Add(T(time + "  ·  " + (st == "delivered" ? "Delivered" : "Sent"), 10.5, "Muted", FontWeights.Normal));
                        var ic = Ic(st == "delivered" ? "check-double" : "check", 10, Ui.Res("Muted")); ic.Margin = new Thickness(5, 0, 0, 0); meta.Children.Add(ic);
                    }
                }
                outer.Children.Add(meta);
            }
            return outer;
        }
        // 1.1: each sender in a group gets their own calm colour (the same one as their round picture), so a run of texts is easy to follow
        static Brush SenderBrush(string who)
        {
            int h = 0; foreach (var ch in who ?? "") h = (h * 31 + ch) & 0x7FFFFFFF;
            var col = (Color)ColorConverter.ConvertFromString(AvatarColors[h % AvatarColors.Length]);
            if (!Look.IsLight) col = Color.FromRgb((byte)(col.R + (255 - col.R) * 0.45), (byte)(col.G + (255 - col.G) * 0.45), (byte)(col.B + (255 - col.B) * 0.45));
            var b = new SolidColorBrush(col); b.Freeze(); return b;
        }
        static FrameworkElement GroupAvatar(double size)
        {
            var g = new Grid { Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center };
            g.Children.Add(new Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x6A, 0x60, 0x86)) });
            var gi = Icons.Make("comments", size * 0.4, Brushes.White); gi.HorizontalAlignment = HorizontalAlignment.Center; gi.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(gi);
            return g;
        }
        UIElement Picture(Message m, MmsPart p)
        {
            var box = new Border { CornerRadius = new CornerRadius(12), Margin = new Thickness(0, 0, 0, 2), ClipToBounds = true, MinWidth = 120 };
            if (p.File != null)
            {
                try
                {
                    var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(p.File); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 520; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.EndInit(); b.Freeze();
                    double w = Math.Min(260, b.PixelWidth), h = w * b.PixelHeight / Math.Max(1, b.PixelWidth); if (h > 300) { w = w * 300 / h; h = 300; }
                    var img = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(12), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }, Cursor = Cursors.Hand, ToolTip = "Open the picture" };
                    img.MouseLeftButtonUp += (s, e) => C.OpenPicture(p);
                    AName(img, "Picture - click to open");
                    return img;
                }
                catch { p.Failed = true; }
            }
            var g = new Border { Width = 220, Height = 140, CornerRadius = new CornerRadius(12), Background = Ui.Res("Line") };
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ic = Ic(p.Failed ? "image" : "spinner", 20, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Center; sp.Children.Add(ic);
            var t = Muted(p.Failed ? "The picture didn't come" : "Getting the picture..."); t.Margin = new Thickness(0, 6, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center; sp.Children.Add(t);
            if (p.Failed) { var tr = Ui.Ghost("Try again", null, () => { p.Failed = false; C.LoadMms(m, p); }); tr.HorizontalAlignment = HorizontalAlignment.Center; tr.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(tr); }
            g.Child = sp; return g;
        }
        string HintText()
        {
            if (!C.CanSend) return C.Ready ? "Sending needs the SMS permission for Remote for Android on the phone." : "Not connected to your phone right now.";
            if (!C.NewMode && C.Open != null)
            {
                var why = C.CantSendTo(C.Open); if (why != null) return why;
                if (C.Open.Group) return "Enter sends to everyone in the group, as one group text from your phone · Shift+Enter for a new line";
            }
            return "Enter sends · Shift+Enter for a new line · SMS from your phone's number";
        }
        void Send()
        {
            var text = compose.Text; var key = composeFor;
            var err = C.SendText(text);
            if (err == null) { compose.Text = ""; if (key != null) C.Drafts.Remove(key); ComposeNote = null; threadAtBottom = true; }
            else { ComposeNote = err; if (composeHint != null) { composeHint.Text = err; composeHint.Foreground = Amber; } }
        }
        UIElement ComposeArea(string key)
        {
            if (composeFor != key)
            {
                composeFor = null; string d; compose.Text = key != null && C.Drafts.TryGetValue(key, out d) ? d : ""; composeFor = key; ComposeNote = null;
            }
            var blocked = !C.NewMode && C.CantSendTo(C.Open) != null;   // 1.1: a group without group sending on the phone
            compose.Style = Ui.St("Compose"); compose.IsEnabled = C.CanSend && !blocked; AName(compose, "Message"); compose.ToolTip = null;
            var outer = new StackPanel { Margin = new Thickness(Narrow ? 12 : 20, 6, Narrow ? 12 : 20, 12) };
            var dp = new DockPanel();
            var right = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(10, 0, 0, 0) };
            counter = T(Sms.CounterText(compose.Text), 10.5, "Muted", FontWeights.Normal); counter.HorizontalAlignment = HorizontalAlignment.Center; counter.Margin = new Thickness(0, 0, 0, 4); counter.ToolTip = "Characters / texts this message takes (70 per text with emoji or other special characters)";
            right.Children.Add(counter);
            var send = Primary("Send", C.Open != null && C.Open.Group && !C.NewMode ? "Send to everyone in the group (Enter)" : "Send (Enter)", Send); send.IsEnabled = C.CanSend && !blocked; AName(send, "Send");
            right.Children.Add(send);
            if (!C.NewMode && C.Open != null && C.Open.Addresses.Count > 0 && C.Status.ScheduleV > 0 && C.Status.Schedule)   // 1.3: send it later
            {
                var sch = Ui.Ghost("Schedule", "Send it later - your phone sends it at the time you pick, with this PC off too", ScheduleFromCompose); sch.IsEnabled = C.CanSend && !blocked; sch.Padding = new Thickness(8, 4, 8, 4); sch.FontSize = 11.5; sch.Margin = new Thickness(0, 4, 0, 0); sch.HorizontalAlignment = HorizontalAlignment.Center; AName(sch, "Schedule");
                right.Children.Add(sch);
            }
            DockPanel.SetDock(right, Dock.Right); dp.Children.Add(right);
            var g = new Grid(); g.Children.Add(compose);
            Hint(g, compose, "Text message", 14);
            dp.Children.Add(g);
            outer.Children.Add(dp);
            composeHint = WrapMuted(ComposeNote ?? HintText()); composeHint.FontSize = 11; composeHint.Margin = new Thickness(4, 6, 0, 0);
            if (ComposeNote != null || !C.CanSend || blocked) composeHint.Foreground = Amber;
            outer.Children.Add(composeHint);
            return outer;
        }
        UIElement NewMessage()
        {
            var dp = new DockPanel();
            var head = ThreadHeader("New message", "To a number, or a contact from your conversations", null, null); DockPanel.SetDock(head, Dock.Top); dp.Children.Add(head);
            var to = new DockPanel { Margin = new Thickness(Narrow ? 12 : 20, 0, Narrow ? 12 : 20, 8) };
            var lab = T("To", 12.5, "Muted", FontWeights.SemiBold); lab.Margin = new Thickness(0, 0, 12, 0); DockPanel.SetDock(lab, Dock.Left); to.Children.Add(lab);
            toBox.Style = Ui.St("Field"); AName(toBox, "To"); if (toBox.Text != C.NewTo) toBox.Text = C.NewTo;
            var tg = new Grid(); tg.Children.Add(toBox);
            Hint(tg, toBox, "Name or phone number", 11);
            to.Children.Add(tg);
            DockPanel.SetDock(to, Dock.Top); dp.Children.Add(to);
            var comp = ComposeArea("new:"); DockPanel.SetDock(comp, Dock.Bottom); dp.Children.Add(comp);
            var list = new StackPanel { Margin = new Thickness(Narrow ? 8 : 16, 4, Narrow ? 8 : 16, 0) };
            var sug = C.Suggestions(C.NewTo);
            Conversation ex; var resolved = C.ResolveTo(C.NewTo, out ex);
            if (C.NewTo.Trim().Length > 0 && resolved == null && sug.Count == 0) list.Children.Add(Pad(WrapMuted("Type a phone number (e.g. +1 555-0100), or the name of someone you've texted before.")));
            else if (resolved != null && ex == null) list.Children.Add(Pad(WrapMuted("A new conversation with " + C.NewTo.Trim() + ".")));
            foreach (var c in sug)
            {
                var g = new DockPanel();
                if (c.Addresses.Count == 1) { var cb = CallButton(c, c.Title); cb.VerticalAlignment = VerticalAlignment.Center; cb.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(cb, Dock.Right); g.Children.Add(cb); }   // 1.2: call a contact
                var av = Avatar(c.Title, c.Photo, 32); av.Margin = new Thickness(0, 0, 10, 0); DockPanel.SetDock(av, Dock.Left); g.Children.Add(av);
                var sp = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; sp.Children.Add(T(c.Title, 12.5, "Text", FontWeights.SemiBold)); sp.Children.Add(Muted(string.Join(", ", c.Addresses))); g.Children.Add(sp);
                var cc = c; list.Children.Add(RowShell(g, false, () => C.OpenThread(cc), null));
            }
            if (C.NewTo.Trim().Length == 0) list.Children.Add(Pad(WrapMuted("Texts go out from your phone as SMS, with your number. Pictures can't be sent from here yet.")));
            dp.Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = list, Focusable = false });
            if (!C.Inline) Dispatcher.BeginInvoke(new Action(() => { if (toBox.Text.Length == 0 && toBox.IsVisible) toBox.Focus(); }), DispatcherPriority.Input);
            return dp;
        }

        // ---- the states before there's anything to show, each in plain words
        public static string[] StateWords(LinkState s, string detail = null)
        {
            switch (s)
            {
                case LinkState.NotInstalled: return new[] { "Hallow Remote isn't installed", "Hallow Messages reaches your phone through Hallow Remote, which pairs your Android phone with this PC - nothing goes through any server. Install Hallow Remote (Hallow Hub > Apps, or Hallow Setup), pair your phone with Remote for Android, then come back here.", "plug" };
                case LinkState.NotRunning: return new[] { "Hallow Remote isn't running", (detail != null ? detail + " " : "") + "Open Hallow Remote - Hallow Messages connects by itself a few seconds later. Tip: Hallow Remote can start with Windows (its Settings).", "power-off" };
                case LinkState.TooOld: return new[] { "Update Hallow Remote to 1.31", "This Hallow Remote" + (detail != null ? " (v" + detail + ")" : "") + " doesn't know Hallow Messages yet. Update it in Hallow Remote > Settings > About, or with Hallow Updates - then Messages connects by itself.", "download" };
                case LinkState.NotPaired: return new[] { "Pair your phone first", "Hallow Remote doesn't have a phone yet. Open Hallow Remote, choose Pair a phone, and scan the code with Remote for Android on your phone. Pairing stays between your phone and this PC.", "mobile-screen" };
                case LinkState.MessagesOff: return new[] { "Turn on Messages on your phone", "On your phone, open Remote for Android > Settings > Messages on your PC and switch it on. It asks for the permissions it needs (texts, contacts for names, notification access) and says what each is for. Then come back here.", "comment" };
                case LinkState.NoSmsPermission: return new[] { "Remote for Android can't read your texts", "Messages on your PC is on, but Android hasn't allowed Remote for Android to read SMS. On your phone: Settings > Apps > Remote for Android > Permissions > SMS > Allow. Then come back here.", "lock" };
                case LinkState.Checking: return new[] { "Connecting to Hallow Remote...", "Asking Hallow Remote on this PC for your phone's texts.", "spinner" };
                default: return new[] { "Connected", "", "circle-check" };
            }
        }
        UIElement StatePanel()
        {
            var w = StateWords(C.State, C.StateDetail);
            var sp = new StackPanel { MaxWidth = 520, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) };
            var ic = Ic(w[2], 30, C.State == LinkState.Checking ? Ui.Res("Muted") : Accent.Brush); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.Margin = new Thickness(0, 0, 0, 16); sp.Children.Add(ic);
            sp.Children.Add(new TextBlock { Text = w[0], FontSize = 20, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), HorizontalAlignment = HorizontalAlignment.Center, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            var t = Wrap(w[1], "Muted"); t.FontSize = 13; t.TextAlignment = TextAlignment.Center; t.LineHeight = 19; t.Margin = new Thickness(0, 10, 0, 18); sp.Children.Add(t);
            var row = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
            if (C.State == LinkState.NotRunning && C.W.Remote.Installed()) { var b = Primary("Open Hallow Remote", null, C.StartRemote); b.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(b); row.Children.Add(Ui.Ghost("Check again", null, C.Connect)); }
            else if (C.State != LinkState.Checking) row.Children.Add(Primary("Check again", "Asks Hallow Remote again (F5)", C.Connect));
            sp.Children.Add(row);
            if (C.State != LinkState.Checking)
            {
                var p = new DockPanel { Margin = new Thickness(0, 26, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                var li = Ic("lock", 11, Ui.Res("Muted")); li.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(li, Dock.Left); p.Children.Add(li);
                var pt = WrapMuted("Private by design: your texts go phone -> Hallow Remote -> this window, on your own network. RCS chats can't be shown - Android doesn't let other apps read them."); pt.FontSize = 11; pt.MaxWidth = 440; p.Children.Add(pt);
                sp.Children.Add(p);
            }
            return new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = sp, Focusable = false };
        }

        // ================================================================ Phone notifications
        UIElement NotificationsPage()
        {
            var sp = PageStack();
            var clear = C.Ready && C.Notices.Count > 0 ? Ui.Ghost("Clear all", "Dismisses every notification on your phone too", () => C.ClearAll()) : null;
            sp.Children.Add(Header("Phone notifications", "Live from your phone. Reply right here when the app allows it.", clear));
            if (!C.Ready && !C.ThreadsLoaded) { sp.Children.Add(Card(StateCard())); return Scroller(sp); }
            if (!C.Status.NoticeAccess)
            {
                var c = new StackPanel(); c.Children.Add(T("Notification access is off", 14, "Text", FontWeights.SemiBold));
                var t = WrapMuted("To see your phone's notifications here, allow it on the phone: Settings > Notifications > Device & app notifications (Notification access) > Remote for Android > On. Android asks you to confirm - it's the same access Phone Link and smartwatches use."); t.Margin = new Thickness(0, 6, 0, 0); c.Children.Add(t);
                sp.Children.Add(Card(c)); return Scroller(sp);
            }
            if (C.Notices.Count == 0)
            {
                var e = new StackPanel { Margin = new Thickness(0, 40, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
                var ic = Ic("bell", 28, Ui.Res("Muted")); ic.HorizontalAlignment = HorizontalAlignment.Center; ic.Margin = new Thickness(0, 0, 0, 12); e.Children.Add(ic);
                var t = T("Nothing new on your phone", 14, "Text", FontWeights.SemiBold); t.HorizontalAlignment = HorizontalAlignment.Center; e.Children.Add(t);
                var t2 = Muted("New notifications show up here as they arrive."); t2.HorizontalAlignment = HorizontalAlignment.Center; t2.Margin = new Thickness(0, 4, 0, 0); e.Children.Add(t2);
                sp.Children.Add(e); return Scroller(sp);
            }
            foreach (var n in C.Notices) sp.Children.Add(NoticeCard(n));
            return Scroller(sp);
        }
        UIElement StateCard()
        {
            var w = StateWords(C.State, C.StateDetail); var c = new StackPanel();
            c.Children.Add(T(w[0], 14, "Text", FontWeights.SemiBold));
            var t = WrapMuted(w[1]); t.Margin = new Thickness(0, 6, 0, 10); c.Children.Add(t);
            if (C.State != LinkState.Checking) { var b = Ui.Btn("Check again", null, C.Connect); b.HorizontalAlignment = HorizontalAlignment.Left; c.Children.Add(b); }
            return c;
        }
        UIElement NoticeCard(PhoneNotice n)
        {
            var dp = new DockPanel();
            var av = Avatar(n.AppName, null, 32); av.VerticalAlignment = VerticalAlignment.Top; av.Margin = new Thickness(0, 2, 14, 0); DockPanel.SetDock(av, Dock.Left); dp.Children.Add(av);
            var sp = new StackPanel();
            var top = new DockPanel();
            var x = Ui.IconBtn("x", "Dismiss (on the phone too)", () => C.Dismiss(n)); x.Padding = new Thickness(7, 5, 7, 5); x.Margin = new Thickness(8, -4, -8, 0); AName(x, "Dismiss"); DockPanel.SetDock(x, Dock.Right); top.Children.Add(x);
            var tm = Muted(Fmt.ListTime(n.Time, C.Now())); tm.FontSize = 11; tm.Margin = new Thickness(8, 0, 0, 0); DockPanel.SetDock(tm, Dock.Right); top.Children.Add(tm);
            top.Children.Add(T(n.AppName, 11, "Muted", FontWeights.SemiBold));
            sp.Children.Add(top);
            if (n.Title.Length > 0) { var tt = T(n.Title, 13.5, "Text", FontWeights.SemiBold); tt.Margin = new Thickness(0, 3, 0, 0); sp.Children.Add(tt); }
            if (n.Text.Length > 0) { var tx = Wrap(n.Text, "Text"); tx.Margin = new Thickness(0, 2, 0, 0); tx.MaxHeight = 120; tx.TextTrimming = TextTrimming.CharacterEllipsis; sp.Children.Add(tx); }
            var ra = n.ReplyAction;
            if (ra != null && (replyOpen.Contains(n.Key) || n.Draft != null))
            {
                TextBox box; if (!replies.TryGetValue(n.Key, out box)) { box = new TextBox(); var nn = n; box.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; C.ReplyNotice(nn, box.Text); } else if (e.Key == Key.Escape) { replyOpen.Remove(nn.Key); Later(); } }; replies[n.Key] = box; box.TextChanged += (s, e) => UpdateHint(box); if (n.Draft != null) box.Text = n.Draft; }
                box.Style = Ui.St("Field"); box.IsEnabled = !n.Sending; AName(box, "Reply to " + n.AppName);
                var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
                var sb = Ui.Btn(n.Sending ? "Sending..." : "Send", "Send the reply (Enter)", () => C.ReplyNotice(n, box.Text)); sb.Margin = new Thickness(8, 0, 0, 0); sb.IsEnabled = !n.Sending; DockPanel.SetDock(sb, Dock.Right); row.Children.Add(sb);
                var g = new Grid(); g.Children.Add(box);
                Hint(g, box, (ra.Title.Length > 0 && ra.Title != "Reply" ? ra.Title : "Reply") + " in " + n.AppName, 11);
                row.Children.Add(g);
                sp.Children.Add(row);
                if (n.Error != null) { var er = WrapMuted("Not sent: " + n.Error); er.Foreground = Red; er.Margin = new Thickness(0, 4, 0, 0); sp.Children.Add(er); }
            }
            else if (ra != null)
            {
                var actions = new WrapPanel { Margin = new Thickness(-8, 6, 0, 0) };
                actions.Children.Add(Quiet("Reply", "Reply in " + n.AppName, () => { replyOpen.Add(n.Key); Later(); Dispatcher.BeginInvoke(new Action(() => { TextBox b; if (replies.TryGetValue(n.Key, out b)) b.Focus(); }), DispatcherPriority.Input); }));
                sp.Children.Add(actions);
            }
            dp.Children.Add(sp);
            return new Border { Child = dp, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 16, 14), Margin = new Thickness(0, 0, 0, 10) };
        }
        // the snaps open a reply box like a click would
        public void OpenReply(string key) { replyOpen.Add(key); Rebuild(); }

        // ================================================================ Settings
        UIElement SettingsPage()
        {
            var sp = PageStack(); var S = C.S;
            sp.Children.Add(Header("Settings", null));
            var nt = new StackPanel(); nt.Children.Add(Ui.Label("Pop-ups on this PC"));
            nt.Children.Add(Ui.Switch("Show a pop-up for new texts (and a notice for incoming calls)", S.Notifications, on => { S.Notifications = on; S.Save(); C.Fire(); Rebuild(); }));
            var pv = Ui.Switch("Hide message text in pop-ups (just who it's from - no words, no picture)", !S.ShowPreview, on => { S.ShowPreview = !on; S.Save(); }); pv.IsEnabled = S.Notifications; nt.Children.Add(pv);
            var gm = WrapMuted("Reply, Mark as read or Open right in the pop-up - a reply to a group goes to everyone. Several texts from one conversation share one pop-up, newest on top, three at most. Pop-ups wait while a full-screen game runs or Windows' Do Not Disturb / Focus Assist is on: afterwards one line says how many texts came. With the window closed they still come while Hallow Messages is in the tray (\"Closing the window keeps Hallow Messages in the tray\" below)."); gm.Margin = new Thickness(0, 6, 0, 0); nt.Children.Add(gm);
            sp.Children.Add(Card(nt));
            var tl = new StackPanel(); tl.Children.Add(Ui.Label("Window and look"));
            tl.Children.Add(Ui.Switch("Start with Windows, in the tray", C.W.Shell.StartsWithWindows(), on => { C.W.Shell.SetStartWithWindows(on); C.Fire(); }));
            tl.Children.Add(Ui.Switch("Closing the window keeps Hallow Messages in the tray (Quit is in the tray menu)", S.CloseToTray, on => { S.CloseToTray = on; S.Save(); }));
            tl.Children.Add(Ui.Switch("Use the Hallow accent", S.UseHallowAccent, on => { S.UseHallowAccent = on; S.Save(); C.ApplyLook(true); }));
            var look = new ComboBox { Style = Ui.St("Combo"), Width = 200, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 8, 0, 0) };
            foreach (var o in new[] { new[] { "follow", "Look: follow Hallow" }, new[] { "light", "Look: light" }, new[] { "dark", "Look: dark" } }) look.Items.Add(new ComboBoxItem { Content = o[1], Tag = o[0] });
            look.SelectedIndex = S.Look == "light" ? 1 : S.Look == "dark" ? 2 : 0;
            look.SelectionChanged += (s, e) => { var it = look.SelectedItem as ComboBoxItem; if (it != null) { S.Look = (string)it.Tag; S.Save(); C.ApplyLook(true); } };
            tl.Children.Add(look);
            sp.Children.Add(Card(tl));
            sp.Children.Add(Card(CallsCard()));   // 1.2
            sp.Children.Add(Card(AnswerCard()));   // 1.4 (Answer14.cs)
            sp.Children.Add(Card(HistoryCard()));   // 1.3 (History13.cs)
            sp.Children.Add(Card(BackupsCard()));   // 1.3 (Schedule13.cs)
            var pr = new StackPanel(); pr.Children.Add(Ui.Label("Privacy"));
            pr.Children.Add(Wrap("Your texts travel from your phone to Hallow Remote on this PC over your own network (or your Tailscale), and from there to this window. Nothing goes to any server. Hallow Remote keeps its own encrypted copy (the newest 10,000 or so); Hallow Messages writes a text, a name or a number to disk only when Full history is on - encrypted, with a key sealed for your Windows account. Other Hallow apps only ever see counts.", "Text"));
            var rcs = WrapMuted("RCS chats (\"chat features\" in Google Messages) can't be shown: Android doesn't give other apps access to them. SMS and MMS only."); rcs.Margin = new Thickness(0, 8, 0, 0); pr.Children.Add(rcs);
            var fg = Ui.Ghost("Forget everything on this PC", "Clears Hallow Remote's copy of your texts and this app's pins and read marks - nothing on the phone", () => C.Forget());
            fg.Foreground = Red; fg.HorizontalAlignment = HorizontalAlignment.Left; fg.Margin = new Thickness(-10, 10, 0, 0); pr.Children.Add(fg);
            sp.Children.Add(Card(pr));
            var ab = new StackPanel(); ab.Children.Add(Ui.Label("About"));
            ab.Children.Add(Wrap("Hallow Messages " + Program.Version + " - your Android phone's texts and notifications on this PC, through Hallow Remote. Needs Hallow Remote 1.31 or newer and Remote for Android 1.8 with Messages on your PC switched on (calling from the PC: Hallow Remote 1.32 and Remote for Android 1.9; full history, scheduled texts and phone backups: Hallow Remote 1.33 and Remote for Android 1.10; answering calls on this PC: Hallow Remote 1.35 and Remote for Android 1.12).", "Text"));
            var arow = new WrapPanel { Margin = new Thickness(-10, 10, 0, 0) };
            if (C.HasUpdate) { var ib = Ui.Btn("Install the update", null, () => C.InstallUpdate(this)); ib.Margin = new Thickness(10, 0, 8, 0); arow.Children.Add(ib); }
            else { var cb = Ui.Ghost("Check for updates", null, () => C.CheckForUpdate(true)); cb.Margin = new Thickness(0, 0, 8, 0); arow.Children.Add(cb); }
            arow.Children.Add(Ui.Ghost("Crash reports", "The folder on this PC (nothing is ever sent)", () => C.OpenFolder(Crash.Dir)));
            ab.Children.Add(arow);
            if (!string.IsNullOrEmpty(C.UpdateText)) { var ut = WrapMuted(C.UpdateText); ut.Margin = new Thickness(0, 6, 0, 0); ab.Children.Add(ut); }
            var icons = WrapMuted("Icons: Font Awesome Free by Fonticons, Inc. (CC BY 4.0)."); icons.Margin = new Thickness(0, 8, 0, 0); ab.Children.Add(icons);
            sp.Children.Add(Card(ab));
            return Scroller(sp);
        }
    }
}
