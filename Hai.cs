// Hai for Windows: say a command in Iraqi Arabic. Speech is understood on this computer (whisper.cpp), nothing is sent out.
// Written for the C# 5 compiler that every Windows 10/11 already has, so install.ps1 needs no developer tools.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;

class App { public string Name; public string Id; }
class Order { public string Do; public string Text = ""; }

/// What the words mean. No Windows calls here, so --test covers it.
static class Words
{
    public const string Hint = "أوامر للحاسبة: افتح كروم، سد البرنامج، صغّر، كبّر، بدّل النافذة، انزل، اصعد، ارجع، حدّث الصفحة، وقف الفيديو، شغل الفيديو، علّي الصوت، نصّي الصوت، اكتب شلونك.";

    // nothing here deletes, sends, or turns the computer off
    static readonly Dictionary<string, string[]> orders = new Dictionary<string, string[]> {
        { "close", new[] { "سد البرنامج", "سد النافذة", "سد التطبيق", "اغلق البرنامج", "اغلق النافذة" } },
        { "minimize", new[] { "صغر", "صغر النافذة", "صغر البرنامج" } },
        { "maximize", new[] { "كبر", "كبر النافذة", "كبر البرنامج" } },
        { "switch", new[] { "بدل النافذة", "بدل البرنامج", "النافذة الثانية", "البرنامج الثاني" } },
        { "desktop", new[] { "سطح المكتب", "الشاشة الرئيسية", "الرئيسية" } },
        { "down", new[] { "انزل", "نزل", "انزل جوه" } },
        { "up", new[] { "اصعد", "صعد", "اصعد فوك" } },
        { "back", new[] { "ارجع", "رجوع", "الصفحة السابقة" } },
        { "refresh", new[] { "حدث الصفحة", "تحديث", "حدث" } },
        { "play", new[] { "وقف الفيديو", "شغل الفيديو", "وقف الاغنية", "شغل الاغنية", "شغل", "كمل الفيديو" } },
        { "louder", new[] { "علي الصوت", "ارفع الصوت", "صعد الصوت" } },
        { "quieter", new[] { "نصي الصوت", "نزل الصوت", "خفض الصوت" } },
        { "mute", new[] { "اكتم الصوت", "سد الصوت", "طفي الصوت" } },
        { "stop", new[] { "وقف", "كافي", "خلص", "لا تسمع", "سد المايك" } },
    };
    // sound like the ones above and must not become them
    static readonly string[] never = { "حذف", "احذف", "امسح", "ارسل", "دز", "اتصل", "نعم", "سد", "افتح", "اطفي الحاسبة", "طفي الحاسبة", "سد الحاسبة" };

    // how people say an app -> part of its name in the Start menu; "|" separates alternatives
    static readonly Dictionary<string, string> known = new Dictionary<string, string> {
        { "كروم", "google chrome" }, { "جوجل كروم", "google chrome" }, { "ايدج", "microsoft edge" }, { "فايرفوكس", "firefox" },
        { "واتساب", "whatsapp" }, { "تليجرام", "telegram" }, { "تليكرام", "telegram" }, { "ديسكورد", "discord" }, { "زوم", "zoom" }, { "تيمز", "teams" },
        { "وورد", "word" }, { "اكسل", "excel" }, { "بوربوينت", "powerpoint" }, { "اوتلوك", "outlook" },
        { "يوتيوب", "youtube" }, { "سبوتيفاي", "spotify" }, { "ستيم", "steam" }, { "فوتوشوب", "photoshop" }, { "كلود", "claude" },
        { "حاسبة", "calculator|الحاسبة" }, { "مفكرة", "notepad|المفكرة" }, { "رسام", "paint|الرسام" }, { "كاميرا", "camera|الكاميرا" },
        { "صور", "photos|الصور" }, { "اعدادات", "settings|الإعدادات" }, { "متجر", "microsoft store" }, { "ملفات", "file explorer|مستكشف الملفات" },
        { "فيجوال ستوديو كود", "visual studio code" }, { "كيت هاب", "github desktop" },
    };

