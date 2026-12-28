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
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Media.Control;
using Point = System.Windows.Point;
using System.Windows.Shapes;

class App { public string Name; public string Id; }
class Order { public string Do; public string Text = ""; }

/// What the words mean. No Windows calls here, so --test covers it.
static class Words
{
    public const string Hint = "أوامر للحاسبة: هاي هاي، افتح كروم، سد البرنامج، صغّر، كبّر، بدّل النافذة، انزل، اصعد، ارجع، حدّث الصفحة، وقف الفيديو، شغل الفيديو، علّي الصوت، نصّي الصوت، اكتم الصوت، سد المايك، اكتب.";

    // nothing here deletes, sends, or turns the computer off
    // "a/b c/d" means every a or b with every c or d
    static readonly Dictionary<string, string[]> orders = new Dictionary<string, string[]> {
        { "close", new[] { "سد/سكر/اغلق البرنامج/النافذة/التطبيق", "سدها", "سده", "سكرها", "اطلع من البرنامج/التطبيق/النافذة" } },
        { "minimize", new[] { "صغر", "صغرها", "صغره", "صغر/نزل النافذة/البرنامج/التطبيق", "صغر الشاشة", "نزل النافذة/البرنامج جوه" } },
        { "maximize", new[] { "كبر", "كبرها", "كبره", "كبر النافذة/البرنامج/التطبيق/الشاشة" } },
        { "switch", new[] { "بدل/غير النافذة/البرنامج/التطبيق", "النافذة الثانية", "البرنامج الثاني", "روح للبرنامج الثاني", "روح للنافذة الثانية" } },
        { "desktop", new[] { "سطح المكتب", "روح/ارجع/رجعني لسطح المكتب", "الشاشة الرئيسية", "الرئيسية", "روح للرئيسية" } },
        { "down", new[] { "انزل/نزل", "انزل/نزل جوه/ليجوه/الصفحة", "انزل بالصفحة" } },
        { "up", new[] { "اصعد/صعد", "اصعد/صعد فوك/ليفوك/الصفحة", "اصعد بالصفحة" } },
        { "back", new[] { "ارجع/رجعني/رجوع", "ارجع/رجع/رجعني ليورة/وره", "الصفحة السابقة/القبلها", "ارجع/رجع/رجعني للصفحة السابقة/القبلها" } },
        { "refresh", new[] { "حدث/تحديث الصفحة", "تحديث", "سوي تحديث/ريفريش", "ريفريش" } },
        { "pause", new[] { "وقف الفيديو/الاغنية/المقطع/الموسيقى", "وقفه" } },
        { "play", new[] { "شغل/كمل الفيديو/الاغنية/المقطع/الموسيقى", "شغل", "شغله", "كمله" } },
        { "louder", new[] { "علي/ارفع/صعد/زيد الصوت", "علي/ارفع صوت الفيديو", "علي", "عليه" } },
        { "quieter", new[] { "نصي/نزل/خفض/قلل الصوت", "نصي/نزل صوت الفيديو", "نصي", "نصيه" } },
        { "mute", new[] { "اكتم/سد/طفي الصوت", "اكتمه", "بلا صوت" } },
        { "stop", new[] { "وقف", "كافي/خلص/خلاص", "بس كافي/خلاص", "خلص/خلاص كافي" } },
        { "off", new[] { "سد/طفي المايك", "لا تسمع/تسمعني" } },
    };
    // sound like the ones above and must not become them
    static readonly string[] never = { "حذف", "احذف", "امسح", "ارسل", "دز", "اتصل", "نعم", "سد", "افتح", "اطفي الحاسبة", "طفي الحاسبة", "سد الحاسبة", "سد الباب", "سد الشباك", "اكتب", "نسيت", "نسيته", "اطلع من الغرفة", "اطلع من البيت" };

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
        s = Regex.Replace(s, @"(^| )[ال]ل(?=\p{L}{3})", "$1");
        // letters the engine mixes up in Iraqi speech
        const string from = "صطقثذضظ", to = "ستكتددد";
        s = new string(s.Select(c => from.IndexOf(c) < 0 ? c : to[from.IndexOf(c)]).ToArray());
        s = Regex.Replace(s, "(?<= )(?:هاي|هدا|هده) (?=.)", ""); // "this"
        s = Regex.Replace(s, "^(?:(?:يله|هسه|عفيه|رجاء|عيني|بعد) )+|(?: (?:شويه|هسه|عفيه|رجاء|عيني|بعد))+$", "");
        return Regex.Replace(s, "^ا?(فتح|شغل|سد|سكر|سغر|كبر|نزل|سعد|رجع|وكف|بدل|غير|كمل) ?لي(?= |$)", m => (m.Groups[1].Value == "فتح" ? "ا" : "") + m.Groups[1].Value);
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

