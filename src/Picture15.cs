// Hallow Messages 1.5 - send a picture from the PC, to one person or a group: Attach (Windows' Open dialog), drag a picture file onto the
// box, or paste one - only when you click Paste or press Ctrl+V in the box (the clipboard is never looked at otherwise). A chip above the
// box shows it with Remove; words are optional. The picture is made small HERE before it goes (Pictures.Prepare: turned upright, on white
// where it was see-through, a JPEG with its longest side 1600 px at most, quality 85 -> 75 -> 65 and then smaller steps until it is under
// about 300 KB - never over Hallow Remote's 1 MB), then Hallow Remote 1.36's msg-send-picture hands it to Hallow Remote for Android 1.14,
// which sends it from the phone as one MMS (the same builder its group texts use). Its answer comes back as a text's does (msg-watch
// "sent"), so the bubble shows Sending / Sent / Not sent + Retry like any text; the picture shows in the bubble from memory (never written
// to disk here). An older Remote or phone app: the Attach button says why and nothing is sent.
//   msg-send-picture <to[,to...]> <base64 JPEG> <base64 text|-> [clientId]   (Hallow Remote 1.36; older: "unknown command")
//   msg-status adds pictureV, picture (the phone knows the job), pictureMax, mmsSend (= picture && send)
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HallowMessages
{
    // a picture made ready to send (in memory only)
    public class Attachment { public byte[] Jpeg; public int Width, Height, Quality; public string Name; }

    public static class Pictures
    {
        public const int Longest = 1600, Target = 300 * 1024, Smallest = 320, Max = 1024 * 1024, FileMax = 40 * 1024 * 1024;
        public const string CantRead = "That file isn't a picture Hallow Messages can read - try a JPEG, PNG, GIF, BMP or TIFF.";
        static readonly string[] Exts = { ".jpg", ".jpeg", ".jfif", ".png", ".gif", ".bmp", ".tif", ".tiff", ".heic", ".heif", ".webp" };
        public static bool LooksLikePicture(string path) { try { return path != null && Exts.Contains(Path.GetExtension(path).ToLowerInvariant()); } catch { return false; } }
        public static bool IsJpeg(byte[] b) { return b != null && b.Length >= 4 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF; }

        // any picture Windows can read -> a JPEG of about `target` bytes (never over `max`), or null and why not
        public static Attachment Prepare(byte[] input, int target, int max, out string why)
        {
            why = null;
            if (input == null || input.Length == 0) { why = "That picture is empty."; return null; }
            if (input.Length > FileMax) { why = "That file is too big to send (40 MB at most)."; return null; }
            BitmapSource src;
            try
            {
                var dec = BitmapDecoder.Create(new MemoryStream(input), BitmapCreateOptions.IgnoreColorProfile | BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                if (dec.Frames.Count == 0) { why = CantRead; return null; }
                src = Upright(dec.Frames[0]);
                if (src.PixelWidth < 1 || src.PixelHeight < 1) { why = CantRead; return null; }
            }
            catch { why = CantRead; return null; }
            if ((long)src.PixelWidth * src.PixelHeight > 150000000L) { why = "That picture is too big to make small (150 megapixels at most)."; return null; }
            int longest = Math.Max(src.PixelWidth, src.PixelHeight);
            double scale = Math.Min(1.0, (double)Longest / longest);
            Attachment best = null; int lastSide = -1;
            while (true)
            {
                var flat = OnWhite(Scale(src, scale));
                int side = Math.Max(flat.PixelWidth, flat.PixelHeight);
                if (side == lastSide) break;
                lastSide = side;
                foreach (var q in new[] { 85, 75, 65 })
                {
                    var b = Jpeg(flat, q);
                    best = new Attachment { Jpeg = b, Width = flat.PixelWidth, Height = flat.PixelHeight, Quality = q };
                    if (b.Length <= target) return best;
                }
                if (side <= Smallest) break;
                scale = Math.Max(scale * 0.8, (double)Smallest / longest);
            }
            if (best != null && best.Jpeg.Length <= max) return best;
            why = "That picture stays too big even made small - try another one."; return null;
        }
        // a phone photo's "turned" flag (EXIF orientation): 3 = upside down, 6 / 8 = on its side
        static BitmapSource Upright(BitmapFrame f)
        {
            int o = 1;
            try { var md = f.Metadata as BitmapMetadata; var v = md == null ? null : md.GetQuery("System.Photo.Orientation"); if (v != null) o = Convert.ToInt32(v); } catch { }
            int angle = o == 3 ? 180 : o == 6 ? 90 : o == 8 ? 270 : 0;
            return angle == 0 ? (BitmapSource)f : new TransformedBitmap(f, new RotateTransform(angle));
        }
        static BitmapSource Scale(BitmapSource s, double k)
        {
            if (k >= 0.999) return s;
            return new TransformedBitmap(s, new ScaleTransform(k, k));
        }
        // see-through parts on white (a JPEG has no transparency), as 24-bit colour
        static BitmapSource OnWhite(BitmapSource s)
        {
            var c = new FormatConvertedBitmap(s, PixelFormats.Bgra32, null, 0);
            int w = c.PixelWidth, h = c.PixelHeight; var px = new byte[w * h * 4]; c.CopyPixels(px, w * 4, 0);
            int stride = (w * 3 + 3) & ~3; var o = new byte[stride * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4, j = y * stride + x * 3, a = px[i + 3];
                    o[j] = (byte)((px[i] * a + 255 * (255 - a)) / 255); o[j + 1] = (byte)((px[i + 1] * a + 255 * (255 - a)) / 255); o[j + 2] = (byte)((px[i + 2] * a + 255 * (255 - a)) / 255);
                }
            return BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr24, null, o, stride);
        }
        static byte[] Jpeg(BitmapSource s, int quality)
        {
            var e = new JpegBitmapEncoder { QualityLevel = quality }; e.Frames.Add(BitmapFrame.Create(s));
            using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
        public static BitmapSource Show(byte[] b, int decodeWidth)
        {
            if (b == null) return null;
            try { var i = new BitmapImage(); i.BeginInit(); i.StreamSource = new MemoryStream(b); i.CacheOption = BitmapCacheOption.OnLoad; i.DecodePixelWidth = decodeWidth; i.EndInit(); i.Freeze(); return i; } catch { return null; }
        }
        public static string Size(long bytes) { return bytes >= 1024 * 1024 ? (bytes / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " MB" : Math.Max(1, (bytes + 1023) / 1024) + " KB"; }
    }

    public partial class RemoteLink
    {
        public Reply SendPicture(string to, byte[] jpeg, string text, string clientId)
        {
            return Ask("msg-send-picture " + Token(to) + " " + Convert.ToBase64String(jpeg ?? new byte[0]) + " " + (string.IsNullOrEmpty(text) ? "-" : B64(text)) + (string.IsNullOrEmpty(clientId) ? "" : " " + Token(clientId)), 60000);
        }
    }

    public static partial class Parse
    {
        // msg-status (Hallow Remote 1.36): all missing (= false) from an older Remote
        public static void Picture15(Dictionary<string, object> d, RemoteStatus s)
        {
            s.PictureV = (int)(J.Long(d, "pictureV") ?? 0);
            s.Picture = s.PictureV > 0 && (J.Bool(d, "picture") ?? false);
            s.PictureMax = (int)Math.Max(0, Math.Min(Pictures.Max, J.Long(d, "pictureMax") ?? 0));
            s.ContactsV = (int)(J.Long(d, "contactsV") ?? 0);
            s.ContactsList = s.ContactsV > 0 && (J.Bool(d, "contactsList") ?? false);
            s.ContactsOn = s.ContactsList && (J.Bool(d, "contactsOn") ?? false);
            s.ContactCount = (int)Math.Max(0, Math.Min(100000, J.Long(d, "contactCount") ?? 0));
        }
    }

    public partial class Controller
    {
        public static readonly TimeSpan PictureTimeout = TimeSpan.FromMinutes(5);   // a picture takes longer than a text (mobile data, the MMS centre)
        public Attachment Attached; public bool Preparing; public string AttachError;
        int attachSeq;

        public bool IsPicture(Message m) { return m != null && m.Mms.Any(p => p.Bytes != null); }
        // why a picture can't go from here now (null = it can): an older Hallow Remote / phone app, no SMS permission, a group without group sending
        public string PictureBlocked(Conversation c)
        {
            if (!Ready) return "Not connected to your phone right now.";
            if (Status.PictureV <= 0) return "Sending a picture needs Hallow Remote 1.36 or newer on this PC - update it, then try again.";
            if (!Status.Picture) return "Sending a picture needs Hallow Remote for Android 1.14 or newer on your phone - update it there.";
            if (!Status.CanSend) return "Remote for Android isn't allowed to send texts - allow SMS on the phone.";
            return c == null ? null : CantSendTo(c);
        }
        public string PictureBlockedNow { get { return PictureBlocked(NewMode ? null : Open); } }
        int PictureMax { get { return Status.PictureMax > 0 ? Math.Min(Status.PictureMax, Pictures.Max) : Pictures.Max; } }

        // Attach / a dropped file: null = being made ready; else why not
        public string AttachFile(string path)
        {
            var why = PictureBlockedNow; if (why != null) return why;
            byte[] b;
            try { var fi = new FileInfo(path); if (!fi.Exists) return "That file isn't there any more."; if (fi.Length > Pictures.FileMax) return "That file is too big to send (40 MB at most)."; b = File.ReadAllBytes(path); }
            catch { return "Hallow Messages couldn't read that file."; }
            return AttachBytes(b, Path.GetFileName(path));
        }
        // a pasted picture (or a file's bytes): made small in the background, then the chip shows it
        public string AttachBytes(byte[] data, string name)
        {
            var why = PictureBlockedNow; if (why != null) return why;
            if (data == null || data.Length == 0) return "That picture is empty.";
            var n = ++attachSeq; int max = PictureMax;
            Preparing = true; AttachError = null; Attached = null; Fire();
            Background(() =>
            {
                string err; var made = Pictures.Prepare(data, Math.Min(Pictures.Target, max), max, out err);
                if (made != null) made.Name = name;
                OnUi(() => { if (n != attachSeq) return; Preparing = false; Attached = made; AttachError = made == null ? err : null; Fire(); });
            }, "picture");
            return null;
        }
        public void RemoveAttachment() { DropAttachment(); Fire(); }
        public void DropAttachment() { attachSeq++; Attached = null; Preparing = false; AttachError = null; }

        // Send with a picture attached (from SendText): to the open conversation, or New message's people
        string SendPicture(string text)
        {
            text = (text ?? "").Trim();
            if (Preparing) return "The picture is still being made ready - a moment.";
            var a = Attached; if (a == null) return AttachError != null ? AttachError + " Remove it to send just the words." : "Attach a picture first.";
            var why = PictureBlockedNow; if (why != null) return why;
            if (text.Length > 5000) return "The words with a picture are 5000 characters at most.";
            Conversation c;
            if (NewMode)
            {
                string to0; Conversation ex; var err = NewTarget(out to0, out ex); if (err != null) return err;
                if (ex != null) { OpenThread(ex); c = ex; }
                else { NewMode = false; Open = new Conversation { Id = null, Addresses = to0.Split(',').ToList(), Date = Now() }; OpenMsgs = new List<Message>(); c = Open; }
            }
            else c = Open;
            if (c == null) return "Pick a conversation first.";
            why = CantSendTo(c); if (why != null) return why;
            var to = c.To; if (string.IsNullOrEmpty(to)) return "This conversation has no number to send to.";
            var m = new Message { Out = true, Status = "sending", Body = text, Date = Now(), ThreadId = c.Id, ClientId = Guid.NewGuid().ToString("N").Substring(0, 12), To = to };
            m.Mms.Add(new MmsPart { PartId = "pc-" + m.ClientId, Mime = "image/jpeg", Size = a.Jpeg.Length, Bytes = a.Jpeg });
            if (Open != null && (Open == c || Open.Id != null && Open.Id == c.Id) && !OpenMsgs.Contains(m)) OpenMsgs.Add(m);
            Pending.Add(m);
            if (c.Id != null) { c.Snippet = text.Length > 0 ? text : "Picture"; c.Date = m.Date; Drafts.Remove(c.Id); }
            DropAttachment();
            Fire();
            DoSendPicture(m);
            return null;
        }
        void DoSendPicture(Message m)
        {
            var part = m.Mms.FirstOrDefault(p => p.Bytes != null); if (part == null) return;
            Background(() =>
            {
                var r = Link.SendPicture(m.To, part.Bytes, m.Body, m.ClientId);
                OnUi(() =>
                {
                    if (r.NoAnswer) { m.Status = "failed"; m.Error = "Hallow Remote didn't answer - is it still running?"; }
                    else if (r.Unknown) { m.Status = "failed"; m.Error = "Sending a picture needs Hallow Remote 1.36 or newer on this PC."; }
                    else if (!r.Ok) { m.Status = "failed"; m.Error = Fmt.OneLine(r.Text, 140); }
                    else
                    {
                        var d = J.Obj(r.Json); var st = (J.Str(d, "status") ?? "").ToLowerInvariant();
                        m.JobId = J.Str(d, "jobId", "id");
                        if (J.Bool(d, "ok") == false || st == "failed" || st == "error") { m.Status = "failed"; m.Error = J.Str(d, "error") ?? "The phone couldn't send it."; }
                        else if (st == "" || st == "sending" || st == "queued" || st == "pending") { if (m.Status != "sent" && m.Status != "delivered") m.Status = "sending"; }
                        else { m.Status = st; Confirmed(m, J.Str(d, "messageId"), J.Str(d, "threadId")); }
                    }
                    Fire();
                });
            }, "send picture");
        }
    }

    public partial class MainWindow
    {
        public void SendNow() { Send(); }   // the Send button (tests and --snap)
        public bool PasteNow() { return PastePicture(); }   // the box's Paste / Ctrl+V (tests)
        public void AttachNow() { AttachClicked(); }   // the Attach button (tests)
        string CounterNow() { return C.Attached != null || C.Preparing ? "MMS" : Sms.CounterText(compose.Text); }
        void SetUpPictures()
        {
            compose.PreviewKeyDown += (s, e) => { if (e.Key == Key.V && Keyboard.Modifiers == ModifierKeys.Control && PastePicture()) e.Handled = true; };
            var menu = new ContextMenu();
            menu.Items.Add(MenuItem("Cut", null, () => compose.Cut()));
            menu.Items.Add(MenuItem("Copy", "copy", () => compose.Copy()));
            menu.Items.Add(MenuItem("Paste", "paste", () => { if (!PastePicture()) compose.Paste(); }));   // a picture first (only now, as you click), else the text
            menu.Items.Add(MenuItem("Select all", null, () => compose.SelectAll()));
            compose.ContextMenu = menu;
        }
        // Ctrl+V / Paste: a picture on the clipboard is attached (true); anything else pastes as text as before (false)
        bool PastePicture()
        {
            if (!compose.IsEnabled || C.PictureBlockedNow != null) return false;
            var b = C.W.Shell.PasteImage(); if (b == null) return false;
            var err = C.AttachBytes(b, "Pasted picture"); if (err != null) ComposeSays(err);
            return true;
        }
        void ComposeSays(string why) { ComposeNote = why; if (composeHint != null) { composeHint.Text = why; composeHint.Foreground = Amber; } }
        void AttachClicked()
        {
            var why = C.PictureBlockedNow; if (why != null) { ComposeSays(why); return; }
            var path = C.W.Shell.PickImage(); if (path == null) return;
            var err = C.AttachFile(path); if (err != null) ComposeSays(err);
        }
        Button AttachButton()
        {
            var why = C.PictureBlockedNow;
            var b = Ui.IconBtn("Attach a picture", why ?? "Attach a picture - or drag one here, or paste it with Ctrl+V", AttachClicked);
            b.VerticalAlignment = VerticalAlignment.Bottom; b.Margin = new Thickness(0, 0, 8, 2); AName(b, "Attach a picture");
            if (why != null) b.Opacity = 0.5;   // still clickable: it says why
            ToolTipService.SetShowOnDisabled(b, true);
            return b;
        }
        // a picture file dragged onto the compose area
        void AllowPictureDrops(Panel el)
        {
            el.AllowDrop = true; if (el.Background == null) el.Background = Brushes.Transparent;
            DragEventHandler over = (s, e) => { if (DroppedPicture(e.Data) != null) { e.Effects = DragDropEffects.Copy; e.Handled = true; } };
            el.PreviewDragEnter += over; el.PreviewDragOver += over;
            el.PreviewDrop += (s, e) => { var f = DroppedPicture(e.Data); if (f == null) return; e.Handled = true; var why = C.AttachFile(f); if (why != null) ComposeSays(why); };
        }
        internal static string DroppedPicture(IDataObject d)
        {
            try { if (d == null || !d.GetDataPresent(DataFormats.FileDrop)) return null; var fs = d.GetData(DataFormats.FileDrop) as string[]; return fs == null ? null : fs.FirstOrDefault(Pictures.LooksLikePicture); } catch { return null; }
        }
        // the chip above the box: the picture small, its size, Remove
        UIElement AttachmentChip()
        {
            if (C.Attached == null && !C.Preparing && C.AttachError == null) return null;
            var dp = new DockPanel();
            var x = Ui.IconBtn("Remove the picture", null, C.RemoveAttachment); x.VerticalAlignment = VerticalAlignment.Center; x.Margin = new Thickness(8, 0, 0, 0); AName(x, "Remove the picture");
            DockPanel.SetDock(x, Dock.Right); dp.Children.Add(x);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (C.Preparing)
            {
                var ic = Ic("spinner", 16, Ui.Res("Muted")); ic.Margin = new Thickness(4, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
                text.Children.Add(T("Making the picture smaller to send...", 12, "Text", FontWeights.Normal));
            }
            else if (C.AttachError != null)
            {
                var ic = Ic("triangle-exclamation", 15, Amber); ic.Margin = new Thickness(4, 0, 10, 0); DockPanel.SetDock(ic, Dock.Left); dp.Children.Add(ic);
                var t = WrapMuted(C.AttachError); t.Foreground = Ui.Res("Text"); t.MaxWidth = 320; text.Children.Add(t);
            }
            else
            {
                var a = C.Attached; var img = Photos.PictureBytes(a.Jpeg, 96);
                var th = new Border { Width = 44, Height = 44, CornerRadius = new CornerRadius(10), Margin = new Thickness(0, 0, 10, 0), Background = img != null ? (Brush)new ImageBrush(img) { Stretch = Stretch.UniformToFill } : Ui.Res("Line") };
                AName(th, "The picture to send"); DockPanel.SetDock(th, Dock.Left); dp.Children.Add(th);
                text.Children.Add(T("Picture · " + Pictures.Size(a.Jpeg.Length) + " · " + a.Width + " × " + a.Height, 12, "Text", FontWeights.SemiBold));
                text.Children.Add(Muted("Goes from your phone as a picture message (MMS)"));
            }
            dp.Children.Add(text);
            return new Border { Child = dp, Background = Ui.Res("PanelHi"), CornerRadius = new CornerRadius(16), Padding = new Thickness(6, 6, 4, 6), Margin = new Thickness(0, 0, 0, 8), HorizontalAlignment = HorizontalAlignment.Left, MaxWidth = 440 };
        }
        // a picture sent from this PC, in its bubble (from memory)
        UIElement LocalPicture(MmsPart p)
        {
            var b = Photos.PictureBytes(p.Bytes, 520); if (b == null) return null;   // 1.7: decoded once (Photos17.cs)
            double w = Math.Min(260, b.PixelWidth), h = w * b.PixelHeight / Math.Max(1, b.PixelWidth); if (h > 300) { w = w * 300 / h; h = 300; }
            var img = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(16), Margin = new Thickness(0, 0, 0, 2), Background = new ImageBrush(b) { Stretch = Stretch.UniformToFill }, ToolTip = "Sent from this PC" };
            AName(img, "Picture sent from this PC");
            return img;
        }
    }

    public static partial class Icons
    {
        static void Add15() { Labels["Attach a picture"] = "image"; Labels["Remove the picture"] = "xmark"; Labels["Refresh contacts"] = "arrows-rotate"; Labels["Back to the list"] = "arrow-left"; }
    }
}
