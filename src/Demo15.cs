// Hallow Messages 1.5 - the made-up phone's side of Hallow Remote 1.36 (for --snap and the tests): msg-status's pictureV / picture /
// pictureMax / mmsSend / contactsV / contactsList / contactsOn / contactCount, msg-send-picture (the phone's answer as a "sent" event, or a
// refusal, or nothing) and msg-contacts (pages, pending until the made-up phone has sent them, a "contacts" event when it has). Shaped like
// Hallow Remote 1.36's (src\Picture136.cs, src\Contacts136.cs there). Invented people and 555-01xx numbers only; nothing is sent.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace HallowMessages
{
    public partial class DemoRemote
    {
        public bool PictureCap = true, ContactsCap = true;   // the phone's 1.14 capabilities (picture, contactsList); Contacts (above) is its permission
        public string PictureMode = "ok";                    // ok (a "sent" event) / fail (the phone couldn't: a "sent" event with ok:false) / quiet (never answers)
        public bool ContactsReady = true;                    // Hallow Remote has the list (else: pending until ContactsArrive)
        public int ManyContacts;                             // > 0: that many more made-up people (for paging)
        public readonly List<string> PicturesSent = new List<string>();   // "<to> <bytes> <text|->" for each picture the phone got
        bool contactsPending; int pictureJobs;

        bool At136(Version v) { return v != null && v >= new Version(1, 36); }
        void Status15(Dictionary<string, object> st, Version v)
        {
            if (!At136(v)) return;
            st["pictureV"] = 1; st["picture"] = PictureCap; st["pictureMax"] = 1048576; st["mmsSend"] = PictureCap && CanSend;
            st["contactsV"] = 1; st["contactsList"] = ContactsCap; st["contactsOn"] = ContactsCap && Contacts; st["contactCount"] = ContactsReady ? ContactList().Count : 0;
        }
        static Dictionary<string, object> Person(string id, string name, bool starred, params string[] numberThenType)
        {
            var nums = new List<object>();
            for (int i = 0; i + 1 < numberThenType.Length; i += 2) { var n = new Dictionary<string, object> { { "number", Sms.CleanNumber(numberThenType[i]) }, { "type", numberThenType[i + 1] } }; if (numberThenType[i + 1] == "custom") n["label"] = "Boat"; nums.Add(n); }
            return new Dictionary<string, object> { { "id", id }, { "name", name }, { "starred", starred }, { "numbers", nums.ToArray() } };
        }
        public List<Dictionary<string, object>> ContactList()
        {
            var l = new List<Dictionary<string, object>> {
                Person("1", "Alex Rivera", true, Num(42), "mobile"), Person("2", "Jordan Lee", false, Num(17), "mobile", Num(18), "work"),
                Person("3", "Casey Morgan", false, Num(23), "mobile"), Person("4", "Robin Patel", true, Num(31), "mobile", Num(32), "home", Num(33), "custom"),
                Person("5", "Priya Natarajan", false, Num(64), "mobile"), Person("6", "Sam Okafor", false, Num(80), "home"),
                Person("7", "Taylor Brooks", false, Num(71), "work"), Person("8", "Morgan Ellis", false, Num(75), "mobile") };
            for (int i = 0; i < ManyContacts; i++) l.Add(Person("x" + i, "Made-up Person " + i.ToString("0000", CultureInfo.InvariantCulture), false, "+1 555-01" + (i % 100).ToString("00", CultureInfo.InvariantCulture), "mobile"));
            return l.OrderBy(c => (string)c["name"], StringComparer.CurrentCultureIgnoreCase).ToList();
        }
        // the made-up phone has sent its contacts: Hallow Remote has the list, msg-watch says so
        public void ContactsArrive() { ContactsReady = true; contactsPending = false; Push(new Dictionary<string, object> { { "kind", "contacts" }, { "ok", true }, { "count", ContactList().Count } }); }

        string Handle15(string cmd, string[] parts, Version v)
        {
            if (cmd != "msg-send-picture" && cmd != "msg-contacts") return null;
            if (!At136(v)) return "error unknown command";
            if (!MessagesOn) return "error Messages are off in Hallow Remote - turn on Messages on its Phone app tab";
            var a = parts.Skip(1).Where(x => x.Length > 0).ToArray();
            if (cmd == "msg-contacts")
            {
                if (a.Length > 3) return "error bad request";
                var refresh = a.Length > 0 && a[0] == "refresh";
                int off = 0, count = 500;
                if (a.Length > 1 && !int.TryParse(a[1], out off) || a.Length > 2 && !int.TryParse(a[2], out count)) return "error bad request";
                count = Math.Max(1, Math.Min(1000, count));
                if (!ContactsCap) return "error Your contacts on the PC need Hallow Remote for Android 1.14 or newer on your phone - update it there";
                if (!Contacts) return "error Your phone hasn't allowed Contacts for Hallow Remote - in Hallow Remote for Android, Settings > Messages on your PC";
                if (refresh || !ContactsReady) contactsPending = true;
                var all = ContactsReady ? ContactList() : new List<Dictionary<string, object>>();
                var page = all.Skip(off).Take(count).ToArray();
                return Ok(new Dictionary<string, object> { { "contacts", page }, { "total", all.Count }, { "offset", off }, { "more", all.Count > off + page.Length },
                    { "at", ContactsReady ? (object)Ms(Now.AddMinutes(-3)) : null }, { "complete", ContactsReady }, { "pending", contactsPending }, { "contactsV", 1 } });
            }
            if (a.Length < 3 || a.Length > 4) return "error bad request";
            var tos = a[0].Split(',').Where(x => x.Length > 0).ToArray();
            if (tos.Length == 0 || tos.Length > 20 || tos.Any(x => !Sms.ValidNumber(x))) return "error That isn't a phone number";
            byte[] pic; try { pic = Convert.FromBase64String(a[1]); } catch { return "error That isn't a picture Hallow Remote can send (a JPEG of 1 MB at most)"; }
            if (!Pictures.IsJpeg(pic) || pic.Length > 1048576) return "error That isn't a picture Hallow Remote can send (a JPEG of 1 MB at most)";
            string text = null; if (a[2] != "-") { text = FromB64(a[2]); if (text == null) return "error bad request"; }
            var cid = a.Length > 3 ? a[3] : null;
            if (!PictureCap) return "error Sending a picture from your PC needs Hallow Remote for Android 1.14 or newer on your phone - update it there";
            if (!CanSend) return "error Your phone hasn't allowed sending texts - in Hallow Remote for Android, Settings > Messages on your PC";
            if (tos.Length > 1 && !GroupSend) return "error Replying to a group text needs Hallow Remote for Android 1.8.1 or newer on your phone - update it there";
            var job = "p" + (++pictureJobs);
            lock (PicturesSent) PicturesSent.Add(a[0] + " " + pic.Length + " " + (text ?? "-"));
            var thread = Threads.FirstOrDefault(t => ((string[])t["addresses"]).Length == tos.Length && tos.All(x => ((string[])t["addresses"]).Any(ad => Sms.SameNumber(ad, x))));
            var tid = thread != null ? (string)thread["id"] : "t" + (Threads.Count + 1);
            if (thread == null) Thread(tid, null, tos, 0);
            if (PictureMode == "ok")
            {
                var m = new Dictionary<string, object> { { "id", "m" + (Messages.Count + 1) }, { "threadId", tid }, { "from", "me" }, { "body", text ?? "" }, { "date", Ms(DateTime.Now) }, { "type", "out" }, { "status", "sent" },
                    { "mms", new object[] { new Dictionary<string, object> { { "partId", "p" + (Messages.Count + 1) }, { "mime", "image/jpeg" }, { "size", pic.Length } } } } };
                lock (Messages) Messages.Add(m);
                Push(new Dictionary<string, object> { { "kind", "sent" }, { "jobId", job }, { "clientId", cid }, { "ok", true }, { "status", "sent" }, { "messageId", m["id"] }, { "threadId", tid }, { "picture", true } });
            }
            else if (PictureMode == "fail") Push(new Dictionary<string, object> { { "kind", "sent" }, { "jobId", job }, { "clientId", cid }, { "ok", false }, { "status", "failed" }, { "error", "The picture didn't go out - no mobile data for MMS" }, { "picture", true } });
            return Ok(new Dictionary<string, object> { { "jobId", job }, { "clientId", cid }, { "status", "queued" }, { "queued", true }, { "phoneConnected", PhoneOnline }, { "messageId", null }, { "threadId", thread != null ? tid : null } });
        }
    }
}
