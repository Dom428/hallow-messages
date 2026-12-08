// Hallow Messages - the few things that leave the window: open a link (only when you click it, only http / https), open an MMS picture in
// Windows' viewer, copy a text to the clipboard (1.2: paste a number on the dial pad), "Start with Windows in the tray" (HKCU Run), and (1.5) pick a picture
// file or paste a picture from the clipboard - each only when you click or press Ctrl+V. Swappable, so tests and --snap never touch
// the real browser, clipboard or registry.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows;

namespace HallowMessages
{
    public interface IShell
    {
        bool OpenUrl(string url);
        bool OpenFile(string path);
        bool Copy(string text);
        string Paste();   // 1.2: the dial pad's Paste (text only, only when clicked)
        string PickImage();   // 1.5: Attach - Windows' Open dialog for one picture file (its path, or null)
        byte[] PasteImage();  // 1.5: a picture on the clipboard (or a copied picture file) as bytes - only when Paste / Ctrl+V is pressed
        bool StartsWithWindows();
        void SetStartWithWindows(bool on);
    }

    public class RealShell : IShell
    {
        const string RunName = "HallowMessages";
        static bool Fenced { get { return Paths.TestMode || Snap.On; } }
        public bool OpenUrl(string url)
        {
            if (Fenced || !Links.Safe(url)) return false;
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); return true; } catch { return false; }
        }
        public bool OpenFile(string path)
        {
            if (Fenced || string.IsNullOrEmpty(path) || !File.Exists(path)) return false;
            try { Process.Start(new ProcessStartInfo(path) { UseShellExecute = true }); return true; } catch { return false; }
        }
        public bool Copy(string text)
        {
            if (Fenced) return false;
            try { Clipboard.SetText(text ?? ""); return true; } catch { return false; }
        }
        public string Paste()
        {
            if (Fenced) return null;
            try { return Clipboard.ContainsText() ? Clipboard.GetText() : null; } catch { return null; }
        }
        public string PickImage()
        {
            if (Fenced) return null;
            var d = new Microsoft.Win32.OpenFileDialog { Title = "Attach a picture", Filter = "Pictures|*.jpg;*.jpeg;*.png;*.gif;*.bmp;*.tif;*.tiff;*.heic;*.webp|All files|*.*", CheckFileExists = true, Multiselect = false };
            try { return d.ShowDialog() == true ? d.FileName : null; } catch { return null; }
        }
        public byte[] PasteImage()
        {
            if (Fenced) return null;
            try
            {
                if (Clipboard.ContainsImage())
                {
                    var img = Clipboard.GetImage(); if (img == null) return null;
                    var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(img));
                    using (var m = new MemoryStream()) { enc.Save(m); return m.ToArray(); }
                }
                if (Clipboard.ContainsFileDropList())
                    foreach (var f in Clipboard.GetFileDropList()) if (Pictures.LooksLikePicture(f) && new FileInfo(f).Length <= Pictures.FileMax) return File.ReadAllBytes(f);
            }
            catch { }
            return null;
        }
        string RunFile { get { return Path.Combine(Paths.Dir, "test-autostart.txt"); } }
        public bool StartsWithWindows()
        {
            if (Snap.On) return false;
            if (Paths.TestMode) return File.Exists(RunFile);
            try { using (var k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run")) return k != null && k.GetValue(RunName) != null; } catch { return false; }
        }
        public void SetStartWithWindows(bool on)
        {
            if (Snap.On) return;
            if (Paths.TestMode) { try { Directory.CreateDirectory(Paths.Dir); if (on) File.WriteAllText(RunFile, "\"HallowMessages.exe\" --tray"); else if (File.Exists(RunFile)) File.Delete(RunFile); } catch { } return; }
            try
            {
                using (var k = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                { if (on) k.SetValue(RunName, "\"" + Assembly.GetExecutingAssembly().Location + "\" --tray"); else k.DeleteValue(RunName, false); }
            }
            catch { }
        }
    }

    // tests and --snap: remembers what would have happened
    public class FakeShell : IShell
    {
        public readonly List<string> Opened = new List<string>(); public string Copied, Clip; public bool AutoStart;
        public string Paste() { return Clip; }
        public string Picked; public byte[] ClipImage; public int PickCalls, PasteImageCalls;   // 1.5: what Attach / Paste would get, and how often they were asked
        public string PickImage() { PickCalls++; return Picked; }
        public byte[] PasteImage() { PasteImageCalls++; return ClipImage; }
        public bool OpenUrl(string url) { if (!Links.Safe(url)) return false; Opened.Add(url); return true; }
        public bool OpenFile(string path) { Opened.Add(path); return true; }
        public bool Copy(string text) { Copied = text; return true; }
        public bool StartsWithWindows() { return AutoStart; }
        public void SetStartWithWindows(bool on) { AutoStart = on; }
    }
}
