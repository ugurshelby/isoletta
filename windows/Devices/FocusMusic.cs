using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using Windows.Media.Control;
using Playing = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;

namespace Isoletta;

// The app behind a Windows media session: a package or the name of a program, never a guess from a title.
internal sealed record MusicApp(string? Family, string? Program)
{
    internal static MusicApp? From(string id)
    {
        foreach (var (start, program) in new[] { ("Chrome", "chrome.exe"), ("MSEdge", "msedge.exe"), ("Microsoft.MicrosoftEdge", "msedge.exe"),
            ("Brave", "brave.exe"), ("Vivaldi", "vivaldi.exe"), ("Opera", "opera.exe"), ("308046B0AF4A39CB", "firefox.exe") })
            if (id.StartsWith(start, StringComparison.OrdinalIgnoreCase)) return new(null, program);
        int mark = id.IndexOf('!');
        if (mark > 0) return new(id[..mark], null);
        return id.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? new(null, id[(id.LastIndexOf('\\') + 1)..]) : null;
    }

    [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint pid);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageName(IntPtr process, uint flags, StringBuilder name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern int GetPackageFamilyName(IntPtr process, ref int size, StringBuilder name);

    internal bool Owns(uint pid)
    {
        var process = pid == 0 ? 0 : OpenProcess(0x1000, false, pid);
        if (process == 0) return false;
        try
        {
            int size = 1024;
            var name = new StringBuilder(size);
            if (Family != null) return GetPackageFamilyName(process, ref size, name) == 0 && name.ToString().Equals(Family, StringComparison.OrdinalIgnoreCase);
            return QueryFullProcessImageName(process, 0, name, ref size) && Path.GetFileName(name.ToString()).Equals(Program, StringComparison.OrdinalIgnoreCase);
        }
        finally { CloseHandle(process); }
    }

    // The player chosen in Ada, else the current one, else the only one. Two others at once are not certain.
    internal static string? Choose(IReadOnlyList<(string Id, bool Current)> playing, string? pinned)
    {
        if (pinned != null && playing.Any(p => p.Id == pinned)) return pinned;
        if (playing.FirstOrDefault(p => p.Current).Id is { } current) return current;
        return playing.Select(p => p.Id).Distinct().Count() == 1 ? playing[0].Id : null;
    }

    internal static MusicApp? Find(string? pinned)
    {
        try
        {
            var manager = GlobalSystemMediaTransportControlsSessionManager.RequestAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(2)).GetAwaiter().GetResult();
            var current = manager.GetCurrentSession();
            var playing = new List<(string, bool)>();
            foreach (var session in manager.GetSessions())
                try { if (session.GetPlaybackInfo().PlaybackStatus == Playing.Playing) playing.Add((session.SourceAppUserModelId, session.Equals(current))); }
                catch (Exception) { /* A tab can close meanwhile. */ }
            return Choose(playing, pinned) is { } id ? From(id) : null;
        }
        catch (Exception) { return null; }
    }
}

// Runs the fades on a thread of its own: neither the interface nor a slow audio driver holds the other up.
internal sealed class FocusMusic
{
    sealed class Voice(string endpoint, AudioSessionControl session, bool mine) : IVoice, IDisposable
    {
        public string Endpoint => endpoint;
        public string Id { get; } = session.GetSessionIdentifier;
        public string Instance { get; } = session.GetSessionInstanceIdentifier;
        public bool Active { get; } = session.State == AudioSessionState.AudioSessionStateActive;
        public bool Mine => mine;
        public float Level { get => session.SimpleAudioVolume.Volume; set => session.SimpleAudioVolume.Volume = value; }
        public void Dispose() { try { session.Dispose(); } catch (Exception) { } }
    }

    readonly string folder;
    readonly MusicDuck duck;
    readonly AutoResetEvent wake = new(false);
    readonly object gate = new();
    Thread? thread;
    (bool Down, bool Fresh, string? Pinned)? order;
    volatile bool quit;
    List<Voice> voices = [];
    MMDeviceEnumerator? devices;
    MusicApp? app;
    Process? guard;
    long ended = Now;

