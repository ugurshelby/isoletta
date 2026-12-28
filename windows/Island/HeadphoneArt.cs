using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using static Isoletta.Kit;

namespace Isoletta;

// One drawing for every pair of headphones, made for Isoletta. The halves mirror each other on a 64 × 64 surface.
internal sealed class HeadphoneArt : FrameworkElement
{
    // How far the cups stand apart, in degrees around the crown of the band.
    internal static readonly DependencyProperty SpreadProperty = DependencyProperty.Register(nameof(Spread), typeof(double),
        typeof(HeadphoneArt), new FrameworkPropertyMetadata(0d, FrameworkPropertyMetadataOptions.AffectsRender));
    internal double Spread { get => (double)GetValue(SpreadProperty); set => SetValue(SpreadProperty, value); }

    static T Still<T>(T item) where T : Freezable { item.Freeze(); return item; }
    static LinearGradientBrush Shade(Point from, Point to, params (string Color, double At)[] stops) =>
        new(new GradientStopCollection(stops.Select(s => new GradientStop(Ink(s.Color).Color, s.At))), from, to);
    static Pen Line(Brush brush, double width) =>
        Still(new Pen(brush, width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round });

    static readonly Pen Band = Line(Metal(), 4.6), Lining = Line(Ink("#3B3E4A"), 2), Arm = Line(Ink("#8C91A1"), 2.6), Gloss = Line(Ink("#BFFFFFFF"), 1.3);
    static readonly Brush Shell = Still(Shade(new(0, 0), new(1, 1), ("#F7F8FC", 0), ("#C6CBD9", .55), ("#858B9F", 1)));
    static readonly Brush Pad = Still(Shade(new(0, 0), new(1, 0), ("#23252E", 0), ("#555A6B", 1)));
    static readonly Geometry Cup = Still(Geometry.Parse("M13.6,31.6 C8.2,31.6 5,36.4 5,43.1 S8.2,54.6 13.6,54.6 C14.9,54.6 15.6,53.8 15.6,52.6 V33.6 C15.6,32.4 14.9,31.6 13.6,31.6 Z"));
    static readonly Geometry Shine = Still(Geometry.Parse("M11.4,34.2 C8.5,35.6 7,38.8 7,42.6"));
    static readonly Transform Tilt = Still(new RotateTransform(5, 13, 43)), Mirror = Still(new ScaleTransform(-1, 1, 32, 0));

    static LinearGradientBrush Metal()
    {
        var brush = Shade(new(32, 6), new(11, 32), ("#FFFFFF", 0), ("#AEB4C4", 1));
        brush.MappingMode = BrushMappingMode.Absolute;
        return Still(brush);
    }

    internal HeadphoneArt() { Width = Height = 64; IsHitTestVisible = false; }

    // One movement: the cups come in, pass their place by a hair and settle.
    internal const int Settled = 790;
    internal void Arrive()
    {
        if (!Fx.Enabled) return;
        var move = new DoubleAnimationUsingKeyFrames { FillBehavior = FillBehavior.Stop };
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(15, TimeSpan.Zero));
        move.KeyFrames.Add(new DiscreteDoubleKeyFrame(15, TimeSpan.FromMilliseconds(140)));
        move.KeyFrames.Add(new SplineDoubleKeyFrame(-2, TimeSpan.FromMilliseconds(510), new(.45, 0, .2, 1)));
        move.KeyFrames.Add(new SplineDoubleKeyFrame(0, TimeSpan.FromMilliseconds(Settled), new(.4, 0, .3, 1)));
        BeginAnimation(SpreadProperty, move);
    }

    protected override void OnRender(DrawingContext g)
    {
        var turn = new RotateTransform(Spread, 32, 9);
        Half(g, turn);
        g.PushTransform(Mirror);
        Half(g, turn);
        g.Pop();
    }

    static void Half(DrawingContext g, Transform turn)
    {
        // The band bends: its middle stays level and its end follows the cup.
        void Bow(Pen pen, Point crown, Point level, Point bend, Point end)
        {
            var path = new StreamGeometry();
            using (var at = path.Open())
            {
                at.BeginFigure(crown, false, false);
                at.BezierTo(level, turn.Transform(bend), turn.Transform(end), true, false);
            }
            g.DrawGeometry(null, pen, path);
        }
        Bow(Band, new(32.2, 9), new(19.5, 9), new(11.6, 18), new(11, 31));
        Bow(Lining, new(32.2, 12.2), new(22.5, 12.2), new(16.4, 18), new(14.8, 25.5));
        g.PushTransform(turn);
        g.DrawLine(Arm, new(11, 28.5), new(10.7, 36));
        g.PushTransform(Tilt);
        g.DrawRoundedRectangle(Pad, null, new Rect(13, 32.6, 7.4, 21), 3.7, 3.7);
        g.DrawGeometry(Shell, null, Cup);
        g.DrawGeometry(null, Gloss, Shine);
        g.Pop();
        g.Pop();
    }
}
