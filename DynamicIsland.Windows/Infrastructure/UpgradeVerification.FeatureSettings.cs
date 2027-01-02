using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Threading;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Q;
using DynamicIsland.Windows.Services.Flow;
using DynamicIsland.Windows.ViewModels;
using DynamicIsland.Windows.Views;
using Button = System.Windows.Controls.Button;
using CheckBox = System.Windows.Controls.CheckBox;
using ComboBox = System.Windows.Controls.ComboBox;

namespace DynamicIsland.Windows.Infrastructure;

internal static partial class UpgradeVerification
{
    private static async Task VerifyFeatureSettingsAsync(IslandViewModel vm, IslandWindow island,
        SettingsService persistence, LoggingService log, IQProviderRegistry registry,
        Action<bool, string> check, string output)
    {
        if (!AppDataPaths.IsPreview) throw new InvalidOperationException("Settings verification requires preview isolation.");
        var defaults = new AppSettings();
        check(defaults.GoogleSearchEnabled && defaults.GoogleSearchOpenHomepageWhenEmpty
            && !defaults.GoogleSearchSafeSearch && defaults.GoogleSearchLanguage == "auto",
            "Google search defaults preserve browser redirects and automatic results language");
        check(defaults.WakeConfidenceThreshold == .86 && defaults.WakeCooldownSeconds == 4
            && !defaults.WakeRequireTraining && defaults.WakeVoiceProfile is null,
            "Wake customization starts with strict confidence, cooldown, and no enrolled voice");
        check(defaults.RememberIslandScreenshots && defaults.IslandScreenshotHistoryLimit == 10,
            "Island screenshots default to bounded session history");
        check(defaults.FlowEnabled && defaults.FlowPushKey == "RightCtrl" && defaults.FlowLanguage == "en"
            && defaults.FlowCleanup == FlowCleanupMode.Basic && defaults.FlowSounds && defaults.FlowSmartFormatting
            && defaults.FlowDuckAudio && defaults.FlowDuckPercent == 10 && defaults.FlowCodeVariables
            && defaults.FlowFileTagging && !defaults.FlowAutoDictionary && !defaults.FlowCreatorMode
            && !defaults.FlowExpressive && defaults.FlowVocabulary.Count == 0,
            "Restored Sutra Flow defaults retain local push-to-talk dictation, basic cleanup, and audio ducking");
        check(defaults.CompactVoiceMode == CompactVoicePolicy.DefaultEnabled,
            "Compact voice settings preserve the restored voice experience default");
        Dictionary<string, string> FlowSnapshot(AppSettings settings) => typeof(AppSettings).GetProperties()
            .Where(property => property.Name.StartsWith("Flow", StringComparison.Ordinal))
            .ToDictionary(property => property.Name, property => System.Text.Json.JsonSerializer.Serialize(property.GetValue(settings)));
        await persistence.SaveAsync(defaults);
        var restoredDefaults = await persistence.LoadAsync();
        check(FlowSnapshot(defaults).All(pair => FlowSnapshot(restoredDefaults).GetValueOrDefault(pair.Key) == pair.Value)
            && restoredDefaults.CompactVoiceMode == defaults.CompactVoiceMode,
            "Every Flow default and compact voice preference survives settings save and reload");
        // Some two-way Flow selectors normalize their value when first bound.
        // Keep the controller disabled even if a selector invokes its normal save
        // path; this must not download a model or enable push-to-talk in a test.
        vm.Settings.FlowEnabled = false;

        using var codex = new AsyncDisposeAdapter(new CodexAppServerClient(log: log));
        var editorVm = new SettingsViewModel(vm.Settings, persistence, new StartupService(log),
            vm.ApplySettings, () => { }, () => { }, new FakeSecrets(), registry,
            new CodexAccountCoordinator(codex.Client, log));
        editorVm.AttachWakeTraining(vm);
        // Construct the settings surface only: never Start/ApplySettings the controller
        // or execute download, recording, paste, or ducking commands in this fixture.
        using var flow = new FlowController(vm.Settings, persistence, island.Dispatcher, log, registry, new FakeSecrets());
        var flowVm = new FlowSettingsViewModel(vm.Settings, persistence, flow);
        var editor = new SettingsWindow(editorVm, vm, island)
        {
            Opacity = 0, ShowActivated = false, ShowInTaskbar = false,
            Title = "Feature settings verification " + Guid.NewGuid().ToString("N")
        };
        async Task Layout()
        {
            await editor.Dispatcher.InvokeAsync(editor.UpdateLayout, DispatcherPriority.ApplicationIdle);
        }
        T Bound<T>(DependencyProperty property, string path) where T : FrameworkElement =>
            FeatureLogicalDescendants(editor).OfType<T>().Single(element =>
                BindingOperations.GetBindingExpression(element, property)?.ParentBinding.Path?.Path == path);
        var flowPage = (FrameworkElement)editor.FindName("FlowPage");
        flowPage.DataContext = flowVm;
        Dictionary<string, string>? customizedFlow = null;
        try
        {
            island.Show(); editor.Show(); editor.OpenQSettings(); await Layout();
            check(editorVm.SelectedSectionKey == "q" && ((FrameworkElement)editor.FindName("QPage")).IsVisible,
                "Assistant settings expose the wake phrase training section");
            var compactVoice = Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.CompactVoiceMode));
            check(compactVoice.IsChecked == vm.Settings.CompactVoiceMode && compactVoice.DataContext == editorVm
                && System.Windows.Automation.AutomationProperties.GetName(compactVoice) == "Compact voice mode",
                "Assistant settings retain the bound and named Compact voice mode checkbox");
            editorVm.CompactVoiceMode = !defaults.CompactVoiceMode;
            await Layout();
            check(compactVoice.IsChecked == !defaults.CompactVoiceMode,
                "Compact voice mode responds immediately to its saved preference");
            check(editorVm.TrainWakeCommand.CanExecute(null) && !editorVm.CancelWakeTrainingCommand.CanExecute(null)
                && !editorVm.ResetWakeTrainingCommand.CanExecute(null) && !editorVm.IsWakeTraining,
                "Training is available while cancel and reset are disabled before enrollment");
            var trainingButtons = FeatureLogicalDescendants(editor).OfType<Button>()
                .Where(button => button.Command == editorVm.TrainWakeCommand
                    || button.Command == editorVm.CancelWakeTrainingCommand || button.Command == editorVm.ResetWakeTrainingCommand).ToArray();
            check(trainingButtons.Length == 3 && trainingButtons.Single(button => button.Command == editorVm.TrainWakeCommand).IsEnabled
                && trainingButtons.Where(button => button.Command != editorVm.TrainWakeCommand).All(button => !button.IsEnabled),
                "Rendered training buttons reflect their command availability without using the microphone");
            check(editorVm.WakeTrainingStatus.Contains("No voice training yet")
                && FeatureLogicalDescendants(editor).OfType<TextBlock>().Any(text => text.Text == editorVm.WakeTrainingStatus),
                "The training section clearly explains that no voice has been enrolled");
            var trainingSteps = Bound<WakeTrainingSteps>(WakeTrainingSteps.AcceptedCountProperty, nameof(SettingsViewModel.WakeTrainingAcceptedCount));
            var enableWake = (Button)editor.FindName("EnableTrainedWake");
            var originalWakePreference = editorVm.WakeListeningEnabled;
            check(trainingSteps is { AcceptedCount: 0, Listening: false, Retry: false, Level: 0 }
                && !enableWake.IsVisible,
                "An empty profile starts with no matches, no microphone activity and no completion action");
            editor.OpenSearch(nameof(SettingsViewModel.TrainWakeCommand)); await Layout();
            check(editorVm.SelectedSectionKey == "q" && trainingButtons.Single(button => button.Command == editorVm.TrainWakeCommand).IsVisible,
                "Settings search opens the training action in the assistant section");
            var confidence = Bound<Slider>(RangeBase.ValueProperty, nameof(SettingsViewModel.WakeConfidenceThreshold));
            var cooldown = Bound<Slider>(RangeBase.ValueProperty, nameof(SettingsViewModel.WakeCooldownSeconds));
            check(confidence.Minimum == .80 && confidence.Maximum == .97 && cooldown.Minimum == 1 && cooldown.Maximum == 15,
                "Wake confidence and cooldown sliders expose their supported adjustment ranges");
            check(FeatureLogicalDescendants(editor).OfType<TextBlock>().Any(text => text.Text.Contains("you only repeat examples", StringComparison.Ordinal)),
                "Training explains that matching examples are retained while an outlier is repeated");
            var previousProfile = vm.Settings.WakeVoiceProfile;
            try
            {
                // Synthetic feature vectors only: this checks persistence and UI
                // compatibility without recording or enrolling anyone's voice.
                var syntheticFeatures = Enumerable.Range(0, 192).Select(i => Math.Sin((i % 12) * .7 + (i / 12) * .12)).ToArray();
                var syntheticProfile = WakeDetectionPolicy.CreateProfile(
                    Enumerable.Range(0, 5).Select(_ => syntheticFeatures.ToArray()).ToArray(), [1, 1, 1, 1, 1]);
                vm.Settings.WakeVoiceProfile = syntheticProfile;
                await persistence.SaveAsync(vm.Settings);
                var savedTraining = (await persistence.LoadAsync()).WakeVoiceProfile;
                check(savedTraining is { Version: 2, IsValid: true, SampleCount: 5 }
                    && System.Text.Json.JsonSerializer.Serialize(savedTraining) == System.Text.Json.JsonSerializer.Serialize(syntheticProfile),
                    "New training profiles survive Settings normalization and save/reload without changing their samples or limits");
                editorVm.RefreshRuntimePreferences(); await Layout();
                check(editorVm.WakeTrainingStatus.Contains("Trained with 5 examples")
                    && FeatureLogicalDescendants(editor).OfType<TextBlock>().Any(text => text.Text == editorVm.WakeTrainingStatus)
                    && editorVm.TrainWakeCommand.CanExecute(null) && editorVm.ResetWakeTrainingCommand.CanExecute(null)
                    && !editorVm.CancelWakeTrainingCommand.CanExecute(null),
                    "Settings recognizes new saved training and enables retraining and reset without microphone input");
                check(trainingSteps.AcceptedCount == WakeDetectionPolicy.RequiredSamples
                    && editorVm.WakeListeningEnabled == originalWakePreference
                    && enableWake.IsVisible == !originalWakePreference,
                    "All matches appear after training without changing the user's wake listening preference");
                syntheticProfile.Version = 1;
                await persistence.SaveAsync(vm.Settings);
                check((await persistence.LoadAsync()).WakeVoiceProfile is { Version: 1, IsValid: true },
                    "Existing Version 1 voice training remains valid through Settings normalization");
            }
            finally
            {
                vm.Settings.WakeVoiceProfile = previousProfile;
                await persistence.SaveAsync(vm.Settings);
                editorVm.RefreshRuntimePreferences(); await Layout();
            }
            await CaptureSutraAsync(editor, output, "feature-settings-wake");

