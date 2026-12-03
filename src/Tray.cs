// Hallow Messages - the tray icon (always there while it runs): Open / New message / Phone notifications / Quit; the tip says how many
// texts are unread (a count - never who or what).
using System;
using System.Reflection;
using WF = System.Windows.Forms;

namespace HallowMessages
{
    public class Tray : IDisposable
    {
        readonly Controller c; WF.NotifyIcon icon;
        public Tray(Controller controller)
        {
            c = controller;
            icon = new WF.NotifyIcon { Text = "Hallow Messages", Visible = !Snap.On && !Paths.TestMode };
            try { using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("HallowMessages.hallow.ico")) icon.Icon = new System.Drawing.Icon(s, 16, 16); } catch { }
            var m = new WF.ContextMenuStrip();
            m.Items.Add("Open Hallow Messages", null, (s, e) => c.OpenPage("messages"));
            m.Items.Add("New message", null, (s, e) => c.Invoke("new"));
            m.Items.Add("Phone notifications", null, (s, e) => c.OpenPage("notifications"));
            m.Items.Add(new WF.ToolStripSeparator());
            m.Items.Add("Quit", null, (s, e) => { if (c.Sending > 0) { c.Say("A text is still being sent - quit when it's done."); c.OpenPage("messages"); return; } c.Quit(); });
            icon.ContextMenuStrip = m;
            icon.MouseClick += (s, e) => { if (e.Button == WF.MouseButtons.Left) c.OpenPage("messages"); };
            c.Changed += () => SetTip(c.UnreadTotal == 0 ? "Hallow Messages" : "Hallow Messages - " + Fmt.Count(c.UnreadTotal, "unread text"));
        }
        public void SetTip(string t) { try { if (icon != null) icon.Text = t.Length > 63 ? t.Substring(0, 63) : t; } catch { } }
        public void Dispose() { try { if (icon != null) { icon.Visible = false; icon.Dispose(); icon = null; } } catch { } }
    }
}
