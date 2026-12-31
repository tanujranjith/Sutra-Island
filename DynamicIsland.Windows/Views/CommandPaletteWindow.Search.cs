using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.ViewModels;
using Brushes = System.Windows.Media.Brushes;

namespace DynamicIsland.Windows.Views;

public partial class CommandPaletteWindow
{
    private enum SearchMode { Google, Assistant }
    private enum SearchLayout { Composer, Working, Answer }
    private SearchMode? _searchMode;
    private bool _screenQuestion, _readingScreens, _largeAnswer;
    private void ExpandAnswer_Click(object sender,RoutedEventArgs e)
    {
        _largeAnswer=!_largeAnswer;
        SearchAnswerScroll.MaxHeight=_largeAnswer ? Math.Max(220,(_paletteWorkArea?.Height ?? 800)*.68) : 335;
        _searchLayout=null;
        RefreshSearch();
    }
    private SearchLayout? _searchLayout;
    private IslandViewModel? _searchAssistant;
    private CancellationTokenSource? _searchTurn;
    private bool _searchTurnVisible;
    private bool _searchTurnStarted;
    private bool _searchStopped;
    private bool SearchMotionEnabled => _presentationMotionEnabled && _searchAssistant?.IsReducedMotion == false;

    private void AttachSearch(IslandViewModel? assistant)
    {
        _searchAssistant = assistant;
        RefreshSearchAvailability();
        if (assistant is null) return;
        SearchSurface.DataContext = null;
        SearchWorking.IsVisibleChanged += (_, _) => UpdateSearchPulse();
        assistant.PropertyChanged += SearchAssistantChanged;
        Closed += (_, _) => assistant.PropertyChanged -= SearchAssistantChanged;
    }

    private void RefreshSearchAvailability()
    {
        var settings = _searchAssistant?.Settings;
        OpenGoogleSearch.Visibility = VisibleWhen(settings?.GoogleSearchEnabled == true);
        OpenAiSearch.Visibility = VisibleWhen(settings?.QEnabled == true);
        SearchGoogleMode.Visibility = OpenGoogleSearch.Visibility;
        SearchAiMode.Visibility = OpenAiSearch.Visibility;
    }