            editorVm.QuotesText = "Original | Ada";
            editor.OpenSearch("QuotesText");
            await Layout();
            var quotes=editor.QuotesTextEditor;
            check(quotes.IsVisible && quotes.Entries.Items.Count==1,"Search opens the personal tab and loads saved quotes");
            quotes.First.Text="Look up.";
            quotes.Second.Text="Alex";
            quotes.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Layout();
            check(vm.Settings.QuotesText=="Original | Ada\nLook up. | Alex" && quotes.Entries.Items.Count==2,
                "Quote and author fields save with no typed separators");
            await CaptureSutraAsync(editor,output,"quote-editor");
            var row=(FrameworkElement)quotes.Entries.ItemContainerGenerator.ContainerFromIndex(1);
            Button RowAction(string title)=>VisualDescendants(row).OfType<Button>().Single(b=>Equals(b.Content,title));
            RowAction("Edit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            quotes.First.Text="One | Two";
            quotes.Second.Clear();
            quotes.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Layout();
            check(QuoteItem.Parse(vm.Settings.QuotesText.Split('\n')[1])==new QuoteItem("One | Two",""),
                "A literal pipe in a quote survives editing with no author");
            row=(FrameworkElement)quotes.Entries.ItemContainerGenerator.ContainerFromIndex(1);
            RowAction("Remove").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(vm.Settings.QuotesText=="Original | Ada","Removing one quote preserves the rest");
            editor.OpenSearch("StockSymbols");
            await Layout();
            editor.StockSymbolsEditor.First.Text="btc-usd";
            editor.StockSymbolsEditor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            editor.StockSymbolsEditor.First.Text="AAPL, MSFT AAPL";
            editor.StockSymbolsEditor.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(vm.Settings.StockSymbols.Contains("AAPL") && vm.Settings.StockSymbols.Contains("MSFT"),
                "Pasting symbols handles spaces, commas and duplicates");
            editor.CountdownPicker.IsDropDownOpen=true;
            await Layout();
            check(editor.CountdownPicker.IsDropDownOpen, "Countdown date opens a calendar");
            editor.CountdownPicker.SelectedDate=new DateTime(2028,2,29);
            editor.CountdownPicker.IsDropDownOpen=false;
            await Layout();
            check(vm.Settings.StockSymbols.Contains("BTC-USD") && vm.Settings.CountdownDate=="2028-02-29",
                "Watchlist and calendar save normalized values");
            await CaptureSutraAsync(editor,output,"personal-editor");
            editor.OpenSearch("FlowSnippets");
            await Layout();
            var snippet=editor.FlowSnippetsEditor;
            snippet.First.Text="my signature";
            snippet.Second.Text="Best,\nAlex";
            snippet.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Layout();
            check(snippet.IsVisible && FlowWriting.Pairs(vm.Settings.FlowSnippets).Any(p=>p.Key=="my signature" && p.Value=="Best,\nAlex"),
                "Snippets preserve real line breaks through the dictation parser");
            await CaptureSutraAsync(editor,output,"snippet-editor");
            flowVm.FlowSnippets="";
            var profile = editor.FlowProfilesEditor;
            profile.First.Text = "sampleapp";
            profile.Profiles.SelectedItem = "Email";
            profile.SaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Layout();
            check(profile.BrowseApp.IsVisible && FlowWriting.Profile(vm.Settings, "sampleapp", "") == "Email",
                "App picker and style selection create a working writing rule");
            flowVm.FlowProfiles = "";
            var keyboardTab=(ToggleButton)editor.FindName("KeyboardTab");
            keyboardTab.IsChecked=true;
            await Layout();
            var keyboardPage=(FrameworkElement)editor.FindName("KeyboardPage");
            var searchKeys=(System.Windows.Controls.TextBox)editor.FindName("KeySearch");
            check(keyboardPage.IsVisible && IslandKeys.All.All(k=>IslandKeys.Conflict(vm.Settings,k,k.Read(vm.Settings))==null),
                "Default keyboard bindings are conflict-free");
            check(IslandKeys.Conflict(vm.Settings,IslandKeys.ById("mute"),"Alt+Ctrl+K")!=null,
                "Recording rejects a conflicting combination regardless of modifier order");
            await Task.Delay(390);
            await CaptureSutraAsync(editor,output,"keyboard-shortcuts");
            searchKeys.Text="Ctrl + Alt + M";
            await Layout();
            var matches=FeatureLogicalDescendants(keyboardPage).OfType<TextBlock>().Select(t=>t.Text).ToArray();
            check(matches.Contains("Mute or unmute") && !matches.Contains("Focus mode"),"Keyboard search filters by key combination");
            searchKeys.Clear();
            var customKey=IslandKeys.ById("assistantCustom");
            searchKeys.Text="Sutra Assistant";
            await Layout();
            var keyLabels=FeatureLogicalDescendants(keyboardPage).OfType<TextBlock>().Select(t=>t.Text).ToArray();
            check(keyLabels.Contains(customKey.Title) && !keyLabels.Any(t=> t is "Enable Shift + ," or "Enable Shift + ." or "Enable Type var")
                && customKey.Optional && IslandKeys.Conflict(vm.Settings,customKey,"Ctrl+Alt+Q")!=null,
                "Custom Assistant shortcut replaces typing triggers and rejects duplicate keys");
            var changeKey=typeof(SettingsWindow).GetMethod("ChangeKey",System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;
            changeKey.Invoke(editor,new object[]{customKey,"Ctrl+Alt+U",false});
            await Layout();
            check(customKey.Read(vm.Settings)=="Ctrl+Alt+U","Custom Assistant shortcut records a user combination");
            await CaptureSutraAsync(editor,output,"assistant-custom");
            changeKey.Invoke(editor,new object[]{customKey,"",false});
            check(customKey.Read(vm.Settings)=="","Custom Assistant shortcut can be cleared");
            searchKeys.Clear();
            var screenAction=IslandKeys.ById("screen");
            screenAction.Set(vm.Settings,"Ctrl+Alt+U");
            check(IslandKeys.Conflict(vm.Settings,IslandKeys.ById("window"),"Alt+Ctrl+U")!=null &&
                IslandKeys.Conflict(vm.Settings,IslandKeys.ById("send"),"Alt+Ctrl+U")==null,
                "Context bindings reject duplicates within the same toolbar but allow separate windows");
            screenAction.Set(vm.Settings,screenAction.Default);
            var mute=IslandKeys.ById("mute");
            mute.Set(vm.Settings,"Ctrl+Shift+M");
            check(mute.Read(vm.Settings)=="Ctrl+Shift+M","Mute can be reassigned");
            mute.Set(vm.Settings,mute.Default);
            check(mute.Read(vm.Settings)=="Ctrl+Alt+M","Reset restores the original combination");
            editor.OpenAppUpdates();
            var offer = new IslandUpdate(new Version(2, 2, 6, 0), new Uri("https://example.invalid/fixture"), 1, new byte[32]);
            editor.ShowAvailableUpdate(offer);
            await Layout();
            var response = new TaskCompletionSource<IslandUpdate?>(TaskCreationOptions.RunContinuationsAsynchronously);
            editor.CheckLatestAsync = () => response.Task;
            check(editor.RecheckUpdateButton.IsVisible && Equals(editor.IslandUpdateButton.Content, "Download update"),
                "An available release has separate check and download actions");
            editor.RecheckUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!editor.IslandUpdateButton.IsEnabled && !editor.RecheckUpdateButton.IsEnabled && !editor.RollbackButton.IsEnabled,
                "Refresh prevents simultaneous updates and rollback");
            response.SetResult(offer with { Version = new Version(2, 2, 7, 0) });
            await WaitForSutraAsync(() => editor.IslandUpdateButton.IsEnabled);
            await Layout();
            check(editor.IslandUpdateStatus.Text.Contains("2.2.7") && !editor.SettingsUpdateMeter.IsVisible,
                "Check again replaces an earlier offer without a download");
            await CaptureSutraAsync(editor,output,"recheck-updates");
            editor.CheckLatestAsync = () => Task.FromResult<IslandUpdate?>(null);
            editor.RecheckUpdateButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!editor.RecheckUpdateButton.IsVisible && Equals(editor.IslandUpdateButton.Content, "Check for updates"),
                "A withdrawn offer restores the check action");
            var flowTab = (ToggleButton)editor.FindName("FlowTab");
            check(flowTab.Content?.ToString() == "Sutra Flow" && flowTab.CommandParameter?.ToString() == "flow"
                && flowTab.Visibility == Visibility.Visible,
                "Settings navigation retains the restored Sutra Flow entry");
            flowTab.IsChecked = true; await Layout();
            check(flowPage.IsVisible && flowTab.IsChecked == true && ReferenceEquals(flowPage.DataContext, flowVm),
                "The Sutra Flow navigation entry opens its own bound settings page");
            var pushKey = Bound<ComboBox>(Selector.SelectedItemProperty, nameof(FlowSettingsViewModel.PushKey));
            var flowLanguage = Bound<ComboBox>(Selector.SelectedItemProperty, nameof(FlowSettingsViewModel.Language));
            var cleanup = Bound<ComboBox>(Selector.SelectedItemProperty, nameof(FlowSettingsViewModel.Cleanup));
            check(pushKey.Items.Count == 3 && pushKey.SelectedItem?.ToString() == "Right Ctrl"
                && flowLanguage.Items.Count >= 10 && flowLanguage.SelectedItem?.ToString() == "English (fastest)"
                && cleanup.Items.Count == 3 && cleanup.SelectedItem?.ToString() == "Clean · on this PC",
                "Flow controls retain push-to-talk key, recognition language, and cleanup choices");
            check(Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(FlowSettingsViewModel.Enabled)).IsChecked == false
                && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(FlowSettingsViewModel.DuckAudio)).IsChecked == true
                && Bound<Slider>(RangeBase.ValueProperty, nameof(FlowSettingsViewModel.DuckPercent)).Value == 10,
                "Flow controls honor an explicit disabled preference while retaining default audio ducking");
            var flowCommands = FeatureLogicalDescendants(flowPage).OfType<Button>().Select(button => button.Command).ToArray();
            check(flowCommands.Contains(flowVm.DownloadModelCommand) && flowCommands.Contains(flowVm.CopyHeldTextCommand)
                && flowCommands.Contains(flowVm.ImportVocabularyCommand) && flowCommands.Contains(flowVm.ResetCommand),
                "Flow retains model download, undelivered dictation, vocabulary import, and reset actions");
            check(flow.Status.State == FlowState.Idle && !flow.Engine.IsDownloading,
                "Restored Flow settings render without starting dictation, opening the microphone, or downloading a model");
            var performance = (ToggleButton)editor.FindName("FlowPerformanceTab");
            performance.IsChecked = true;
            await Layout();
            check(flowVm.Modes.Length == 6 && flowVm.FlowModel=="Automatic" && !flowVm.Compare && !flowVm.Context &&
                flowCommands.Contains(flowVm.BenchmarkCommand) && flowCommands.Contains(flowVm.RuntimeCommand),
                "Adaptive speech settings expose local calibration with private context and comparison off");
            await Task.Delay(420);
            await CaptureSutraAsync(editor,output,"flow-performance");
            var processor = Bound<ComboBox>(Selector.SelectedValueProperty, nameof(FlowSettingsViewModel.Device));
            var mode = Bound<ComboBox>(Selector.SelectedValueProperty, nameof(FlowSettingsViewModel.FlowModel));
            check(processor.SelectedItem?.ToString() == "Processor (CPU)" &&
                mode.SelectedItem?.ToString() == "Automatic · Recommended" && !flowVm.CanTestSpeed,
                "Flow shows plain labels for the default model and CPU before a model is installed");
            processor.SelectedValue = "CUDA";
            await Layout();
            check(flowVm.Device == "CUDA" && processor.SelectedItem?.ToString() == "NVIDIA GPU (CUDA)"
                && !flow.Engine.IsDownloading, "Choosing GPU support preserves the backend key without starting a download");
            processor.SelectedValue = "CPU";
            await Layout();
            vm.Settings.FlowModel="Accurate";
            flowVm.Refresh(); await Layout();
            check(flowVm.Custom && flowVm.CustomSize=="small" && !flowVm.Quantized && flow.Engine.Requested=="ggml-small.en.bin",
                "An existing Accurate selection retains full-size Small English");
            vm.Settings.FlowModel="Custom";
            vm.Settings.FlowCustomSize="large-v3-turbo";
            vm.Settings.FlowQuantized=true;
            flowVm.Refresh(); await Layout();
            check(flow.Engine.Requested=="ggml-large-v3-turbo-q5_0.bin" && !flow.Engine.IsDownloading,
                "Custom Turbo Q5 changes the recommendation without starting a download");
            vm.Settings.FlowModel="Automatic";
            vm.Settings.FlowCustomSize="base";
            flowVm.Refresh();
            ((ToggleButton)editor.FindName("DictationDictation")).IsChecked = true;
            await Layout();
            FeatureLogicalDescendants(flowPage).OfType<TextBlock>().First().BringIntoView(); await Layout();
            await CaptureSutraAsync(editor, output, "feature-settings-flow-restored");

            var originalProvider = editorVm.QSelectedProvider;
            var keyLink = (Button)editor.FindName("FlowProviderKeysButton");
            keyLink.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Layout();
            await WaitForSutraAsync(() => editorVm.SelectedSectionKey == "q" && ((FrameworkElement)editor.FindName("QProviderKeysRow")).IsVisible);
            check(editorVm.SelectedSectionKey == "q" && ((FrameworkElement)editor.FindName("QProviderKeysRow")).IsVisible &&
                originalProvider == editorVm.QSelectedProvider, $"Flow links directly to saved credentials without changing the assistant provider (section={editorVm.SelectedSectionKey}, visible={((FrameworkElement)editor.FindName("QProviderKeysRow")).IsVisible}, provider={originalProvider}/{editorVm.QSelectedProvider})");
            await CaptureSutraAsync(editor, output, "flow-provider-link");
            flowTab.IsChecked = true; await Layout();

            // Change the model directly and refresh bindings. Flow preference setters
            // normally reconfigure/download the engine; this fixture stays offline.
            vm.Settings.FlowEnabled = false;
            vm.Settings.FlowPushKey = "RightShift";
            vm.Settings.FlowLanguage = "ta";
            vm.Settings.FlowCleanup = FlowCleanupMode.Off;
            vm.Settings.FlowSounds = false;
            vm.Settings.FlowSmartFormatting = false;
            vm.Settings.FlowDuckAudio = false;
            vm.Settings.FlowDuckPercent = 27;
            vm.Settings.FlowCreatorMode = true;
            vm.Settings.FlowAutoDictionary = true;
            vm.Settings.FlowCodeVariables = false;
            vm.Settings.FlowFileTagging = false;
            vm.Settings.FlowExpressive = true;
            vm.Settings.FlowVocabulary = ["Sutra", "Fixture"];
            vm.Settings.FlowWordsDictated = 42;
            customizedFlow = FlowSnapshot(vm.Settings);
            flowVm.Refresh(); await Layout();
            check(pushKey.SelectedItem?.ToString() == "Right Shift" && flowLanguage.SelectedItem?.ToString() == "Tamil"
                && cleanup.SelectedItem?.ToString() == "Verbatim"
                && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(FlowSettingsViewModel.Enabled)).IsChecked == false
                && Bound<Slider>(RangeBase.ValueProperty, nameof(FlowSettingsViewModel.DuckPercent)).Value == 27,
                "Restored Flow controls continue to display customized key, language, enable, cleanup, and ducking preferences");

            editorVm.GoogleSearchEnabled = false;
            editorVm.GoogleSearchOpenHomepageWhenEmpty = false;
            editorVm.GoogleSearchSafeSearch = true;
            editorVm.GoogleSearchLanguage = "hi";
            editorVm.WakeConfidenceThreshold = .91;
            editorVm.WakeCooldownSeconds = 9;
            editorVm.WakeRequireTraining = true;
            editorVm.RememberIslandScreenshots = false;
            editorVm.IslandScreenshotHistoryLimit = 7;
            await Layout();
            check(confidence.Value == .91 && cooldown.Value == 9
                && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.WakeRequireTraining)).IsChecked == true,
                "Wake controls synchronize immediately with customized preference values");

            editor.OpenSearch(nameof(SettingsViewModel.GoogleSearchLanguage)); await Layout();
            check(editorVm.SelectedSectionKey == "advanced", "Google language can be opened directly from settings search");
            var language = Bound<ComboBox>(Selector.SelectedValueProperty, nameof(SettingsViewModel.GoogleSearchLanguage));
            check(language.Items.Count >= 10 && language.SelectedValue?.ToString() == "hi"
                && language.DisplayMemberPath == "Name" && language.SelectedValuePath == "Code",
                "Google results language displays named choices and retains the chosen language code");
            check(Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.GoogleSearchEnabled)).IsChecked == false
                && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.GoogleSearchOpenHomepageWhenEmpty)).IsChecked == false
                && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.GoogleSearchSafeSearch)).IsChecked == true,
                "Google enable, empty-query, and SafeSearch controls reflect their individual preferences");
            await CaptureSutraAsync(editor, output, "feature-settings-google");

            editor.OpenSearch(nameof(SettingsViewModel.RememberIslandScreenshots)); await Layout();
            var historyLimit = Bound<Slider>(RangeBase.ValueProperty, nameof(SettingsViewModel.IslandScreenshotHistoryLimit));
            check(editorVm.SelectedSectionKey == "advanced" && historyLimit.Minimum == 1 && historyLimit.Maximum == 30
                && historyLimit.Value == 7 && Bound<CheckBox>(ToggleButton.IsCheckedProperty, nameof(SettingsViewModel.RememberIslandScreenshots)).IsChecked == false,
                "Screenshot session history has a searchable toggle and adjustable capture limit");
            await CaptureSutraAsync(editor, output, "feature-settings-screenshots");

            var heightBeforeScrollCheck = editor.Height;
            editor.Height = 740;
            // The Updates tab can fit without scrolling. Use a page with a real scroll range.
            flowTab.IsChecked = true;
            performance.IsChecked = true;
            await Layout();
            editor.SettingsContentScroller.ScrollToTop();
            await Layout();
            var initialPageOffset = editor.SettingsContentScroller.VerticalOffset;
            var initialNavigationOffset = editor.SettingsNavigationScroller.VerticalOffset;
            editor.NavigationLayout.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(
                System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount, -120)
                { RoutedEvent = UIElement.PreviewMouseWheelEvent });
            await Layout();
            check(Math.Abs(editor.SettingsNavigationScroller.VerticalOffset - initialNavigationOffset) <= .5 &&
                editor.SettingsContentScroller.VerticalOffset > initialPageOffset,
                $"The navigation stays fixed and the wheel scrolls the settings page (navigation {initialNavigationOffset:F0} → {editor.SettingsNavigationScroller.VerticalOffset:F0}, page {initialPageOffset:F0} → {editor.SettingsContentScroller.VerticalOffset:F0}, page range {editor.SettingsContentScroller.ScrollableHeight:F0})");
            editor.Height = heightBeforeScrollCheck;

            editor.OpenSearch(nameof(SettingsViewModel.IslandOpeningSpeedPercent)); await Layout();
            editorVm.AnimationIntensity = AnimationIntensity.Normal;
            var speed = Bound<Slider>(RangeBase.ValueProperty, nameof(SettingsViewModel.IslandOpeningSpeedPercent));
            var opening = island.MainIslandMorphDuration(expanded: true);
            var closing = island.MainIslandMorphDuration(expanded: false);
            check(editorVm.SelectedSectionKey == "appearance" && speed.Minimum == 50 && speed.Maximum == 150
                && speed.Value == 100 && speed.IsEnabled && opening.TotalMilliseconds == 140,
                "Appearance exposes a searchable opening-speed slider with the current timing at 100 percent");
            speed.SetCurrentValue(RangeBase.ValueProperty, 150d);
            speed.GetBindingExpression(RangeBase.ValueProperty)?.UpdateSource();
            check(vm.Settings.IslandOpeningSpeedPercent == 150 &&
                Math.Abs(island.MainIslandMorphDuration(expanded: true).TotalMilliseconds - 140d / 1.5) < .01 &&
                island.MainIslandMorphDuration(expanded: false) == closing,
                "Changing the slider speeds up the next opening and preserves closing duration");
            editorVm.AnimationIntensity = AnimationIntensity.Reduced; await Layout();
            check(!speed.IsEnabled && speed.Value == 150, "Reduced motion disables the slider and retains the selected speed");
            editorVm.AnimationIntensity = AnimationIntensity.Normal;

            // Persist the isolated fixture directly; never touch Windows startup registration.
            await persistence.SaveAsync(vm.Settings);
            var reloaded = await persistence.LoadAsync();
            check(reloaded.IslandOpeningSpeedPercent == 150, "Opening speed survives settings save and reload");
            check(!reloaded.GoogleSearchEnabled && !reloaded.GoogleSearchOpenHomepageWhenEmpty
                && reloaded.GoogleSearchSafeSearch && reloaded.GoogleSearchLanguage == "hi",
                "All four Google customization options survive settings save and reload");
            check(reloaded.WakeConfidenceThreshold == .91 && reloaded.WakeCooldownSeconds == 9 && reloaded.WakeRequireTraining,
                "Wake confidence, cooldown, and training requirement survive settings save and reload");
            check(!reloaded.RememberIslandScreenshots && reloaded.IslandScreenshotHistoryLimit == 7,
                "Screenshot history preferences survive settings save and reload");
            var reloadedFlow = FlowSnapshot(reloaded);
            check(customizedFlow.All(pair => reloadedFlow.GetValueOrDefault(pair.Key) == pair.Value)
                && !reloaded.FlowEnabled && reloaded.FlowPushKey == "RightShift" && reloaded.FlowLanguage == "ta"
                && reloaded.FlowWordsDictated == 42 && reloaded.FlowVocabulary.SequenceEqual(new[] { "Sutra", "Fixture" }),
                "Every customized Flow property, vocabulary, and usage count survives settings save and reload");
            check(reloaded.CompactVoiceMode == !defaults.CompactVoiceMode && !flow.Engine.IsDownloading
                && flow.Status.State == FlowState.Idle,
                "Compact voice customization persists while restored Flow verification remains idle and offline");
            check(reloaded.WakeVoiceProfile is null && !editorVm.IsWakeTraining,
                "Settings verification never enrolls a voice or records microphone audio");

            editorVm.QSelectedProvider = "gemini";
            editorVm.QSelectedModel = "gemini-3.7-flash";
            editor.OpenSearch("web search"); await Layout();
            var search = editor.QWebSearchToggle;
            check(editorVm.SelectedSectionKey == "q" && search.IsVisible && search.IsChecked == false &&
                System.Windows.Automation.AutomationProperties.GetName(search) == "Automatic web search",
                "Settings finds Automatic web search and keeps it opt-in");
            search.SetCurrentValue(ToggleButton.IsCheckedProperty, true);
            await Layout();
            check(vm.Settings.QWebSearchEnabled && System.Windows.Automation.AutomationProperties.GetHelpText(search).Contains("don’t search"),
                "The switch enables per-turn decisions and explains how to skip one lookup");
            await CaptureSutraAsync(editor, output, "automatic-web-search");
            var provider = (ProviderFixture)registry.Find("gemini")!;
            await vm.StartChatAsync("Where is Paris?", newConversation: true); await Layout();
            check(provider.LastRequest is { WebSearch: true, ScreenContext: null } && !vm.QSearchUsed && !vm.QIsSearching,
                "A direct chat reply can skip search without showing search activity");
            provider.UseSearch = true;
            await vm.SubmitVoiceTurnAsync("Will it rain there tomorrow?", CancellationToken.None); await Layout();
            check(provider.LastRequest is { WebSearch: true, History.Count: 2 } && vm.QSearchUsed && vm.QWebSourceCount == 1,
                "A spoken follow-up carries the conversation and displays a confirmed source");
            await vm.SubmitVoiceTurnAsync("Do not search. Summarize that.", CancellationToken.None); await Layout();
            check(provider.LastRequest is { WebSearch: false } && vm.QWebSourceCount == 0 && !vm.QSearchUsed && vm.Settings.QWebSearchEnabled,
                "A spoken opt-out clears search results for this turn without changing the preference");
            search.SetCurrentValue(ToggleButton.IsCheckedProperty, false); await Layout();
            await vm.SubmitQAsync("Look up today's weather"); await Layout();
            check(provider.LastRequest is { WebSearch: false } && vm.QSearchNotice.Contains("off") && !vm.QSearchUsed,
                "Explicit lookup respects a disabled switch and explains how to enable search");
        }
        finally { editor.Close(); }
    }

    private static IEnumerable<DependencyObject> FeatureLogicalDescendants(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            yield return child;
            foreach (var nested in FeatureLogicalDescendants(child)) yield return nested;
        }
    }
}