    public static string Key(string s)
    {
        s = Regex.Replace(s.ToLowerInvariant(), "[\u064B-\u065F\u0670\u0640]", "");
        s = Regex.Replace(s, "[أإآ]", "ا").Replace('ة', 'ه').Replace('ى', 'ي').Replace('گ', 'ك').Replace('چ', 'ج');
        s = Regex.Replace(s, @"[^\p{L}\p{N}]+", " ").Trim();
        return Regex.Replace(s, @"(^| )ال(?=\p{L}{3})", "$1");
    }

    /// Letters to change, add or drop.
    static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (int i = 0; i < a.Length; i++)
        {
            var next = new int[b.Length + 1];
            next[0] = i + 1;
            for (int j = 0; j < b.Length; j++) next[j + 1] = Math.Min(Math.Min(next[j] + 1, row[j + 1] + 1), row[j] + (a[i] == b[j] ? 0 : 1));
            row = next;
        }
        return row[b.Length];
    }
    static bool Near(string heard, string want) { return Distance(heard, want) <= want.Length / 4; }

    static readonly Regex write = new Regex(@"^\s*[اأإ]?كتب(?:ي|لي)?(?:[\s:،,.]+(.*))?$", RegexOptions.Singleline);

    /// Null when it is not a command we know.
    public static Order Understand(string said, List<App> apps)
    {
        var text = write.Match(said);
        if (text.Success)
        {
            // one line only: a line break could send a message or run a command
            var words = Regex.Replace(text.Groups[1].Value, @"[\p{C}\s]+", " ").Trim();
            return words == "" ? null : new Order { Do = "write", Text = words };
        }
        var key = Key(said);
        if (key == "") return null;
        var open = Regex.Match(key, "^(?:افتح|افتحلي|شغل|شغللي) (.+)$");
        if (open.Success)
        {
            var app = Find(open.Groups[1].Value, apps);
            if (app != null) return new Order { Do = "open", Text = app.Id };
        }
        string best = null; int least = int.MaxValue; int length = 0;
        foreach (var w in never) { int d = Distance(key, Key(w)); if (d < least) { least = d; best = null; length = Key(w).Length; } }
        foreach (var o in orders) foreach (var w in o.Value) { int d = Distance(key, Key(w)); if (d < least) { least = d; best = o.Key; length = Key(w).Length; } }
        return best != null && least <= length / 4 ? new Order { Do = best } : null;
    }

    static App Find(string name, List<App> apps)
    {
        var usable = apps.Where(a => !Regex.IsMatch(a.Name, "uninstall|إزالة", RegexOptions.IgnoreCase)).ToList();
        foreach (var k in known.Where(k => Near(name, k.Key)).OrderBy(k => Distance(name, k.Key)))
            foreach (var part in k.Value.Split('|'))
            {
                var hit = usable.Where(a => a.Name.ToLowerInvariant().Contains(part)).OrderBy(a => a.Name.Length).FirstOrDefault();
                if (hit != null) return hit;
            }
        return usable.Where(a => Key(a.Name) != "" && Near(name, Key(a.Name))).OrderBy(a => Distance(name, Key(a.Name))).FirstOrDefault();
    }

    public static int Test()
    {
        var apps = new List<App> { new App { Name = "Uninstall Google Chrome", Id = "bad" }, new App { Name = "Google Chrome", Id = "chrome" }, new App { Name = "الحاسبة", Id = "calc" }, new App { Name = "Steam", Id = "steam" } };
        var cases = new[] {
            "انزل.=down", "أصعد=up", "أرجع=back", "حديث الصفحه=refresh", "وقف الفيديو=play", "وقف=stop", "سد البرنامج=close", "صغّر=minimize", "كبّر=maximize",
            "بدّل النافذة=switch", "علّي الصوت=louder", "نصّي الصوت=quieter", "افتح كروم=open:chrome", "افتح الكروم=open:chrome", "افتح الحاسبة=open:calc", "افتح steam=open:steam",
            "اكتب شلونك اليوم؟=write:شلونك اليوم؟", "اكتب سطر\nثاني=write:سطر ثاني",
            "حذف=", "ارسل=", "احذف الملف=", "اطفي الحاسبة=", "سد الحاسبة=", "افتح=", "اكتب=", "شكرا للمشاهدة=", "=", "افتح برنامج ما موجود=",
        };
        int bad = 0;
        foreach (var c in cases)
        {
            int at = c.LastIndexOf('=');
            var o = Understand(c.Substring(0, at), apps);
            var got = o == null ? "" : o.Text == "" ? o.Do : o.Do + ":" + o.Text;
            if (got != c.Substring(at + 1)) { bad++; Program.Print("FAIL " + c + " -> " + got); }
        }
        Program.Print(bad == 0 ? "ok " + cases.Length : bad + " failed");
        return bad;
    }
}

