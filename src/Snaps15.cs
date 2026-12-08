// Hallow Messages 1.5 - the new screens for --snap: a picture attached (the chip), sent (inline in the bubble), not sent (Retry), the Attach
// button explaining an older phone app; New message with the phone's contacts (the list, a search, a contact's numbers, two people for a
// group text, Contacts not allowed, the phone still sending them). The made-up phone (Demo15.cs) and the drawn picture only.
using System;
using System.IO;
using System.Linq;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static void All15(string dir, string look, string tag, double wide, double h, bool narrow)
        {
            Controller c; MainWindow w; DemoRemote r;
            var bytes = File.ReadAllBytes(pic);
            // a picture attached, then sent, in a one-to-one conversation
            Make(wide, null, out c, out w, out r); c.OpenThread(c.Threads.First(t => t.Id == "t2")); w.Rebuild();
            c.AttachBytes(bytes, "hills.png"); w.SetDraft("The view from the hill"); w.Rebuild();
            Save(w, dir, "picture-attached-" + tag, wide, h);
            w.SendNow(); c.WatchOnce(0); w.Rebuild();
            Save(w, dir, "picture-sent-" + tag, wide, h); Done(w);
            // to a group, and the phone couldn't send it
            Make(wide, null, out c, out w, out r); r.PictureMode = "fail"; c.OpenThread(c.Threads.First(t => t.Id == "t3")); w.Rebuild();
            c.AttachBytes(bytes, "hills.png"); w.SendNow(); c.WatchOnce(0); w.Rebuild();
            Save(w, dir, "picture-failed-" + tag, wide, h); Done(w);
            // an older phone app: Attach says why
            Make(wide, null, out c, out w, out r); r.PictureCap = false; c.Connect(); c.OpenThread(c.Threads.First(t => t.Id == "t2")); w.Rebuild();
            w.ComposeNote = c.PictureBlockedNow; w.Rebuild();
            Save(w, dir, "picture-phone-old-" + tag, wide, h); Done(w);
            // New message with the phone's contacts
            Make(wide, null, out c, out w, out r); w.Go("messages"); c.StartNew(); w.Rebuild();
            Save(w, dir, "new-contacts-" + tag, wide, h);
            c.NewTo = "rob"; w.Rebuild(); Save(w, dir, "new-contacts-search-" + tag, wide, h);
            c.PickContact(c.Contacts.First(x => x.Name == "Robin Patel"), null); w.Rebuild(); Save(w, dir, "new-contacts-numbers-" + tag, wide, h);
            c.PickContact(c.Choosing, c.Choosing.Numbers[0]); c.PickContact(c.Contacts.First(x => x.Name == "Alex Rivera"), null); w.Rebuild();
            Save(w, dir, "new-contacts-group-" + tag, wide, h); Done(w);
            // Contacts not allowed on the phone: type a number; the phone still sending them
            Make(wide, null, out c, out w, out r); r.Contacts = false; c.Connect(); c.StartNew(); w.Rebuild();
            Save(w, dir, "new-contacts-off-" + tag, wide, h); Done(w);
            Make(wide, null, out c, out w, out r); r.ContactsReady = false; c.StartNew(); w.Rebuild();
            Save(w, dir, "new-contacts-pending-" + tag, wide, h); Done(w);
        }
    }
}
