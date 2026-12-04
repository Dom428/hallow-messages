// Hallow Messages tests, 1.1: group texts (titles from the people, who wrote each text, a reply to everyone - or plainly not, with an
// older phone app), and the pop-ups (one per conversation, newest on top, three at most, hidden text, pictures, quick reply, Mark as read,
// Open, games, full screen and Do Not Disturb). Made-up names and 555-01xx numbers only; the fake Remote only.
namespace HallowMessages.Tests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.Linq;
    using System.Windows;
    using System.Windows.Controls;

    public static partial class Run
    {
        static Conversation Conv(string name, params string[] numberThenName)
        {
            var c = new Conversation { Id = "g", Name = name };
            for (int i = 0; i + 1 < numberThenName.Length; i += 2) { c.Addresses.Add(numberThenName[i]); if (numberThenName[i + 1] != null) c.Members.Add(new Member { Address = numberThenName[i], Name = numberThenName[i + 1] }); }
            return c;
        }
        static void GroupRules()
        {
            var g = Conv(null, "+1 555-0123", "Casey Morgan", "+1 555-0131", "Robin Patel", "+1 555-0158", null);
            Ok(g.Group && g.Title == "Casey, Robin and +1 555-0158", "a group without a name is called by its people (first names, numbers last)");
            Ok(Conv("Bike club", "1", "A", "2", "B").Title == "Bike club", "a group with its own name keeps it");
            Ok(Conv(null, "+1 555-0101", "Sam Lee", "+1 555-0102", "Sam Okafor").Title == "Sam Lee and Sam Okafor", "two people with the same first name: full names");
            Ok(Conv(null, "+1 555-0101", "Ana B", "+1 555-0102", "Ben C", "+1 555-0103", "Cy D", "+1 555-0104", "Di E", "+1 555-0105", null).Title == "Ana, Ben, Cy +2", "more than three: the first three and how many more");
            Ok(Conv(null, "+1 555-0101", null, "+1 555-0102", null).Title == "+1 555-0101 and +1 555-0102", "nobody in the contacts: the numbers");
            Ok(Groups.Subtitle(g) == "3 people · Casey Morgan, Robin Patel, +1 555-0158", "under the title: how many, full names and numbers");
            var one = new Conversation { Id = "o", Name = "Jordan Lee", Addresses = { "+1 555-0158" } };
            Ok(Groups.Who(g, new Message { From = "+15550131", FromName = "Robin P." }, null) == "Robin P." && Groups.Who(g, new Message { From = "5550123" }, null) == "Casey Morgan"
               && Groups.Who(g, new Message { From = "+1 555-0158" }, new[] { one }) == "Jordan Lee" && Groups.Who(g, new Message { From = "+1 555-0199" }, new[] { one }) == "+1 555-0199" && Groups.Who(g, new Message(), null) == "Someone",
               "who wrote a text: the phone's name for it, the group's members, a one-to-one conversation, else the number");
            var old = Conv(null, "+1 555-0123", null, "+1 555-0158", null); Groups.Fill(old, new[] { one, old });
            Ok(old.Title == "Jordan and +1 555-0123", "an older Remote (no members): names come from one-to-one conversations - never made up");
            var t = Parse.Thread(J.Parse("{\"id\":\"4\",\"addresses\":[\"+15550123\",\"+15550131\"],\"members\":[{\"address\":\"+15550123\",\"name\":\"Casey\\nMorgan\"},{\"address\":\"+15550131\"},\"+15550131\"]}"));
            Ok(t.Members.Count == 2 && t.Members[0].Name == "Casey Morgan" && t.Members[1].Name == null, "members are read leniently (one line, no duplicates)");
            var m = Parse.Msg(J.Parse("{\"id\":\"m\",\"threadId\":\"4\",\"from\":\"+15550123\",\"fromName\":\"  \",\"type\":\"in\"}"));
            Ok(m.FromName == null && Parse.Msg(J.Parse("{\"id\":\"m\",\"fromName\":\"Casey\"}")).FromName == "Casey", "fromName is read (blank = none)");
            Ok(Parse.Status(J.Parse("{\"groupSend\":true}")).GroupSend && Parse.Status(J.Parse("{\"permissions\":{\"groupSend\":true}}")).GroupSend && !Parse.Status(J.Parse("{\"paired\":true}")).GroupSend, "groupSend from Remote's status (missing = an older Remote: no)");
        }
        static void GroupSending()
        {
            var r = new DemoRemote(); var c = Make(r); c.Connect();
            var t3 = c.Threads.First(x => x.Id == "t3");
            Ok(t3.Title == "Casey, Robin and +1 555-0158" && t3.Members.Count == 3, "over the fake Remote: the group comes with its people");
            c.OpenThread(t3);
            Ok(c.OpenMsgs.Where(x => !x.Out).Select(x => Groups.Who(t3, x, c.Threads)).Distinct().SequenceEqual(new[] { "Robin Patel", "Casey Morgan", "+1 555-0158" }), "each incoming text in the group knows who wrote it");
            Ok(c.SendText("See you at 9:30") == null && r.Seen.Any(l => l.StartsWith("msg-send +15550123,+15550131,+15550158 ")) && r.Seen.Count(l => l.StartsWith("msg-send ")) == 1, "a reply to a group goes to everyone in ONE msg-send (never a text per person)");
            Ok(c.OpenMsgs.Last().State == "sent" && c.OpenMsgs.Last().ThreadId == "t3", "...and shows in the group");
            var r2 = new DemoRemote { GroupSend = false }; var c2 = Make(r2); c2.Connect(); var g2 = c2.Threads.First(x => x.Id == "t3"); c2.OpenThread(g2);
            var why = c2.SendText("hello all");
            Ok(why != null && why.Contains("Remote for Android 1.8.1") && !r2.Seen.Any(l => l.StartsWith("msg-send")), "an older phone app: the group reply isn't sent, it says what to update");
            c2.OpenThread(c2.Threads.First(x => x.Id == "t2"));
            Ok(c2.SendText("just you") == null, "...one-to-one texts still go");
            var w = new MainWindow(c2) { Width = 1100 }; c2.Win = w; c2.OpenThread(g2); w.Rebuild();
            Ok(w.Content != null, "the group with sending off builds (reply box off, with the reason)");
            w.ClosingForQuit = true; w.Close();
        }
        static void Popups()
        {
            var r = new DemoRemote(); r.MakeImage(Path.Combine(Dir, "work")); var c = Make(r); c.Connect();
            c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "First")));
            c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "Second")));
            Ok(c.Popups.Count == 1 && c.Popups[0].Count == 2 && c.Popups[0].Text == "Second" && c.Popups[0].Title == "Jordan Lee", "two texts from one conversation share one pop-up (the newest text, a count)");
            c.ApplyEvents(L(r.IncomingText("t3", DemoRemote.Num(31), "Group hello")));
            Ok(c.Popups.Count == 2 && c.Popups[0].ThreadId == "t3" && c.Popups[0].Group && c.Popups[0].Sender == "Robin Patel", "a group's pop-up says who wrote it; the newest pop-up is on top");
            c.ApplyEvents(L(r.IncomingText("t1", DemoRemote.Num(42), "Look", D("partId", "p9", "mime", "image/png", "size", 10))));
            var pic = c.Popups[0];
            Ok(pic.Picture != null && pic.PictureFile != null && File.Exists(pic.PictureFile), "a text with a picture: the pop-up shows it small");
            c.ApplyEvents(L(r.IncomingText("t5", DemoRemote.Num(64), "Fourth")));
            Ok(c.Popups.Count == 3 && c.Popups.Select(p => p.ThreadId).SequenceEqual(new[] { "t5", "t1", "t3" }), "three pop-ups at most - the oldest goes");
            c.ApplyEvents(L(r.IncomingText("t3", DemoRemote.Num(23), "Again")));
            Ok(c.Popups[0].ThreadId == "t3" && c.Popups[0].Sender == "Casey Morgan" && c.Popups.Count == 3, "a new text moves its conversation's pop-up back on top");
            // quick reply
            var gp = c.Popups[0];
            Ok(c.PopupReply(gp, "On my way") == null && gp.Reply != null && gp.Done && r.Seen.Any(l => l.StartsWith("msg-send +15550123,+15550131,+15550158 ")), "Send in a group's pop-up replies to everyone");
            Ok(c.Threads.First(x => x.Id == "t3").Unread == 0 && c.Popups.Contains(gp), "replying marks it read; the pop-up stays to show it went (then closes)");
            Ok(c.PopupReply(c.Popups[1], "  ") != null, "an empty reply isn't sent");
            var t5 = c.Popups.First(p => p.ThreadId == "t5");
            c.PopupMarkRead(t5);
            Ok(!c.Popups.Contains(t5) && c.Threads.First(x => x.Id == "t5").Unread == 0, "Mark as read: read on this PC, the pop-up goes");
            var t1p = c.Popups.First(p => p.ThreadId == "t1");
            c.OpenThread(c.Threads.First(x => x.Id == "t1"));
            Ok(!c.Popups.Contains(t1p), "reading the conversation in the window closes its pop-up");
            c.ApplyEvents(L(r.IncomingText("t2", DemoRemote.Num(17), "x")));
            var p2 = c.Popups[0]; var w = new MainWindow(c) { Width = 1100 }; c.Win = w;
            c.PopupOpen(p2);
            Ok(!c.Popups.Contains(p2) && c.Open != null && c.Open.Id == "t2" && w.Page == "messages", "Open: the window on that conversation");
            w.ClosingForQuit = true; w.Close(); c.Win = null;
            // privacy and quiet
            var r2 = new DemoRemote(); r2.MakeImage(Path.Combine(Dir, "work")); var q = new FakeQuiet(); var games = new FakeGames(); FakeShell sh;
            var c2 = new Controller(new World { Remote = r2, Games = games, Quiet = q, Shell = sh = new FakeShell() }, new MessagesSettings(), new LocalState(), true, false); c2.Connect();
            c2.S.ShowPreview = false;
            c2.ApplyEvents(L(r2.IncomingText("t3", DemoRemote.Num(31), "secret plan", D("partId", "p9", "mime", "image/png", "size", 10))));
            var h = c2.Popups[0];
            Ok(h.Hidden && h.Text == "New message" && h.Picture == null && h.Sender == null && !c2.ToastLog.Any(x => x[2].Contains("secret")), "Hide message text: no words, no picture, no sender - just the conversation");
            c2.ApplyEvents(L(r2.IncomingText("t3", DemoRemote.Num(31), "more")));
            Ok(h.Text == "2 new messages", "...and how many");
            c2.S.ShowPreview = true; c2.Popups.Clear();
            games.FullOn = true; c2.ApplyEvents(L(r2.IncomingText("t2", DemoRemote.Num(17), "a"))); games.FullOn = false;
            Ok(c2.Popups.Count == 0 && c2.MissedWhileGame == 1, "a full-screen game: no pop-up, the text is counted");
            c2.SetGame(true); c2.SetGame(false);
            Ok(c2.Popups.Count == 1 && c2.Popups[0].Info && c2.Popups[0].Text == "1 new text while you played", "after the game: one line");
            c2.Popups.Clear(); q.On = true;
            c2.ApplyEvents(L(r2.IncomingText("t2", DemoRemote.Num(17), "b"), r2.IncomingText("t1", DemoRemote.Num(42), "c")));
            Ok(c2.Popups.Count == 0 && c2.QuietNow && c2.MissedWhileQuiet == 2, "Do Not Disturb / Focus Assist: no pop-ups, counted");
            q.On = false; c2.SetQuiet(false);
            Ok(c2.Popups.Count == 1 && c2.Popups[0].Text == "2 new texts while Do Not Disturb was on" && c2.MissedWhileQuiet == 0, "when it ends: one line");
            c2.Popups.Clear(); c2.S.Notifications = false;
            c2.ApplyEvents(L(r2.IncomingText("t2", DemoRemote.Num(17), "d")));
            Ok(c2.Popups.Count == 0, "pop-ups off: none");
            File.WriteAllText(Path.Combine(Dir, "test-quiet.txt"), "x"); var rq = new RealQuiet().Quiet(); File.Delete(Path.Combine(Dir, "test-quiet.txt"));
            Ok(rq && !new RealQuiet().Quiet(), "test mode: Do Not Disturb comes from the test folder, never Windows");
            Ok(c2.StatusJson().Contains("\"quietNow\":false") && !c2.StatusJson().Contains("Jordan"), "status.json: the quiet state as a flag only");
            // the cards build in every variant, light and dark
            bool built = true;
            foreach (var light in new[] { false, true })
            {
                Look.IsLight = light; Program.LoadTheme(Application.Current);
                try
                {
                    var r3 = new DemoRemote(); var c3 = Make(r3); c3.Connect();
                    c3.ApplyEvents(L(r3.IncomingText("t3", DemoRemote.Num(31), "x"), r3.IncomingText("t1", DemoRemote.Num(42), "y", D("partId", "p9", "mime", "image/png", "size", 10))));
                    c3.PopupReply(c3.Popups[1], "z"); c3.SetGame(true); c3.ApplyEvents(L(r3.IncomingText("t2", DemoRemote.Num(17), "g"))); c3.SetGame(false);
                    foreach (var p in c3.Popups) built &= Toasts.PopupCard(c3, p, new TextBox()) != null;
                    var r4 = new DemoRemote { GroupSend = false }; var c4 = Make(r4); c4.Connect(); c4.ApplyEvents(L(r4.IncomingText("t3", DemoRemote.Num(31), "x")));
                    built &= Toasts.PopupCard(c4, c4.Popups[0], new TextBox()) != null && c4.PopupCantReply(c4.Popups[0]).Contains("1.8.1");
                }
                catch (Exception e) { built = false; Console.WriteLine("  " + e.Message); }
            }
            Look.IsLight = false; Program.LoadTheme(Application.Current);
            Ok(built, "every pop-up builds (text, group, picture, reply sent, a note, group reply not possible) in light and dark");
        }
    }
}
