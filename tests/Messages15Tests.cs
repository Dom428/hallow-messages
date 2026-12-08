// Hallow Messages tests, 1.5: a picture from this PC and your contacts in New message - msg-status's new fields and the pipe lines
// (msg-send-picture / msg-contacts), making a picture small (size, the 300 KB aim, see-through on white, not a picture), sending it to one
// person and a group (Sending / Sent / Not sent + Retry, the 5-minute wait, the phone's MMS coming back as the same bubble), older Remotes
// and phone apps (a plain "why" - nothing sent), the clipboard only on Paste / Ctrl+V, the contacts list (pages, pending, refresh, search,
// a contact's numbers, several people for one group text), no permission (type a number), nothing written to disk, and the new parts of
// the window in both looks. Made-up people, 555-01xx numbers and drawn pictures only; never the real clipboard, Remote or phone.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Text;
    using System.Windows;
    using System.Windows.Media;
    using System.Windows.Media.Imaging;

    public static partial class Run
    {
        static byte[] Png(int w, int h, bool noise, bool clear = false)
        {
            var px = new byte[w * h * 4]; var rnd = new Random(7);
            for (int i = 0; i < w * h; i++)
            {
                if (noise) { px[i * 4] = (byte)rnd.Next(256); px[i * 4 + 1] = (byte)rnd.Next(256); px[i * 4 + 2] = (byte)rnd.Next(256); }
                else { px[i * 4] = (byte)(i % w * 255 / w); px[i * 4 + 1] = (byte)(i / w * 255 / h); px[i * 4 + 2] = 128; }
                px[i * 4 + 3] = clear ? (byte)0 : (byte)255;
            }
            var bs = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            var e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(bs));
            using (var m = new MemoryStream()) { e.Save(m); return m.ToArray(); }
        }
        static Controller Picturer(DemoRemote r, out FakeShell sh) { var c = Make(r, out sh); c.Now = () => DemoRemote.Now; c.Connect(); return c; }
        static Controller Picturer(DemoRemote r) { FakeShell sh; return Picturer(r, out sh); }
        static Conversation Thr(Controller c, string id) { return c.Threads.First(t => t.Id == id); }
        static Dictionary<string, object> OutMms(string id, string thread, string body) { return D("kind", "mms", "message", D("id", id, "threadId", thread, "from", "me", "body", body, "date", J.UnixMs(DemoRemote.Now), "type", "out", "status", "sent", "mms", new object[] { D("partId", "q" + id, "mime", "image/jpeg", "size", 1000) })); }

        static void PictureProtocol()
        {
            var s = Parse.Status(J.Parse("{\"version\":\"1.36\",\"paired\":true,\"messagesOn\":true,\"pictureV\":1,\"picture\":true,\"pictureMax\":1048576,\"mmsSend\":true,\"contactsV\":1,\"contactsList\":true,\"contactsOn\":true,\"contactCount\":8}"));
            Ok(s.PictureV == 1 && s.Picture && s.PictureMax == 1048576 && s.MmsSend && s.ContactsV == 1 && s.ContactsList && s.ContactsOn && s.ContactCount == 8, "msg-status 1.36: pictureV, picture, pictureMax, contactsV, contactsList, contactsOn, contactCount");
            var old = Parse.Status(J.Parse("{\"version\":\"1.35\",\"paired\":true,\"messagesOn\":true,\"answerV\":1}"));
            Ok(old.PictureV == 0 && !old.Picture && old.PictureMax == 0 && old.ContactsV == 0 && !old.ContactsList && !old.ContactsOn, "msg-status from 1.35 and older: no pictures, no contacts list");
            var odd = Parse.Status(J.Parse("{\"picture\":true,\"contactsOn\":true,\"contactsV\":1,\"pictureMax\":99999999}"));
            Ok(!odd.Picture && !odd.ContactsOn && odd.PictureMax == Pictures.Max, "picture without pictureV, contactsOn without contactsList count as off; pictureMax is capped at 1 MB");
            var r = new DemoRemote(); var link = new RemoteLink(r); var jpg = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3 };
            link.SendPicture("+15550142", jpg, "Made-up view", "c1");
            Ok(LastSent(r, "msg-send-picture") == "msg-send-picture +15550142 " + Convert.ToBase64String(jpg) + " " + B64("Made-up view") + " c1", "msg-send-picture <to> <base64 JPEG> <base64 words> <clientId>");
            link.SendPicture("+15550123,+15550131", jpg, null, null);
            Ok(LastSent(r, "msg-send-picture") == "msg-send-picture +15550123,+15550131 " + Convert.ToBase64String(jpg) + " -", "no words: \"-\"; a group: the numbers comma-separated");
            link.Contacts(true, 0, 500); var a = LastSent(r, "msg-contacts"); link.Contacts(false, 500, 500);
            Ok(a == "msg-contacts refresh 0 500" && LastSent(r, "msg-contacts") == "msg-contacts - 500 500", "msg-contacts [refresh|-] <offset> <count>");
            var pc = Parse.Contact(D("id", "9", "name", "  Made-Up Person ", "starred", true, "photo", Convert.ToBase64String(jpg), "numbers", new object[] { D("number", "+15550100", "type", "mobile"), D("number", "+15550100", "type", "home"), D("number", "not a number", "type", "work"), D("number", "+15550101", "type", "custom", "label", "Boat") }));
            Ok(pc != null && pc.Name == "Made-Up Person" && pc.Starred && pc.Photo != null && pc.Numbers.Count == 2 && pc.Numbers[0].Kind == "Mobile" && pc.Numbers[1].Kind == "Boat", "a contact: name, star, photo, numbers (once each, numbers only) with their kind");
            Ok(Parse.Contact(D("id", "8", "name", "No Number", "numbers", new object[0])) == null && Parse.Contact(D("id", "7", "numbers", new object[] { D("number", "+15550102", "type", "iphone") })).Name == null, "a contact without a number is left out; one without a name shows its number");
        }

        static void PicturePrepare()
        {
            string why;
            var big = Pictures.Prepare(Png(4000, 2400, false), Pictures.Target, Pictures.Max, out why);
            Ok(big != null && big.Width == 1600 && big.Height == 960 && Pictures.IsJpeg(big.Jpeg) && big.Jpeg.Length <= Pictures.Target, "a big picture: a JPEG, its longest side 1600, under 300 KB");
            var noisy = Pictures.Prepare(Png(2000, 1500, true), Pictures.Target, Pictures.Max, out why);
            Ok(noisy != null && noisy.Jpeg.Length <= Pictures.Target && Math.Max(noisy.Width, noisy.Height) < 1600 && Math.Max(noisy.Width, noisy.Height) >= Pictures.Smallest && noisy.Quality == 65, "a picture that doesn't shrink: quality 85 -> 75 -> 65, then smaller steps until it is under 300 KB");
            var small = Pictures.Prepare(Png(300, 200, false), Pictures.Target, Pictures.Max, out why);
            Ok(small != null && small.Width == 300 && small.Height == 200 && small.Quality == 85, "a small picture keeps its size");
            var clear = Pictures.Prepare(Png(50, 40, false, true), Pictures.Target, Pictures.Max, out why);
            var dec = BitmapDecoder.Create(new MemoryStream(clear.Jpeg), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];
            var px = new byte[4]; new FormatConvertedBitmap(dec, PixelFormats.Bgra32, null, 0).CopyPixels(new Int32Rect(25, 20, 1, 1), px, 4, 0);
            Ok(px[0] > 240 && px[1] > 240 && px[2] > 240, "see-through parts become white (a JPEG has no transparency)");
            Ok(Pictures.Prepare(Encoding.UTF8.GetBytes("not a picture at all"), Pictures.Target, Pictures.Max, out why) == null && why == Pictures.CantRead, "not a picture: said in plain words");
            Ok(Pictures.Prepare(new byte[0], Pictures.Target, Pictures.Max, out why) == null && why.Contains("empty"), "an empty file: said");
            Ok(Pictures.Prepare(Png(2000, 1500, true), 1000, 2000, out why) == null && why.Contains("too big"), "a picture that can't get small enough: said, nothing sent");
            Ok(Pictures.LooksLikePicture(@"C:\x\Hills.JPG") && Pictures.LooksLikePicture("a.png") && !Pictures.LooksLikePicture("a.txt") && !Pictures.LooksLikePicture(null), "which dropped / copied files count as pictures");
        }

        static void PictureFlows()
        {
            var r = new DemoRemote(); var c = Picturer(r); c.OpenThread(Thr(c, "t2"));
            Ok(c.AttachBytes(Png(800, 600, false), "made-up.png") == null && c.Attached != null && !c.Preparing && Pictures.IsJpeg(c.Attached.Jpeg) && c.Attached.Name == "made-up.png", "Attach: the picture is made ready (the chip shows it)");
            var before = c.OpenMsgs.Count;
            Ok(c.SendText("Made-up view") == null && c.Attached == null, "Send: the picture goes, the chip clears");
            var m = c.OpenMsgs.Last();
            Ok(c.OpenMsgs.Count == before + 1 && m.Out && m.State == "sending" && c.IsPicture(m) && m.Mms[0].Bytes != null && m.Body == "Made-up view" && c.Pending.Contains(m), "a Sending bubble with the picture (from memory) and the words");
            Ok(LastSent(r, "msg-send-picture") == "msg-send-picture +15550117 " + Convert.ToBase64String(m.Mms[0].Bytes) + " " + B64("Made-up view") + " " + m.ClientId && r.PicturesSent.Last() == "+15550117 " + m.Mms[0].Bytes.Length + " Made-up view", "msg-send-picture with the number, the JPEG, the words and the clientId");
            c.WatchOnce(0);
            Ok(m.State == "sent" && m.Id != null && !c.Pending.Contains(m) && Thr(c, "t2").Snippet == "Made-up view", "the phone's \"sent\" answer: Sent, the real message's id");
            Ok(Sent(r, "msg-mms") == 0, "a picture sent from here is shown from memory - never fetched back");
            c.AttachBytes(Png(400, 300, false), "x.png"); c.SendText("");
            Ok(LastSent(r, "msg-send-picture").EndsWith(" - " + c.OpenMsgs.Last().ClientId), "a picture without words: \"-\"");
            c.WatchOnce(0); Ok(Thr(c, "t2").Snippet == "Picture", "...and the list says Picture");
            // the phone couldn't: Not sent + Retry sends the same picture again
            r.PictureMode = "fail"; c.AttachBytes(Png(400, 300, false), "x.png"); c.SendText("Made-up again"); var f = c.OpenMsgs.Last(); c.WatchOnce(0);
            Ok(f.State == "failed" && f.Error.Contains("no mobile data"), "the phone couldn't: Not sent, with the reason");
            r.PictureMode = "ok"; var n = Sent(r, "msg-send-picture"); c.Retry(f);
            Ok(Sent(r, "msg-send-picture") == n + 1 && LastSent(r, "msg-send-picture").Contains(Convert.ToBase64String(f.Mms[0].Bytes)) && f.State == "sending", "Retry sends the same picture again (not as a text)");
            c.WatchOnce(0); Ok(f.State == "sent", "...and it goes");
            // a group: one MMS to everyone
            c.OpenThread(Thr(c, "t3")); c.AttachBytes(Png(400, 300, false), "x.png"); c.SendText("");
            Ok(LastSent(r, "msg-send-picture").StartsWith("msg-send-picture +15550123,+15550131,+15550158 "), "a group: one picture message to everyone");
            // no answer for a while: a picture waits 5 minutes (a text 2)
            r.PictureMode = "quiet"; c.OpenThread(Thr(c, "t2")); c.AttachBytes(Png(400, 300, false), "x.png"); c.SendText("Made-up dedupe"); var q = c.OpenMsgs.Last();
            c.Now = () => DemoRemote.Now.AddMinutes(3); c.CheckPending(); var stillSending = q.State == "sending";
            c.Now = () => DemoRemote.Now.AddMinutes(6); c.CheckPending();
            Ok(stillSending && q.State == "failed" && q.Error.Contains("didn't confirm"), "a picture waits 5 minutes for the phone before Not sent");
            // the phone's own copy of the picture (an MMS out) is the same bubble, not a second one
            c.Now = () => DemoRemote.Now; c.Retry(q); var count = c.OpenMsgs.Count;
            c.ApplyEvents(L(OutMms("m900", "t2", "Made-up dedupe")));
            Ok(c.OpenMsgs.Count == count && q.Id == "m900" && q.State == "sent" && !c.Pending.Contains(q), "the sent MMS coming back from the phone becomes the same bubble");
            // a text with the same words isn't taken for the picture
            r.SendMode = "later"; c.SendText("Made-up twin"); var t = c.OpenMsgs.Last(); c.AttachBytes(Png(100, 100, false), "x.png"); c.SendText("Made-up twin"); var p = c.OpenMsgs.Last();
            c.ApplyEvents(L(OutMms("m901", "t2", "Made-up twin")));
            Ok(p.Id == "m901" && t.Id != "m901", "...matched by kind: a picture to a picture, a text to a text");
        }

        static void PictureRefusals()
        {
            var r1 = new DemoRemote { Version = "1.35" }; var c1 = Picturer(r1); c1.OpenThread(Thr(c1, "t2"));
            var w1 = c1.PictureBlockedNow;
            Ok(w1 != null && w1.Contains("Hallow Remote 1.36") && c1.AttachBytes(Png(100, 100, false), "x.png") == w1 && c1.Attached == null && Sent(r1, "msg-send-picture") == 0, "Hallow Remote 1.35: \"needs Hallow Remote 1.36\", nothing sent");
            Ok(c1.SendText("Made-up words only") == null && Sent(r1, "msg-send ") == 1, "...and texts go as before");
            var r2 = new DemoRemote { PictureCap = false }; var c2 = Picturer(r2); c2.OpenThread(Thr(c2, "t2"));
            Ok(c2.PictureBlockedNow.Contains("Remote for Android 1.14") && c2.AttachBytes(Png(100, 100, false), "x.png") != null && Sent(r2, "msg-send-picture") == 0, "an older phone app: \"needs Hallow Remote for Android 1.14\", nothing sent");
            var r3 = new DemoRemote { CanSend = false }; var c3 = Picturer(r3); c3.OpenThread(Thr(c3, "t2"));
            Ok(c3.PictureBlockedNow.Contains("allow SMS"), "no SMS permission on the phone: said");
            var r4 = new DemoRemote { GroupSend = false }; var c4 = Picturer(r4); c4.OpenThread(Thr(c4, "t3"));
            Ok(c4.PictureBlockedNow != null && c4.PictureBlockedNow.Contains("group"), "a group without group sending: said (never one picture to each)");
            // the phone app changed after the check: Hallow Remote refuses, the bubble says why
            var r5 = new DemoRemote(); var c5 = Picturer(r5); c5.OpenThread(Thr(c5, "t2")); c5.AttachBytes(Png(100, 100, false), "x.png"); r5.PictureCap = false; c5.SendText("");
            Ok(c5.OpenMsgs.Last().State == "failed" && c5.OpenMsgs.Last().Error.Contains("1.14"), "Hallow Remote's refusal: Not sent, with its words");
            // not a picture: the chip says so, Send says to remove it
            var r6 = new DemoRemote(); var c6 = Picturer(r6); c6.OpenThread(Thr(c6, "t2")); c6.AttachBytes(Encoding.UTF8.GetBytes("not a picture"), "x.txt");
            Ok(c6.Attached == null && c6.AttachError == Pictures.CantRead && c6.SendText("Made-up").Contains("Remove it") && Sent(r6, "msg-send") == 0, "not a picture: said on the chip; Send doesn't quietly drop it");
            c6.RemoveAttachment(); Ok(c6.AttachError == null && c6.SendText("Made-up") == null && Sent(r6, "msg-send ") == 1, "Remove: the words go alone");
        }

        static void PictureClipboard()
        {
            var r = new DemoRemote(); FakeShell sh; var c = Picturer(r, out sh); c.OpenThread(Thr(c, "t2"));
            var w = new MainWindow(c); c.Win = w; w.Rebuild();
            var file = Path.Combine(Dir, "made-up-attach.png"); File.WriteAllBytes(file, Png(300, 200, false));
            sh.Picked = file; w.AttachNow();
            Ok(sh.PickCalls == 1 && c.Attached != null, "Attach: Windows' Open dialog, then the picture");
            w.SendNow(); c.WatchOnce(0); w.Rebuild();
            Ok(sh.PasteImageCalls == 0, "the clipboard is never looked at for a picture unless Paste / Ctrl+V is pressed");
            sh.ClipImage = Png(200, 100, false);
            Ok(w.PasteNow() && sh.PasteImageCalls == 1 && c.Attached != null, "Ctrl+V / Paste with a picture on the clipboard: attached");
            c.RemoveAttachment(); sh.ClipImage = null;
            Ok(!w.PasteNow() && sh.PasteImageCalls == 2 && c.Attached == null, "...without one: the text pastes as before");
            var r2 = new DemoRemote { PictureCap = false }; FakeShell sh2; var c2 = Picturer(r2, out sh2); c2.OpenThread(Thr(c2, "t2")); var w2 = new MainWindow(c2); c2.Win = w2; w2.Rebuild();
            sh2.ClipImage = Png(10, 10, false); sh2.Picked = file;
            Ok(!w2.PasteNow() && sh2.PasteImageCalls == 0, "an older phone app: Ctrl+V doesn't even look for a picture");
            w2.AttachNow(); Ok(sh2.PickCalls == 0 && w2.ComposeNote != null && w2.ComposeNote.Contains("1.14"), "...and Attach says why instead of opening the dialog");
            Ok(MainWindow.DroppedPicture(new DataObject(DataFormats.FileDrop, new[] { file })) == file && MainWindow.DroppedPicture(new DataObject(DataFormats.FileDrop, new[] { Path.Combine(Dir, "notes.txt") })) == null && MainWindow.DroppedPicture(new DataObject(DataFormats.Text, "x")) == null, "a dropped picture file is taken; other files and text aren't");
            var rs = new RealShell();
            Ok(rs.PickImage() == null && rs.PasteImage() == null, "test mode: no Open dialog, no clipboard");
            foreach (var ww in new[] { w, w2 }) { ww.ClosingForQuit = true; ww.Close(); }
            File.Delete(file);
        }

        static void ContactsFlows()
        {
            var r = new DemoRemote(); var c = Picturer(r); c.StartNew();
            Ok(c.Contacts != null && c.Contacts.Count == 8 && LastSent(r, "msg-contacts") == "msg-contacts - 0 500" && c.ContactsAt.HasValue && c.ContactsWhy == null, "New message asks Hallow Remote for the contacts");
            var all = c.ContactMatches("");
            Ok(all[0].Name == "Alex Rivera" && all[1].Name == "Robin Patel" && all[2].Name == "Casey Morgan", "the list: favourites first, then by name");
            Ok(c.ContactMatches("rob").Single().Name == "Robin Patel" && c.ContactMatches("0131").Single().Name == "Robin Patel" && c.ContactMatches("555").Count == 8 && c.ContactMatches("zzz").Count == 0, "search by name or number");
            Ok(c.ContactMatches("pat").First().Name == "Robin Patel" && c.ContactMatches("Morgan").Select(x => x.Name).SequenceEqual(new[] { "Morgan Ellis", "Casey Morgan" }), "names that start with the search come first");
            var robin = c.Contacts.First(x => x.Name == "Robin Patel");
            Ok(robin.Numbers.Select(x => x.Kind).SequenceEqual(new[] { "Mobile", "Home", "Boat" }), "each number with its kind (or its own label)");
            c.PickContact(robin, null);
            Ok(c.Choosing == robin && c.NewPeople.Count == 0, "a contact with several numbers: which one?");
            c.PickContact(robin, robin.Numbers[1]);
            Ok(c.Choosing == null && c.NewPeople.Count == 1 && c.NewPeople[0].Number == "+15550132" && c.NewPeople[0].Name == "Robin Patel", "...the one picked");
            c.PickContact(robin, robin.Numbers[1]); Ok(c.NewPeople.Count == 1, "the same number twice counts once");
            c.NewTo = "+1 555-0199"; Ok(c.AddTyped() && c.NewPeople.Last().Number == "+15550199" && c.NewTo == "", "Enter on a typed number adds it");
            c.NewTo = "priya"; Ok(c.AddTyped() && c.NewPeople.Last().Name == "Priya Natarajan", "Enter with one matching contact picks it");
            c.NewTo = "zzz"; Ok(!c.AddTyped(), "Enter with nothing matching: the box keeps it");
            // one person picked: the conversation with them, as before
            c.StartNew(); Ok(c.NewPeople.Count == 0 && c.Choosing == null, "a new New message starts empty");
            var jordan = c.Contacts.First(x => x.Name == "Jordan Lee"); c.PickContact(jordan, jordan.Numbers[0]);
            Ok(c.SendText("Made-up hello") == null && c.Open.Id == "t2" && LastSent(r, "msg-send ").StartsWith("msg-send +15550117 "), "a picked contact you've texted before: their conversation");
            // the phone still sending them: pending, then the list
            var r2 = new DemoRemote { ContactsReady = false }; var c2 = Picturer(r2); c2.StartNew();
            Ok(c2.Contacts == null && c2.ContactsPending && c2.ContactsWhy == null, "no list on the PC yet: \"your phone is sending them\"");
            r2.ContactsArrive(); c2.WatchOnce(0);
            Ok(c2.Contacts != null && c2.Contacts.Count == 8 && !c2.ContactsPending, "the phone's \"contacts\" answer: the list shows");
            // Refresh
            c2.LoadContacts(true);
            Ok(LastSent(r2, "msg-contacts") == "msg-contacts refresh 0 500" && c2.ContactsPending && c2.Contacts.Count == 8, "Refresh asks the phone again (the list stays meanwhile)");
            r2.ContactsArrive(); c2.WatchOnce(0); Ok(!c2.ContactsPending, "...and is done when the phone is");
            // a long list in pages
            var r3 = new DemoRemote { ManyContacts = 1200 }; var c3 = Picturer(r3); c3.StartNew();
            Ok(c3.Contacts.Count == 1208 && Sent(r3, "msg-contacts") == 3 && LastSent(r3, "msg-contacts") == "msg-contacts - 1000 500", "a long list comes in pages of 500");
            Ok(c3.ContactMatches("").Count == 80 && c3.ContactMatches("Made-up").Count == 40, "the window shows a screenful (search finds the rest)");
        }

        static void ContactsRefusals()
        {
            var r1 = new DemoRemote { Version = "1.35" }; var c1 = Picturer(r1); c1.StartNew();
            Ok(c1.ContactsWhy != null && c1.ContactsWhy.Contains("Hallow Remote 1.36") && Sent(r1, "msg-contacts") == 0 && c1.Contacts == null, "Hallow Remote 1.35: \"needs Hallow Remote 1.36\", never asked");
            c1.NewTo = DemoRemote.Num(99); Ok(c1.SendText("Made-up") == null && LastSent(r1, "msg-send ").StartsWith("msg-send +15550199 "), "...typing a number works as before");
            var r2 = new DemoRemote { ContactsCap = false }; var c2 = Picturer(r2); c2.StartNew();
            Ok(c2.ContactsWhy.Contains("Remote for Android 1.14") && Sent(r2, "msg-contacts") == 0, "an older phone app: \"needs Hallow Remote for Android 1.14\"");
            var r3 = new DemoRemote { Contacts = false }; var c3 = Picturer(r3); c3.StartNew();
            Ok(c3.ContactsWhy.Contains("hasn't allowed Contacts") && c3.ContactsWhy.Contains("type a number") && Sent(r3, "msg-contacts") == 0, "Contacts not allowed on the phone: said, type a number");
            var r4 = new DemoRemote { ContactsReady = false }; var c4 = Picturer(r4); c4.StartNew();
            c4.ApplyEvents(L(D("kind", "contacts", "ok", false, "error", "made-up reason")));
            Ok(!c4.ContactsPending && c4.ContactsWhy.Contains("made-up reason"), "the phone couldn't send them: its reason");
            var r5 = new DemoRemote(); var c5 = Picturer(r5); c5.StartNew(); r5.Running = false; c5.LoadContacts(true);
            Ok(c5.ContactsWhy != null && c5.Contacts.Count == 8, "Hallow Remote gone: said, the list kept");
        }

        static void NewGroupText()
        {
            var r = new DemoRemote(); var c = Picturer(r); c.StartNew();
            var alex = c.Contacts.First(x => x.Name == "Alex Rivera"); var casey = c.Contacts.First(x => x.Name == "Casey Morgan");
            c.PickContact(alex, null); c.PickContact(casey, null);
            Ok(c.SendText("Made-up plan") == null && LastSent(r, "msg-send ").StartsWith("msg-send +15550142,+15550123 ") && c.Open.Addresses.Count == 2 && !c.NewMode, "two people: one group text to both");
            c.WatchOnce(0); Ok(c.Open.Id != null, "...the new group conversation gets its id");
            c.StartNew(); c.PickContact(casey, null); c.PickContact(c.Contacts.First(x => x.Name == "Robin Patel"), c.Contacts.First(x => x.Name == "Robin Patel").Numbers[0]); c.NewTo = DemoRemote.Num(58);
            Ok(c.SendText("Made-up ride") == null && c.Open.Id == "t3", "the same people as a group you have: that conversation");
            c.StartNew(); c.PickContact(alex, null); c.NewTo = "rob";
            Ok(c.SendText("Made-up").Contains("Pick someone"), "a half-typed name next to the people: said, nothing sent");
            c.StartNew(); c.PickContact(alex, null); c.PickContact(casey, null); c.AttachBytes(Png(300, 200, false), "x.png");
            Ok(c.SendText("") == null && LastSent(r, "msg-send-picture").StartsWith("msg-send-picture +15550142,+15550123 "), "a picture to several people: one picture message");
            var r2 = new DemoRemote { GroupSend = false }; var c2 = Picturer(r2); c2.StartNew(); c2.PickContact(c2.Contacts[0], null); c2.PickContact(c2.Contacts[1], null);
            var n = Sent(r2, "msg-send ");
            Ok(c2.SendText("Made-up").Contains("group text") && Sent(r2, "msg-send ") == n, "without group sending: said, never one text to each");
            var c3 = Picturer(new DemoRemote()); c3.StartNew();
            for (int i = 0; i < Controller.MaxPeople; i++) c3.AddPerson(null, "+1555010" + i.ToString("00"));
            Ok(c3.NewPeople.Count == Controller.MaxPeople && c3.AddPerson(null, "+15550199") != null && c3.NewPeople.Count == Controller.MaxPeople, "20 people at most");
        }

        static void Privacy15()
        {
            var r = new DemoRemote(); var c = Picturer(r); c.StartNew(); c.PickContact(c.Contacts.First(x => x.Name == "Robin Patel"), c.Contacts.First(x => x.Name == "Robin Patel").Numbers[2]);
            c.AttachBytes(Png(300, 200, false), "x.png"); c.SendText("Made-up secret words"); c.WatchOnce(0);
            var json = c.StatusJson();
            Ok(!json.Contains("Robin") && !json.Contains("555") && !json.Contains("Made-up secret"), "status.json: no contact, number or words");
            bool clean = true;
            foreach (var f in Directory.GetFiles(Dir, "*", SearchOption.AllDirectories))
            {
                var b = File.ReadAllBytes(f); var t = Encoding.UTF8.GetString(b);
                if (Pictures.IsJpeg(b) || t.Contains("Robin Patel") || t.Contains("+15550133") || t.Contains("Made-up secret")) clean = false;
            }
            Ok(clean, "nothing on disk: no contact, no picture, no words (the contacts and pictures stay in memory)");
            var code = Code("Picture15.cs") + Code("Contacts15.cs");
            Ok(code.Length > 0 && !code.Contains("File.Write") && !code.Contains("L.Save") && !code.Contains("S.Save"), "the picture and contacts code never writes a file");
            Ask.Answer = x => true; c.Forget(); Ask.Answer = x => false; Ok(c.Contacts == null && c.NewPeople.Count == 0, "Forget everything clears the contacts here too");
        }

        static void Ui15()
        {
            Ask.Answer = x => false;
            bool okAll = true; string where = null;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                foreach (var wide in new[] { 1100, 600 })
                    foreach (var stage in new[] { "attached", "bad", "sent", "failed", "old-phone", "list", "search", "numbers", "group", "off", "pending", "old-remote" })
                        try
                        {
                            var r = new DemoRemote(); if (stage == "failed") r.PictureMode = "fail"; if (stage == "old-phone") r.PictureCap = false; if (stage == "off") r.Contacts = false; if (stage == "pending") r.ContactsReady = false; if (stage == "old-remote") r.Version = "1.35";
                            var c = Picturer(r); var w = new MainWindow(c) { Width = wide }; c.Win = w;
                            if (new[] { "attached", "bad", "sent", "failed", "old-phone" }.Contains(stage))
                            {
                                c.OpenThread(Thr(c, stage == "failed" ? "t3" : "t2"));
                                if (stage == "bad") c.AttachBytes(new byte[] { 1, 2, 3 }, "x.bin"); else if (stage != "old-phone") c.AttachBytes(Png(640, 480, false), "x.png");
                                if (stage == "sent" || stage == "failed") { w.Rebuild(); w.SendNow(); c.WatchOnce(0); }
                                if (stage == "old-phone") w.AttachNow();
                            }
                            else
                            {
                                c.StartNew();
                                if (stage == "search") c.NewTo = "rob";
                                if (stage == "numbers") c.PickContact(c.Contacts.First(x => x.Name == "Robin Patel"), null);
                                if (stage == "group") { c.PickContact(c.Contacts[0], null); c.PickContact(c.Contacts[1], null); }
                            }
                            w.Go("messages"); w.Rebuild();
                            w.Content.ToString(); w.ClosingForQuit = true; w.Close();
                        }
                        catch (Exception e) { okAll = false; where = light + "/" + wide + "/" + stage + ": " + e.Message; }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(okAll, "the picture chip, a sent / failed picture, Attach's why and New message's contacts build in both looks, wide and narrow" + (where != null ? " (" + where + ")" : ""));
        }
    }
}
