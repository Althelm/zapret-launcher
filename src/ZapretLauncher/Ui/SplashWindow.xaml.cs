using System.Windows;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace ZapretLauncher.Ui;

/// <summary>
/// Startup splash: the red door opens, then "ZAPRET" fades in.
/// Total ~1.8 s, click anywhere to skip; plays a subtle drone flyby sound.
/// </summary>
public partial class SplashWindow : Window
{
    private readonly DispatcherTimer _timer;
    private bool _closing;

    public SplashWindow()
    {
        InitializeComponent();
        SkipHint.Text = Core.Loc.Instance["splash.skip"];
        _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1800) };
        _timer.Tick += (_, _) => BeginClose();
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaySound();
        Animate();
        _timer.Start();
    }

    private static void PlaySound()
    {
        try
        {
            // MediaPlayer cannot read pack URIs directly — extract the embedded WAV to temp once
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "zapret_splash.wav");
            if (!System.IO.File.Exists(path))
            {
                using var src = System.Windows.Application.GetResourceStream(
                    new Uri("pack://application:,,,/ZapretLauncher;component/Assets/splash.wav")).Stream;
                using var dst = System.IO.File.Create(path);
                src.CopyTo(dst);
            }
            var player = new System.Windows.Media.MediaPlayer { Volume = 0.55 };
            player.Open(new Uri(path));
            player.MediaEnded += (_, _) => player.Close();
            player.Play();
        }
        catch (Exception ex)
        {
            Core.CrashReporter.Report(ex, "splash.sound");
        }
    }

    private void Animate()
    {
        var ease = new CubicEase { EasingMode = EasingMode.EaseOut };

        // stage fade in
        Animate(Stage, OpacityProperty, 0, 1, 250, ease, 0);
        Animate(SkipHint, OpacityProperty, 0, 0.8, 400, ease, 600);

        // door swings open (left panel collapses toward the hinge) + slight zoom
        Animate(LeftPanel, System.Windows.Media.ScaleTransform.ScaleXProperty, 1, 0.22, 850, ease, 120);
        Animate(DoorScale, System.Windows.Media.ScaleTransform.ScaleXProperty, 0.94, 1.04, 900, ease, 60);
        Animate(DoorScale, System.Windows.Media.ScaleTransform.ScaleYProperty, 0.94, 1.04, 900, ease, 60);

        // full lockup (ZAPRET letters) crossfades in over the animated door
        Animate(FullLogo, OpacityProperty, 0, 1, 420, ease, 950);
        Animate(Door, OpacityProperty, 1, 0, 420, ease, 950);
    }

    private void Animate(System.Windows.DependencyObject target, DependencyProperty p,
        double from, double to, int ms, IEasingFunction ease, int beginMs)
    {
        var anim = new DoubleAnimation
        {
            From = from,
            To = to,
            Duration = TimeSpan.FromMilliseconds(ms),
            EasingFunction = ease,
            FillBehavior = FillBehavior.HoldEnd,
        };
        Storyboard.SetTarget(anim, target);
        Storyboard.SetTargetProperty(anim, new PropertyPath(p));
        var sb = new Storyboard { BeginTime = TimeSpan.FromMilliseconds(beginMs) };
        sb.Children.Add(anim);
        sb.Begin(this);
    }

    private void OnSkip(object sender, System.Windows.Input.MouseButtonEventArgs e) => BeginClose();

    private void BeginClose()
    {
        if (_closing) return;
        _closing = true;
        _timer.Stop();

        var fade = new DoubleAnimation { To = 0, Duration = TimeSpan.FromMilliseconds(200) };
        fade.Completed += (_, _) => Close();
        BeginAnimation(OpacityProperty, fade);
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        base.OnClosed(e);
    }
}
