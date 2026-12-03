// Hallow Messages - the network, and only for one thing: Hallow Messages' own update check and download from GitHub (https only).
// Your messages never go over the network from here - they come from Hallow Remote on this PC through its pipe (Remote.cs).
// Test mode (HALLOW_MESSAGES_TESTDIR): only this PC (127.0.0.1) - the tests' stand-in for GitHub. Nothing else, ever.
using System;
using System.IO;
using System.Net;
using System.Text;

namespace HallowMessages
{
    public class HttpResult
    {
        public int Status; public byte[] Body = new byte[0]; public string Error;
        public string Text { get { return Body == null ? "" : Encoding.UTF8.GetString(Body); } }
    }

    public interface INet
    {
        HttpResult Send(string method, string url, string contentType, byte[] body, int timeoutMs);
        string Download(string url, string file);   // null = done, else why not (GitHub only)
    }

    public static class Net
    {
        public static bool Permitted(string url)
        {
            Uri u; if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out u)) return false;
            if (Paths.TestMode) return (u.Scheme == "http" || u.Scheme == "https") && u.IsLoopback;
            var h = u.Host.ToLowerInvariant();
            return u.Scheme == "https" && (h == "github.com" || h == "api.github.com" || h.EndsWith(".githubusercontent.com") || h == "codeload.github.com");
        }
    }

    public class RealNet : INet
    {
        public HttpResult Send(string method, string url, string contentType, byte[] body, int timeoutMs)
        {
            if (!Net.Permitted(url)) return new HttpResult { Status = -2, Error = Paths.TestMode ? "Test mode: only this PC." : "Hallow Messages only talks to GitHub (its own updates)." };
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var r = (HttpWebRequest)WebRequest.Create(url);
                r.Method = method; r.UserAgent = "HallowMessages"; r.Timeout = timeoutMs; r.ReadWriteTimeout = timeoutMs; r.Accept = "application/vnd.github+json";
                if (Paths.TestMode) r.Proxy = null;
                if (body != null) { r.ContentType = contentType; r.ContentLength = body.Length; using (var s = r.GetRequestStream()) s.Write(body, 0, body.Length); }
                using (var resp = (HttpWebResponse)r.GetResponse()) return Read(resp);
            }
            catch (WebException e)
            {
                var hr = e.Response as HttpWebResponse;
                if (hr != null) using (hr) return Read(hr);
                return new HttpResult { Status = -1, Error = "Couldn't connect (" + e.Status + ")." };
            }
            catch (Exception e) { return new HttpResult { Status = -1, Error = "Couldn't connect: " + Crash.NoPaths(e.Message) }; }
        }
        static HttpResult Read(HttpWebResponse resp)
        {
            var res = new HttpResult { Status = (int)resp.StatusCode };
            using (var s = resp.GetResponseStream()) using (var m = new MemoryStream())
            {
                var buf = new byte[65536]; int n; long total = 0;
                while ((n = s.Read(buf, 0, buf.Length)) > 0) { m.Write(buf, 0, n); total += n; if (total > 8L * 1024 * 1024) break; }
                res.Body = m.ToArray();
            }
            return res;
        }
        public string Download(string url, string file)
        {
            if (!Net.Permitted(url)) return "Downloads come only from GitHub.";
            try
            {
                ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
                var r = (HttpWebRequest)WebRequest.Create(url); r.UserAgent = "HallowMessages"; r.Timeout = 60000; r.AllowAutoRedirect = true;
                using (var resp = r.GetResponse()) using (var s = resp.GetResponseStream()) using (var f = File.Create(file)) s.CopyTo(f);
                return null;
            }
            catch (Exception e) { return "The download didn't finish: " + Crash.NoPaths(e.Message); }
        }
    }
}
