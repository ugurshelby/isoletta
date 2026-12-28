using System.IO;

namespace Isoletta;

// Focus music with invented sessions. No real volume is read or changed.
internal static class MusicChecks
{
    static void Require(bool ok, string name) { if (!ok) throw new InvalidOperationException("Focus music · " + name); }

    sealed class Voice(string id, float level, string endpoint = "speakers", bool mine = true) : IVoice
    {
        static int made;
        public string Endpoint => endpoint;
        public string Id => id;
        public string Instance { get; } = id + "#" + made++;
        public bool Active { get; set; } = true;
        public bool Mine => mine;
        public bool Closed;
        float now = level;
        public float Level { get => Closed ? throw new IOException() : now; set => now = Closed ? throw new IOException() : value; }
    }

    public static void Run(List<string> log)
    {
        string folder = Directory.CreateTempSubdirectory("Isoletta-music").FullName, file = Path.Combine(folder, "music.txt");
        try
        {
            long now = 0;
            MusicDuck Make() { File.Delete(file); return new(file); }
            void Pass(MusicDuck duck, IVoice[] voices, int ms) { for (int t = 0; t < ms; t += 20) { now += 20; duck.Step(voices, now); } }
            static bool Is(IVoice voice, float level) => Math.Abs(voice.Level - level) < .002f;

            var duck = Make();
            Voice music = new("player", .8f), other = new("game", .6f, mine: false);
            IVoice[] both = [music, other];
            duck.Lower(both, now);
            Require(File.Exists(file) && Is(music, .8f), "record before the first change");
            Pass(duck, both, 740);
            Require(music.Level is > .3f and < .75f && duck.Fading, "soft");
            Pass(duck, both, 800);
            Require(Is(music, .24f) && Is(other, .6f) && !duck.Fading, "thirty percent, only the player");
            duck.Follow(both, now); Pass(duck, both, 200);
            Require(Is(music, .24f), "lowered once");
            duck.Raise(both, now); Pass(duck, both, 700);
            duck.Lower(both, now); Pass(duck, both, 1600);
            Require(Is(music, .24f), "resumed in the middle of a fade");
            duck.Raise(both, now); Pass(duck, both, 1600);
            Require(Is(music, .8f) && Is(other, .6f) && !File.Exists(file) && duck.Count == 0, "back to the start");

            // The user's own level wins, also after a pause, until the next session.
            duck.Lower(both, now); Pass(duck, both, 1600);
            music.Level = .5f; duck.Follow(both, now);
            duck.Raise(both, now); Pass(duck, both, 1600);
            Require(Is(music, .5f) && !File.Exists(file), "user level kept");
            duck.Lower(both, now); Pass(duck, both, 1600);
            Require(Is(music, .5f), "user level kept after a pause");
            duck.Raise(both, now); duck.Fresh(); duck.Lower(both, now); Pass(duck, both, 700);
            Require(music.Level < .5f, "next session starts again");
            music.Level = .9f; Pass(duck, both, 1600);
            Require(Is(music, .9f) && duck.Count == 0, "user level during a fade");

            // Closed while low, opened again with the level Windows remembers.
            duck = Make(); music = new("player", .8f);
            duck.Lower([music], now); Pass(duck, [music], 1600);
            music.Closed = true;
            duck.Follow([], now); duck.Raise([], now); Pass(duck, [], 1600);
            Require(duck.Count == 1 && File.Exists(file), "waits for a closed app");
            var again = new Voice("player", .24f) { Active = false };
            duck.Follow([again], now); Pass(duck, [again], 1600);
            Require(Is(again, .8f) && !File.Exists(file), "opened after focus");
            duck.Lower([again], now); Require(duck.Count == 0, "a silent app is not touched");
            again.Active = true;
            duck.Lower([again], now); Pass(duck, [again], 1600);
            var third = new Voice("player", .24f);
            duck.Follow([third], now); Pass(duck, [third], 1600);
            Require(Is(third, .24f), "opened during focus");
            var second = new Voice("player", .24f);
            duck.Follow([third, second], now); Pass(duck, [third, second], 1600);
            Require(Is(second, .24f), "a second session of the app");
            duck.Raise([third, second], now); Pass(duck, [third, second], 1600);
            Require(Is(third, .8f) && Is(second, .8f), "both sessions back");

            // Headphones take over in the middle of a session and have a level of their own.
            duck = Make(); music = new("player", .8f);
            var phones = new Voice("player", .5f, "headphones");
            duck.Lower([music], now); Pass(duck, [music], 1600);
            duck.Follow([music, phones], now); Pass(duck, [music, phones], 1600);
            Require(Is(phones, .15f) && Is(music, .24f), "new output");
            duck.Raise([music, phones], now); Pass(duck, [music, phones], 1600);
            Require(Is(phones, .5f) && Is(music, .8f), "each output has its own level");

            // Another run reads the record: after a crash at rest, in the middle of a fade, and after the user moved the level.
            foreach (int ms in new[] { 1600, 600 })
            {
                duck = Make(); music = new("player", .8f);
                duck.Lower([music], now); Pass(duck, [music], ms);
                var next = new MusicDuck(file); next.Load();
                next.Raise([music], now); Pass(next, [music], 1600);
                Require(Is(music, .8f) && !File.Exists(file), "after a crash at " + ms);
            }
            duck = Make(); music = new("player", .8f);
            duck.Lower([music], now); Pass(duck, [music], 1600);
            music.Level = .4f;
            var later = new MusicDuck(file); later.Load();
            later.Raise([music], now); Pass(later, [music], 1600);
            Require(Is(music, .4f) && !File.Exists(file), "moved after a crash");
            File.WriteAllText(file, "broken\nspeakers\tplayer\tx\t7\t-1\tlow\tnever\n");
            later.Load();
            Require(later.Count == 0, "broken record");

            // No record can be written, so no level changes.
            string blocked = Path.Combine(folder, "blocked");
            File.WriteAllText(blocked, "");
            var unsafeDuck = new MusicDuck(Path.Combine(blocked, "music.txt"));
            music = new("player", .8f);
            unsafeDuck.Lower([music], now); Pass(unsafeDuck, [music], 1600);
            Require(Is(music, .8f), "no change without a record");

            Require(MusicApp.From("Spotify.exe") is { Program: "Spotify.exe", Family: null } &&
                MusicApp.From("SpotifyAB.SpotifyMusic_zpdnekdrzrea0!Spotify") is { Family: "SpotifyAB.SpotifyMusic_zpdnekdrzrea0", Program: null } &&
                MusicApp.From("Chrome.UserData.Default") is { Program: "chrome.exe" } && MusicApp.From("MSEdge") is { Program: "msedge.exe" } &&
                MusicApp.From(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Player\player.exe") is { Program: "player.exe" } &&
                MusicApp.From("com.example.player") == null, "player names");
            Require(MusicApp.Choose([("a", false), ("b", true)], null) == "b" && MusicApp.Choose([("a", false), ("b", true)], "a") == "a" &&
                MusicApp.Choose([("a", false), ("b", false)], null) == null && MusicApp.Choose([("a", false), ("a", false)], "c") == "a" &&
                MusicApp.Choose([], null) == null, "which player");
            log.Add("Focus music · fade, pause, own level, closed player, second output, crash and broken record OK");
        }
        finally { Directory.Delete(folder, true); }
    }
}
