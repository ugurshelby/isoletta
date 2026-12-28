using System.Runtime.CompilerServices;

namespace Isoletta;

internal static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // The guard never loads the interface, so it stays small.
        if (args is [FocusMusic.GuardArgument, var folder])
        {
            var watch = new Thread(() => FocusMusic.Watch(folder));
            watch.SetApartmentState(ApartmentState.MTA);
            watch.Start();
            watch.Join();
            return;
        }
        Open();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Open() => App.Main();
}
