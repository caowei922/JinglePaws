using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace JinglePaws;

/// <summary>The cat and its sticks are vector art layered over a transparent drum-kit plate.</summary>
public sealed class KittenArt : FrameworkElement
{
    private readonly BitmapImage? _kit;
    /// <summary>Per-drum hit strength, 0..1, in drum order. Written by the host on every frame.</summary>
    public readonly double[] Impacts = new double[8];
    public double Squint { get; set; }
    public bool AutoPlay { get; set; }
    public int Beat { get; set; }
    public int Groove { get; set; }
    public bool ReducedMotion { get; set; }
    public bool HasKit => _kit is not null;
    public KittenArt()
    {
        IsHitTestVisible = false;
        try
        {
            using var input = typeof(KittenArt).Assembly.GetManifestResourceStream("JinglePaws.drum-kit.png");
            if (input is null) return;
            var image = new BitmapImage(); image.BeginInit(); image.CacheOption = BitmapCacheOption.OnLoad; image.StreamSource = input; image.EndInit(); image.Freeze();
            _kit = image;
        }
        catch { _kit = null; }
    }
    protected override void OnRender(DrawingContext g)
    {
        var w = ActualWidth; var h = ActualHeight;
        if (w < 200 || h < 200) return;
        g.PushTransform(new ScaleTransform(w / 760, h / 670));
        g.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 760, 670));
        if (_kit is null) { DrawPlaceholder(g); g.Pop(); return; }
        // Soft ground shadow without a window background; keeps the pet visually grounded.
        g.DrawEllipse(new SolidColorBrush(Color.FromArgb(21, 24, 44, 36)), null, new Point(374, 598), 300, 29);
        g.DrawEllipse(new SolidColorBrush(Color.FromArgb(14, 24, 44, 36)), null, new Point(374, 598), 220, 17);
        g.DrawImage(_kit, new Rect(0, 0, 760, 670));

        var beat = AutoPlay ? Math.Sin(Beat * Math.PI) : 0;
        var bob = -3.6 * beat - 1.4 * (Impacts[0] + Impacts[1]) * 0.7;
        var bobX = 3.2 * beat * (Beat % 2 == 0 ? 1 : -1);
        // The cat sits at the left of the kit so the drums stay readable; everything the
        // cat draws lives in its own 760x670 space and is mapped through CatTransform.
        var cat = CatTransform;
        g.PushTransform(cat);
        // Far-side foot disappears behind the bass drum. Left side uses a high stance.
        var liftLeft = Impacts[3] + Impacts[1] * 0.18;
        var liftRight = Impacts[5] + Impacts[6] * 0.24;
        DrawPaw(g, new Point(155, 492 - liftLeft * 5), -0.26, 0.5 + liftLeft * 0.4);
        DrawPaw(g, new Point(523, 507 - liftRight * 6), 0.34, 0.50 + liftRight * 0.34);

        g.PushTransform(new TranslateTransform(bobX, bob));
        // Tail sits behind the body, with an evergreen-red ribbon.
        var tail = new StreamGeometry();
        using (var ctx = tail.Open())
        {
            ctx.BeginFigure(new Point(434, 389), false, false);
            ctx.BezierTo(new Point(520, 424), new Point(579, 374), new Point(576, 327), true, true);
            ctx.BezierTo(new Point(573, 290), new Point(599, 269), new Point(616, 291), true, true);
        }
        tail.Freeze();
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(224, 142, 55)), 39) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail);
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(250, 192, 102)), 27) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail);
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(245, 207, 138)), 14) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, tail);
        DrawTailRibbon(g, tail);

        // A rounded ginger torso, cream bib and paws resting on the bass drum.
        var body = new StreamGeometry();
        using (var ctx = body.Open())
        {
            ctx.BeginFigure(new Point(312, 246), true, true);
            ctx.BezierTo(new Point(280, 266), new Point(267, 328), new Point(279, 375), true, true);
            ctx.BezierTo(new Point(289, 426), new Point(347, 444), new Point(387, 444), true, true);
            ctx.BezierTo(new Point(444, 444), new Point(488, 416), new Point(494, 362), true, true);
            ctx.BezierTo(new Point(501, 302), new Point(458, 247), new Point(400, 241), true, true);
        }
        g.DrawGeometry(new LinearGradientBrush(Color.FromRgb(255, 208, 124), Color.FromRgb(237, 151, 62), 90), new Pen(new SolidColorBrush(Color.FromRgb(167, 94, 40)), 2.2), body);
        DrawBib(g);
        DrawPaw(g, new Point(279, 406), -0.19, 0.45);
        DrawPaw(g, new Point(477, 409), 0.12, 0.49);

        // Head, ears and muzzle, drawn at a slight jaunty tilt.
        g.PushTransform(new RotateTransform(-5 + beat * 3, 357, 210));
        DrawHead(g, beat);
        DrawFestiveDetails(g);
        g.Pop();

        // Shoulders and paws, still in the cat's own space.
        var leftShoulder = new Point(293, 279);
        var rightShoulder = new Point(450, 283);
        g.Pop();
        g.Pop();

        // Arms and sticks live in plate space so each tip lands exactly on its drum.
        DrawSticks(g, cat, bobX, bob, leftShoulder, rightShoulder);
    }

    /// <summary>Maps the cat's own drawing space onto the plate: smaller, and seated at the left.</summary>
    private static TransformGroup CatTransform
    {
        get
        {
            var group = new TransformGroup();
            group.Children.Add(new ScaleTransform(0.66, 0.66));
            group.Children.Add(new TranslateTransform(-16, 118));
            return group;
        }
    }

    /// <summary>Drums the cat's left paw reaches, in the same order as <see cref="KitRules.Keys"/>.</summary>
    private static readonly int[] LeftHand = { 0, 4, 3, 1 };
    /// <summary>Drums the cat's right paw reaches.</summary>
    private static readonly int[] RightHand = { 2, 5, 6, 7 };

    /// <summary>
    /// Draws both arms and their sticks on top of the plate. Each tip is anchored to the real
    /// drum it is playing, so a stick never floats in mid air, while the paw follows the cat.
    /// </summary>
    private void DrawSticks(DrawingContext g, Transform cat, double bobX, double bob,
        Point leftShoulder, Point rightShoulder)
    {
        var leftTarget = PickTarget(LeftHand, 0);
        var rightTarget = PickTarget(RightHand, 2);
        var leftImpact = ImpactOf(leftTarget);
        var rightImpact = ImpactOf(rightTarget);

        var leftTip = DrumPoint(leftTarget);
        var rightTip = DrumPoint(rightTarget);
        // An idle stick still hovers over its drum, so the pose never looks broken.
        if (leftImpact <= 0) leftTip = new Point(leftTip.X, leftTip.Y - 30);
        if (rightImpact <= 0) rightTip = new Point(rightTip.X, rightTip.Y - 30);

        // Shoulders and paws, all in plate space. The paws keep a natural resting place
        // next to the body; the sticks do the reaching, which is how a drummer looks.
        // The far shoulder sits lower and further out so a long stick clears the face.
        var leftShoulderPoint = CatPoint(cat, bobX, bob, new Point(268, 316));
        var rightShoulderPoint = CatPoint(cat, bobX, bob, rightShoulder);
        var leftPawPoint = Reach(leftShoulderPoint, leftTip, .34);
        var rightPawPoint = Reach(rightShoulderPoint, rightTip, .30);

        var leftFarShoulder = CatPoint(cat, bobX, bob, new Point(258, 328));
        var leftFarPaw = Reach(leftFarShoulder, leftTip, .31);
        var rightFarShoulder = CatPoint(cat, bobX, bob, new Point(470, 268));
        var rightFarPaw = Reach(rightFarShoulder, rightTip, .27);

        // Far arm and stick first, then the near pair on top.
        DrawStick(g, leftFarPaw, leftTip, leftImpact, ImpactOf(4) * .6, 2);
        DrawStick(g, rightFarPaw, rightTip, rightImpact, ImpactOf(5), 0);
        DrawArm(g, leftFarShoulder, leftFarPaw, leftPawPoint, true);
        DrawArm(g, rightFarShoulder, rightFarPaw, rightPawPoint, false);
    }

    /// <summary>A point part of the way from the shoulder toward the drum, used to place the paw.</summary>
    private static Point Reach(Point shoulder, Point target, double ratio = .40)
    {
        var dx = target.X - shoulder.X; var dy = target.Y - shoulder.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        if (len < 1) return shoulder;
        var r = Math.Min(ratio, 132 / len);
        return new Point(shoulder.X + dx * r, shoulder.Y + dy * r);
    }

    private double ImpactOf(int drum) => drum >= 0 && drum < Impacts.Length ? Impacts[drum] : 0;

    /// <summary>The strongest hit among a hand's drums wins; that is the drum the hand plays.</summary>
    private int PickTarget(int[] owned, int fallback)
    {
        var best = fallback; var bestValue = 0.0;
        foreach (var drum in owned)
        {
            var value = ImpactOf(drum);
            if (value > bestValue) { bestValue = value; best = drum; }
        }
        return best;
    }

    private static Point CatPoint(Transform cat, double bobX, double bob, Point p) => cat.Transform(new Point(p.X + bobX, p.Y + bob));

    /// <summary>Where the stick tip lands: on the upper rim of the drum head.</summary>
    private static Point DrumPoint(int drum)
    {
        var pos = KitRules.Positions[drum];
        return new Point(pos.X, pos.Y - pos.Ry * .55);
    }

    private static Point Shoulder(Point home, Point control, Point rest, double impact, double extra) =>
        impact > 0 ? new Point(control.X - (control.X - rest.X) * 0.20, control.Y - (control.Y - rest.Y) * 0.20 - extra) : home;

    private static void DrawHead(DrawingContext g, double squintLevel)
    {
        var outline = new Pen(new SolidColorBrush(Color.FromRgb(170, 96, 43)), 2.5) { LineJoin = PenLineJoin.Round };
        var fur = new LinearGradientBrush(Color.FromRgb(255, 216, 143), Color.FromRgb(241, 161, 69), 85);        var farEar = new StreamGeometry();
        using (var c = farEar.Open())
        {
            c.BeginFigure(new Point(402, 142), true, true); c.LineTo(new Point(432, 69), true, true); c.QuadraticBezierTo(new Point(437, 55), new Point(443, 69), true, true);
            c.LineTo(new Point(477, 148), true, true);
        }
        g.DrawGeometry(fur, outline, farEar);
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(243, 165, 149)), null, Geometry.Parse("M 425,123 L 435,85 Q 438,79 441,87 L 451,127 Z"));
        var ear = new StreamGeometry();
        using (var c = ear.Open())
        {
            c.BeginFigure(new Point(240, 141), true, true); c.LineTo(new Point(244, 67), true, true); c.QuadraticBezierTo(new Point(247, 54), new Point(258, 61), true, true);
            c.LineTo(new Point(320, 112), true, true);
        }
        g.DrawGeometry(fur, outline, ear);
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(242, 155, 140)), null, Geometry.Parse("M 261,121 L 260,86 Q 260,79 268,84 L 300,112 Z"));
        // Soft cheeks, with three tiny cheek marks.
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 211, 135)), outline, new Point(354, 188), 112, 91);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(213, 122, 58)), null, new Point(363, 121), 5, 13);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(217, 131, 64)), null, new Point(381, 117), 4.5, 12);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(219, 134, 66)), null, new Point(398, 123), 4.5, 11);
        var muzzle = new SolidColorBrush(Color.FromRgb(255, 240, 210));
        g.DrawEllipse(muzzle, null, new Point(316, 220), 34, 27);
        g.DrawEllipse(muzzle, null, new Point(400, 221), 37, 28);
        g.DrawEllipse(muzzle, null, new Point(356, 247), 36, 29);
        // Eyelids close briefly on a heavy hit.
        var squint = Math.Min(1, squintLevel);
        var eyeHeight = Math.Max(2, 14.3 * (1 - squint * 0.86));
        var ink = new SolidColorBrush(Color.FromRgb(65, 43, 33));
        foreach (var x in new[] { 313.0, 395.0 })
        {
            g.DrawEllipse(ink, null, new Point(x, 182 + squint * 3), 10, eyeHeight);
            if (squint < 0.6)
            {
                g.DrawEllipse(Brushes.White, null, new Point(x - 3.2, 177), 3.4, 3.5);
                g.DrawEllipse(Brushes.White, null, new Point(x + 3, 186.7), 1.3, 1.4);
            }
        }
        g.DrawEllipse(new SolidColorBrush(Color.FromArgb(140, 244, 125, 116)), null, new Point(278, 215), 16, 8);
        g.DrawEllipse(new SolidColorBrush(Color.FromArgb(135, 244, 125, 116)), null, new Point(430, 216), 16, 8);
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(170, 84, 69)), null, Geometry.Parse("M 348,209 Q 357,204 366,209 Q 358,220 348,209 Z"));
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(129, 71, 50)), 2.5) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }, Geometry.Parse("M 357,218 Q 354,231 345,231 M 357,218 Q 361,231 371,230"));
        var whisker = new Pen(new SolidColorBrush(Color.FromRgb(154, 100, 55)), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        g.DrawLine(whisker, new Point(278, 219), new Point(252, 214)); g.DrawLine(whisker, new Point(278, 228), new Point(249, 233));
        g.DrawLine(whisker, new Point(430, 220), new Point(462, 215)); g.DrawLine(whisker, new Point(430, 228), new Point(463, 234));
    }

    private static void DrawBib(DrawingContext g)
    {
        var bib = new StreamGeometry();
        using (var c = bib.Open())
        {
            c.BeginFigure(new Point(341, 270), true, true); c.BezierTo(new Point(373, 288), new Point(401, 292), new Point(423, 270), true, true);
            c.BezierTo(new Point(451, 308), new Point(418, 355), new Point(384, 373), true, true);
            c.BezierTo(new Point(351, 348), new Point(321, 314), new Point(341, 270), true, true);
        }
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(255, 235, 197)), null, bib);
        // An embroidered holly sprig on the cream chest, and a matching scarf.
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(28, 112, 86)), null, Geometry.Parse("M 379,307 Q 392,291 404,291 Q 402,305 383,312 Z M 381,309 Q 365,299 362,294 Q 380,292 387,304 Z M 384,309 Q 395,316 394,327 Q 380,323 379,313 Z"));
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(205, 59, 57)), null, new Point(387, 313), 5.2, 5.2);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(242, 150, 74)), null, new Point(385, 311), 1.6, 1.6);
        var scarf = Geometry.Parse("M 274,252 Q 353,277 445,251 L 448,274 Q 357,301 278,278 Z");
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(27, 109, 83)), new Pen(new SolidColorBrush(Color.FromRgb(18, 76, 62)), 1.8), scarf);
        var fold = Geometry.Parse("M 399,276 Q 417,272 430,280 L 417,341 Q 405,345 388,339 Z");
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(44, 133, 100)), new Pen(new SolidColorBrush(Color.FromRgb(18, 76, 62)), 1.8), fold);
        var stripe = new Pen(new SolidColorBrush(Color.FromRgb(224, 184, 105)), 3.3) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
        g.DrawLine(stripe, new Point(405, 326), new Point(412, 328)); g.DrawLine(stripe, new Point(400, 333), new Point(407, 335)); g.DrawLine(stripe, new Point(395, 338), new Point(401, 340));
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(41, 127, 96)), new Pen(new SolidColorBrush(Color.FromRgb(17, 76, 61)), 1.8), Geometry.Parse("M 350,276 Q 364,270 375,280 L 369,307 Q 354,307 345,298 Z"));
    }

    private static void DrawPaw(DrawingContext g, Point p, double tilt, double scale)
    {
        g.PushTransform(new RotateTransform(tilt * 57.3, p.X, p.Y));
        var fur = new LinearGradientBrush(Color.FromRgb(255, 213, 137), Color.FromRgb(238, 157, 70), 90);
        var outline = new Pen(new SolidColorBrush(Color.FromRgb(167, 94, 40)), 2.1);
        g.DrawEllipse(fur, outline, p, 33 * scale, 25 * scale);
        var pink = new SolidColorBrush(Color.FromRgb(223, 143, 112));
        g.DrawEllipse(pink, null, new Point(p.X - 10 * scale, p.Y + 6 * scale), 3.3 * scale, 4.2 * scale);
        g.DrawEllipse(pink, null, new Point(p.X, p.Y + 9 * scale), 3.5 * scale, 4.6 * scale);
        g.DrawEllipse(pink, null, new Point(p.X + 10 * scale, p.Y + 6 * scale), 3.3 * scale, 4.2 * scale);
        g.Pop();
    }

    /// <summary>Draws one arm in plate space: a shoulder, a paw and the limb between them.</summary>
    private static void DrawArm(DrawingContext g, Point shoulder, Point farPaw, Point nearPaw, bool leftSide)
    {
        var far = DrawLimb(g, shoulder, farPaw);
        var near = DrawLimb(g, shoulder, nearPaw);
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(171, 97, 43)), 2.2), far);
        g.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromRgb(171, 97, 43)), 2.2), near);
        DrawPaw(g, farPaw, leftSide ? -0.25 : 0.25, 0.34);
        DrawPaw(g, nearPaw, leftSide ? -0.45 : 0.42, 0.36);
    }

    private static Geometry DrawLimb(DrawingContext g, Point shoulder, Point hand)
    {
        var path = new StreamGeometry();
        using (var c = path.Open())
        {
            c.BeginFigure(shoulder, true, true);
            c.BezierTo(new Point(shoulder.X, shoulder.Y + 36), new Point(hand.X, hand.Y + 39), new Point(hand.X + 7, hand.Y + 6), true, true);
            c.LineTo(new Point(hand.X - 6, hand.Y - 9), true, true);
            c.BezierTo(new Point(hand.X, hand.Y + 8), new Point(shoulder.X + 18, shoulder.Y + 25), shoulder, true, true);
        }
        path.Freeze();
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(249, 186, 91)), new Pen(new SolidColorBrush(Color.FromRgb(178, 101, 44)), 2.1) { LineJoin = PenLineJoin.Round }, path);
        return path;
    }

    private static void DrawStick(DrawingContext g, Point paw, Point tip, double impact, double crash, int lengthVariant)
    {
        var tipPos = new Point(tip.X + (paw.X - tip.X) * 0.085 * impact, tip.Y + (paw.Y - tip.Y) * 0.085 * impact);
        // A cymbal contact reaches further out than a drum head, so the tip travels a little wider.
        if (crash > 0) tipPos = new Point(tipPos.X - (lengthVariant == 2 ? 23 : -27) * impact, tipPos.Y - 3 * crash);
        var dx = tipPos.X - paw.X; var dy = tipPos.Y - paw.Y;
        var len = Math.Sqrt(dx * dx + dy * dy);
        var angle = Math.Atan2(dy, dx);
        g.PushTransform(new RotateTransform(angle * 180 / Math.PI, tipPos.X, tipPos.Y));
        var wood = new LinearGradientBrush(Color.FromRgb(248, 211, 154), Color.FromRgb(193, 130, 75), 90);
        var pen = new Pen(new SolidColorBrush(Color.FromRgb(126, 81, 51)), 1.2);
        g.DrawRoundedRectangle(wood, pen, new Rect(tipPos.X - 15, tipPos.Y - 4, len + 30, 8), 4, 4);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(239, 183, 107)), pen, new Point(tipPos.X + 5, tipPos.Y), 6.6, 5);
        // Felt beater head, with a small golden binding; reads clearly against both cymbals and fur.
        g.DrawRoundedRectangle(new SolidColorBrush(Color.FromRgb(212, 66, 63)), pen, new Rect(tipPos.X - 20, tipPos.Y - 10.5, 27, 21), 9, 9);
        g.DrawLine(new Pen(new SolidColorBrush(Color.FromRgb(254, 224, 156)), 2.1), new Point(tipPos.X - 5, tipPos.Y - 9), new Point(tipPos.X - 5, tipPos.Y + 9));
        g.Pop();
    }

    private static void DrawTailRibbon(DrawingContext g, Geometry tail)
    {
        // Fitted bow near the curl: gold bell in the center, red ribbon tails.
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(201, 56, 55)), new Pen(new SolidColorBrush(Color.FromRgb(143, 43, 43)), 1.3),
            Geometry.Parse("M 578,313 Q 565,299 561,301 Q 556,310 576,318 Q 558,320 559,329 Q 568,335 581,322 Z M 580,317 Q 599,302 602,305 Q 606,314 585,321 Q 604,324 602,333 Q 594,337 580,322 Z"));
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 213, 114)), new Pen(new SolidColorBrush(Color.FromRgb(183, 120, 49)), 1.8), new Point(581, 319), 8.4, 8.4);
    }

    private static void DrawFestiveDetails(DrawingContext g)
    {
        // A sprig of holly on the little red Santa hat.
        g.PushTransform(new RotateTransform(-9, 332, 113));
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(207, 57, 57)), new Pen(new SolidColorBrush(Color.FromRgb(137, 45, 46)), 2.2), Geometry.Parse("M 250,125 Q 252,82 287,56 Q 316,42 344,52 Q 359,58 369,67 Q 334,75 311,87 Q 282,100 269,132 Z"));
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(251, 246, 232)), new Pen(new SolidColorBrush(Color.FromRgb(215, 207, 189)), 2.1), Geometry.Parse("M 245,119 Q 282,104 321,109 Q 341,110 355,114 Q 354,128 339,129 Q 289,119 250,136 Q 242,132 245,119 Z"));
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(255, 250, 235)), new Pen(new SolidColorBrush(Color.FromRgb(194, 187, 172)), 1.8), Geometry.Parse("M 331,60 Q 344,44 354,51 Q 368,58 366,71 Q 353,77 342,71 Q 331,68 331,60 Z"));
        g.DrawGeometry(new SolidColorBrush(Color.FromRgb(33, 116, 83)), null, Geometry.Parse("M 302,84 Q 294,70 281,70 Q 282,84 302,89 Z M 308,85 Q 320,69 331,73 Q 325,88 309,91 Z"));
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(239, 182, 88)), null, new Point(307, 86), 3.5, 3.5);
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(201, 61, 57)), null, new Point(310, 89), 3.1, 3.1);
        g.Pop();
    }

    private static void DrawPlaceholder(DrawingContext g)
    {
        g.DrawEllipse(new SolidColorBrush(Color.FromRgb(255, 219, 163)), new Pen(Brushes.Brown, 3), new Point(380, 330), 170, 175);
        g.DrawText(new FormattedText("鼓组插图未载入", CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Microsoft YaHei"), 26, Brushes.SaddleBrown, 1), new Point(266, 310));
    }
}