/// Doing it: keys, windows, apps.
static class Pc
{
    [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr w, StringBuilder name, int max);
    [DllImport("user32.dll")] static extern bool PostMessage(IntPtr w, uint message, IntPtr a, IntPtr b);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(IntPtr w, int how);
    [DllImport("user32.dll", SetLastError = true)] static extern uint SendInput(uint n, Input[] all, int size);
    [StructLayout(LayoutKind.Explicit, Size = 40)] struct Input { [FieldOffset(0)] public uint Type; [FieldOffset(8)] public Key Key; }
    [StructLayout(LayoutKind.Explicit, Size = 32)] struct Key { [FieldOffset(0)] public ushort Code; [FieldOffset(2)] public ushort Scan; [FieldOffset(4)] public uint Flags; }

    static bool Send(IEnumerable<Key> keys) { var all = keys.Select(k => new Input { Type = 1, Key = k }).ToArray(); return SendInput((uint)all.Length, all, Marshal.SizeOf(typeof(Input))) == all.Length; }
    static bool Press(params ushort[] keys)
    {
        return Send(keys.Select(k => new Key { Code = k, Flags = Extended(k) }).Concat(keys.Reverse().Select(k => new Key { Code = k, Flags = 2 | Extended(k) })));
    }
    static uint Extended(ushort k) { return k >= 0x21 && k <= 0x28 || k == 0x5B || k >= 0xA6 && k <= 0xB7 ? 1u : 0u; }
    static bool Write(string text) { return Send(text.SelectMany(c => new[] { new Key { Scan = c, Flags = 4 }, new Key { Scan = c, Flags = 6 } })); }

    /// The window in front, or zero for the desktop and taskbar: closing those asks to shut Windows down.
    static IntPtr Front()
    {
        var w = GetForegroundWindow(); var name = new StringBuilder(100); GetClassName(w, name, 100);
        return new[] { "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd" }.Contains(name.ToString()) ? IntPtr.Zero : w;
    }

    /// What to show, or null if it did not work.
    public static string Do(Order o)
    {
        bool ok = true;
        switch (o.Do)
        {
            case "open": Process.Start("explorer.exe", "\"shell:AppsFolder\\" + o.Text + "\""); break;
            case "write": ok = Write(o.Text); break;
            case "close": case "minimize": case "maximize":
                var w = Front();
                if (w == IntPtr.Zero) return "ماكو نافذة مفتوحة";
                ok = o.Do == "close" ? PostMessage(w, 0x10, IntPtr.Zero, IntPtr.Zero) : ShowWindowAsync(w, o.Do == "minimize" ? 6 : 3); // WM_CLOSE: the app still asks to save
                break;
            case "switch": ok = Press(0x12, 0x09); break;
            case "desktop": ok = Press(0x5B, 0x44); break;
            case "down": ok = Press(0x22); break;
            case "up": ok = Press(0x21); break;
            case "back": ok = Press(0x12, 0x25); break;
            case "refresh": ok = Press(0x74); break;
            case "play": ok = Press(0xB3); break; // shortcut: one key for play and pause, so it flips whatever is on now
            case "mute": ok = Press(0xAD); break;
            case "louder": case "quieter": for (int i = 0; i < 5; i++) ok &= Press((ushort)(o.Do == "louder" ? 0xAF : 0xAE)); break;
        }
        return ok ? "تم ✓" : null;
    }

