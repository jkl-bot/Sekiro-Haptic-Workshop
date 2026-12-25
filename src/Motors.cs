using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;

// Single caller. Tick every ~5 ms, including while the game is paused.
// The caller must call Suppress before Tick when the game's own damage cue starts.
internal sealed class Motors : IDisposable
{
    private const uint Missing = 1167;
    private const uint ApiFailure = 0xffffffff;
    private const int MaxBurstMs = 640;
    private const int DamageGraceMs = 380;
    private readonly Action<string> log;
    private readonly Func<long> nowMs;
    private readonly Func<int, uint> probe;
    private readonly Func<int, ushort, ushort, uint> write;
    private static readonly string[] names = { "Normal", "Item", "Deflect", "Heavy", "Shuriken" };
    private static readonly int[] priority = { 0, 1, 2, 3, 1 };
    private readonly ushort[] left = new ushort[5], right = new ushort[5];
    private readonly int[] duration = new int[5], hold = new int[5];
    private long started, lastWrite, largestGap;
    private int writes;
    public bool Playing { get { return active >= 0 && !deferred; } }
    private readonly int preferred;
    private readonly string settingsFile;
    private DateTime settingsStamp;
    private long checkAt;
    private int device = -1, active = -1;
    private long scanAt, mutedUntil, expires, burstEnd, refreshAt, retryAt, reportAt;
    private bool disposed, waiting, deferred;
    // A successful API call only means the driver accepted the command.
    public string LastPulse { get; private set; }
    public int Accepted { get; private set; }

    public Motors(Action<string> log, string iniFile, bool simulation = false)
        : this(log, iniFile, simulation, null, null, null) { }

    // Injectable clock and output for tests. In simulation, never resolve a native API.
    internal Motors(Action<string> logger, string iniFile, bool simulation,
                    Func<long> clock, Func<int, uint> testProbe,
                    Func<int, ushort, ushort, uint> testWrite)
    {
        log = logger ?? delegate(string s) { };
        Stopwatch elapsed = Stopwatch.StartNew();
        nowMs = clock ?? delegate { return elapsed.ElapsedMilliseconds; };
        settingsFile = iniFile;
        settingsStamp = Stamp();
        Dictionary<string, int> cfg = ReadSettings(iniFile);
        preferred = Value(cfg, "Controller", -1, -1, 3);
        ApplyLevels(cfg);
        if (simulation)
        {
            probe = testProbe ?? delegate(int index) { return index == Math.Max(0, preferred) ? 0u : Missing; };
            write = testWrite ?? delegate(int index, ushort l, ushort r)
            {
                Log("SIM XInput[" + index + "] L=" + l + " R=" + r);
                return 0u;
            };
        }
        else
        {
            Native api = new Native();
            probe = api.Probe;
            write = api.Write;
        }
    }

