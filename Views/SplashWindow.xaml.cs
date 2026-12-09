using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using PcChecker.Services;

namespace PcChecker.Views;

public partial class SplashWindow : Window
{
    private readonly DateTime startedAt = DateTime.UtcNow;
    private bool isClosing;

    public SplashWindow()
    {
        InitializeComponent();

        LoadLogo();
        Loaded += OnLoaded;
    }

    public void SetStatus(string message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => SetStatus(message)));
            return;
        }

        SplashStatusText.Text = message;
    }

    public async Task FinishAsync(TimeSpan minimumVisible)
    {
        var elapsed = DateTime.UtcNow - startedAt;
        if (elapsed < minimumVisible)
        {
            await Task.Delay(minimumVisible - elapsed);
        }

        await FadeOutAsync();
    }

    private void LoadLogo()
    {
        var image = LogoLoader.TryLoad(256);
        if (image is null)
        {
            LogoImage.Visibility = Visibility.Collapsed;
            LogoFallback.Visibility = Visibility.Visible;
            return;
        }

        LogoImage.Source = image;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var fade = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(1100))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
        };

        Root.BeginAnimation(OpacityProperty, fade);

        var scaleIn = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 };
        LogoScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(1500)) { EasingFunction = scaleIn });
        LogoScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.78, 1, TimeSpan.FromMilliseconds(1500)) { EasingFunction = scaleIn });

        var shimmer = new DoubleAnimation(-210, 430, TimeSpan.FromMilliseconds(2600))
        {
            RepeatBehavior = RepeatBehavior.Forever,
            EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
        };

        ProgressShift.BeginAnimation(TranslateTransform.XProperty, shimmer);
    }

    private Task FadeOutAsync()
    {
        if (isClosing)
        {
            return Task.CompletedTask;
        }

        isClosing = true;

        var completion = new TaskCompletionSource();

        var fadeOut = new DoubleAnimation(0, TimeSpan.FromMilliseconds(320))
        {
            EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseIn }
        };

        fadeOut.Completed += (_, _) =>
        {
            try
            {
                Close();
            }
            catch (InvalidOperationException)
            {
            }

            completion.TrySetResult();
        };

        Root.BeginAnimation(OpacityProperty, fadeOut);
        return completion.Task;
    }
}