    static readonly List<KeyValuePair<string, string>> ways = orders.SelectMany(o => o.Value.SelectMany(All).Select(w => new KeyValuePair<string, string>(o.Key, Key(w)))).ToList();
    static IEnumerable<string> All(string pattern)
    {
        IEnumerable<string> all = new[] { "" };
        foreach (var word in pattern.Split(' ')) all = all.SelectMany(start => word.Split('/').Select(w => (start + " " + w).Trim()));
        return all;
    }

    /// The verb decides: "make this window smaller" is one word away from "close this window".
    static bool SameVerb(string heard, string want)
    {
        string h = heard.Split(' ')[0], w = want.Split(' ')[0];
        return Near(h, w) || (h.StartsWith(w) && h.Length <= w.Length + 2);
    }

    static readonly Regex write = new Regex(@"^\s*[اأإ]?كتب(?:ي|لي)?(?:[\s:،,.]+(.*))?$", RegexOptions.Singleline);

    static readonly Regex wake = new Regex(@"(?:^|.*[\s،,.!؟])(?:هاي|هي|يا|هلو)[\s،,.!]+هاي(?:[\s،,.!؟]+(.*))?$", RegexOptions.Singleline);
    /// What follows "هاي هاي", empty if nothing does, null if it was not said.
    public static string AfterWake(string said) { var m = wake.Match(said); return m.Success ? m.Groups[1].Value.Trim() : null; }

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
        var open = Regex.Match(key, "^(?:ا?فتح|شغل) (.+)$");
        if (open.Success)
        {
            var app = Find(open.Groups[1].Value, apps);
            if (app != null) return new Order { Do = "open", Text = app.Id };
        }
        string best = null; int least = int.MaxValue; int length = 0;
        foreach (var w in never) { int d = Distance(key, Key(w)); if (d < least) { least = d; best = null; length = Key(w).Length; } }
        foreach (var w in ways) { int d = Distance(key, w.Value); if (d < least && SameVerb(key, w.Value)) { least = d; best = w.Key; length = w.Value.Length; } }
        if (best != null && least <= length / 4) return new Order { Do = best };
        // one extra bit after the command is a slip; a longer list is the engine reading out the hint, which it does on noise
        var parts = said.Split('،', ',');
        return parts.Length == 2 && Key(parts[0]).Contains(" ") ? Understand(parts[0], apps) : null;
    }

    static App Find(string name, List<App> apps)
    {
        var usable = apps.Where(a => !Regex.IsMatch(a.Name, "uninstall|إزالة", RegexOptions.IgnoreCase)).ToList();
        foreach (var k in known.Where(k => Near(name, Key(k.Key))).OrderBy(k => Distance(name, Key(k.Key))))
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
            "انزل.=down", "أصعد=up", "أرجع=back", "حديث الصفحه=refresh", "وقف الفيديو=pause", "شغل الفيديو=play", "وقف=stop", "سد المايك=off", "سد المايكروسوفت=", "سد البرنامج=close", "صغّر=minimize", "كبّر=maximize",
            "بدّل النافذة=switch", "علّي الصوت=louder", "نصّي الصوت=quieter", "افتح كروم=open:chrome", "افتح الكروم=open:chrome", "افتح الحاسبة=open:calc", "افتح steam=open:steam",
            "صغرها=minimize", "صغر هاي النافذة=minimize", "كبر هاي النافذة=maximize", "سد هاي النافذة=close", "احذف الصفحة=", "سكر التطبيق=close", "رجعني للصفحة السابقة=back", "كمل المقطع=play", "سد لي النافذة=close", "وقف الفيديو، شوي=pause", "شغل الفيديو، علّي الصوت، اكتب.=", "سد الباب، سد البرنامج=", "سدلي البرنامج=close", "افتحلي الكروم=open:chrome", "فتحلي الحاسبة=open:calc", "وكف الاغنية=pause", "اصعد شوية=up", "صد البرنامج=close", "بس خلاص=stop", "سد الشباك=", "اطلع من الغرفة=", "انزل من السيارة=", "اصعد للبيت=", "نسيت=", "امسح=",
            "اكتب شلونك اليوم؟=write:شلونك اليوم؟", "اكتب سطر\nثاني=write:سطر ثاني",
            "حذف=", "حدث=", "ارسل=", "احذف الملف=", "اطفي الحاسبة=", "سد الحاسبة=", "افتح=", "اكتب=", "شكرا للمشاهدة=", "=", "افتح برنامج ما موجود=",
        };
        int bad = 0;
        foreach (var c in cases)
        {
            int at = c.LastIndexOf('=');
            var o = Understand(c.Substring(0, at), apps);
            var got = o == null ? "" : o.Text == "" ? o.Do : o.Do + ":" + o.Text;
            if (got != c.Substring(at + 1)) { bad++; Program.Print("FAIL " + c + " -> " + got); }
        }
        foreach (var c in new[] { "هاي هاي=", "هاي، هاي! افتح كروم=افتح كروم", "كلام قبلها هاي هاي انزل=انزل", "هاي شلونك=-", "افتح كروم=-", "هاي=-" })
            if ((AfterWake(c.Split('=')[0]) ?? "-") != c.Split('=')[1]) { bad++; Program.Print("FAIL wake " + c); }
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
            case "pause": case "play": return Media(o.Do == "play");
            case "mute": ok = Press(0xAD); break;
            case "louder": case "quieter": for (int i = 0; i < 5; i++) ok &= Press((ushort)(o.Do == "louder" ? 0xAF : 0xAE)); break;
        }
        return ok ? "تم ✓" : null;
    }

    /// Real pause and play, not the keyboard's single key that flips between them.
    static string Media(bool play)
    {
        var manager = Wait(GlobalSystemMediaTransportControlsSessionManager.RequestAsync());
        const GlobalSystemMediaTransportControlsSessionPlaybackStatus on = GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
        var playing = manager.GetSessions().Where(m => m.GetPlaybackInfo().PlaybackStatus == on).ToList();
        if (!play)
        {
            if (playing.Count == 0) return "ماكو شي شغال";
            bool ok = true;
            foreach (var m in playing) ok &= Wait(m.TryPauseAsync());
            return ok ? "وگفته" : null;
        }
        if (playing.Count > 0) return "هو شغال";
        var last = manager.GetCurrentSession();
        return last == null ? "ماكو شي أشغّله" : Wait(last.TryPlayAsync()) ? "شغّلته" : null;
    }

    static T Wait<T>(IAsyncOperation<T> work)
    {
        for (int i = 0; work.Status == AsyncStatus.Started && i < 300; i++) Thread.Sleep(10);
        if (work.Status != AsyncStatus.Completed) throw new InvalidOperationException("media control: " + work.Status);
        return work.GetResults();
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

    const int Bytes = 3200, Count = 40; // four seconds, so what is said while the engine works is not lost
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
        foreach (var f in new[] { "language=ar", "temperature=0.0", "temperature_inc=0.4", "response_format=text", "prompt=" + Words.Hint })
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
    const int Off = 0, Waiting = 1, Listening = 2; // Waiting: the microphone is on, but only "هاي هاي" counts
    Engine engine; volatile int state; volatile int since; volatile int session; volatile bool wake; bool locked;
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
        help.Click += delegate { MessageBox.Show("افتح كروم (أو أي برنامج)\nسد البرنامج، صغّر، كبّر، بدّل النافذة، سطح المكتب\nانزل، اصعد، ارجع، حدّث الصفحة\nوقف الفيديو، شغل الفيديو\nعلّي الصوت، نصّي الصوت، اكتم الصوت\nاكتب … (وينكتب بالمكان المفتوح)\nوقف (حتى يخلص)، سد المايك (حتى يبطّل يسمع نهائياً)\n\nالبداية: اضغط الوجه أو Ctrl+Alt+H، أو گول «هاي هاي» إذا مفعّلها", "Hai", MessageBoxButton.OK, MessageBoxImage.None, MessageBoxResult.OK, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign); };
        var exit = new MenuItem { Header = "خروج" };
        exit.Click += delegate { Close(); };
        var touchFree = new MenuItem { Header = "اسمعني من أگول «هاي هاي»", IsCheckable = true };
        touchFree.Click += delegate { SetWake(touchFree.IsChecked); };
        var startup = new MenuItem { Header = "اشتغل ويا الويندوز", IsCheckable = true };
        startup.Click += delegate { Settings.Startup = startup.IsChecked; };
        menu.Opened += delegate { touchFree.IsChecked = wake; startup.IsChecked = Settings.Startup; };
        menu.Items.Add(touchFree); menu.Items.Add(startup); menu.Items.Add(help); menu.Items.Add(exit);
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
        SessionSwitchEventHandler onSwitch = (s, e) => Dispatcher.BeginInvoke(new Action(() => // never listen behind a locked screen
        {
            if (e.Reason == SessionSwitchReason.SessionLock) { locked = true; Go(Off); }
            else if (e.Reason == SessionSwitchReason.SessionUnlock) { locked = false; Go(wake ? Waiting : Off); }
        }));
        SystemEvents.SessionSwitch += onSwitch;
        Closed += delegate { SystemEvents.SessionSwitch -= onSwitch; state = Off; if (engine != null) engine.Dispose(); };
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
            Dispatcher.Invoke(new Action(Ready));
        }
        catch (Exception e) { Program.Log(e.ToString()); Say("ما گدرت أشتغل. أعد التثبيت بملف install.ps1"); }
    }

    void Ready()
    {
        if (Settings.Wake == null)
        {
            bool yes = MessageBox.Show("تريد Hai يسمعك من تگول «هاي هاي»، ويشتغل وحده من تفتح الحاسبة؟\n\nيبقى المايك شغال طول ما الحاسبة مفتوحة ومو مقفولة. الصوت يتحلل داخل حاسبتك بس، وما ينخزن ولا ينرسل.\n\nتگدر تغيّرها بأي وقت بكليك يمين على الوجه.", "Hai",
                MessageBoxButton.YesNo, MessageBoxImage.None, MessageBoxResult.No, MessageBoxOptions.RtlReading | MessageBoxOptions.RightAlign) == MessageBoxResult.Yes;
            Settings.Startup = yes;
            Settings.Wake = yes;
        }
        wake = Settings.Wake == true;
        Say(wake ? "جاهز. گول «هاي هاي»" : "جاهز. اضغط الوجه أو Ctrl+Alt+H");
        if (wake && !locked) Go(Waiting);
    }

    void SetWake(bool on)
    {
        Settings.Wake = wake = on;
        if (engine == null || state == Listening) return;
        Go(on ? Waiting : Off);
        Say(on ? "گول «هاي هاي»" : "");
    }

    void Toggle()
    {
        if (engine == null || locked) return;
        if (state == Listening) { Go(wake ? Waiting : Off); Say(""); }
        else { Go(Listening); Say("أسمعك…"); }
    }

    /// Main thread only. One thread listens from Off until Off again.
    void Go(int to)
    {
        if (engine == null) return;
        bool start = state == Off && to != Off;
        since = Environment.TickCount;
        state = to;
        Paint(to == Listening);
        if (to == Off) session++;
        if (!start) return;
        int mine = ++session;
        new Thread(() => Listen(mine)) { IsBackground = true }.Start();
    }
    void Later(int mine, int to, string words) { Dispatcher.Invoke(new Action(() => { if (mine == session) { Go(to); Say(words); } })); }

    void Listen(int mine)
    {
        while (mine == session)
        {
            try { using (var mic = new Microphone()) while (mine == session) Next(mine, mic); }
            catch (Exception e)
            {
                Program.Log(e.ToString());
                if (state == Listening) Later(mine, wake ? Waiting : Off, e is IOException ? "ما گدرت أفتح المايك" : "صار خطأ، جرّب مرة ثانية");
                Thread.Sleep(3000); // while waiting for the wake words, an unplugged microphone may come back
            }
        }
    }

    void Next(int mine, Microphone mic)
    {
        var sentence = new Sentence();
        while (!sentence.Add(mic.Read()))
        {
            if (mine != session) return;
            if (!sentence.Spoke && state == Listening && Environment.TickCount - since > 60000) { Later(mine, wake ? Waiting : Off, ""); return; }
        }
        var said = engine.Hear(sentence.Wav());
        if (mine != session) return;
        if (state == Waiting)
        {
            said = Words.AfterWake(said);
            if (said == null) return;
            Later(mine, Listening, said == "" ? "نعم؟" : "أسمعك…");
            if (said == "") return;
        }
        else said = Words.AfterWake(said) ?? said;
        if (said == "") return;
        var order = Words.Understand(said, apps);
        if (order == null) { Say("ما أعرف: «" + (said.Length > 60 ? said.Substring(0, 60) + "…" : said) + "»\nأسمعك…"); return; }
        if (order.Do == "off") { Later(mine, Off, "سديت المايك. اضغط الوجه من تحتاجني"); return; }
        if (order.Do == "stop") { Later(mine, wake ? Waiting : Off, ""); return; }
        Say((Pc.Do(order) ?? "ما گدرت. إذا البرنامج شغال كمسؤول، الويندوز يمنعني") + "\nأسمعك…");
        since = Environment.TickCount;
    }
}