    private static Visibility VisibleWhen(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    private void GoogleMode_Click(object sender, RoutedEventArgs e) => OpenSearch(SearchMode.Google);
    private void AiMode_Click(object sender, RoutedEventArgs e) => OpenSearch(SearchMode.Assistant);

    internal void OpenStandardChat()
    {
        _screenQuestion=false;
        OpenSearch(SearchMode.Assistant, "");
    }

    internal async Task<bool> TryOpenSearchCommandAsync()
    {
        if (_viewModel.SelectedSuggestion is { IsCalculation: true }) return false;
        var match = PaletteSelection.Resolve(_viewModel.Query, _viewModel.SelectedSuggestion?.Command, _viewModel.SelectedSuggestion?.Argument);
        var mode = match?.Command.Id switch
        {
            PaletteCommand.GoogleSearch when _searchAssistant?.Settings.GoogleSearchEnabled == true => SearchMode.Google,
            PaletteCommand.Chat or PaletteCommand.Ask or PaletteCommand.AskScreen when _searchAssistant?.Settings.QEnabled == true => SearchMode.Assistant,
            _ => (SearchMode?)null
        };
        if (mode is null || match is null) return false;
        _screenQuestion=match.Command.Id==PaletteCommand.AskScreen;
        OpenSearch(mode.Value, match.Argument);
        if (match.Argument.Length > 0) await SubmitSearchAsync();
        return true;
    }

    private void OpenSearch(SearchMode mode, string? query = null)
    {
        if (IsDismissing || _searchTurn is not null) return;
        if (_searchMode is null)
        {
            var command = CommandCatalog.Match(_viewModel.Query);
            SearchBox.Text = query ?? (command?.Command.Id is PaletteCommand.Ask or PaletteCommand.GoogleSearch
                ? command.Argument : _viewModel.Query);
            PaletteSurface.Visibility = Visibility.Collapsed;
            SearchSurface.Visibility = Visibility.Visible;
        }
        var leavingAssistant = _searchMode == SearchMode.Assistant && mode == SearchMode.Google;
        if (mode == SearchMode.Google) _screenQuestion=false;
        _searchMode = mode;
        SearchSurface.DataContext = mode == SearchMode.Assistant ? _searchAssistant : null;
        if (leavingAssistant)
        {
            _searchTurnVisible = false;
            _searchAssistant?.CloseSearchChat();
        }
        SearchConsent.Visibility = Visibility.Collapsed;
        SetSearchError("");
        RefreshSearch();
        FocusSearchBox();
    }

    private void FocusSearchBox()
    {
        SearchBox.Focus();
        Keyboard.Focus(SearchBox);
        SearchBox.CaretIndex = SearchBox.Text.Length;
    }

    private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
    {
        if (_searchMode is null) return;
        SetSearchError("");
        UpdateSearchSubmit();
    }

    private void UpdateSearchSubmit()
    {
        var google = _searchMode == SearchMode.Google;
        var hasQuery = !string.IsNullOrWhiteSpace(SearchBox.Text);
        AllowSearch.IsEnabled = hasQuery;
        SearchPlaceholder.Visibility = VisibleWhen(!hasQuery);
        var followUp = _searchMode == SearchMode.Assistant && _searchTurnVisible;
        SendSearchFollowUp.IsEnabled = hasQuery && _searchTurn is null && SearchConsent.Visibility != Visibility.Visible;
        SubmitSearchLabel.Text = google ? (hasQuery ? "Show Google results" : "Open Google") : _searchTurnVisible ? "Send follow-up" : "Ask Sutra";
        SubmitSearch.Visibility = VisibleWhen(!followUp && _searchTurn is null && SearchConsent.Visibility != Visibility.Visible &&
            (hasQuery || (google && _searchAssistant?.Settings.GoogleSearchOpenHomepageWhenEmpty == true)));
        SubmitSearch.IsEnabled = _searchTurn is null;
    }

    private async void SubmitSearch_Click(object sender, RoutedEventArgs e) => await SubmitSearchAsync();

    private void CopySearchReply_Click(object sender, RoutedEventArgs e)
    {
        try { _searchAssistant?.CopyQResponse(); }
        catch (System.Runtime.InteropServices.ExternalException) { SetSearchError("Couldn't copy the answer. Try again."); }
    }

    private async void SearchAllow_Click(object sender, RoutedEventArgs e)
    {
        _searchAssistant?.AcceptQDisclosure();
        SearchConsent.Visibility = Visibility.Collapsed;
        await SubmitSearchAsync();
    }

    private async Task SubmitSearchAsync()
    {
        if (_searchAssistant is not { } assistant || _searchTurn is not null || IsDismissing) return;
        var query = SearchBox.Text.Trim();
        SetSearchError("");
        if (_searchMode == SearchMode.Google)
        {
            if (query.Length == 0 && !assistant.Settings.GoogleSearchOpenHomepageWhenEmpty) return;
            _commandHistory.Remember(query.Length == 0 ? "google" : $"google {query}");
            await _viewModel.OpenGoogleResultsAsync(query);
            if (_searchMode == SearchMode.Google && _viewModel.IsStatusError) SetSearchError(_viewModel.StatusMessage);
            return;
        }
        if (_searchMode != SearchMode.Assistant || query.Length == 0) return;
        if (assistant.QNeedsConsent)
        {
            SearchConsent.Visibility = Visibility.Visible;
            UpdateSearchSubmit();
            return;
        }
        if (!assistant.Settings.QEnabled || assistant.QCanStop)
        {
            SetSearchError(assistant.Settings.QEnabled ? "Sutra is already working on a request." : "Sutra Assistant is disabled in Settings.");
            return;
        }

        // Keep screen context explicit for every turn until this chat is dismissed.
        _readingScreens=_screenQuestion;
        _commandHistory.Remember((_readingScreens?"ask screen ":"ask ")+query);
        if (_readingScreens)
        {
            ScreenQuestionText.Text=query;
            var count=assistant.Settings.QAskAllDisplays ? System.Windows.Forms.Screen.AllScreens.Length : 1;
            ScreenStatus.Text=count==1 ? "Reading your screen…" : $"Reading {count} screens…";
            ExternalChip.Visibility=VisibleWhen(count>1);
            ExternalChip.Text=count==2 ? "2 · External" : $"{count-1} external displays";
        }
        using var turn = new CancellationTokenSource();
        _searchTurn = turn;
        _searchTurnVisible = false;
        _searchTurnStarted = false;
        _searchStopped = false;
        SearchBox.Clear();
        SearchAnswerScroll.ScrollToTop();
        RefreshSearch();
        var failed = false;
        try
        {
            await assistant.StartSearchChatAsync(query, turn.Token, _readingScreens);
        }
        catch (OperationCanceledException) when (turn.IsCancellationRequested)
        {
            if (ReferenceEquals(_searchTurn, turn)) _searchStopped = true;
        }
        catch (Exception)
        {
            failed = true;
        }
        finally
        {
            if (ReferenceEquals(_searchTurn, turn))
            {
                _searchTurn = null;
                _searchTurnVisible = true;
                if ((_searchStopped || failed || assistant.QState == QRunState.Error) && SearchBox.Text.Length == 0)
                    SearchBox.Text = query;
                if (failed) SetSearchError("Sutra couldn’t send this question. Try again.");
                RefreshSearch();
                if (IsActive && !IsDismissing && !IsKeyboardFocusWithin) FocusSearchBox();
            }
        }
    }

    private void StopSearch_Click(object sender, RoutedEventArgs e)
    {
        _searchStopped = true;
        _searchTurn?.Cancel();
    }

    private void CloseSearch_Click(object sender, RoutedEventArgs e) => SafeClose();

    private void SearchAssistantChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_searchMode != SearchMode.Assistant ||
            e.PropertyName is not (nameof(IslandViewModel.QState) or nameof(IslandViewModel.QResponse) or nameof(IslandViewModel.QIsSearching))) return;
        // The reply bindings handle text updates once the card is open.
        if (_searchTurnVisible && e.PropertyName is (nameof(IslandViewModel.QResponse) or nameof(IslandViewModel.QIsSearching))) return;
        var assistant = _searchAssistant!;
        if (_searchTurn is not null && assistant.QState is QRunState.Thinking or QRunState.Streaming)
            _searchTurnStarted = true;
        if (_searchTurnStarted && (assistant.QResponse.Length > 0 || assistant.QHasActionFeedback ||
            assistant.QState is QRunState.Complete or QRunState.Error or QRunState.Cancelled))
            _searchTurnVisible = true;
        RefreshSearch();
    }

    private void RefreshSearch()
    {
        var assistant = _searchAssistant!;
        var google = _searchMode == SearchMode.Google;
        var working = _searchTurn is not null && !_searchTurnVisible;
        var answer = !google && _searchTurnVisible;
        var revealComposer = answer && _searchTurn is null && SearchComposer.Visibility != Visibility.Visible;
        var reading=working && _readingScreens;
        SearchCard.Visibility = VisibleWhen(!working || reading);
        SearchWorking.Visibility = VisibleWhen(working && !reading);
        if (ScreenReading.Visibility != VisibleWhen(reading))
        {
            ScreenReading.Visibility=VisibleWhen(reading);
            ScanIcon.BeginAnimation(OpacityProperty,reading && SearchMotionEnabled ?
                new DoubleAnimation(.45,1,TimeSpan.FromMilliseconds(680)){AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever}:null);
        }
        SearchWorkingStatus.Text = _searchTurnStarted && assistant.QIsSearching ? "Searching…" : "Thinking…";
        SearchAssistantHeader.Visibility = VisibleWhen(!google);
        SearchAnswerActions.Visibility = VisibleWhen(answer);
        SearchAnswer.Visibility = VisibleWhen(answer);
        StopSearchReply.Visibility = VisibleWhen(answer && _searchTurn is not null);
        SearchReply.Visibility = VisibleWhen(answer && _searchTurnStarted && (assistant.QResponse.Length > 0 || assistant.QSearchUsed));
        SearchTurnStatus.Text = _searchStopped || assistant.QState == QRunState.Cancelled ? "Answer stopped." : assistant.QState == QRunState.Error
            ? (string.IsNullOrWhiteSpace(assistant.QError) ? "Sutra couldn’t answer. Try again." : assistant.QError)
            : !assistant.QHasActionFeedback && assistant.QResponse.Length == 0 && _searchTurn is null &&
              SearchError.Visibility != Visibility.Visible ? "Sutra returned an empty answer." : "";
        SearchTurnStatus.Visibility = VisibleWhen(answer && SearchTurnStatus.Text.Length > 0);
        SearchComposer.Visibility = VisibleWhen(_searchTurn is null);
        SearchComposerDivider.Visibility = VisibleWhen(answer && _searchTurn is null);
        SearchModeButtons.Visibility = VisibleWhen(!answer);
        SearchModeIcon.Visibility = VisibleWhen(!answer);
        SendSearchFollowUp.Visibility = VisibleWhen(answer);
        SearchModeIcon.Text = google ? "\uE721" : "\uE945";
        SearchHeading.Text = _screenQuestion ? "Ask Screen" : "Sutra Assistant";
        SearchPlaceholder.Text = google ? "Search Google" : _screenQuestion
            ? (answer ? "Ask about your screen again" : "Ask about your screen")
            : answer ? "Ask a follow-up" : "Ask Sutra a question";
        AutomationProperties.SetName(SearchBox, SearchPlaceholder.Text);
        SearchGoogleMode.FontWeight = google ? FontWeights.Bold : FontWeights.Normal;
        SearchAiMode.FontWeight = google ? FontWeights.Normal : FontWeights.Bold;
        SearchGoogleMode.Foreground = google ? Brushes.White : Brushes.Silver;
        SearchAiMode.Foreground = google ? Brushes.Silver : Brushes.White;
        UpdateSearchSubmit();
        PresentSearchLayout(working && !reading ? SearchLayout.Working : answer ? SearchLayout.Answer : SearchLayout.Composer);
        if (revealComposer && SearchMotionEnabled)
            AnimateSearchEntry(SearchComposer, SearchComposerOffset, 0.2, 7, 180);
    }

    private void UpdateSearchPulse()
    {
        var animate = SearchWorking.IsVisible && SearchMotionEnabled;
        for (var i = 0; i < SearchPulse.Children.Count; i++)
        {
            var dot = SearchPulse.Children[i];
            dot.BeginAnimation(OpacityProperty, animate ? new DoubleAnimation(0.28, 1, TimeSpan.FromMilliseconds(440))
            {
                AutoReverse = true,
                RepeatBehavior = RepeatBehavior.Forever,
                BeginTime = TimeSpan.FromMilliseconds(120 * i)
            } : null);
        }
    }

    private void PresentSearchLayout(SearchLayout layout)
    {
        if (_searchLayout == layout) return;
        _searchLayout = layout;
        double target = layout switch { SearchLayout.Working => 224, SearchLayout.Answer => _largeAnswer ? 840 : 560, _ => 520 };
        if (_paletteWorkArea is { } area) target = Math.Min(target, Math.Max(1, area.Width - 16));

        // Size the native window once so wrapped text does not reflow on every animation frame.
        Width = target;
        QueuePalettePlacement();
        if (!SearchMotionEnabled) return;

        var expanding = layout == SearchLayout.Answer;
        var duration = expanding ? 250 : 180;
        SearchTransitionScale.BeginAnimation(ScaleTransform.ScaleXProperty,
            SearchEntryAnimation(expanding ? 0.82 : 0.94, 1, duration));
        SearchTransitionScale.BeginAnimation(ScaleTransform.ScaleYProperty,
            SearchEntryAnimation(expanding ? 0.92 : 0.96, 1, duration));
        AnimateSearchEntry(SearchSurface, SearchTransitionOffset, 0.45, -7, duration);
        if (expanding)
            AnimateSearchEntry(SearchAnswerScroll, SearchAnswerOffset, 0.1, 9, 250);
    }

    private static DoubleAnimation SearchEntryAnimation(double from, double to, int milliseconds) =>
        new(from, to, TimeSpan.FromMilliseconds(milliseconds))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.Stop
        };

    private static void AnimateSearchEntry(UIElement element, TranslateTransform offset, double opacity, double y, int milliseconds)
    {
        element.BeginAnimation(OpacityProperty, SearchEntryAnimation(opacity, 1, milliseconds));
        offset.BeginAnimation(TranslateTransform.YProperty, SearchEntryAnimation(y, 0, milliseconds));
    }

    private void SetSearchError(string message)
    {
        SearchError.Text = message;
        SearchError.Visibility = VisibleWhen(message.Length > 0);
    }

    private void ResetSearch()
    {
        if (_searchMode is null) return;
        _screenQuestion=_readingScreens=_largeAnswer=false;
        ScreenReading.Visibility=Visibility.Collapsed;
        ScanIcon.BeginAnimation(OpacityProperty,null);
        ScreenQuestionText.Text="";
        SearchAnswerScroll.MaxHeight=335;
        _searchMode = null;
        _searchLayout = null;
        var turn = _searchTurn;
        _searchTurn = null;
        turn?.Cancel();
        SearchSurface.DataContext = null;
        _searchAssistant?.CloseSearchChat();
        _searchTurnVisible = false;
        _searchTurnStarted = false;
        _searchStopped = false;
        SearchBox.Clear();
        SearchSurface.Visibility = Visibility.Collapsed;
        PaletteSurface.Visibility = Visibility.Visible;
        SearchSurface.BeginAnimation(OpacityProperty, null);
        SearchTransitionOffset.BeginAnimation(TranslateTransform.YProperty, null);
        SearchTransitionScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
        SearchTransitionScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
        SearchAnswerScroll.BeginAnimation(OpacityProperty, null);
        SearchAnswerOffset.BeginAnimation(TranslateTransform.YProperty, null);
        SearchComposer.BeginAnimation(OpacityProperty, null);
        SearchComposerOffset.BeginAnimation(TranslateTransform.YProperty, null);
        Width = 640;
    }
}
