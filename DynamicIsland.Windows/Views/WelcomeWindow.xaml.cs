using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.ViewModels;

namespace DynamicIsland.Windows.Views;

public partial class WelcomeWindow : Window
{
    private readonly IslandWindow _window;
    private readonly AppSettings _settings;
    private readonly IslandViewModel _island;
    private readonly FlowController? _flow;
    private readonly LocalSpeechOutput _voicePreview = new();
    private CancellationTokenSource? _previewCancellation;
    private readonly SettingsViewModel _training;
    private const int TrainingStep = 4;
    private bool _startedHere;
    private int _step;
    public bool Completed { get; private set; }
    private static readonly (string Name, string Eyebrow, string Title, string Description, string Hint)[] Steps =
    [
        ("Welcome", "WELCOME TO SUTRA", "Your desktop,\nmore in tune.", "A little space that keeps your music, tools, voice and assistant within reach. Let’s make it feel like yours.", "This is a live view of your actual island, not a demo."),
        ("Your Island", "MEET YOUR ISLAND", "Go ahead.\nMake it yours.", "Your island is already running above. Try expanding it or opening the assistant using the buttons below, then interact with the real island.", "The preview follows your real island as it changes."),
        ("Dictation", "SUTRA FLOW", "Say it.\nSee it written.", "Try dictation here. The dots in your island respond to your microphone, then your words appear in the practice box.", "Flow transcribes on your device. Your practice text stays here."),
        ("Sutra’s voice", "YOUR VOICE", "Find a voice\nyou actually like.", "Choose how Sutra sounds and preview it. Voice synthesis runs locally, and you can change your choice later.", "Your voice choice is saved when you finish setup."),
        ("Hey Sutra", "", "", "", ""),
        ("Finish", "READY WHEN YOU ARE", "That was just\nthe beginning.", "Your island is ready. Explore the assistant, music controls, timers and more—or return to this guide anytime in Assistant settings.", "Your desktop. Your pace. Your island.")
    ];