    private DateTime Stamp()
    {
        try { return File.Exists(settingsFile) ? File.GetLastWriteTimeUtc(settingsFile) : DateTime.MinValue; }
        catch (IOException) { return DateTime.MinValue; }
        catch (UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    private void ApplyLevels(Dictionary<string,int> cfg)
    {
        int level = Value(cfg, "Strength", 100, 0, 200);
        int[] low = { 46, 50, 48, 50, 50 }, high = { 40, 47, 50, 50, 50 };
        int[] ms = { 180, 215, 185, 280, 260 }, peak = { 78, 110, 104, 150, 150 };
        string report = "Strength=" + level + "%";
        for (int i = 0; i < names.Length; ++i)
        {
            left[i] = Speed(level, Value(cfg, names[i] + "Left", low[i], 0, 100));
            right[i] = Speed(level, Value(cfg, names[i] + "Right", high[i], 0, 100));
            duration[i] = Value(cfg, names[i] + "Ms", ms[i], 0, 350);
            hold[i] = Math.Min(duration[i],Value(cfg,names[i]+"Hold",peak[i],0,350));
            report += "  " + names[i] + "=" + left[i] + "/" + right[i] + "/" + duration[i] + "ms" + " peak=" + hold[i];
        }
        if (settingsFile!=null) Log(report);
    }

    // Change strength between contacts, never while the motors are running.
    private void ReloadIfChanged(long now)
    {
        if (settingsFile==null || now<checkAt) return;
        checkAt=now+500;
        DateTime stamp=Stamp();
        if (stamp==settingsStamp || stamp==DateTime.MinValue) return;
        var cfg=ReadSettings(settingsFile);
        int level;
        if (!cfg.TryGetValue("Strength",out level) || level<0 || level>200 || stamp!=Stamp()) return;
        settingsStamp=stamp;
        ApplyLevels(cfg);
    }

    private static ushort Speed(int level, int percent)
    {
        return (ushort)((Math.Min(10000, level * percent) * 65535 + 5000) / 10000);
    }

    private void Log(string message)
    {
        // A failed log sink must not prevent a motor stop.
        try { log(message); } catch (Exception) { }
    }

    private Dictionary<string, int> ReadSettings(string path)
    {
        Dictionary<string, int> settings = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (String.IsNullOrEmpty(path) || !File.Exists(path)) return settings;
        try
        {
            bool motors = false;
            foreach (string raw in File.ReadAllLines(path))
            {
                string line = raw.Split(';', '#')[0].Trim();
                if (line.StartsWith("[", StringComparison.Ordinal))
                {
                    motors = line.Equals("[Motors]", StringComparison.OrdinalIgnoreCase);
                    continue;
                }
                int cut = line.IndexOf('=');
                if (!motors || cut < 1) continue;
                string key = line.Substring(0, cut).Trim();
                int value;
                if (Int32.TryParse(line.Substring(cut + 1), NumberStyles.Integer,
                                   CultureInfo.InvariantCulture, out value))
                    settings[key] = value;
                else Log("[Motors] Invalid integer for " + key + ", ignored.");
            }
        }
        catch (Exception ex) { Log("[Motors] Cannot read INI: " + ex.Message); }
        return settings;
    }

    private int Value(Dictionary<string, int> cfg, string key, int fallback, int min, int max)
    {
        int value;
        if (!cfg.TryGetValue(key, out value)) return fallback;
        if (value >= min && value <= max) return value;
        Log("[Motors] " + key + " out of range, using " + fallback);
        return fallback;
    }

    private void Error(long now, string message)
    {
        if (now < reportAt) return;
        reportAt = now + 3000;
        Log("XInput " + message);
    }

    private uint Call(long now, int index, bool read, ushort low, ushort high)
    {
        try
        {
            uint rc = read ? probe(index) : write(index, low, high);
            if (rc != 0 && rc != Missing)
                Error(now, (read ? "GetState" : "SetState") + "[" + index + "] error " + rc);
            return rc;
        }
        catch (Exception ex)
        {
            Error(now, ex.GetType().Name + ": " + ex.Message);
            return ApiFailure;
        }
    }

    private void Lost(long now)
    {
        int old = device;
        device = -1;
        active = -1;
        deferred = false;
        scanAt = now + 250;
        Log("XInput[" + old + "] disconnected.");
    }

    private void Scan(long now)
    {
        if (now < scanAt || active >= 0) return;
        scanAt = now + 1000;
        if (device >= 0)
        {
            if (Call(now, device, true, 0, 0) == 0) return;
            Lost(now);
            return;
        }
        int first = Math.Max(0, preferred);
        int last = preferred < 0 ? 3 : preferred;
        for (int i = first; i <= last; ++i)
        {
            uint rc = Call(now, i, true, 0, 0);
            if (rc == ApiFailure) break;
            if (rc != 0) continue;
            device = i;
            waiting = false;
            Log("XInput[" + device + "] connected.");
            return;
        }
        if (!waiting) Log("XInput waiting for " + (preferred < 0 ? "a controller." : "controller " + preferred + "."));
        waiting = true;
    }

    // active >= 0 means we have a successful nonzero write to clear.
    // A transient error does not waive that obligation.
    private void Clear(long now)
    {
        if (active < 0) return;
        expires = now;
        uint result = Call(now, device, false, 0, 0);
        if (result == 0)
        {
            if (!deferred && (active == 4 || active == 1 || largestGap > 25))
                Log(names[active]+" 停止回执=0 时长="+(now-started)+"ms 写入="+writes+" 最大间隔="+Math.Max(largestGap,now-lastWrite)+"ms");
            active = -1;
            deferred = false;
        }
        else if (result == Missing) Lost(now);
        else retryAt = now + 25;
    }

    // A hard leading edge spins up the two motors. Keep some low-frequency weight
    // into the tail of a hit, and let the high-frequency side ring on a deflect.
    private ushort Envelope(ushort peak, int kind, bool low, long elapsed)
    {
        if (elapsed <= hold[kind]) return peak;
        int release = duration[kind]-hold[kind];
        if (release <= 0 || elapsed >= duration[kind]) return 0;
        int x = (int)((elapsed-hold[kind])*1000/release);
        int shoulder = (kind==2 ? (low ? 28 : 75) : (low ? 70 : 43));
        int gain = x<750 ? 1000-(100-shoulder)*10*x/750 : shoulder*10*(1000-x)/250;
        return (ushort)((peak*gain+500)/1000);
    }

    private void Send(long now, int kind, bool newPulse)
    {
        long elapsed = newPulse ? 0 : now-started;
        uint result = Call(now,device,false,Envelope(left[kind],kind,true,elapsed),
                                      Envelope(right[kind],kind,false,elapsed));
        if (newPulse)
        {
            LastPulse = "XInput[" + device + "] SetState=" + result +
                " L=" + left[kind] + " R=" + right[kind];
            if (result == 0) Accepted++;
        }
        if (result == 0)
        {
            if (newPulse)
            {
                if (active < 0 || deferred) burstEnd = now + MaxBurstMs;
                expires = Math.Min(now + duration[kind], burstEnd);
                started = now;
                largestGap = 0;
                writes = 0;
                LastPulse += " " + (expires-now) + "ms";
            }
            else largestGap = Math.Max(largestGap,now-lastWrite);
            lastWrite = now;
            writes++;
            deferred = false;
            active = kind;
            refreshAt = now + 5;
            retryAt = 0;
        }
        else if (result == Missing) Lost(now);
        else
        {
            if (!deferred) Clear(now);
            mutedUntil = Math.Max(mutedUntil, now + 250);
        }
    }

    private bool EndIfDue(long now)
    {
        if (active < 0 || now < expires) return false;
        if (!deferred && expires == burstEnd) mutedUntil = Math.Max(mutedUntil, burstEnd + 25);
        if (now >= retryAt) Clear(now);
        return true;
    }

    public void Pulse(int kind)
    {
        LastPulse = "本档震动已关闭";
        if (disposed || kind < 0 || kind >= names.Length || duration[kind] == 0 ||
            (left[kind] == 0 && right[kind] == 0)) return;
        long now = nowMs();
        LastPulse = "等待上一次停止回执";
        if (!deferred && EndIfDue(now) && active >= 0) return;
        LastPulse = now < mutedUntil ? "暂缓输出" : "保留更强的震动";
        if (now < mutedUntil || (Playing && now-started<42 && priority[kind]<priority[active])) return;
        if (device < 0) Scan(now);
        if (device < 0) { LastPulse = "没有已连接的 XInput 手柄"; return; }
        Send(nowMs(), kind, true);
    }

    public void Tick()
    {
        if (disposed) return;
        long now = nowMs();
        if (EndIfDue(now)) return;
        if (active < 0) { ReloadIfChanged(now); Scan(now); }
        else if (!deferred && now >= refreshAt) Send(now, active, false);
    }

    public void Stop()
    {
        if (disposed || active < 0) return;
        long now = nowMs();
        if (!deferred || (now >= expires && now >= retryAt)) Clear(now);
    }

    public void Suppress(int ms)
    {
        if (disposed || ms <= 0) return;
        long now = nowMs();
        mutedUntil = Math.Max(mutedUntil, now + ms);
        // Yield to the game's damage cue. Poison and other damage can be silent,
        // so retain a single delayed stop unless a newer write replaces this one.
        if (active >= 0 && !deferred)
        {
            deferred = true;
            expires = now + DamageGraceMs;
            retryAt = 0;
        }
    }

    public void Dispose()
    {
        if (disposed) return;
        for (int i = 0; i < 3 && active >= 0; ++i) Clear(nowMs());
        if (active >= 0) Log("XInput stop was not acknowledged.");
        disposed = true;
    }

    private sealed class Native
    {
        // XINPUT_STATE contains a DWORD and a 12-byte XINPUT_GAMEPAD.
        [StructLayout(LayoutKind.Sequential, Size = 16)]
        private struct State { public uint Packet; }
        [StructLayout(LayoutKind.Sequential)]
        private struct Vibration { public ushort Left, Right; }

        [DllImport("xinput1_4.dll", EntryPoint = "XInputGetState", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint Get14(int index, out State state);
        [DllImport("xinput1_4.dll", EntryPoint = "XInputSetState", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint Set14(int index, ref Vibration speed);
        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputGetState", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint Get91(int index, out State state);
        [DllImport("xinput9_1_0.dll", EntryPoint = "XInputSetState", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern uint Set91(int index, ref Vibration speed);

        private bool legacy;

        internal uint Probe(int index)
        {
            State ignored;
            if (!legacy)
            {
                try { return Get14(index, out ignored); }
                catch (DllNotFoundException) { legacy = true; }
                catch (EntryPointNotFoundException) { legacy = true; }
            }
            return Get91(index, out ignored);
        }

        internal uint Write(int index, ushort low, ushort high)
        {
            Vibration value = new Vibration { Left = low, Right = high };
            return legacy ? Set91(index, ref value) : Set14(index, ref value);
        }
    }
}
