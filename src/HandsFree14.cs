// Hallow Messages 1.4 - this PC's side of "Answer calls on your PC": the phone's Bluetooth hands-free link (the Hands-Free Profile - the PC
// is the phone's "headset", as with Phone Link), found and connected with what Windows itself offers, no extra packages:
//  - FIND: Windows' audio endpoints (MMDevice, Core Audio): a paired Bluetooth hands-free device shows as a render and a capture endpoint
//    whose KS filter comes from the Bluetooth hands-free enumerator (BTHHFENUM in the topology's device id) and whose name says "Hands-Free".
//    The one named like the phone (Remote's phone name) is used, or the only one, or the one picked in Settings > Calls on this PC.
//  - CONNECT: KSPROPSETID_BtAudio / KSPROPERTY_ONESHOT_RECONNECT sent as a GET to the endpoint's KS filter through IKsControl (IMMDevice ->
//    IDeviceTopology -> connector 0 -> the part it's connected to -> IKsControl). That is what "Connect" for a Bluetooth audio device in
//    Sound settings does; ONESHOT_DISCONNECT undoes it afterwards when this app connected it. Windows' own phone-line API
//    (Windows.ApplicationModel.Calls.PhoneLineTransportDevice) needs a restricted capability and answers DeniedBySystem to apps other than
//    Phone Link on Windows 11 - not used.
//  - DURING THE CALL: the hands-free render / capture endpoints become Windows' default *communications* devices (IPolicyConfig, the same
//    call Sound settings makes), the earlier ones are put back afterwards; Mute mutes this PC's microphone (IAudioEndpointVolume) and is
//    undone at the end.
//  - If any of it isn't possible: a plain guide - Bluetooth settings > pair your phone > Sound settings > "<phone> Hands-Free".
// Everything goes through IAudio: WinAudio is the real one (only ever created by the app itself, never in --snap, the tests or test mode);
// FakeAudio stands in everywhere else. Nothing here runs unless you pressed Answer, Move audio or Connect now.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace HallowMessages
{
    public class AudioEndpoint
    {
        public string Id, Name, Flow, State, TopoId;   // Flow: render / capture; State: active / disabled / notpresent / unplugged
        public bool HandsFree { get { return (TopoId ?? "").IndexOf("bthhfenum", StringComparison.OrdinalIgnoreCase) >= 0 || (Name ?? "").IndexOf("hands-free", StringComparison.OrdinalIgnoreCase) >= 0; } }
        // "Headset (Pixel Hands-Free AG Audio)" -> "Pixel Hands-Free AG Audio": the Bluetooth device's part of the name
        public string Device { get { var n = Name ?? ""; int a = n.IndexOf('('), b = n.LastIndexOf(')'); return a >= 0 && b > a ? n.Substring(a + 1, b - a - 1).Trim() : n.Trim(); } }
    }

    // Windows' audio, swappable (WinAudio / FakeAudio)
    public interface IAudio
    {
        List<AudioEndpoint> Endpoints();
        string DefaultId(string flow, string role);        // role: comms / console
        bool SetDefaultComms(string id);                    // this endpoint becomes the default communications device (its flow)
        bool Connect(string id); bool Disconnect(string id);   // KSPROPERTY_ONESHOT_RECONNECT / _DISCONNECT on its Bluetooth filter
        bool? Muted(string id); bool SetMute(string id, bool mute);
        bool OpenSettings(string page);                     // bluetooth / sound (ms-settings:)
    }

    // a Bluetooth hands-free device: its render and capture endpoints
    public class HandsFreeDevice
    {
        public string Name; public AudioEndpoint Render, Capture;
        public bool Connected { get { return Render != null && Render.State == "active" && (Capture == null || Capture.State == "active"); } }
        public bool Present { get { return Render != null && Capture != null && Render.State != "notpresent" && Render.State != "disabled"; } }
    }

    public static class HandsFree
    {
        public const string Guide = "Open Bluetooth settings > pair your phone with this PC (turn on Phone calls for it on the phone), then in Sound settings choose \"{0} Hands-Free\".";
        public static string GuideFor(string phone) { return string.Format(Guide, string.IsNullOrWhiteSpace(phone) ? "<your phone>" : phone.Trim()); }
        static string Norm(string s) { return new string((s ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray()); }
        static readonly string[] Tails = { "handsfreeagaudio", "handsfreeag", "handsfreeaudio", "handsfree", "headset" };
        // the Bluetooth device's own name, without "Hands-Free AG Audio"
        public static string Short(string device)
        {
            var d = (device ?? "").Trim();
            var i = d.IndexOf("Hands-Free", StringComparison.OrdinalIgnoreCase); if (i > 0) d = d.Substring(0, i).Trim();
            return d.Length > 0 ? d : (device ?? "").Trim();
        }
        // the hands-free devices Windows knows (paired; connected or not)
        public static List<HandsFreeDevice> Devices(IAudio a)
        {
            List<AudioEndpoint> all; try { all = a.Endpoints() ?? new List<AudioEndpoint>(); } catch { all = new List<AudioEndpoint>(); }
            var hf = all.Where(e => e.HandsFree).ToList();
            var l = new List<HandsFreeDevice>();
            foreach (var g in hf.GroupBy(e => !string.IsNullOrEmpty(e.TopoId) ? e.TopoId.ToLowerInvariant() : Norm(e.Device)))
            {
                var r = g.FirstOrDefault(e => e.Flow == "render"); var c = g.FirstOrDefault(e => e.Flow == "capture");
                l.Add(new HandsFreeDevice { Name = Short((r ?? c).Device), Render = r, Capture = c });
            }
            return l.OrderBy(d => d.Name, StringComparer.OrdinalIgnoreCase).ToList();
        }
        // which one is the phone: the one picked in Settings, else the one named like the phone, else the only one; why = when none / several
        public static HandsFreeDevice Pick(List<HandsFreeDevice> l, string phone, string chosen, out string why)
        {
            why = null;
            if (l.Count == 0) { why = "No phone is paired with this PC over Bluetooth hands-free."; return null; }
            if (!string.IsNullOrWhiteSpace(chosen)) { var c = l.FirstOrDefault(d => string.Equals(d.Name, chosen.Trim(), StringComparison.OrdinalIgnoreCase)); if (c != null) return c; }
            var p = Norm(phone);
            if (p.Length > 0)
            {
                var m = l.FirstOrDefault(d => Norm(d.Name) == p) ?? l.FirstOrDefault(d => Norm(d.Name).Contains(p) || p.Contains(Norm(d.Name)) && Norm(d.Name).Length >= 3);
                if (m != null) return m;
            }
            if (l.Count == 1) return l[0];
            why = "Several Bluetooth hands-free devices are paired - pick your phone in Settings > Calls on this PC."; return null;
        }
        public static string NameOf(IAudio a, string id)
        {
            if (id == null) return null;
            try { var e = a.Endpoints().FirstOrDefault(x => x.Id == id); return e == null ? null : e.Name; } catch { return null; }
        }
    }

    // what this PC changed for one call, so it can all be put back
    public class HandsFreeSession
    {
        public HandsFreeDevice Device; public bool Ok, ConnectedByUs, Restored; public string Problem, PrevRender, PrevCapture, MicId, MicName, SpeakerName;
        public bool MutedByUs, Muted, CommsSet;
        public static int ConnectWaitMs = 8000;   // how long a Connect may take (tests: 0)
        // find the phone's hands-free link, connect it if it isn't, and make it the communications device for the call
        public static HandsFreeSession Start(IAudio a, string phone, string chosen)
        {
            var s = new HandsFreeSession(); string why;
            var dev = HandsFree.Pick(HandsFree.Devices(a), phone, chosen, out why);
            s.SpeakerName = Safe(() => HandsFree.NameOf(a, a.DefaultId("render", "console"))); s.MicId = Safe(() => a.DefaultId("capture", "console")); s.MicName = Safe(() => HandsFree.NameOf(a, s.MicId));
            if (dev == null) { s.Problem = why + " " + HandsFree.GuideFor(phone); return s; }
            s.Device = dev;
            if (!dev.Present) { s.Problem = "Windows has " + dev.Name + " but its hands-free audio is off. " + HandsFree.GuideFor(dev.Name); return s; }
            if (!dev.Connected)
            {
                bool asked = false; try { asked = a.Connect(dev.Render.Id); } catch { }
                if (asked) s.ConnectedByUs = true;
                var until = DateTime.UtcNow.AddMilliseconds(ConnectWaitMs);
                while (true)
                {
                    var now = HandsFree.Devices(a).FirstOrDefault(d => d.Render != null && d.Render.Id == dev.Render.Id);
                    if (now != null && now.Connected) { s.Device = dev = now; break; }
                    if (DateTime.UtcNow >= until) break;
                    Thread.Sleep(250);
                }
                if (!dev.Connected) { s.Problem = "Couldn't connect " + dev.Name + "'s hands-free audio" + (asked ? "" : " (Windows didn't take the request)") + ". " + HandsFree.GuideFor(dev.Name); if (s.ConnectedByUs) Safe(() => a.Disconnect(dev.Render.Id)); s.ConnectedByUs = false; return s; }
            }
            s.PrevRender = Safe(() => a.DefaultId("render", "comms")); s.PrevCapture = Safe(() => a.DefaultId("capture", "comms"));
            bool r1 = Safe(() => a.SetDefaultComms(dev.Render.Id)), r2 = dev.Capture == null || Safe(() => a.SetDefaultComms(dev.Capture.Id));
            s.CommsSet = r1 || r2;
            s.Ok = true;
            if (!r1 || !r2) s.Problem = "Connected, but Windows didn't take " + dev.Name + " as the communications device - choose it in Sound settings if you don't hear the call.";
            return s;
        }
        // this PC's microphone during the call
        public bool SetMute(IAudio a, bool mute)
        {
            if (MicId == null) return false;
            if (mute && !Muted) { var was = Safe(() => a.Muted(MicId)); if (was == true) { Muted = true; return true; } if (!Safe(() => a.SetMute(MicId, true))) return false; MutedByUs = true; Muted = true; return true; }
            if (!mute && Muted) { if (MutedByUs && !Safe(() => a.SetMute(MicId, false))) return false; MutedByUs = false; Muted = false; return true; }
            return true;
        }
        // the sound went back to the phone: the communications devices go back, the link stays for now
        public void GiveBackComms(IAudio a)
        {
            if (!CommsSet) return;
            if (PrevRender != null && Device != null && PrevRender != Device.Render.Id) Safe(() => a.SetDefaultComms(PrevRender));
            if (PrevCapture != null && Device != null && Device.Capture != null && PrevCapture != Device.Capture.Id) Safe(() => a.SetDefaultComms(PrevCapture));
            CommsSet = false;
        }
        // the call is over: everything back the way it was (once)
        public void Restore(IAudio a)
        {
            if (Restored) return; Restored = true;
            GiveBackComms(a);
            if (MutedByUs && MicId != null) Safe(() => a.SetMute(MicId, false)); MutedByUs = false; Muted = false;
            if (ConnectedByUs && Device != null) Safe(() => a.Disconnect(Device.Render.Id)); ConnectedByUs = false;
        }
        static T Safe<T>(Func<T> f) { try { return f(); } catch { return default(T); } }
    }

    // ================================================================ the stand-in (--snap, the tests, the app in test mode)
    public class FakeAudio : IAudio
    {
        public readonly List<AudioEndpoint> List = new List<AudioEndpoint>();
        public readonly Dictionary<string, string> Defaults = new Dictionary<string, string>();   // "<flow>:<role>" -> id
        public readonly HashSet<string> MutedIds = new HashSet<string>();
        public readonly List<string> Did = new List<string>();
        public bool ConnectWorks = true, ConnectTakes = true, SetDefaultWorks = true;
        public FakeAudio() { }
        // a PC with speakers, a microphone and (optionally) a paired phone's hands-free link
        public static FakeAudio Pc(string phone, bool connected)
        {
            var f = new FakeAudio();
            f.List.Add(new AudioEndpoint { Id = "spk", Name = "Speakers (Made-up Audio)", Flow = "render", State = "active", TopoId = "{2}.\\\\?\\hdaudio#made-up" });
            f.List.Add(new AudioEndpoint { Id = "mic", Name = "Microphone (Made-up USB Mic)", Flow = "capture", State = "active", TopoId = "{2}.\\\\?\\usb#made-up" });
            if (phone != null) f.AddPhone(phone, connected);
            f.Defaults["render:console"] = "spk"; f.Defaults["render:comms"] = "spk"; f.Defaults["capture:console"] = "mic"; f.Defaults["capture:comms"] = "mic";
            return f;
        }
        public void AddPhone(string phone, bool connected)
        {
            var k = new string(phone.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
            List.Add(new AudioEndpoint { Id = "hf-r-" + k, Name = "Headset (" + phone + " Hands-Free AG Audio)", Flow = "render", State = connected ? "active" : "unplugged", TopoId = "{2}.\\\\?\\bthhfenum#bthhfpaudio#" + k });
            List.Add(new AudioEndpoint { Id = "hf-c-" + k, Name = "Headset (" + phone + " Hands-Free AG Audio)", Flow = "capture", State = connected ? "active" : "unplugged", TopoId = "{2}.\\\\?\\bthhfenum#bthhfpaudio#" + k });
        }
        void SetState(string renderId, string state)
        {
            var r = List.FirstOrDefault(e => e.Id == renderId); if (r == null) return;
            foreach (var e in List.Where(x => x.TopoId == r.TopoId)) e.State = state;
        }
        public List<AudioEndpoint> Endpoints() { return List.Select(e => new AudioEndpoint { Id = e.Id, Name = e.Name, Flow = e.Flow, State = e.State, TopoId = e.TopoId }).ToList(); }
        public string DefaultId(string flow, string role) { string v; return Defaults.TryGetValue(flow + ":" + role, out v) ? v : null; }
        public bool SetDefaultComms(string id)
        {
            Did.Add("default " + id); if (!SetDefaultWorks) return false;
            var e = List.FirstOrDefault(x => x.Id == id); if (e == null) return false;
            Defaults[e.Flow + ":comms"] = id; return true;
        }
        public bool Connect(string id) { Did.Add("connect " + id); if (!ConnectWorks) return false; if (ConnectTakes) SetState(id, "active"); return true; }
        public bool Disconnect(string id) { Did.Add("disconnect " + id); SetState(id, "unplugged"); return true; }
        public bool? Muted(string id) { return MutedIds.Contains(id); }
        public bool SetMute(string id, bool mute) { Did.Add((mute ? "mute " : "unmute ") + id); if (mute) MutedIds.Add(id); else MutedIds.Remove(id); return true; }
        public bool OpenSettings(string page) { Did.Add("settings " + page); return true; }
    }

    // ================================================================ the real one: Core Audio (MMDevice), IKsControl, IPolicyConfig
    public class WinAudio : IAudio
    {
        public List<AudioEndpoint> Endpoints()
        {
            var l = new List<AudioEndpoint>();
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try
            {
                IMMDeviceCollection col; if (en.EnumAudioEndpoints(EDataFlow.All, 0xF, out col) != 0) return l;
                uint n; col.GetCount(out n);
                for (uint i = 0; i < n && i < 200; i++)
                {
                    IMMDevice d; if (col.Item(i, out d) != 0 || d == null) continue;
                    try
                    {
                        string id; d.GetId(out id); int st; d.GetState(out st);
                        var ep = new AudioEndpoint { Id = id, State = st == 1 ? "active" : st == 2 ? "disabled" : st == 4 ? "notpresent" : "unplugged" };
                        var ee = d as IMMEndpoint; int flow; if (ee != null && ee.GetDataFlow(out flow) == 0) ep.Flow = flow == 0 ? "render" : "capture";
                        ep.Name = Prop(d, FriendlyName) ?? id;
                        ep.TopoId = TopoId(d);
                        l.Add(ep);
                    }
                    catch { }
                    finally { Marshal.ReleaseComObject(d); }
                }
                Marshal.ReleaseComObject(col);
            }
            finally { Marshal.ReleaseComObject(en); }
            return l;
        }
        public string DefaultId(string flow, string role)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try
            {
                IMMDevice d; if (en.GetDefaultAudioEndpoint(flow == "render" ? EDataFlow.Render : EDataFlow.Capture, role == "comms" ? ERole.Communications : ERole.Console, out d) != 0 || d == null) return null;
                try { string id; d.GetId(out id); return id; } finally { Marshal.ReleaseComObject(d); }
            }
            finally { Marshal.ReleaseComObject(en); }
        }
        public bool SetDefaultComms(string id)
        {
            var pc = (IPolicyConfig)new PolicyConfigCom();
            try { return pc.SetDefaultEndpoint(id, ERole.Communications) == 0; } finally { Marshal.ReleaseComObject(pc); }
        }
        public bool Connect(string id) { return OneShot(id, 0); }
        public bool Disconnect(string id) { return OneShot(id, 1); }
        public bool? Muted(string id) { var v = Volume(id); if (v == null) return null; try { bool m; return v.GetMute(out m) == 0 ? (bool?)m : null; } finally { Marshal.ReleaseComObject(v); } }
        public bool SetMute(string id, bool mute) { var v = Volume(id); if (v == null) return false; try { var g = Guid.Empty; return v.SetMute(mute, ref g) == 0; } finally { Marshal.ReleaseComObject(v); } }
        public bool OpenSettings(string page)
        {
            var uri = page == "bluetooth" ? "ms-settings:bluetooth" : page == "sound" ? "ms-settings:sound" : null;
            if (uri == null) return false;
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(uri) { UseShellExecute = true }); return true; } catch { return false; }
        }

        // ---- the parts
        static readonly PropertyKey FriendlyName = new PropertyKey(new Guid("a45c254e-df1c-4efd-8020-67d146a850e0"), 14);
        static readonly Guid KsPropSetIdBtAudio = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D");
        static readonly Guid IidDeviceTopology = new Guid("2A07407E-6497-4A18-9787-32F79BD0D98F");
        static readonly Guid IidKsControl = new Guid("28F54685-06FD-11D2-B27A-00A0C9223196");
        static readonly Guid IidEndpointVolume = new Guid("5CDF2C82-841E-4546-9722-0CF74078229A");
        const int ClsCtxAll = 23;
        static IMMDevice Device(string id)
        {
            var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
            try { IMMDevice d; return en.GetDevice(id, out d) == 0 ? d : null; } finally { Marshal.ReleaseComObject(en); }
        }
        static string Prop(IMMDevice d, PropertyKey key)
        {
            IPropertyStore ps; if (d.OpenPropertyStore(0, out ps) != 0 || ps == null) return null;
            try
            {
                var pv = new PropVariant(); var k = key;
                if (ps.GetValue(ref k, out pv) != 0) return null;
                try { return pv.vt == 31 && pv.p != IntPtr.Zero ? Marshal.PtrToStringUni(pv.p) : null; } finally { PropVariantClear(ref pv); }
            }
            finally { Marshal.ReleaseComObject(ps); }
        }
        // the KS filter's device id the endpoint's connector 0 is connected to ("...bthhfenum#..." for a Bluetooth hands-free device)
        static string TopoId(IMMDevice d)
        {
            object o; var iid = IidDeviceTopology;
            if (d.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o) != 0 || o == null) return null;
            var t = (IDeviceTopology)o; IConnector c = null;
            try { if (t.GetConnector(0, out c) != 0 || c == null) return null; string id; return c.GetDeviceIdConnectedTo(out id) == 0 ? id : null; }
            catch { return null; }
            finally { if (c != null) Marshal.ReleaseComObject(c); Marshal.ReleaseComObject(t); }
        }
        // KSPROPERTY_ONESHOT_RECONNECT (0) / _DISCONNECT (1), a GET with no data, on the KS filter behind the endpoint
        static bool OneShot(string id, uint which)
        {
            var d = Device(id); if (d == null) return false;
            object o = null; IConnector c = null, to = null; object ks = null;
            try
            {
                var iid = IidDeviceTopology; if (d.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o) != 0 || o == null) return false;
                var t = (IDeviceTopology)o;
                if (t.GetConnector(0, out c) != 0 || c == null) return false;
                if (c.GetConnectedTo(out to) != 0 || to == null) return false;
                var part = to as IPart; if (part == null) return false;
                var kid = IidKsControl; if (part.Activate(ClsCtxAll, ref kid, out ks) != 0 || ks == null) return false;
                var p = new KsProperty { Set = KsPropSetIdBtAudio, Id = which, Flags = 1 };   // KSPROPERTY_TYPE_GET
                uint got; return ((IKsControl)ks).KsProperty(ref p, (uint)Marshal.SizeOf(typeof(KsProperty)), IntPtr.Zero, 0, out got) == 0;
            }
            catch { return false; }
            finally { if (ks != null) Marshal.ReleaseComObject(ks); if (to != null) Marshal.ReleaseComObject(to); if (c != null) Marshal.ReleaseComObject(c); if (o != null) Marshal.ReleaseComObject(o); Marshal.ReleaseComObject(d); }
        }
        static IAudioEndpointVolume Volume(string id)
        {
            var d = Device(id); if (d == null) return null;
            try { object o; var iid = IidEndpointVolume; return d.Activate(ref iid, ClsCtxAll, IntPtr.Zero, out o) == 0 ? o as IAudioEndpointVolume : null; }
            catch { return null; }
            finally { Marshal.ReleaseComObject(d); }
        }

        // ---- COM declarations (Windows SDK mmdeviceapi.h, devicetopology.h, ks.h, endpointvolume.h; IPolicyConfig as Sound settings uses it)
        enum EDataFlow { Render = 0, Capture = 1, All = 2 }
        enum ERole { Console = 0, Multimedia = 1, Communications = 2 }
        [StructLayout(LayoutKind.Sequential)] struct PropertyKey { public Guid fmtid; public int pid; public PropertyKey(Guid g, int p) { fmtid = g; pid = p; } }
        [StructLayout(LayoutKind.Sequential)] struct PropVariant { public ushort vt; public ushort r1, r2, r3; public IntPtr p; public IntPtr p2; }
        [StructLayout(LayoutKind.Sequential)] struct KsProperty { public Guid Set; public uint Id; public uint Flags; }
        [DllImport("ole32.dll")] static extern int PropVariantClear(ref PropVariant pv);
        [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] class MMDeviceEnumeratorCom { }
        [ComImport, Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")] class PolicyConfigCom { }
        [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(EDataFlow flow, int mask, out IMMDeviceCollection devices);
            [PreserveSig] int GetDefaultAudioEndpoint(EDataFlow flow, ERole role, out IMMDevice device);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
        }
        [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDeviceCollection { [PreserveSig] int GetCount(out uint n); [PreserveSig] int Item(uint i, out IMMDevice d); }
        [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
            [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetState(out int state);
        }
        [ComImport, Guid("1BE09788-6894-4089-8586-9A2A6C265AC5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IMMEndpoint { [PreserveSig] int GetDataFlow(out int flow); }
        [ComImport, Guid("886d8eeb-8cf2-4446-8d02-cdba1dbdcf99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPropertyStore
        {
            [PreserveSig] int GetCount(out int n);
            [PreserveSig] int GetAt(int i, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant pv);
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant pv);
            [PreserveSig] int Commit();
        }
        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out uint n);
            [PreserveSig] int GetConnector(uint i, out IConnector c);
            [PreserveSig] int GetSubunitCount(out uint n);
            [PreserveSig] int GetSubunit(uint i, [MarshalAs(UnmanagedType.IUnknown)] out object s);
            [PreserveSig] int GetPartById(uint id, out IPart p);
            [PreserveSig] int GetDeviceId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetSignalPath(IPart from, IPart to, bool rejectMixedPaths, [MarshalAs(UnmanagedType.IUnknown)] out object parts);
        }
        [ComImport, Guid("9c2c4058-23f5-41de-877a-df3af236a09e"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IConnector
        {
            [PreserveSig] int GetType(out int type);
            [PreserveSig] int GetDataFlow(out int flow);
            [PreserveSig] int ConnectTo(IConnector to);
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected(out bool connected);
            [PreserveSig] int GetConnectedTo(out IConnector to);
            [PreserveSig] int GetConnectorIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }
        [ComImport, Guid("AE2DE0E4-5BCA-4F2D-AA46-5D13F8FDB3A9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPart
        {
            [PreserveSig] int GetName([MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetLocalId(out uint id);
            [PreserveSig] int GetGlobalId([MarshalAs(UnmanagedType.LPWStr)] out string id);
            [PreserveSig] int GetPartType(out int type);
            [PreserveSig] int GetSubType(out Guid sub);
            [PreserveSig] int GetControlInterfaceCount(out uint n);
            [PreserveSig] int GetControlInterface(uint i, [MarshalAs(UnmanagedType.IUnknown)] out object c);
            [PreserveSig] int EnumPartsIncoming([MarshalAs(UnmanagedType.IUnknown)] out object parts);
            [PreserveSig] int EnumPartsOutgoing([MarshalAs(UnmanagedType.IUnknown)] out object parts);
            [PreserveSig] int GetTopologyObject(out IDeviceTopology t);
            [PreserveSig] int Activate(int clsCtx, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object o);
            [PreserveSig] int RegisterControlChangeCallback(ref Guid iid, IntPtr cb);
            [PreserveSig] int UnregisterControlChangeCallback(IntPtr cb);
        }
        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IKsControl
        {
            [PreserveSig] int KsProperty(ref KsProperty property, uint propertyLength, IntPtr data, uint dataLength, out uint returned);
            [PreserveSig] int KsMethod(IntPtr method, uint methodLength, IntPtr data, uint dataLength, out uint returned);
            [PreserveSig] int KsEvent(IntPtr ev, uint eventLength, IntPtr data, uint dataLength, out uint returned);
        }
        [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IAudioEndpointVolume
        {
            [PreserveSig] int RegisterControlChangeNotify(IntPtr n);
            [PreserveSig] int UnregisterControlChangeNotify(IntPtr n);
            [PreserveSig] int GetChannelCount(out uint n);
            [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid ctx);
            [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid ctx);
            [PreserveSig] int GetMasterVolumeLevel(out float db);
            [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
            [PreserveSig] int SetChannelVolumeLevel(uint ch, float db, ref Guid ctx);
            [PreserveSig] int SetChannelVolumeLevelScalar(uint ch, float level, ref Guid ctx);
            [PreserveSig] int GetChannelVolumeLevel(uint ch, out float db);
            [PreserveSig] int GetChannelVolumeLevelScalar(uint ch, out float level);
            [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid ctx);
            [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
        }
        // IPolicyConfig (Windows 7 and newer): the first ten methods aren't used here, but their places in the table are kept
        [ComImport, Guid("f8679f50-850a-41cf-9c72-430f290290c8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IPolicyConfig
        {
            [PreserveSig] int GetMixFormat(); [PreserveSig] int GetDeviceFormat(); [PreserveSig] int ResetDeviceFormat(); [PreserveSig] int SetDeviceFormat();
            [PreserveSig] int GetProcessingPeriod(); [PreserveSig] int SetProcessingPeriod(); [PreserveSig] int GetShareMode(); [PreserveSig] int SetShareMode();
            [PreserveSig] int GetPropertyValue(); [PreserveSig] int SetPropertyValue();
            [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string id, ERole role);
            [PreserveSig] int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string id, [MarshalAs(UnmanagedType.Bool)] bool visible);
        }
    }
}
