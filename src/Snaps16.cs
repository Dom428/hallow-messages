// Hallow Messages 1.6 - the new screens for --snap: a conversation with someone on iPhone, on Android, and not known (the header's label
// and the other person's tinted bubbles), the same with Bubbles: Grey (the old look), Settings' bubbles choice, and the list after the
// phone stopped listing a conversation (Spam & blocked) - from the made-up phone in Demo.cs only.
using System.Linq;

namespace HallowMessages
{
    public static partial class Snaps
    {
        static void All16(string dir, string look, string tag, double wide, double h, bool narrow)
        {
            Controller c; MainWindow w; DemoRemote r;
            foreach (var t in new[] { new[] { "t1", "iphone" }, new[] { "t2", "android" }, new[] { "t5", "unknown" } })
            {
                Make(wide, null, out c, out w, out r); c.OpenThread(c.Threads.First(x => x.Id == t[0])); w.Rebuild();
                Save(w, dir, "device-" + t[1] + "-" + tag, wide, h); Done(w);
            }
            Make(wide, null, out c, out w, out r); c.S.Bubbles = BubbleTint.Grey; c.OpenThread(c.Threads.First(x => x.Id == "t1")); w.Rebuild();
            Save(w, dir, "bubbles-grey-" + tag, wide, h); Done(w);
            Make(wide, null, out c, out w, out r); w.Go("settings"); Save(w, dir, "settings-bubbles-" + tag, wide, h); Done(w);
            Make(wide, null, out c, out w, out r); c.OpenThread(c.Threads.First(x => x.Id == "t4")); r.RemoveThreads("t4"); c.WatchOnce(0); w.Rebuild();
            Save(w, dir, "removed-" + tag, wide, h); Done(w);
        }
    }
}