    public static List<App> Apps()
    {
        var all = new List<App>();
        var thread = new Thread(() =>
        {
            try
            {
                dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("Shell.Application"));
                foreach (dynamic item in shell.NameSpace("shell:AppsFolder").Items()) all.Add(new App { Name = (string)item.Name, Id = (string)item.Path });
            }
            catch (Exception e) { Program.Log("apps: " + e.Message); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start(); thread.Join();
        return all;
    }
}

/// The default microphone, 16 kHz, 16 bit, one channel, in 100 ms pieces.
class Microphone : IDisposable
{
    [StructLayout(LayoutKind.Sequential, Pack = 1)] struct Format { public short Tag, Channels; public int Rate, Bytes; public short Block, Bits, Extra; }
    [StructLayout(LayoutKind.Sequential)] struct Header { public IntPtr Data; public int Length, Recorded; public IntPtr User; public int Flags, Loops; public IntPtr Next, Reserved; }
    [DllImport("winmm.dll")] static extern int waveInOpen(out IntPtr h, int device, ref Format f, IntPtr callback, IntPtr user, int flags);
    [DllImport("winmm.dll")] static extern int waveInPrepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInUnprepareHeader(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInAddBuffer(IntPtr h, IntPtr header, int size);
    [DllImport("winmm.dll")] static extern int waveInStart(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInReset(IntPtr h);
    [DllImport("winmm.dll")] static extern int waveInClose(IntPtr h);

    const int Bytes = 3200, Count = 8;
    static readonly int size = Marshal.SizeOf(typeof(Header));
    readonly AutoResetEvent ready = new AutoResetEvent(false);
    readonly IntPtr[] headers = new IntPtr[Count];
    IntPtr handle; int next;

    public Microphone()
    {
        var f = new Format { Tag = 1, Channels = 1, Rate = 16000, Bytes = 32000, Block = 2, Bits = 16 };
        int error = waveInOpen(out handle, -1, ref f, ready.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, 0x50000);
        if (error != 0) throw new IOException("microphone " + error);
        for (int i = 0; i < Count; i++)
        {
            headers[i] = Marshal.AllocHGlobal(size);
            Marshal.StructureToPtr(new Header { Data = Marshal.AllocHGlobal(Bytes), Length = Bytes }, headers[i], false);
            waveInPrepareHeader(handle, headers[i], size);
            waveInAddBuffer(handle, headers[i], size);
        }
        waveInStart(handle);
    }

    public short[] Read()
    {
        while (true)
        {
            var h = (Header)Marshal.PtrToStructure(headers[next], typeof(Header));
            if ((h.Flags & 1) != 0) // WHDR_DONE
            {
                var piece = new short[h.Recorded / 2];
                Marshal.Copy(h.Data, piece, 0, piece.Length);
                waveInAddBuffer(handle, headers[next], size);
                next = (next + 1) % Count;
                return piece;
            }
            if (!ready.WaitOne(3000)) throw new IOException("microphone stopped");
        }
    }

    public void Dispose()
    {
        waveInReset(handle);
        foreach (var p in headers)
        {
            waveInUnprepareHeader(handle, p, size);
            Marshal.FreeHGlobal(((Header)Marshal.PtrToStructure(p, typeof(Header))).Data);
            Marshal.FreeHGlobal(p);
        }
        waveInClose(handle);
        ready.Dispose();
    }
}

/// Knows when a spoken sentence is over. The same rules as Sentence in the Android app.
class Sentence
{
    readonly Queue<short[]> kept = new Queue<short[]>();
    double floor = double.MaxValue; int loud, quiet;
    public bool Spoke;

    public bool Add(short[] piece)
    {
        double level = Math.Sqrt(piece.Sum(s => (double)s * s) / Math.Max(piece.Length, 1));
        floor = Math.Min(floor * 1.02 + 1, level);
        bool voice = level > Math.Max(floor * 2.5, 120);
        kept.Enqueue(piece);
        loud = voice ? loud + 1 : 0;
        quiet = voice ? 0 : quiet + 1;
        if (loud >= 2) Spoke = true;
        if (!Spoke && kept.Count > 6) kept.Dequeue();
        return Spoke && (quiet >= 8 || kept.Count >= 85);
    }

    /// A WAV file with half a second of silence on both sides, which short words need.
    public byte[] Wav()
    {
        var all = new short[8000].Concat(kept.SelectMany(p => p)).Concat(new short[8000]).ToArray();
        var stream = new MemoryStream(); var w = new BinaryWriter(stream);
        w.Write(Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + all.Length * 2); w.Write(Encoding.ASCII.GetBytes("WAVEfmt ")); w.Write(16);
        w.Write((short)1); w.Write((short)1); w.Write(16000); w.Write(32000); w.Write((short)2); w.Write((short)16);
        w.Write(Encoding.ASCII.GetBytes("data")); w.Write(all.Length * 2);
        foreach (var s in all) w.Write(s);
        return stream.ToArray();
    }
}

/// whisper.cpp's own server, reachable only from this computer. It ends together with Hai.
class Engine : IDisposable
{
    [DllImport("kernel32.dll")] static extern IntPtr CreateJobObject(IntPtr a, IntPtr name);
    [DllImport("kernel32.dll")] static extern bool SetInformationJobObject(IntPtr job, int kind, byte[] info, int size);
    [DllImport("kernel32.dll")] static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);

    readonly Process server; readonly string url;

    public Engine(string folder)
    {
        var free = new TcpListener(IPAddress.Loopback, 0); free.Start(); int port = ((IPEndPoint)free.LocalEndpoint).Port; free.Stop();
        url = "http://127.0.0.1:" + port + "/inference";
        int threads = Math.Max(2, Math.Min(8, Environment.ProcessorCount / 2));
        server = Process.Start(new ProcessStartInfo(System.IO.Path.Combine(folder, @"engine\whisper-server.exe"),
            "-m \"" + System.IO.Path.Combine(folder, @"engine\model.bin") + "\" -l ar -ac 512 -t " + threads + " --host 127.0.0.1 --port " + port) { UseShellExecute = false, CreateNoWindow = true });
        var limits = new byte[144]; limits[17] = 0x20; // JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE: no server left behind, even after a crash
        var job = CreateJobObject(IntPtr.Zero, IntPtr.Zero);
        SetInformationJobObject(job, 9, limits, limits.Length);
        AssignProcessToJobObject(job, server.Handle);
        for (int i = 0; ; i++)
        {
            try { using (var c = new TcpClient()) c.Connect(IPAddress.Loopback, port); return; }
            catch (SocketException) { if (server.HasExited || i > 100) throw new IOException("the speech engine did not start"); Thread.Sleep(200); }
        }
    }

    public string Hear(byte[] wav)
    {
        const string line = "----hai-voice-part";
        var body = new MemoryStream();
        Action<string> put = s => { var b = Encoding.UTF8.GetBytes(s); body.Write(b, 0, b.Length); };
        foreach (var f in new[] { "language=ar", "temperature=0.0", "temperature_inc=0.0", "response_format=text", "prompt=" + Words.Hint })
            put("--" + line + "\r\nContent-Disposition: form-data; name=\"" + f.Split('=')[0] + "\"\r\n\r\n" + f.Substring(f.IndexOf('=') + 1) + "\r\n");
        put("--" + line + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"a.wav\"\r\nContent-Type: audio/wav\r\n\r\n");
        body.Write(wav, 0, wav.Length);
        put("\r\n--" + line + "--\r\n");
        var ask = (HttpWebRequest)WebRequest.Create(url);
        ask.Method = "POST"; ask.Proxy = null; ask.Timeout = 30000; ask.ContentType = "multipart/form-data; boundary=" + line;
        using (var to = ask.GetRequestStream()) body.WriteTo(to);
        using (var answer = ask.GetResponse()) using (var from = new StreamReader(answer.GetResponseStream(), Encoding.UTF8)) return from.ReadToEnd().Trim();
    }

    public void Dispose() { try { server.Kill(); } catch (InvalidOperationException) { } }
}

/// The floating face. It never takes the focus, so typing and closing reach the window the user works in.
class Face : Window
{
    [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr w, int what);
    [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr w, int what, int value);
    [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr w, int id, uint with, uint key);

    readonly TextBlock text = new TextBlock { Foreground = Brushes.White, FontSize = 16, TextWrapping = TextWrapping.Wrap, MaxWidth = 260, FlowDirection = FlowDirection.RightToLeft };
    readonly Border bubble; readonly Ellipse body;
    readonly List<App> apps = new List<App>();
    Engine engine; volatile bool listening; int session;
    Point down; bool dragged;

    public Face()
    {
        Title = "Hai"; WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent; Topmost = true; ShowInTaskbar = false; ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight; ResizeMode = ResizeMode.NoResize;
        body = new Ellipse { Width = 84, Height = 84 };
        var face = new Canvas { Width = 84, Height = 84, Cursor = System.Windows.Input.Cursors.Hand };
        face.Children.Add(body);
        foreach (int x in new[] { 18, 46 })
        {
            Put(face, new Ellipse { Width = 20, Height = 24, Fill = Brushes.White }, x, 26);
            Put(face, new Ellipse { Width = 14, Height = 18, Fill = new SolidColorBrush(Color.FromRgb(28, 18, 64)) }, x + 3, 30);
            Put(face, new Ellipse { Width = 6, Height = 6, Fill = Brushes.White }, x + 9, 32);
        }
        Put(face, new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 Q7,8 14,0"), Stroke = Brushes.White, StrokeThickness = 2.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }, 35, 58);
        System.Windows.Automation.AutomationProperties.SetName(this, "Hai");
        bubble = new Border { Background = new SolidColorBrush(Color.FromArgb(235, 58, 46, 94)), CornerRadius = new CornerRadius(14), Padding = new Thickness(14, 8, 14, 8), Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Child = text };
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(6) };
        row.Children.Add(bubble); row.Children.Add(face);
        Content = row;
        Paint(false);

        var menu = new ContextMenu { FlowDirection = FlowDirection.RightToLeft };
        var help = new MenuItem { Header = "شنو أگدر أگول؟" };
        help.Click += delegate { MessageBox.Show("افتح كروم (أو أي برنامج)\nسد البرنامج، صغّر، كبّر، بدّل النافذة، سطح المكتب\nانزل، اصعد، ارجع، حدّث الصفحة\nوقف الفيديو، شغل الفيديو\nعلّي الصوت، نصّي الصوت، اكتم الصوت\nاكتب … (وينكتب بالمكان المفتوح)\nوقف (حتى يبطّل يسمع)\n\nالبداية: اضغط الوجه أو Ctrl+Alt+H", "Hai", MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign); };
        var exit = new MenuItem { Header = "خروج" };
        exit.Click += delegate { Close(); };
        menu.Items.Add(help); menu.Items.Add(exit);
        ContextMenu = menu;

        face.MouseLeftButtonDown += (s, e) => { down = e.GetPosition(this); dragged = false; face.CaptureMouse(); };
        face.MouseMove += (s, e) =>
        {
            if (!face.IsMouseCaptured) return;
            var move = e.GetPosition(this) - down;
            if (!dragged && move.Length < 6) return;
            dragged = true; Left += move.X; Top += move.Y;
        };
        face.MouseLeftButtonUp += delegate { face.ReleaseMouseCapture(); if (!dragged) Toggle(); };
        SizeChanged += (s, e) => { if (e.PreviousSize.Width > 0) Left -= e.NewSize.Width - e.PreviousSize.Width; }; // the bubble grows to the left, the face stays
        Closed += delegate { listening = false; if (engine != null) engine.Dispose(); };
        SourceInitialized += delegate
        {
            var h = new WindowInteropHelper(this).Handle;
            SetWindowLong(h, -20, GetWindowLong(h, -20) | 0x08000000 | 0x80); // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
            HwndSource.FromHwnd(h).AddHook((IntPtr w, int m, IntPtr a, IntPtr b, ref bool handled) => { if (m == 0x312) { Toggle(); handled = true; } return IntPtr.Zero; });
            if (!RegisterHotKey(h, 1, 0x4003, 0x48)) Program.Log("Ctrl+Alt+H is taken by another program");
        };
        Loaded += delegate
        {
            Left = SystemParameters.WorkArea.Right - ActualWidth - 16; Top = SystemParameters.WorkArea.Bottom - ActualHeight - 16;
            Say("لحظة، أتجهز…");
            new Thread(Prepare) { IsBackground = true }.Start();
        };
    }

    static void Put(Canvas on, UIElement what, double x, double y) { Canvas.SetLeft(what, x); Canvas.SetTop(what, y); on.Children.Add(what); }

    void Paint(bool on)
    {
        body.Fill = on ? new LinearGradientBrush(Color.FromRgb(20, 190, 90), Color.FromRgb(225, 80, 90), 0) : new LinearGradientBrush(Color.FromRgb(82, 38, 255), Color.FromRgb(140, 110, 255), 45);
    }

    void Say(string words) { Dispatcher.BeginInvoke(new Action(() => { text.Text = words; bubble.Visibility = words == "" ? Visibility.Collapsed : Visibility.Visible; })); }

    void Prepare()
    {
        try
        {
            apps.AddRange(Pc.Apps());
            engine = new Engine(AppDomain.CurrentDomain.BaseDirectory);
            Say("جاهز. اضغط الوجه أو Ctrl+Alt+H");
        }
        catch (Exception e) { Program.Log(e.ToString()); Say("ما گدرت أشتغل. أعد التثبيت بملف install.ps1"); }
    }

    void Toggle()
    {
        if (engine == null) return;
        if (listening) { listening = false; Paint(false); Say(""); return; }
        listening = true; Paint(true); Say("أسمعك…");
        int mine = ++session;
        new Thread(() => Listen(mine)) { IsBackground = true }.Start();
    }

    bool On(int mine) { return listening && mine == session; }

    void Listen(int mine)
    {
        string last = "";
        try
        {
            var until = DateTime.UtcNow.AddMinutes(1);
            while (On(mine) && DateTime.UtcNow < until)
            {
                var sentence = new Sentence();
                using (var mic = new Microphone())
                    while (On(mine) && !sentence.Add(mic.Read())) if (!sentence.Spoke && DateTime.UtcNow > until) break;
                if (!On(mine) || !sentence.Spoke) continue;
                var said = engine.Hear(sentence.Wav());
                if (!On(mine)) return;
                var order = Words.Understand(said, apps);
                if (order == null) { Say((said == "" ? "" : "ما أعرف: «" + (said.Length > 60 ? said.Substring(0, 60) + "…" : said) + "»\n") + "أسمعك…"); continue; }
                if (order.Do == "stop") break;
                Say((Pc.Do(order) ?? "ما گدرت. إذا البرنامج شغال كمسؤول، الويندوز يمنعني") + "\nأسمعك…");
                until = DateTime.UtcNow.AddMinutes(1);
            }
        }
        catch (Exception e) { Program.Log(e.ToString()); last = e is IOException ? "ما گدرت أفتح المايك" : "صار خطأ، جرّب مرة ثانية"; }
        if (mine != session) return;
        listening = false;
        Dispatcher.BeginInvoke(new Action(() => Paint(false)));
        Say(last);
    }
}

static class Program
{
    static readonly string folder = AppDomain.CurrentDomain.BaseDirectory;
    static StreamWriter output;
    public static void Print(string line) { output.WriteLine(line); output.Flush(); }
    /// Problems only, never what was said.
    public static void Log(string line) { try { File.WriteAllText(System.IO.Path.Combine(folder, "error.log"), DateTime.Now + " " + line); } catch (IOException) { } }

    [STAThread] static int Main(string[] args)
    {
        if (args.Length > 0) output = new StreamWriter(Console.OpenStandardOutput(), new UTF8Encoding(false));
        if (args.Length == 1 && args[0] == "--test") return Words.Test();
        if (args.Length == 1 && args[0] == "--apps") { foreach (var a in Pc.Apps()) Print(a.Name); return 0; }
        if (args.Length > 1 && args[0] == "--wav") // what would happen, without doing it
        {
            var apps = Pc.Apps();
            using (var engine = new Engine(folder)) foreach (var f in args.Skip(1))
            {
                var clock = Stopwatch.StartNew(); var said = engine.Hear(File.ReadAllBytes(f)); var o = Words.Understand(said, apps);
                Print(said + " -> " + (o == null ? "-" : o.Do + " " + o.Text) + " (" + clock.ElapsedMilliseconds + " ms)");
            }
            return 0;
        }
        bool first;
        using (var one = new Mutex(true, "HaiWindows", out first)) { if (first) new Application().Run(new Face()); GC.KeepAlive(one); }
        return 0;
    }
}