    static string Record(string folder) => Path.Combine(folder, "music.txt");
    static Mutex Turn(string folder) => new(false, @"Local\Isoletta.Music." +
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(Path.GetFullPath(folder).ToUpperInvariant())))[..12]);

    internal FocusMusic(string folder)
    {
        this.folder = folder;
        duck = new(Record(folder));
        // The last run ended without putting the music back.
        if (File.Exists(Record(folder))) Start();
    }

    // fresh: a new focus session, not one that goes on after a pause.
    internal void Set(bool down, bool fresh, string? pinned)
    {
        lock (gate)
        {
            if (quit || !down && thread == null) return;
            order = (down, fresh || order?.Fresh == true, pinned);
            if (thread == null) Start();
        }
        wake.Set();
    }

    void Start()
    {
        thread = new Thread(Run) { IsBackground = true, Name = "Focus music" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    // Isoletta closes: the music comes back quickly. The guard covers a thread that does not finish in time.
    internal void Close()
    {
        lock (gate) quit = true;
        wake.Set();
        thread?.Join(1500);
    }

    void Run()
    {
        using var turn = Turn(folder);
        Take(turn, 6000);
        duck.Load();
        while (true)
        {
            try
            {
                (bool Down, bool Fresh, string? Pinned)? next;
                lock (gate) (next, order) = (order, null);
                if (quit) { duck.Span = 250; Scan(); duck.Raise(voices, Now); while (duck.Fading) { Thread.Sleep(15); duck.Step(voices, Now); } break; }
                if (next is { } wish)
                {
                    if (wish.Fresh) duck.Fresh();
                    if (wish.Down)
                    {
                        app = MusicApp.Find(wish.Pinned);
                        if (app != null)
                        {
                            Scan();
                            if (voices.Any(v => v.Mine && v.Active) && !OnCall()) { duck.Lower(voices, Now); Guard(true); }
                        }
                    }
                    else { Scan(); duck.Raise(voices, Now); }
                }
                else if (!duck.Fading && (duck.Down || duck.Count > 0))
                {
                    Scan();
                    // A call began in the same app.
                    if (duck.Down && OnCall()) duck.Raise(voices, Now); else duck.Follow(voices, Now);
                }
                duck.Step(voices, Now);
                if (!duck.Fading && !duck.Down) Guard(false);
            }
            catch (Exception) { Forget(); }
            if (duck.Down) ended = Now;
            // A closed app can stay away for days, so the look for it becomes rare.
            wake.WaitOne(duck.Fading ? 20 : duck.Down ? 2000 : duck.Count > 0 ? Now - ended < 600_000 ? 3000 : 10_000 : Timeout.Infinite);
        }
        Forget();
        Guard(false);
        try { turn.ReleaseMutex(); } catch (Exception) { }
    }

    static long Now => Environment.TickCount64;

    static void Take(Mutex turn, int ms)
    {
        try { turn.WaitOne(ms); }
        catch (AbandonedMutexException) { }
    }

    void Forget()
    {
        foreach (var voice in voices) voice.Dispose();
        voices = [];
        try { devices?.Dispose(); } catch (Exception) { }
        devices = null;
    }

    // Every output, not only the default one: headphones can take over in the middle of a session.
    void Scan()
    {
        var found = new List<Voice>();
        Sessions(DataFlow.Render, (endpoint, session) => { found.Add(new(endpoint, session, app?.Owns(session.GetProcessID) == true)); return true; });
        foreach (var voice in voices) voice.Dispose();
        voices = found;
    }

    bool OnCall()
    {
        bool call = false;
        Sessions(DataFlow.Capture, (_, session) => { call |= session.State == AudioSessionState.AudioSessionStateActive && app?.Owns(session.GetProcessID) == true; return false; });
        return call;
    }

    // take returns true when it keeps the session.
    void Sessions(DataFlow flow, Func<string, AudioSessionControl, bool> take)
    {
        devices ??= new();
        foreach (var device in devices.EnumerateAudioEndPoints(flow, NAudio.CoreAudioApi.DeviceState.Active))
            using (device)
                try
                {
                    var sessions = device.AudioSessionManager.Sessions;
                    for (int i = 0; i < sessions.Count; i++)
                    {
                        var session = sessions[i];
                        bool kept = false;
                        try { kept = session.GetProcessID != 0 && session.State != AudioSessionState.AudioSessionStateExpired && take(device.ID, session); }
                        catch (Exception) { /* Closed while it was read. */ }
                        finally { if (!kept) session.Dispose(); }
                    }
                }
                catch (Exception) { /* An output can disappear while it is read. */ }
    }

    // A second, small process that only waits. Its input closes when Isoletta ends, however that happens.
    void Guard(bool on)
    {
        if (on == (guard != null)) return;
        if (!on)
        {
            try { guard!.StandardInput.Close(); } catch (Exception) { }
            guard!.Dispose();
            guard = null;
            return;
        }
        try
        {
            if (Environment.ProcessPath is not { } path) return;
            var start = new ProcessStartInfo(path) { UseShellExecute = false, RedirectStandardInput = true, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(path) };
            start.ArgumentList.Add(GuardArgument);
            start.ArgumentList.Add(folder);
            guard = Process.Start(start);
        }
        catch (Exception) { /* The record on disk still repairs the level at the next start. */ }
    }

    internal const string GuardArgument = "--music-guard";

    internal static void Watch(string folder)
    {
        using (var input = Console.OpenStandardInput())
            try { while (input.ReadByte() >= 0) { } } catch (Exception) { }
        if (!File.Exists(Record(folder))) return;
        using var turn = Turn(folder);
        Take(turn, 3000);
        var music = new FocusMusic(folder, true);
        var clock = Stopwatch.StartNew();
        music.duck.Load();
        music.Scan();
        music.duck.Raise(music.voices, Now);
        while (music.duck.Fading && clock.ElapsedMilliseconds < 5000) { Thread.Sleep(20); music.duck.Step(music.voices, Now); }
        music.Forget();
        try { turn.ReleaseMutex(); } catch (Exception) { }
    }

    FocusMusic(string folder, bool _) { this.folder = folder; duck = new(Record(folder)); }
}
