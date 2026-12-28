using System.Globalization;
using System.IO;

namespace Isoletta;

// One volume slider in the Windows mixer.
internal interface IVoice
{
    string Endpoint { get; }
    // Windows remembers the level under this name, also after the app closed. Instance names one running session.
    string Id { get; }
    string Instance { get; }
    bool Active { get; }
    // Belongs to the music app of this focus session.
    bool Mine { get; }
    float Level { get; set; }
}

// Lowers the music during focus and puts it back. Windows keeps an app's level for good, so every
// change is written to a file first: nothing may stay quiet after a crash or a power cut.
internal sealed class MusicDuck(string file)
{
    internal const float Share = .3f;
    const float Same = .004f;

    sealed class Held
    {
        public string Endpoint = "", Id = "", Instance = "";
        public float Original, Target, From, Goal;
        // NaN: read from the file, this copy has not seen the level yet.
        public float Last = float.NaN;
        public bool Moving, Fading;
        public long Begun;
        public DateTime Day = DateTime.UtcNow;
        public bool Named(IVoice v) => v.Endpoint == Endpoint && v.Id == Id;
        public bool Expected(float level) => Near(level, Target) ||
            Moving && level > Math.Min(Target, Original) - Same && level < Math.Max(Target, Original) + Same;
    }

    readonly List<Held> held = [];
    // The user moved these during the session. They stay as they are until the next one.
    readonly HashSet<(string, string)> left = [];

    internal int Span = 1500;
    internal bool Down { get; private set; }
    internal bool Fading => held.Any(h => h.Fading);
    internal int Count => held.Count;

    static bool Near(float a, float b) => Math.Abs(a - b) <= Same;

    internal void Fresh() => left.Clear();
    internal void Lower(IReadOnlyList<IVoice> voices, long now) { Down = true; Follow(voices, now); }
    internal void Raise(IReadOnlyList<IVoice> voices, long now) { Down = false; Follow(voices, now); }

    // Compares what Windows has now with what this class last wrote, then heads for the right level.
    internal void Follow(IReadOnlyList<IVoice> voices, long now)
    {
        var taken = new HashSet<string>(held.Select(h => h.Instance));
        foreach (var h in held.ToArray())
        {
            try
            {
                var voice = voices.FirstOrDefault(v => h.Named(v) && v.Instance == h.Instance);
                bool known = voice != null && !float.IsNaN(h.Last);
                // The app was closed and opened again. Windows gave it the level it had when it closed.
                voice ??= voices.FirstOrDefault(v => h.Named(v) && !taken.Contains(v.Instance));
                if (voice == null) { h.Fading = false; continue; }
                float level = voice.Level;
                if (known ? !Near(level, h.Last) : !h.Expected(level) && !Near(level, h.Original)) { Leave(h); continue; }
                if (!known) { taken.Add(h.Instance = voice.Instance); h.Fading = false; }
                h.Last = level;
                Head(h, Down && voice.Mine ? h.Target : h.Original, now);
            }
            catch (Exception) { h.Fading = false; /* The session closed. Its record waits for the app. */ }
        }
        if (!Down) return;
        foreach (var voice in voices)
        {
            try
            {
                if (!voice.Mine || taken.Contains(voice.Instance) || left.Contains((voice.Endpoint, voice.Id))) continue;
                var twin = held.FirstOrDefault(h => h.Named(voice));
                if (!voice.Active && twin == null) continue;
                float level = voice.Level;
                // A second session of the same app starts at the lowered level, which is not the user's.
                float original = twin != null && twin.Expected(level) ? twin.Original : level;
                if (original < .01f) continue;
                var added = new Held { Endpoint = voice.Endpoint, Id = voice.Id, Instance = voice.Instance,
                    Original = original, Target = original * Share, Last = level, Moving = true };
                held.Add(added);
                // Without a record a crash would leave the app quiet, so then nothing is touched.
                if (!Save()) { held.Remove(added); continue; }
                Head(added, added.Target, now);
            }
            catch (Exception) { }
        }
    }

    void Head(Held h, float goal, long now)
    {
        if (h.Fading && h.Goal == goal) return;
        if (Near(h.Last, goal)) { Settle(h, goal); return; }
        if (!h.Moving) { h.Moving = true; Save(); }
        (h.From, h.Goal, h.Begun, h.Fading) = (h.Last, goal, now, true);
    }

    void Settle(Held h, float goal)
    {
        h.Fading = false;
        if (goal == h.Original) held.Remove(h);
        else if (h.Moving) h.Moving = false;
        else return;
        Save();
    }

    void Leave(Held h)
    {
        left.Add((h.Endpoint, h.Id));
        held.Remove(h);
        Save();
    }

    internal void Step(IReadOnlyList<IVoice> voices, long now)
    {
        foreach (var h in held.Where(h => h.Fading).ToArray())
        {
            try
            {
                var voice = voices.FirstOrDefault(v => h.Named(v) && v.Instance == h.Instance);
                if (voice == null) { h.Fading = false; continue; }
                if (!Near(voice.Level, h.Last)) { Leave(h); continue; }
                double part = Math.Clamp((now - h.Begun) / (double)Math.Max(1, Span), 0, 1);
                float next = part >= 1 ? h.Goal : (float)(h.From + (h.Goal - h.From) * part * part * (3 - 2 * part));
                voice.Level = next;
                h.Last = voice.Level;
                if (part >= 1) Settle(h, h.Goal);
            }
            catch (Exception) { h.Fading = false; }
        }
    }

    internal void Load()
    {
        held.Clear();
        string[] lines;
        try { lines = File.Exists(file) ? File.ReadAllLines(file) : []; }
        catch (Exception) { return; }
        foreach (var line in lines)
        {
            var part = line.Split('\t');
            if (part.Length != 7 || !Number(part[3], out float original) || !Number(part[4], out float target) ||
                !DateTime.TryParse(part[6], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var day)) continue;
            // An app that never came back, or an output that is gone for good.
            if (DateTime.UtcNow - day > TimeSpan.FromDays(30)) continue;
            held.Add(new() { Endpoint = part[0], Id = part[1], Instance = part[2], Original = original, Target = target, Moving = part[5] == "moving", Day = day });
        }
        static bool Number(string text, out float value) =>
            float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && value is >= 0 and <= 1;
    }

    bool Save()
    {
        try
        {
            if (held.Count == 0) { File.Delete(file); return true; }
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            string draft = file + ".tmp";
            using (var stream = new FileStream(draft, FileMode.Create, FileAccess.Write))
            {
                using var writer = new StreamWriter(stream);
                foreach (var h in held)
                    writer.WriteLine(string.Join('\t', h.Endpoint, h.Id, h.Instance, h.Original.ToString("R", CultureInfo.InvariantCulture),
                        h.Target.ToString("R", CultureInfo.InvariantCulture), h.Moving ? "moving" : "low", h.Day.ToString("O", CultureInfo.InvariantCulture)));
                writer.Flush();
                stream.Flush(true);
            }
            File.Move(draft, file, true);
            return true;
        }
        catch (Exception) { return false; }
    }
}
