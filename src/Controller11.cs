// Hallow Messages 1.1 - pop-ups for new texts with quick reply, and sending to a conversation from anywhere (the window, or a pop-up).
//  - One pop-up per conversation (a second text from the same people updates it: "3 new messages"), newest on top, three at most; each
//    with who and what (and the picture, small), a reply box with Send, Mark as read and Open. Toasts.cs draws them in the corner.
//  - None while a full-screen game runs or while Windows' Do Not Disturb / Focus Assist is on - those texts are counted and said in one
//    line afterwards. None when pop-ups are off (Settings), and "Hide message text in pop-ups" shows only who it's from (no words, no
//    picture). With the window closed they still come while Hallow Messages runs in the tray (it always does while it runs - closing the
//    window without "keep in the tray" quits it).
using System;
using System.Collections.Generic;
using System.Linq;

namespace HallowMessages
{
    // one pop-up: a conversation's newest text(s), or a one-line note (after a game / Do Not Disturb)
    public class Popup
    {
        public string ThreadId, Title, Text, Sender; public int Count; public bool Group, Hidden, Info;
        public Message Last; public MmsPart Picture; public string PictureFile; public bool PictureFailed;
        public Message Reply; public string Error; public DateTime At;
        public bool Done { get { return Reply != null && (Reply.State == "sent" || Reply.State == "delivered"); } }
    }

    public partial class Controller
    {
        public const int MaxPopups = 3;
        public readonly List<Popup> Popups = new List<Popup>();   // newest first
        public bool QuietNow; public int MissedWhileQuiet;

        void PopupsChanged() { if (!Inline) Toasts.Sync(this); }

        // a new text from someone else, not being read right now
        void NotifyText(Conversation c, Message m)
        {
            if (!S.Notifications) return;
            if (!Inline && TrayIcon == null && (Win == null || !Win.IsVisible)) return;   // not running in the tray: no pop-ups
            bool full = false; try { full = W.Games.Fullscreen(); } catch { }
            if (GameNow || full) { MissedWhileGame++; return; }
            bool quiet = QuietNow; if (!quiet && W.Quiet != null) try { quiet = W.Quiet.Quiet(); } catch { }
            if (quiet) { QuietNow = true; MissedWhileQuiet++; Fire(); return; }
            var tid = m.ThreadId ?? (c != null ? c.Id : null);
            var p = tid == null ? null : Popups.FirstOrDefault(x => !x.Info && x.ThreadId == tid);
            if (p == null) p = new Popup { ThreadId = tid }; else Popups.Remove(p);
            Popups.Insert(0, p);
            if (p.Reply != null) { p.Reply = null; p.Count = 0; }   // a new text after our reply starts the count again
            p.Count++; p.Hidden = !S.ShowPreview; p.Group = c != null && c.Group; p.Last = m; p.At = Now(); p.Error = null;
            p.Title = c != null ? c.Title : Fmt.Number(m.From) ?? "Someone";
            p.Sender = p.Group && !p.Hidden ? Groups.Who(c, m, Threads) : null;
            p.Text = p.Hidden ? (p.Count > 1 ? p.Count + " new messages" : "New message") : m.Body.Length > 0 ? m.Body : "Sent a picture";
            p.Picture = p.Hidden ? null : m.Mms.FirstOrDefault(x => x.Mime.StartsWith("image/")); p.PictureFile = null; p.PictureFailed = false;
            while (Popups.Count > MaxPopups) Popups.RemoveAt(Popups.Count - 1);
            Log("text", p.Title, p.Text, tid);
            if (p.Picture != null) LoadPopupPicture(p, m, p.Picture);
            PopupsChanged();
        }
        void LoadPopupPicture(Popup p, Message m, MmsPart part)
        {
            if (m.Id == null || part.PartId == null) return;
            Background(() => { var f = Link.MmsFile(Link.Mms(m.Id, part.PartId)); OnUi(() => { if (p.Picture != part) return; p.PictureFile = f; p.PictureFailed = f == null; PopupsChanged(); }); }, "popup picture");
        }
        void Log(string kind, string title, string text, string threadId)
        {
            ToastLog.Add(new[] { kind, title, text, threadId });
            if (ToastLog.Count > 50) ToastLog.RemoveAt(0);
        }
        // a one-line note in the corner (no reply box)
        void Note(string title, string text)
        {
            Log("text", title, text, null);
            Popups.Insert(0, new Popup { Info = true, Title = title, Text = text, Count = 1, At = Now() });
            while (Popups.Count > MaxPopups) Popups.RemoveAt(Popups.Count - 1);
            PopupsChanged();
        }
        // Do Not Disturb / Focus Assist ended: one line for what came meanwhile
        public void SetQuiet(bool q)
        {
            if (q == QuietNow) return;
            QuietNow = q;
            if (!q && MissedWhileQuiet > 0) { var n = MissedWhileQuiet; MissedWhileQuiet = 0; if (S.Notifications && !GameNow) Note("Hallow Messages", Fmt.Count(n, "new text") + " while Do Not Disturb was on"); }
            Fire();
        }

