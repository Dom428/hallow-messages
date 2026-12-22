// Hallow Messages 1.7 - the new screens for --snap: conversations with (drawn, made-up) contact photos from the shared in-memory cache -
// the list and an open conversation, the same after the phone sent a different photo for one of them, and a pop-up using the same
// cached photo. From the made-up phone in Demo.cs only.
using System.Collections.Generic;
using System.Linq;
using System.Windows.Controls;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static void Photos17(DemoRemote r) { r.SetPhoto("t1", DemoRemote.DrawnPhoto(0)); r.SetPhoto("t2", DemoRemote.DrawnPhoto(1)); r.SetPhoto("t5", DemoRemote.DrawnPhoto(2)); }
        static void All17(string dir, string look, string tag, double wide, double h, bool narrow)
        {
            Controller c; MainWindow w; DemoRemote r;
            Make(wide, null, out c, out w, out r); Photos17(r); c.Connect(); w.Rebuild();
            if (narrow) Save(w, dir, "photos-list-" + tag, wide, h);
            c.OpenThread(c.Threads.First(x => x.Id == "t1")); w.Rebuild(); Save(w, dir, "photos-conversation-" + tag, wide, h);
            r.SetPhoto("t1", DemoRemote.DrawnPhoto(3)); r.SetPhoto("t2", null); c.LoadThreads(false); w.Rebuild();   // the phone changed Alex's photo, took Jordan's away
            Save(w, dir, "photos-changed-" + tag, wide, h);
            if (!narrow)
            {
                c.ApplyEvents(new List<Dictionary<string, object>> { r.IncomingText("t5", DemoRemote.Num(64), "Coffee on Friday works for me") });
                var stack = new StackPanel();
                foreach (var p in c.Popups) stack.Children.Add(Toasts.PopupCard(c, p, new TextBox()));
                SaveCard(dir, "photos-popup-" + look, stack);
            }
            Done(w);
        }
    }
}