    public WelcomeWindow(AppSettings settings, IslandViewModel island, IslandWindow islandWindow, FlowController? flow, SettingsViewModel settingsViewModel)
    {
        InitializeComponent();
        _window = islandWindow;
        GalleryPicker.Chosen += PreviewPreset;
        _settings = settings; _island = island; _flow = flow;
        _training = settingsViewModel;
        TrainingPanel.DataContext = _training;
        _training.PropertyChanged += TrainingChanged;
        TrainingPanel.ReducedMotion = WelcomeLogo.ReducedMotion = island.IsReducedMotion;
        VoiceChoice.ItemsSource = LocalSpeechOutput.Voices;
        VoiceChoice.SelectedItem = LocalSpeechOutput.Voices.Contains(settings.VoiceName) ? settings.VoiceName : LocalSpeechOutput.Voices[0];
        WakeChoice.IsChecked = settings.WakeListeningEnabled;
        var pushKey = settings.FlowPushKey switch { "RightAlt" => "Right Alt", "RightShift" => "Right Shift", _ => "Right Ctrl" };
        FlowInstructions.Text = $"Click the box, hold {pushKey}, speak a sentence, then release.";
        FlowFeedback.Text = settings.FlowEnabled ? "Ready when you are." : "Sutra Flow is off. Enable it in Settings to try dictation.";
        PracticeText.IsReadOnly = !settings.FlowEnabled;
        LiveIslandPreview.Fill = new VisualBrush(islandWindow.ExpandedPreviewVisual) { Stretch = Stretch.Uniform, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
        PreviewFallback.Visibility = Visibility.Collapsed;
        _island.PropertyChanged += Island_PropertyChanged;
        if (_flow is not null) _flow.StatusChanged += Flow_StatusChanged;
        Closed += (_, _) =>
        {
            _training.PropertyChanged -= TrainingChanged;
            if (_startedHere) _training.CancelWakeTraining();
            _island.PropertyChanged -= Island_PropertyChanged;
            if (_flow is not null) _flow.StatusChanged -= Flow_StatusChanged;
            _previewCancellation?.Cancel();
            _voicePreview.Dispose();
            LiveIslandPreview.Fill = null;
        };
        ShowStep(); UpdateIslandStatus();
    }

    private void ShowStep()
    {
        var item = Steps[_step];
        Eyebrow.Text = item.Eyebrow; Headline.Text = item.Title; Description.Text = item.Description; Hint.Text = item.Hint;
        bool training = _step == TrainingStep;
        ProgressLabel.Text = $"Step {_step + 1} of {Steps.Length}";
        SectionTitle.Text = training ? "Voice training" : _step == 1 ? "Your Island" : "Getting started";
        OptionalHint.Visibility = training ? Visibility.Visible : Visibility.Collapsed;
        Navigation.ItemsSource = Steps.Select((step, i) => new
        {
            step.Name, Number = i + 1, Current = i == _step, Future = i > _step,
            Done = i < _step && (i != TrainingStep || _settings.WakeVoiceProfile?.IsValid == true)
        }).ToArray();

        if (_step != 3) { _previewCancellation?.Cancel(); _voicePreview.StopSpeaking(); }
        if (training) TrainingPanel.WakeRequested = WakeChoice.IsChecked == true;
        TrainingPanel.ShowSamples = false;
        TrainingPanel.Visibility = training ? Visibility.Visible : Visibility.Collapsed;
        Gallery.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        if (_step == 1) GalleryPicker.Populate(_training, _island, false);
        else GalleryPicker.Tag = null;
        TourPanel.Visibility = training || _step == 1 ? Visibility.Collapsed : Visibility.Visible;
        IslandPanel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        FlowPanel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        VoicePanel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;
        UpdateFooter();
    }

    private void PreviewPreset()
    {
        var preview = new DesktopPreviewWindow(_training, _island, false, _window)
        {
            Owner = this, TransitionSource = GalleryPicker.SelectedTile()
        };
        preview.UseSetup(_training, GalleryPicker);
        preview.ShowDialog();
        if (!IsVisible) return;
        if (preview.AdvanceSetup) { _step++; ShowStep(); }
        else GalleryPicker.FocusChoice();
    }

    private void TrainingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsViewModel.IsWakeTraining)) return;
        if (!_training.IsWakeTraining)
        {
            _startedHere = false;
            TrainingPanel.ShowSamples = false;
        }
        if (_step == TrainingStep) UpdateFooter();
    }

    private bool Dictating => FlowRecorder.IsRecording || _flow?.Status.State is FlowState.Listening or FlowState.Released;

    private void UpdateFooter()
    {
        bool training = _step == TrainingStep;
        bool active = training && _training.IsWakeTraining;
        bool optional = training && !_training.WakeTrainingComplete;
        BackButton.Visibility = _step == 0 ? Visibility.Hidden : Visibility.Visible;
        BackButton.Content = active && _startedHere ? "✕   Cancel training" : "←  Back";
        NextButton.Content = optional ? "Skip for now" : _step == Steps.Length - 1 ? "Finish setup  →" : "Continue  →";
        NextButton.Style = (Style)FindResource(optional ? "QuietButton" : "PrimaryButton");
        NextButton.Visibility = active && _startedHere ? Visibility.Collapsed : Visibility.Visible;
        StartTrainingButton.Visibility = training && !active ? Visibility.Visible : Visibility.Collapsed;
        StartTrainingButton.IsEnabled = !Dictating && _training.TrainWakeCommand.CanExecute(null);
        StartTrainingButton.Content = _training.WakeTrainingComplete ? "Train again" : "Start training";
        StartTrainingButton.Style = (Style)FindResource(optional ? "PrimaryButton" : "QuietButton");
        // Keep the primary action at the right edge both before and after enrollment.
        Grid.SetColumn(StartTrainingButton, optional ? 3 : 2);
        Grid.SetColumn(NextButton, optional ? 2 : 3);
        SampleDetailsButton.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
        SampleDetailsButton.Content = TrainingPanel.ShowSamples ? "Hide samples" : "Show samples";
        FooterHint.Text = training
            ? Dictating ? "Finish dictation before training." : active && !_startedHere ? "Training is running in Settings." : ""
            : _step == 0 ? "A short tour · skip or return anytime" : "Your island remains available while you explore";
    }

    private void StartTraining_Click(object sender, RoutedEventArgs e)
    {
        if (_step != TrainingStep || !_training.TrainWakeCommand.CanExecute(null)) return;
        if (Dictating) { UpdateFooter(); return; }
        _startedHere = true;
        _training.TrainWakeCommand.Execute(null);
    }

    private void SampleDetails_Click(object sender, RoutedEventArgs e)
    {
        if (_step != TrainingStep || !_training.IsWakeTraining) return;
        TrainingPanel.ShowSamples = !TrainingPanel.ShowSamples;
        UpdateFooter();
    }

    private void Island_PropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(IslandViewModel.IsExpanded) or nameof(IslandViewModel.IsQActive)) UpdateIslandStatus();
        if (e.PropertyName == nameof(IslandViewModel.IsReducedMotion))
            TrainingPanel.ReducedMotion = WelcomeLogo.ReducedMotion = _island.IsReducedMotion;
    }
    private void UpdateIslandStatus()
    {
        ToggleIslandButton.Content = _island.IsExpanded ? "Collapse the island" : "Expand the island";
        LiveStatus.Text = _island.IsQActive ? "Assistant is open in your island" : _island.IsExpanded ? "Your island is expanded" : "Your island is live";
    }
    private void ToggleIsland_Click(object sender, RoutedEventArgs e)
    {
        _island.ToggleExpandedCommand.Execute(null);
        IslandActionStatus.Text = "That changed your actual island. Try interacting with it above.";
    }
    private async void OpenAssistant_Click(object sender, RoutedEventArgs e)
    {
        if (!_settings.QEnabled) { IslandActionStatus.Text = "Enable Sutra Assistant in Settings to open it."; return; }
        try { await _island.StartChatAsync(); _island.IsExpanded = true; IslandActionStatus.Text = "Assistant is open in your island. Connect a provider in Settings when you are ready to ask."; }
        catch (Exception ex) { IslandActionStatus.Text = "Couldn’t open Assistant: " + ex.Message; }
    }
    private void Flow_StatusChanged(object? sender, FlowStatus status)
    {
        if (_step == TrainingStep) UpdateFooter();
        FlowFeedback.Text = status.State switch
        {
            FlowState.Listening => "Listening… keep holding the key.",
            FlowState.Released or FlowState.Polishing => "Turning your words into text…",
            FlowState.Pasted => "Nice—your words arrived in the practice box.",
            FlowState.Error => status.Detail,
            _ => _settings.FlowEnabled ? "Ready for another try." : "Enable Sutra Flow in Settings to try dictation."
        };
    }
    private async void PreviewVoice_Click(object sender, RoutedEventArgs e)
    {
        _previewCancellation?.Cancel();
        _voicePreview.StopSpeaking();
        using var preview = new CancellationTokenSource();
        _previewCancellation = preview;
        PreviewVoiceButton.IsEnabled = false;
        VoiceFeedback.Text = "Preparing your local voice…";
        try
        {
            await _voicePreview.SpeakAsync("Hello, I’m Sutra. It’s nice to meet you.", VoiceChoice.SelectedItem as string ?? LocalSpeechOutput.Voices[0], preview.Token);
            if (!preview.IsCancellationRequested) VoiceFeedback.Text = "That’s your local voice. Try another, or continue.";
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { VoiceFeedback.Text = "Voice preview unavailable: " + ex.Message; }
        finally
        {
            if (ReferenceEquals(_previewCancellation, preview)) _previewCancellation = null;
            PreviewVoiceButton.IsEnabled = true;
        }
    }
    private void Back_Click(object sender, RoutedEventArgs e)
    {
        if (_step == TrainingStep && _startedHere) { _training.CancelWakeTraining(); return; }
        if (_step == TrainingStep) WakeChoice.IsChecked = TrainingPanel.WakeRequested;
        if (_step > 0) { _step--; ShowStep(); }
    }
    private void Header_Drag(object sender, MouseButtonEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed) DragMove(); }
    private void Close_Click(object sender, RoutedEventArgs e) => Close();
    private void Next_Click(object sender, RoutedEventArgs e)
    {
        if (_step == TrainingStep)
        {
            if (_startedHere) return;
            WakeChoice.IsChecked = TrainingPanel.WakeRequested;
        }
        if (_step < Steps.Length - 1) { _step++; ShowStep(); return; }
        _settings.VoiceName = VoiceChoice.SelectedItem as string ?? LocalSpeechOutput.Voices[0];
        _settings.WakeListeningEnabled = WakeChoice.IsChecked == true;
        Completed = true;
        Close();
    }
}
