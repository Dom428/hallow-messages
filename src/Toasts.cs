// Hallow Messages - its own small windows in the corner of the screen (above the taskbar, bottom-right), in the app's look:
//  - 1.1: a pop-up per conversation with new texts - who, the text (in a group: who wrote it), a small picture when the text has one, a
//    reply box with Send (Enter), Mark as read and Open; newest on top, three at most; it goes after 12 seconds untouched (not while the
//    mouse is on it or something is typed), and a sent reply closes it. "Hide message text in pop-ups" leaves only who it's from.
//  - an incoming call (Decline / Open, until the call stops ringing), always at the bottom.
// They never take the focus from what you're doing (shown without activating; a click into the reply box is what activates one), and
// Controller decides when none show (pop-ups off, a full-screen game, Do Not Disturb / Focus Assist).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace HallowMessages
{
    public static class Toasts
    {
        static readonly Dictionary<Popup, Window> wins = new Dictionary<Popup, Window>();
        static readonly Dictionary<Popup, TextBox> boxes = new Dictionary<Popup, TextBox>();
        static Window call;
        const double W = 360;
        public const int IdleSeconds = 12;

        // ---- the cards (also what --snap draws)
        public static Border Card(UIElement child)
        {
            return new Border
            {
                Child = child, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(12), Padding = new Thickness(16, 12, 12, 14), Width = W,
                BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(12),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = Look.IsLight ? 0.16 : 0.4, Color = Colors.Black },
            };
        }
        static DockPanel Head(string icon, Brush iconBrush, string app, Action close)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var x = Ui.IconBtn("x", "Close", close); x.Padding = new Thickness(6, 4, 6, 4); DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
            System.Windows.Automation.AutomationProperties.SetName(x, "Close");
            var ic = Icons.Make(icon, 13, iconBrush); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ic);
            head.Children.Add(new TextBlock { Text = app, FontSize = 11, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            return head;
        }
        // a one-line note ("2 new texts while you played") - a click opens the window
        public static Border TextCard(string title, string text, Action open, Action close)
        {
            var sp = new StackPanel();
            sp.Children.Add(Head("comment", Accent.Brush, "Hallow Messages", close));
            sp.Children.Add(new TextBlock { Text = title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = Fmt.OneLine(text, 180), FontSize = 12.5, Foreground = Ui.Res("Text"), TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0) });
            var card = Card(sp); card.Cursor = Cursors.Hand;
            card.MouseLeftButtonUp += (s, e) => { if (open != null) open(); };
            return card;
        }
        // 1.1: a conversation's pop-up. c may be a --snap controller (its buttons then do nothing on screen); box = the reply box, kept
        // across redraws so typing is never lost
        public static Border PopupCard(Controller c, Popup p, TextBox box)
        {
            if (p.Info) return TextCard(p.Title, p.Text, () => c.PopupOpen(p), () => c.ClosePopup(p));
            var sp = new StackPanel();
            var app = "Hallow Messages" + (p.Count > 1 && !p.Hidden ? "  ·  " + p.Count + " new messages" : "") + (p.Group ? "  ·  group" : "");
            sp.Children.Add(Head("comment", Accent.Brush, app, () => c.ClosePopup(p)));
            // who: the conversation's picture and title, the time
            var conv = c.PopupConversation(p);
            var who = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            FrameworkElement av;
            if (p.Group) av = GroupAvatar(36); else av = MainWindow.Avatar(p.Title, conv != null ? conv.Photo : null, 36);
            av.VerticalAlignment = VerticalAlignment.Top; av.Margin = new Thickness(0, 2, 12, 0); DockPanel.SetDock(av, Dock.Left); who.Children.Add(av);
            var right = new StackPanel();
            var top = new DockPanel();
            var tm = new TextBlock { Text = Fmt.Time(p.At), FontSize = 11, Foreground = Ui.Res("Muted"), Margin = new Thickness(8, 1, 0, 0) }; DockPanel.SetDock(tm, Dock.Right); top.Children.Add(tm);
            top.Children.Add(new TextBlock { Text = p.Title, FontSize = 13.5, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            right.Children.Add(top);
            if (p.Sender != null) right.Children.Add(new TextBlock { Text = p.Sender, FontSize = 11.5, FontWeight = FontWeights.SemiBold, Foreground = Accent.Brush, Margin = new Thickness(0, 2, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis });
            var text = new TextBlock { Text = Fmt.OneLine(p.Text, 240), FontSize = 12.5, Foreground = Ui.Res(p.Hidden ? "Muted" : "Text"), TextWrapping = TextWrapping.Wrap, MaxHeight = 54, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 2, 0, 0), LineHeight = 18 };
            if (p.Hidden) text.FontStyle = FontStyles.Italic;
            right.Children.Add(text);
            if (p.Picture != null) right.Children.Add(Thumb(p));
            who.Children.Add(right);
            sp.Children.Add(who);
            // reply, or why not
            var why = c.PopupCantReply(p);
            if (p.Reply != null)
            {
                var st = p.Reply.State;
                var line = new TextBlock { FontSize = 11.5, Margin = new Thickness(48, 10, 0, 0), TextWrapping = TextWrapping.Wrap,
                    Text = st == "failed" ? "Not sent" + (p.Reply.Error != null ? " - " + p.Reply.Error : "") : st == "sending" ? "Sending your reply..." : "Sent from your phone",
                    Foreground = st == "failed" ? Pal.B("#E05A64") : Ui.Res("Muted") };
                sp.Children.Add(line);
            }
            else if (why == null)
            {
                Detach(box);
                box.Style = Ui.St("Field"); System.Windows.Automation.AutomationProperties.SetName(box, p.Group ? "Reply to everyone" : "Reply");
                var g = new Grid(); g.Children.Add(box);
                var hint = new TextBlock { Text = p.Group ? "Reply to everyone" : "Reply", FontSize = 12.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
                hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                box.TextChanged += (s, e) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                g.Children.Add(hint);
                var row = new DockPanel { Margin = new Thickness(48, 10, 0, 0) };
                var send = new Button { Content = "Send", Style = Ui.St("Accent"), Padding = new Thickness(14, 6, 14, 6), Margin = new Thickness(8, 0, 0, 0), ToolTip = p.Group ? "Send to everyone in the group (Enter)" : "Send (Enter)" };
                send.Click += (s, e) => { if (c.PopupReply(p, box.Text) == null) box.Text = ""; };
                DockPanel.SetDock(send, Dock.Right); row.Children.Add(send);
                row.Children.Add(g);
                sp.Children.Add(row);
                if (p.Error != null) sp.Children.Add(new TextBlock { Text = p.Error, FontSize = 11.5, Foreground = Pal.B("#E05A64"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(48, 4, 0, 0) });
            }
            else if (why != "nothing to reply to")
                sp.Children.Add(new TextBlock { Text = why, FontSize = 11.5, Foreground = Ui.Res("Muted"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(48, 8, 0, 0) });
            var acts = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(38, 6, 0, 0) };
            var read = Ui.Ghost("Mark as read", "Marks this conversation read on this PC and closes the pop-up", () => c.PopupMarkRead(p)); read.Padding = new Thickness(10, 4, 10, 4); acts.Children.Add(read);
            var open = Ui.Ghost("Open", "Opens the conversation in Hallow Messages", () => c.PopupOpen(p)); open.Padding = new Thickness(10, 4, 10, 4); acts.Children.Add(open);
            sp.Children.Add(acts);
            return Card(sp);
        }
        static FrameworkElement GroupAvatar(double size)
        {
            var g = new Grid { Width = size, Height = size };
            g.Children.Add(new System.Windows.Shapes.Ellipse { Fill = new SolidColorBrush(Color.FromRgb(0x6A, 0x60, 0x86)) });
            var gi = Icons.Make("comments", size * 0.42, Brushes.White); gi.HorizontalAlignment = HorizontalAlignment.Center; gi.VerticalAlignment = VerticalAlignment.Center; g.Children.Add(gi);
            return g;
        }
        static FrameworkElement Thumb(Popup p)
        {
            if (p.PictureFile != null)
            {
                try
                {
                    var b = new BitmapImage(); b.BeginInit(); b.UriSource = new Uri(p.PictureFile); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = 320; b.CreateOptions = BitmapCreateOptions.IgnoreImageCache; b.EndInit(); b.Freeze();
                    double w = 160, h = w * b.PixelHeight / Math.Max(1, b.PixelWidth); if (h > 110) { w = w * 110 / h; h = 110; }
                    return new Border { Width = w, Height = h, CornerRadius = new CornerRadius(8), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }, Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left, ToolTip = "The picture - Open shows it in the conversation" };
                }
                catch { }
            }
            var ph = new Border { Width = 160, Height = 34, CornerRadius = new CornerRadius(8), Background = Ui.Res("PanelHi"), Margin = new Thickness(0, 6, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            var ic = Icons.Make("image", 12, Ui.Res("Muted")); ic.Margin = new Thickness(0, 0, 6, 0); ic.VerticalAlignment = VerticalAlignment.Center; row.Children.Add(ic);
            row.Children.Add(new TextBlock { Text = p.PictureFailed ? "Picture - open to see it" : "Getting the picture...", FontSize = 11, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            ph.Child = row; return ph;
        }
        public static Border CallCard(string who, Action decline, Action openApp, Action close) { return CallCard(who, null, decline, openApp, close); }
        // 1.4: answer (null = it can't be answered here) - it rings on the phone as well
        public static Border CallCard(string who, Action answer, Action decline, Action openApp, Action close)
        {
            var sp = new StackPanel();
            sp.Children.Add(Head("mobile-screen", Accent.Brush, "Incoming call on your phone", close));
            sp.Children.Add(new TextBlock { Text = who, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = answer != null ? "Answer here to talk through this PC - it rings on your phone too." : "Answer on the phone, or decline it here.", FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var o = Ui.Ghost("Open Hallow Messages", null, openApp); o.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(o);
            row.Children.Add(DeclineButton(decline));
            if (answer != null) { var a = DialPad.GreenButton("Answer", "Answers on your phone and talks through this PC", answer); a.Padding = new Thickness(14, 6, 14, 6); a.Margin = new Thickness(8, 0, 0, 0); row.Children.Add(a); }
            sp.Children.Add(row);
            return Card(sp);
        }
        // red: it stops the call
        public static Button DeclineButton(Action decline)
        {
            var red = Look.IsLight ? Look.LRed : "#C8414B";
            var b = new Button { Content = "Decline", Style = Ui.St("Btn"), Padding = new Thickness(14, 6, 14, 6), Background = Pal.B(red), BorderBrush = Pal.B(red), Foreground = Brushes.White, FontWeight = FontWeights.SemiBold, ToolTip = "Declines the call on your phone" };
            b.Click += (s, e) => { if (decline != null) decline(); };
            return b;
        }
        static void Detach(FrameworkElement e)
        {
            var parent = e.Parent;
            if (parent is Panel) ((Panel)parent).Children.Remove(e);
            else if (parent is Decorator) ((Decorator)parent).Child = null;
            else if (parent is ContentControl) ((ContentControl)parent).Content = null;
        }

        // ---- the windows
        static Window Host(FrameworkElement card)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Topmost = true, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, Content = card,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5, Foreground = Ui.Res("Text"), Title = "Hallow Messages",
            };
            return w;
        }
        // bottom-right, above the taskbar: the call at the bottom, then the pop-ups from the oldest up to the newest on top
        static void Place()
        {
            var area = SystemParameters.WorkArea; double bottom = area.Bottom;
            var order = new List<Window>(); if (call != null) order.Add(call);
            order.AddRange(Current.AsEnumerable().Reverse().Select(p => wins[p]));
            foreach (var w in order) { w.UpdateLayout(); var h = w.ActualHeight > 0 ? w.ActualHeight : 140; var wd = w.ActualWidth > 0 ? w.ActualWidth : W + 24; w.Left = area.Right - wd - 4; w.Top = bottom - h - 4; bottom -= h - 8; }
        }
        static List<Popup> Current = new List<Popup>();
        // what's on screen follows the controller's list
        public static void Sync(Controller c)
        {
            if (Snap.On || c.Inline) return;
            bool moved = false;
            foreach (var p in wins.Keys.Where(k => !c.Popups.Contains(k)).ToList()) { var w = wins[p]; wins.Remove(p); boxes.Remove(p); try { w.Close(); } catch { } moved = true; }
            foreach (var p in c.Popups)
            {
                Window w; TextBox box;
                if (!boxes.TryGetValue(p, out box)) { box = NewBox(c, p); boxes[p] = box; }
                var sig = Sig(c, p);
                if (!wins.TryGetValue(p, out w))
                {
                    w = Host(PopupCard(c, p, box)); w.Tag = sig; wins[p] = w;
                    var pp = p; var ww = w; w.KeyDown += (s, e) => { if (e.Key == Key.Escape) c.ClosePopup(pp); };
                    Watch(c, p, w, box);
                    w.Show(); moved = true;
                }
                else if ((string)w.Tag != sig)
                {
                    var focused = box.IsKeyboardFocusWithin;
                    w.Content = PopupCard(c, p, box); w.Tag = sig; moved = true;
                    if (focused) w.Dispatcher.BeginInvoke(new Action(() => box.Focus()), DispatcherPriority.Input);
                }
            }
            var order = c.Popups.ToList();
            if (!order.SequenceEqual(Current)) { Current = order; moved = true; }
            if (moved) try { Place(); } catch { }
        }
        static TextBox NewBox(Controller c, Popup p)
        {
            var b = new TextBox { MaxLength = 5000 };
            b.KeyDown += (s, e) => { if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Shift) == 0) { e.Handled = true; if (c.PopupReply(p, b.Text) == null) b.Text = ""; } };
            return b;
        }
        // what a redraw depends on
        static string Sig(Controller c, Popup p)
        {
            return string.Join("|", p.Count, p.Text, p.Title, p.Sender, p.Hidden, p.PictureFile, p.PictureFailed, p.Error, p.Reply != null ? p.Reply.State + p.Reply.Error : "-", c.PopupCantReply(p), Look.IsLight, Accent.Hex);
        }
        // it goes after IdleSeconds untouched (never while the mouse is on it, the reply box has the focus or text, or a reply is going
        // out); a reply that went out closes it two seconds later; a failed one stays until closed
        static void Watch(Controller c, Popup p, Window w, TextBox box)
        {
            int idle = 0, done = 0;
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            t.Tick += (s, e) =>
            {
                if (!wins.ContainsKey(p)) { t.Stop(); return; }
                if (p.Done) { if (++done >= 2) { t.Stop(); c.ClosePopup(p); } return; }
                bool busy = w.IsMouseOver || box.IsKeyboardFocusWithin || box.Text.Length > 0 || p.Reply != null;
                idle = busy ? 0 : idle + 1;
                if (idle >= (p.Info ? 7 : IdleSeconds)) { t.Stop(); c.ClosePopup(p); }
            };
            t.Start();
        }
        public static void ShowCall(Controller c, string who)
        {
            if (Snap.On) return;
            CloseCall();
            Window w = null;
            w = Host(CallCard(who, c.CanAnswer ? (Action)(() => c.AnswerCall()) : null, () => c.DeclineCall(), () => { CloseCall(); c.OpenPage("messages"); }, CloseCall));
            call = w; w.Show(); Place();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            t.Tick += (s, e) => { t.Stop(); if (call == w) CloseCall(); };
            t.Start();
        }
        public static void CloseCall() { var w = call; call = null; if (w != null) try { w.Close(); } catch { } if (!Snap.On) try { Place(); } catch { } }
        public static void CloseAll() { CloseCall(); foreach (var w in wins.Values.ToList()) try { w.Close(); } catch { } wins.Clear(); boxes.Clear(); Current = new List<Popup>(); }
        public static int Open { get { return wins.Count; } }
    }
}
