using System.Windows;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Infrastructure.CommandPalette;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyGoogleBrowserAsync(IslandViewModel island, IslandWindow window,
        MediaSessionService media, TimerAlarmService timers, TimerAlarmViewModel timerVm,
        Action<bool, string> check, string output)
    {
        var settings = island.Settings;
        var originalEnabled = settings.GoogleSearchEnabled;
        var originalHomepage = settings.GoogleSearchOpenHomepageWhenEmpty;
        var originalSafeSearch = settings.GoogleSearchSafeSearch;
        var originalLanguage = settings.GoogleSearchLanguage;
        var originalRecents = settings.PaletteRecents.ToArray();
        var host = new SutraPaletteHost(island, window);
        var runner = new CommandRunner(island, media, new PaletteAudioFixture(), timers, timerVm, host);
        try
        {
            settings.GoogleSearchEnabled = true;
            settings.GoogleSearchOpenHomepageWhenEmpty = true;
            settings.GoogleSearchSafeSearch = true;
            settings.GoogleSearchLanguage = "hi";
            var result = await runner.ExecuteAsync(CommandCatalog.Match("google C# & C++")!);
            check(result.Close && !result.IsError && host.LastBrowserDestination?.AbsoluteUri ==
                "https://www.google.com/search?q=C%23%20%26%20C%2B%2B&hl=hi&lr=lang_hi&safe=active",
                "Google command queues an encoded default-browser search with selected language and SafeSearch");

            settings.GoogleSearchSafeSearch = false;
            settings.GoogleSearchLanguage = "auto";
            result = await runner.ExecuteAsync(CommandCatalog.Match("google")!);
            check(result.Close && !result.IsError && host.LastBrowserDestination?.AbsoluteUri == "https://www.google.com/",
                "Bare Google command queues the homepage when the empty-query preference allows it");

            var previousDestination = host.LastBrowserDestination;
            settings.GoogleSearchOpenHomepageWhenEmpty = false;
            result = await runner.ExecuteAsync(CommandCatalog.Match("google")!);
            check(!result.Close && result.IsError && ReferenceEquals(previousDestination, host.LastBrowserDestination),
                "Google requires a query without launching or closing when empty-query homepage is disabled");

            settings.GoogleSearchEnabled = false;
            var disabledPalette = new CommandPaletteViewModel(runner, settings) { Query = "google" };
            check(disabledPalette.Suggestions.All(item => item.Command?.Id != PaletteCommand.GoogleSearch),
                "Disabling Google search removes its command from palette suggestions");
            result = await runner.ExecuteAsync(CommandCatalog.Match("google disabled request")!);
            check(!result.Close && result.IsError && ReferenceEquals(previousDestination, host.LastBrowserDestination),
                "Disabled Google search cannot queue a browser even when its command is invoked directly");

            settings.GoogleSearchEnabled = true;
            var pendingSave = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var saveStarted = false;
            var closeRequested = false;
            var queueObservedBeforeClose = false;
            var closeObservedBeforeSave = false;
            var palette = new CommandPaletteViewModel(runner, settings, () =>
            {
                saveStarted = true;
                return pendingSave.Task;
            }) { Query = "google immediate handoff verification" };
            palette.CloseRequested += (_, _) =>
            {
                closeRequested = true;
                queueObservedBeforeClose = host.LastBrowserDestination?.AbsoluteUri ==
                    "https://www.google.com/search?q=immediate%20handoff%20verification";
                closeObservedBeforeSave = !saveStarted;
            };
            var execution = palette.ExecuteAsync();
            try
            {
                check(closeRequested && queueObservedBeforeClose && closeObservedBeforeSave && saveStarted && !execution.IsCompleted,
                    "Google queues its browser handoff and requests palette dismissal before waiting for settings persistence");
            }
            finally
            {
                pendingSave.TrySetResult();
                await execution;
            }
            check(!palette.IsStatusError && settings.PaletteRecents.Contains(PaletteCommand.GoogleSearch.ToString()),
                "Google execution completes and records its recent command after persistence resumes");

            var searchVm = new CommandPaletteViewModel(runner, settings);
            var searchWindow = new CommandPaletteWindow(searchVm, () => true, island) { ShowActivated = false, Opacity = 0 };
            try
            {
                var anchor = new Rect(600, 0, 240, 44);
                var workArea = new Rect(0, 0, 1440, 900);
                void Click(string name) => ((System.Windows.Controls.Button)searchWindow.FindName(name))
                    .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                bool Visible(string name) => ((FrameworkElement)searchWindow.FindName(name)).IsVisible;
                void ShowSearchPalette()
                {
                    searchWindow.PrepareForShow();
                    searchWindow.PresentFromIsland(anchor, workArea, reducedMotion: true);
                }

                ShowSearchPalette();
                // Simulate a cached narrow native width being applied on restore.
                searchWindow.Width = 494;
                searchWindow.UpdateLayout();
                await searchWindow.Dispatcher.InvokeAsync(searchWindow.UpdateLayout, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                check(Math.Abs(searchWindow.ActualWidth - 640) < 1 &&
                    Math.Abs(searchWindow.Left + searchWindow.ActualWidth/2 - 720) < 1,
                    "Palette restores normal width and recenters after a late resize");
                searchWindow.Hide();
                searchWindow.PrepareForShow();
                searchWindow.PresentFromIsland(new Rect(160,0,180,44),new Rect(0,0,500,850),true,
                    System.Windows.Media.VisualTreeHelper.GetDpi(searchWindow).DpiScaleX);
                searchWindow.UpdateLayout();
                check(Math.Abs(searchWindow.ActualWidth - 484) < 1 && Math.Abs(searchWindow.Left-8) < 1,
                    "Palette fits a narrow work area without losing its center");
                var list = (System.Windows.Controls.ListBox)searchWindow.FindName("SuggestionList");
                if (list.ItemContainerGenerator.ContainerFromIndex(0) is FrameworkElement row)
                    check(row.ActualWidth <= list.ActualWidth && row.ActualWidth > 0, "Suggestion row fits the narrow palette");
                searchWindow.Hide();
                ShowSearchPalette();
                check(Math.Abs(searchWindow.ActualWidth - 640) < 1 && Math.Abs(searchWindow.Left - 400) < 1,
                    "Reopening on a wider display restores full palette width and centering");
                searchVm.Query = "C# & C++";
                Click("OpenGoogleSearch");
                var searchBox = (System.Windows.Controls.TextBox)searchWindow.FindName("SearchBox");
                check(searchBox.Text == "C# & C++" && Visible("SubmitSearch"), "Google search shows its results pill under the existing draft");
                Click("SearchAiMode");
                Click("SearchGoogleMode");
                check(searchBox.Text == "C# & C++" && Visible("SubmitSearch"), "Switching between Google and Ask AI preserves the draft");
                Click("SubmitSearch");
                check(!searchWindow.IsVisible && host.LastBrowserDestination?.AbsoluteUri == "https://www.google.com/search?q=C%23%20%26%20C%2B%2B",
                    "The search pill hands the encoded query to the browser and dismisses the palette");

                ShowSearchPalette();
                Click("OpenAiSearch");
                searchBox.Text = "How does binary search work?";
                Click("SubmitSearch");
                check(Visible("SearchWorking") && !Visible("SearchComposer") && !island.ShowQSurface,
                    "Ask AI retracts to a working pill and keeps the full chat surface closed");
                await WaitForSutraAsync(() => island.QState == QRunState.Complete && Visible("SearchComposer"));
                var reply = (AssistantReplyView)searchWindow.FindName("SearchReply");
                await WaitForSutraAsync(() => reply.DisplayedText == reply.Text);
                check(!Visible("SearchWorking") && Visible("SearchAnswer") && reply.DisplayedText.Contains("Local fixture response"),
                    "The working pill expands into the answer card and offers a follow-up");
                reply.SetCurrentValue(AssistantReplyView.SearchUsedProperty, true);
                reply.SetCurrentValue(AssistantReplyView.SourcesProperty, new[] { new QWebSource("https://example.com/search", "Fixture source") });
                searchWindow.UpdateLayout();
                var body = (System.Windows.Controls.TextBlock)reply.FindName("Answer");
                var web = (WebSearchView)reply.FindName("WebActivity");
                var sourceLabel = (System.Windows.Controls.TextBlock)web.FindName("SourceDisclosureLabel");
                var sourceCards = (System.Windows.Controls.WrapPanel)web.FindName("SourceCards");
                var sourceCardsOffset = (System.Windows.Media.TranslateTransform)web.FindName("SourceCardsOffset");
                var disclosure = (System.Windows.Controls.Button)web.FindName("SourceDisclosure");
                check(sourceLabel.IsVisible && body.TranslatePoint(new(0, body.ActualHeight), reply).Y <=
                    web.TranslatePoint(default, reply).Y, "Ask AI shows the answer above the search sources");
                check(IsLightText(body) && IsLightText(sourceLabel), "The answer and source details use light text on the dark card");
                check(sourceLabel.Text == "1 source" && sourceCards.Children.Count == 0, "Ask AI sources start collapsed");
                disclosure.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(sourceCards.Children.Count == 1, "Expanding the disclosure shows the source link");
                check(sourceCardsOffset.HasAnimatedProperties,
                    "Opening the sources drawer animates its content");
                disclosure.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Button.ClickEvent));
                check(sourceCards.Children.Count == 0, "Collapsing the disclosure hides the source link");
                check(Visible("SearchAssistantMark") && Visible("CopySearchReply") && Visible("SendSearchFollowUp") && !Visible("SearchModeButtons"),
                    "The answer card shows the Sutra logo and copy and send controls without the mode selector");
                check(island.PrimaryActivity != Models.IslandActivity.Q, "Ask AI leaves the Island's media artwork in its normal activity slot");
                await CaptureSutraAsync(searchWindow, output, "ask-ai-answer-card");
                searchBox.Text = "Could you give an example?";
                Click("SendSearchFollowUp");
                await WaitForSutraAsync(() => island.QState == QRunState.Complete && Visible("SearchComposer"));
                check(island.QPromptText == "Could you give an example?", "A follow-up submits from the same answer card");
                searchWindow.Dismiss();
                check(!searchWindow.IsVisible && !island.IsQActive, "Closing the search card clears its assistant session");

                ShowSearchPalette();
                searchVm.Query = "ask screen Describe my display";
                var screenRequest = searchWindow.TryOpenSearchCommandAsync();
                check(Visible("ScreenReading") && Visible("SearchCard"),"Ask Screen shows a compact screen status in the Ask card");
                await CaptureSutraAsync(searchWindow,output,"ask-screen-status");
                check(await screenRequest && Visible("SearchAnswer") && !Visible("ScreenReading"),"Ask Screen returns to the shared answer");
                searchWindow.Dismiss();
                searchWindow.PrepareForShow();
                searchWindow.PresentFromIsland(anchor, workArea, reducedMotion: false);
                await WaitForSutraAsync(() => searchWindow.PresentationProgress >= 1);
                Click("OpenAiSearch");
                check(searchWindow.Width == 520 && !DependencyPropertyHelper.GetValueSource(searchWindow, FrameworkElement.WidthProperty).IsAnimated,
                    "Search transitions set the final window width without animating native layout");
                var searchScale = (System.Windows.Media.ScaleTransform)searchWindow.FindName("SearchTransitionScale");
                check(searchScale.HasAnimatedProperties,
                    "The search composer animates into view");
                searchBox.Text = "Explain binary search again";
                Click("SubmitSearch");
                await WaitForSutraAsync(() => island.QState == QRunState.Complete && Visible("SearchComposer"));
                var answerOffset = (System.Windows.Media.TranslateTransform)searchWindow.FindName("SearchAnswerOffset");
                var composerOffset = (System.Windows.Media.TranslateTransform)searchWindow.FindName("SearchComposerOffset");
                check(answerOffset.HasAnimatedProperties && composerOffset.HasAnimatedProperties && searchWindow.Width == 560,
                    "The answer and follow-up field have separate entrance animations at the final card width");
                var run = (System.Windows.Documents.Run)reply.FindName("AnswerText");
                await WaitForSutraAsync(() => run.Text.Length > 0 && run.Text.Length < reply.Text.Length);
                check(reply.Text.StartsWith(run.Text, StringComparison.Ordinal), "A fast provider response types into the actual answer run");
                reply.SetCurrentValue(AssistantReplyView.SourcesProperty, new[] { new QWebSource("https://example.com/search", "Search reference") });
                await WaitForSutraAsync(() => run.Text == reply.Text);
                check(ReferenceEquals(body.Inlines.FirstInline, run), "Drawer-only sources preserve the text run as letters are appended");
                check(((FrameworkElement)reply.FindName("StreamingCaret")).Visibility == Visibility.Collapsed,
                    "The typing caret clears after the last character");
            }
            finally { searchWindow.Close(); }
        }
        finally
        {
            settings.GoogleSearchEnabled = originalEnabled;
            settings.GoogleSearchOpenHomepageWhenEmpty = originalHomepage;
            settings.GoogleSearchSafeSearch = originalSafeSearch;
            settings.GoogleSearchLanguage = originalLanguage;
            settings.PaletteRecents.Clear();
            settings.PaletteRecents.AddRange(originalRecents);
        }
    }

    private static bool IsLightText(System.Windows.Controls.TextBlock text) =>
        text.Foreground is System.Windows.Media.SolidColorBrush { Color: { R: > 170, G: > 170, B: > 170 } };
}
