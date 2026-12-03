// Hallow Messages - its own small notices in the corner of the screen (above the taskbar): a new text (click = that conversation, gone
// after 7 seconds) and an incoming call (Decline / Open, until the call stops ringing). They never take the focus from what you're
// doing, and none show while a game runs (Controller: texts are counted and said once after the game; a call only shows in the window).
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace HallowMessages
{
    public static class Toasts
    {
        static readonly List<Window> open = new List<Window>();
        static Window call;
        const double W = 340;

        // ---- the cards (also what --snap draws)
        public static Border Card(UIElement child)
        {
            return new Border
            {
                Child = child, Background = Ui.Res("Panel"), CornerRadius = new CornerRadius(10), Padding = new Thickness(16, 12, 12, 14), Width = W,
                BorderBrush = Ui.Res("Line"), BorderThickness = new Thickness(1), Margin = new Thickness(12),
                Effect = new DropShadowEffect { BlurRadius = 20, ShadowDepth = 3, Opacity = Look.IsLight ? 0.16 : 0.4, Color = Colors.Black },
            };
        }
        static DockPanel Head(string icon, Brush iconBrush, string app, Action close)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            var x = Ui.IconBtn("x", "Close", close); x.Padding = new Thickness(6, 4, 6, 4); DockPanel.SetDock(x, Dock.Right); head.Children.Add(x);
            var ic = Icons.Make(icon, 13, iconBrush); ic.Margin = new Thickness(0, 0, 8, 0); ic.VerticalAlignment = VerticalAlignment.Center; head.Children.Add(ic);
            head.Children.Add(new TextBlock { Text = app, FontSize = 11, Foreground = Ui.Res("Muted"), VerticalAlignment = VerticalAlignment.Center });
            return head;
        }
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
        public static Border CallCard(string who, Action decline, Action openApp, Action close)
        {
            var sp = new StackPanel();
            sp.Children.Add(Head("mobile-screen", Accent.Brush, "Incoming call on your phone", close));
            sp.Children.Add(new TextBlock { Text = who, FontSize = 16, FontWeight = FontWeights.SemiBold, Foreground = Ui.Res("Text"), TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(new TextBlock { Text = "Answer on the phone, or decline it here.", FontSize = 11.5, Foreground = Ui.Res("Muted"), Margin = new Thickness(0, 2, 0, 10), TextWrapping = TextWrapping.Wrap });
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var o = Ui.Ghost("Open Hallow Messages", null, openApp); o.Margin = new Thickness(0, 0, 8, 0); row.Children.Add(o);
            row.Children.Add(DeclineButton(decline));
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

        // ---- the windows
        static Window Host(FrameworkElement card)
        {
            var w = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
                Topmost = true, ShowActivated = false, SizeToContent = SizeToContent.WidthAndHeight, Content = card, Focusable = false,
                FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5, Foreground = Ui.Res("Text"), Title = "Hallow Messages",
            };
            return w;
        }
        static void Place()
        {
            var area = SystemParameters.WorkArea; double bottom = area.Bottom;
            var all = (call != null ? new[] { call } : new Window[0]).Concat(open.AsEnumerable().Reverse()).ToList();
            foreach (var w in all) { w.UpdateLayout(); var h = w.ActualHeight > 0 ? w.ActualHeight : 120; w.Left = area.Right - (W + 24) - 4; w.Top = bottom - h - 4; bottom -= h - 8; }
        }
        public static void ShowText(Controller c, string title, string text, string threadId)
        {
            if (Snap.On) return;
            Window w = null;
            Action close = () => { if (w == null) return; open.Remove(w); try { w.Close(); } catch { } Place(); };
            w = Host(TextCard(title, text, () => { close(); c.OpenFromToast(threadId); }, close));
            open.Add(w); while (open.Count > 3) { var old = open[0]; open.RemoveAt(0); try { old.Close(); } catch { } }
            w.Show(); Place();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(7) };
            t.Tick += (s, e) => { if (w.IsMouseOver) return; t.Stop(); close(); };
            t.Start();
        }
        public static void ShowCall(Controller c, string who)
        {
            if (Snap.On) return;
            CloseCall();
            Window w = null;
            w = Host(CallCard(who, () => c.DeclineCall(), () => { CloseCall(); c.OpenPage("messages"); }, CloseCall));
            call = w; w.Show(); Place();
            var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(45) };
            t.Tick += (s, e) => { t.Stop(); if (call == w) CloseCall(); };
            t.Start();
        }
        public static void CloseCall() { var w = call; call = null; if (w != null) try { w.Close(); } catch { } if (!Snap.On) try { Place(); } catch { } }
        public static void CloseAll() { CloseCall(); foreach (var w in open.ToList()) try { w.Close(); } catch { } open.Clear(); }
    }
}