static class Settings
{
    static readonly string file = System.IO.Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "wake.txt");
    /// Null until the user was asked.
    public static bool? Wake
    {
        get { return File.Exists(file) ? File.ReadAllText(file).Trim() == "on" : (bool?)null; }
        set { File.WriteAllText(file, value == true ? "on" : "off"); }
    }

    const string run = @"Software\Microsoft\Windows\CurrentVersion\Run";
    public static bool Startup
    {
        get { using (var k = Registry.CurrentUser.OpenSubKey(run)) return k != null && k.GetValue("Hai") != null; }
        set
        {
            using (var k = Registry.CurrentUser.CreateSubKey(run))
                if (value) k.SetValue("Hai", "\"" + System.Reflection.Assembly.GetExecutingAssembly().Location + "\""); else k.DeleteValue("Hai", false);
        }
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
                var clock = Stopwatch.StartNew(); string said;
                try { said = engine.Hear(File.ReadAllBytes(f)); } catch (WebException e) { said = "error " + e.Status; } var rest = Words.AfterWake(said); var o = Words.Understand(rest ?? said, apps);
                Print((rest == null ? "" : "[wake] ") + said + " -> " + (o == null ? "-" : o.Do + " " + o.Text) + " (" + clock.ElapsedMilliseconds + " ms)");
            }
            return 0;
        }
        bool first;
        using (var one = new Mutex(true, "HaiWindows", out first)) { if (first) new Application().Run(new Face()); GC.KeepAlive(one); }
        return 0;
    }
}