        // ---- the pop-up's buttons
        public Conversation PopupConversation(Popup p) { return p == null || p.ThreadId == null ? null : Threads.FirstOrDefault(x => x.Id == p.ThreadId); }
        // why a pop-up can't take a reply (null = it can)
        public string PopupCantReply(Popup p)
        {
            if (p == null || p.Info) return "nothing to reply to";
            var c = PopupConversation(p); if (c == null) return "Open the conversation to reply.";
            if (!Ready) return "Not connected to your phone right now.";
            if (!Status.CanSend) return "Remote for Android isn't allowed to send texts - allow SMS on the phone.";
            return CantSendTo(c);
        }
        public string PopupReply(Popup p, string text)
        {
            var why = PopupCantReply(p); if (why != null) { if (p != null) p.Error = why; PopupsChanged(); return why; }
            var c = PopupConversation(p); Message sent;
            var err = SendTo(c, text, out sent);
            if (err != null) { p.Error = err; PopupsChanged(); return err; }
            p.Reply = sent; p.Error = null;
            MarkRead(c);
            PopupsChanged();
            return null;
        }
        public void PopupMarkRead(Popup p) { var c = PopupConversation(p); if (c != null) MarkRead(c); ClosePopup(p); }
        public void PopupOpen(Popup p) { if (p == null) return; ClosePopup(p); if (p.Info && p.ThreadId == null) OpenPage("messages"); else OpenFromToast(p.ThreadId); }
        public void ClosePopup(Popup p) { if (p != null && Popups.Remove(p)) PopupsChanged(); }
        // read in the window (or Mark as read): that conversation's pop-up goes, unless it's showing our reply going out
        void PopupRead(string threadId) { if (threadId != null && Popups.RemoveAll(p => !p.Info && p.ThreadId == threadId && p.Reply == null) > 0) PopupsChanged(); }

        // ================================================================ sending to a conversation (the window and the pop-ups)
        // why a conversation can't be sent to from here (null = it can): a group needs Hallow Remote 1.31.1 + Remote for Android 1.8.1, so
        // the reply goes to everyone as one group text - never separate texts to each person
        public string CantSendTo(Conversation c)
        {
            if (c != null && c.Group && !Status.GroupSend) return "Replying to a group needs Hallow Remote 1.31.1 on this PC and Remote for Android 1.8.1 on the phone - then it goes to everyone as one group text. Until then, reply on the phone.";
            return null;
        }
        public string SendTo(Conversation c, string text, out Message sent)
        {
            sent = null; text = (text ?? "").TrimEnd();
            if (text.Trim().Length == 0) return "Type a message first.";
            if (!Ready) return "Not connected to your phone right now.";
            if (!Status.CanSend) return "Remote for Android isn't allowed to send texts - allow SMS on the phone.";
            if (c == null) return "Pick a conversation first.";
            var why = CantSendTo(c); if (why != null) return why;
            var to = c.To; if (string.IsNullOrEmpty(to)) return "This conversation has no number to send to.";
            var m = new Message { Out = true, Status = "sending", Body = text, Date = Now(), ThreadId = c.Id, ClientId = Guid.NewGuid().ToString("N").Substring(0, 12), To = to };
            if (Open != null && (Open == c || Open.Id != null && Open.Id == c.Id)) OpenMsgs.Add(m);
            Pending.Add(m);
            if (c.Id != null) { c.Snippet = text; c.Date = m.Date; Drafts.Remove(c.Id); }
            Fire();
            DoSend(m);
            sent = m;
            return null;
        }
    }
}
