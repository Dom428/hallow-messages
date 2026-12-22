// Hallow Messages 1.7 - drawn contact photos for --snap and the tests (a soft gradient with a round "head and shoulders" shape in it,
// coloured by a number) - made here, never a real photo or a real contact.
using System;
using System.Collections.Generic;
using System.IO;

namespace HallowMessages
{
    public partial class DemoRemote
    {
        public static byte[] DrawnPhoto(int seed)
        {
            var hues = new[] { new[] { 90, 150, 220 }, new[] { 230, 140, 90 }, new[] { 110, 190, 140 }, new[] { 200, 110, 170 } };
            var c = hues[Math.Abs(seed) % hues.Length];
            using (var b = new System.Drawing.Bitmap(160, 160))
            using (var g = System.Drawing.Graphics.FromImage(b))
            {
                g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
                using (var bg = new System.Drawing.Drawing2D.LinearGradientBrush(new System.Drawing.Rectangle(0, 0, 160, 160), System.Drawing.Color.FromArgb(255, c[0], c[1], c[2]), System.Drawing.Color.FromArgb(255, c[0] / 3, c[1] / 3, c[2] / 3), 60f + seed * 10)) g.FillRectangle(bg, 0, 0, 160, 160);
                using (var fg = new System.Drawing.SolidBrush(System.Drawing.Color.FromArgb(225, 250, 240, 228)))
                {
                    g.FillEllipse(fg, 52, 30, 56, 56);
                    g.FillEllipse(fg, 24, 96, 112, 100);
                }
                using (var ms = new MemoryStream()) { b.Save(ms, System.Drawing.Imaging.ImageFormat.Png); return ms.ToArray(); }
            }
        }
        /// <summary>gives a made-up conversation a drawn photo (as Remote sends it: base64 in "photo"); null takes it away</summary>
        public void SetPhoto(string thread, byte[] photo)
        {
            foreach (var t in Threads) if ((string)t["id"] == thread) { if (photo == null) t.Remove("photo"); else t["photo"] = Convert.ToBase64String(photo); }
        }
    }
}
