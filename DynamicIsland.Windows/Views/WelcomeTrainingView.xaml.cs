using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media.Animation;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.ViewModels;
using Brush = System.Windows.Media.Brush;
using Stage = DynamicIsland.Windows.Services.Q.WakeTrainingStage;

namespace DynamicIsland.Windows.Views;

public partial class WelcomeTrainingView : System.Windows.Controls.UserControl
{
    private static readonly DependencyProperty SlideProperty = DependencyProperty.Register(
        "Slide", typeof(double), typeof(WelcomeTrainingView), new PropertyMetadata(0d,
            (sender, _) => ((WelcomeTrainingView)sender).ArrangePanels()));

    private bool _showSamples, _split, _ready;
    public bool WakeRequested { get => WakeSwitch.IsChecked == true; set => WakeSwitch.IsChecked = value; }
    public bool ShowSamples
    {
        get => _showSamples;
        set { _showSamples = value; Present(); }
    }

    public bool ReducedMotion
    {
        get => Mascot.ReducedMotion;
        set
        {
            Mascot.ReducedMotion = Orbit.ReducedMotion = Traces.ReducedMotion = value;
            if (value) BeginAnimation(SlideProperty, null);
        }
    }

    public WelcomeTrainingView()
    {
        InitializeComponent();
        SizeChanged += (_, _) => ArrangePanels();
        IsVisibleChanged += (_, _) => { if (!IsVisible) BeginAnimation(SlideProperty, null); else Present(); };
        DataContextChanged += (_, args) =>
        {
            if (args.OldValue is SettingsViewModel old)
                PropertyChangedEventManager.RemoveHandler(old, OnProgress, nameof(SettingsViewModel.WakeTrainingStatus));
            if (args.NewValue is SettingsViewModel current)
                PropertyChangedEventManager.AddHandler(current, OnProgress, nameof(SettingsViewModel.WakeTrainingStatus));
            Present();
        };
    }

    private void OnProgress(object? sender, PropertyChangedEventArgs args) => Present();

    private void Present()
    {
        if (DataContext is not SettingsViewModel model) return;
        int count = model.WakeTrainingAcceptedCount;
        _ready = model.WakeTrainingComplete;
        var stage = model.WakeTrainingStage;
        bool split = ShowSamples && model.IsWakeTraining && !_ready;
        if (_split != split)
        {
            _split = split;
            double from = (double)GetValue(SlideProperty), to = split ? 1 : 0;
            SetValue(SlideProperty, to);
            if (IsVisible && !ReducedMotion)
                BeginAnimation(SlideProperty, new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(340))
                {
                    FillBehavior = FillBehavior.Stop,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseInOut }
                });
        }
        ArrangePanels();
        Mascot.Expression = _ready ? SutraMascotExpression.Happy : SutraMascotExpression.Open;
        Mascot.State = model.WakeTrainingListening ? QRunState.Listening : _ready ? QRunState.Complete : QRunState.Idle;
        WakeSwitch.Visibility = _ready ? Visibility.Visible : Visibility.Collapsed;

        var ice = WelcomeTrainingMeter.Ice;
        var amber = WelcomeTrainingMeter.Amber;
        var mint = WelcomeTrainingMeter.Mint;
        (string title, string message, string status, Brush color) = stage switch
        {
            Stage.Preparing => ("Say “Hey Sutra”", "Wait for the listening prompt.", "Starting microphone…", ice),
            Stage.Listening when model.WakeTrainingListening =>
                ("Say “Hey Sutra”", "Speak naturally, then pause.", $"Listening   ·   Sample {count + 1} of 5", ice),
            Stage.Listening => ("Voice training", "Stopping microphone…", "", ice),
            Stage.Checking => ("Say “Hey Sutra”", "Speak naturally, then pause.", $"Checking sample {count + 1} of 5…", ice),
            Stage.Accepted => ("Say “Hey Sutra”", "Speak naturally, then pause.", $"Sample {count} matched", mint),
            Stage.Retry => ("One more try", count == 0 ? "Say just the wake phrase." :
                count == 1 ? "We kept your first sample." : $"We kept your first {count} samples.",
                "Wait for the next prompt", amber),
            Stage.Saving => ("All five matched", "Saving your voice profile…", "", mint),
            Stage.Complete when _ready => ("Your voice profile is ready", "You can retrain in Settings at any time.", "", mint),
            Stage.Canceled => ("Training stopped", model.WakeTrainingStatus, "", amber),
            Stage.Failed => ("Training couldn’t finish", model.WakeTrainingStatus, "", amber),
            _ => ("Set up “Hey Sutra”", "Say the phrase five times so Sutra can recognize your voice.",
                model.WakeListeningEnabled ? "Training uses your microphone. Wake listening resumes afterward."
                    : "Training uses your microphone. Wake listening stays off.", WelcomeTrainingMeter.Muted)
        };
        Heading.Text = title;
        if (Message.Text != message) { Message.Text = message; MessageScroller.ScrollToTop(); }
        Status.Text = status;
        Status.Foreground = color;
        Status.Visibility = status.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        var announcement = $"{title}. {message} {status}";
        if (AutomationProperties.GetName(Heading) == announcement) return;
        AutomationProperties.SetName(Heading, announcement);
        if (IsVisible && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            UIElementAutomationPeer.CreatePeerForElement(Heading)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void ArrangePanels()
    {
        if (ActualWidth <= 0) return;
        var slide = (double)GetValue(SlideProperty);
        Prompt.Width = _split ? ActualWidth * .48 : Math.Min(620, ActualWidth);
        PromptShift.X = -ActualWidth * .26 * slide;
        Samples.Width = ActualWidth * .52;
        SamplesShift.X = 28 * (1 - slide);
        Samples.Opacity = Math.Clamp((slide - .18) / .82, 0, 1);
        Samples.Visibility = slide > 0 ? Visibility.Visible : Visibility.Collapsed;
        OrbitScale.ScaleX = OrbitScale.ScaleY = _ready ? .86 : 1 - .15 * slide;
    }
}
