using System.Windows;
using Application = System.Windows.Application;
using System.Windows.Input;
using DynamicIsland.Q.Core;
using DynamicIsland.Windows.Infrastructure;
using DynamicIsland.Windows.Models;
using DynamicIsland.Windows.Services;
using DynamicIsland.Windows.Services.Flow;

namespace DynamicIsland.Windows.ViewModels;

/// <summary>Settings → Sutra Flow.</summary>
public sealed partial class FlowSettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;
    private readonly SettingsService _settingsService;
    private readonly FlowController _flow;

    public FlowSettingsViewModel(AppSettings settings, SettingsService settingsService, FlowController flow)
    {
        _settings = settings;
        _settingsService = settingsService;
        _flow = flow;
        DownloadModelCommand = new RelayCommand(DownloadRequested, () => !_flow.Engine.Ready && !_flow.Engine.IsDownloading);
        BenchmarkCommand = new RelayCommand(() => Benchmark(false));
        VoiceTestCommand = new RelayCommand(() => Benchmark(true));
        RuntimeCommand = new RelayCommand(InstallRuntime);
        CopyHeldTextCommand = new RelayCommand(() =>
        {
            _heldNote = _flow.CopyHeldText() ? "Copied to the clipboard." : "Clipboard busy. Try copying again.";
            RaisePropertyChanged(nameof(HeldDescription));
        }, () => _flow.HasHeldText);
        DiscardHeldTextCommand = new RelayCommand(_flow.ClearHeld, () => _flow.HasHeldText);
        RefreshUsageCommand = new RelayCommand(() => RaisePropertyChanged(nameof(WordsDictated)));
        ImportVocabularyCommand = new RelayCommand(ImportVocabulary);
        TestDuckingCommand = new RelayCommand(TestDucking);
        ResetCommand = new RelayCommand(ResetFlow);
        _flow.VocabularyLearned += (_, words) =>
        {
            LearnedNote = "Just added: " + string.Join(", ", words);
            RaisePropertyChanged(nameof(Vocabulary)); RaisePropertyChanged(nameof(FlowLearned)); RaisePropertyChanged(nameof(Matches));
        };
        _flow.HeldTextChanged += (_, _) =>
        {
            _heldNote = null;
            ((RelayCommand)CopyHeldTextCommand).RaiseCanExecuteChanged();
            ((RelayCommand)DiscardHeldTextCommand).RaiseCanExecuteChanged();
            RaisePropertyChanged(nameof(HeldDescription));
            RaisePropertyChanged(nameof(HasHeldText));
        };
        _flow.HeldTimeChanged += (_, _) => RaisePropertyChanged(nameof(HeldDescription));
        _flow.StatusChanged += (_, status) =>
        {
            RaisePropertyChanged(nameof(Diagnostics));
            RaisePropertyChanged(nameof(Hardware));
            RaisePropertyChanged(nameof(DeviceStatus));
            RaisePropertyChanged(nameof(ModelPurpose));
            RaisePropertyChanged(nameof(ModelHeadline));
            RaisePropertyChanged(nameof(ModelDetail));
            if (_flow.Busy) _calibration?.Cancel();
            if (status.State == FlowState.Pasted) RaisePropertyChanged(nameof(WordsDictated));
        };
        _flow.Engine.ModelStatusChanged += (_, _) => Application.Current?.Dispatcher.BeginInvoke(() =>
        {
            RaisePropertyChanged(nameof(Report));
            RaisePropertyChanged(nameof(CanTestSpeed));
            RaisePropertyChanged(nameof(Comparison));
            RaisePropertyChanged(nameof(ModelStatus));
            RaisePropertyChanged(nameof(ModelReady));
            RaisePropertyChanged(nameof(ModelAction));
            ((RelayCommand)DownloadModelCommand).RaiseCanExecuteChanged();
        });
    }

    public bool Enabled
    {
        get => _settings.FlowEnabled;
        set
        {
            if (_settings.FlowEnabled == value) return;
            _settings.FlowEnabled = value;
            RaisePropertyChanged();
            Save(reconfigure: true);
        }
    }

    // ---- General -------------------------------------------------------------------------

    private static readonly (string Label, string Value)[] PushKeys =
        [("Right Ctrl", "RightCtrl"), ("Right Alt", "RightAlt"), ("Right Shift", "RightShift")];
    public IReadOnlyList<string> PushKeyOptions { get; } = PushKeys.Select(k => k.Label).ToArray();
    public string PushKey
    {
        get => PushKeys.FirstOrDefault(k => k.Value == _settings.FlowPushKey).Label ?? "Right Ctrl";
        set
        {
            var key = PushKeys.FirstOrDefault(k => k.Label == value).Value;
            if (key is null || key == _settings.FlowPushKey) return;
            _settings.FlowPushKey = key;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(PushKeyNote));
            Save(reconfigure: true);
        }
    }
    public string PushKeyNote => $"Hold {PushKey} to speak. Tap Space after the dots appear to write or edit. Esc cancels."
        + (_settings.FlowPushKey == "RightAlt" ? " Right Alt replaces AltGr while selected." : "");

    private const string DefaultMic = "Windows default";
    public IReadOnlyList<string> MicrophoneOptions => [DefaultMic, .. FlowRecorder.Microphones()];
    public string Microphone
    {
        get => string.IsNullOrWhiteSpace(_settings.FlowMicrophone) ? DefaultMic : _settings.FlowMicrophone;
        set
        {
            var name = value == DefaultMic || value is null ? "" : value;
            if (name == _settings.FlowMicrophone) return;
            _settings.FlowMicrophone = name;
            RaisePropertyChanged();
            Save();
        }
    }

    private static readonly (string Label, string Code)[] Languages =
    [
        ("English (fastest)", "en"), ("Auto-detect (99 languages)", "auto"), ("Spanish", "es"), ("Tamil", "ta"), ("Hindi", "hi"),
        ("French", "fr"), ("German", "de"), ("Portuguese", "pt"), ("Chinese", "zh"), ("Japanese", "ja"), ("Korean", "ko"), ("Arabic", "ar"),
    ];
    public IReadOnlyList<string> LanguageOptions { get; } = Languages.Select(l => l.Label).ToArray();
    public string Language
    {
        get => Languages.FirstOrDefault(l => l.Code == _settings.FlowLanguage).Label ?? "English (fastest)";
        set
        {
            var code = Languages.FirstOrDefault(l => l.Label == value).Code;
            if (code is null || code == _settings.FlowLanguage) return;
            _settings.FlowLanguage = code;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(Report));
            RaisePropertyChanged(nameof(CanTestSpeed));
            RaisePropertyChanged(nameof(Comparison));
            RaisePropertyChanged(nameof(ModelStatus));
            RaisePropertyChanged(nameof(ModelReady));
            RaisePropertyChanged(nameof(ModelAction));
            ((RelayCommand)DownloadModelCommand).RaiseCanExecuteChanged();
            UpdateSpeech();
        }
    }

    // ---- Sound & extras --------------------------------------------------------------------

    public bool Sounds { get => _settings.FlowSounds; set => Set(value, _settings.FlowSounds, v => _settings.FlowSounds = v); }
    public bool SmartFormatting { get => _settings.FlowSmartFormatting; set => Set(value, _settings.FlowSmartFormatting, v => _settings.FlowSmartFormatting = v); }
    public bool AutoDictionary { get => _settings.FlowAutoDictionary; set => Set(value, _settings.FlowAutoDictionary, v => _settings.FlowAutoDictionary = v); }
    private string _learnedNote = "";
    /// <summary>The latest words auto-added to the dictionary.</summary>
    public string LearnedNote { get => _learnedNote; private set { _learnedNote = value; RaisePropertyChanged(); } }
    public bool CreatorMode { get => _settings.FlowCreatorMode; set => Set(value, _settings.FlowCreatorMode, v => _settings.FlowCreatorMode = v); }
    public bool CodeVariables { get => _settings.FlowCodeVariables; set => Set(value, _settings.FlowCodeVariables, v => _settings.FlowCodeVariables = v); }
    public bool FileTagging { get => _settings.FlowFileTagging; set => Set(value, _settings.FlowFileTagging, v => _settings.FlowFileTagging = v); }

    private void Set(bool value, bool current, Action<bool> apply, [System.Runtime.CompilerServices.CallerMemberName] string? name = null)
    {
        if (value == current) return;
        apply(value);
        RaisePropertyChanged(name);
        Save();
    }

    // ---- Data ------------------------------------------------------------------------------

    public ICommand ImportVocabularyCommand { get; }
    public ICommand ResetCommand { get; }

    /// <summary>Adds terms from a .txt or .csv file to the vocabulary (duplicates skipped).</summary>
    private void ImportVocabulary()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog { Title = "Import vocabulary", Filter = "Word lists (*.txt;*.csv)|*.txt;*.csv|All files (*.*)|*.*" };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var terms = FlowCodeText.ParseVocabulary(System.IO.File.ReadAllText(dialog.FileName));
            var before = _settings.FlowVocabulary.Count;
            Vocabulary = string.Join(", ", _settings.FlowVocabulary.Concat(terms));
            var added = _settings.FlowVocabulary.Count - before;
            System.Windows.MessageBox.Show($"Added {added} new term{(added == 1 ? "" : "s")} to your vocabulary.", "Sutra Flow", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show("Couldn't read that file: " + ex.Message, "Sutra Flow", System.Windows.MessageBoxButton.OK, System.Windows.MessageBoxImage.Warning);
        }
    }

    /// <summary>Puts every Sutra Flow setting back to its default. Usage and the downloaded model are kept.</summary>
    private void ResetFlow()
    {
        if (System.Windows.MessageBox.Show("Reset every Sutra Flow setting to its default? Your vocabulary is cleared; your word count and the downloaded speech model are kept.",
                "Reset Sutra Flow", System.Windows.MessageBoxButton.OKCancel, System.Windows.MessageBoxImage.Warning) != System.Windows.MessageBoxResult.OK) return;
        var defaults = new AppSettings();
        foreach (var property in typeof(AppSettings).GetProperties())
        {
            if (!property.Name.StartsWith("Flow", StringComparison.Ordinal) || property.Name == nameof(AppSettings.FlowWordsDictated) || !property.CanWrite) continue;
            property.SetValue(_settings, property.GetValue(defaults));
        }
        Save(reconfigure: true);
        Refresh();
    }

    /// <summary>Keep uhs, ohs and drawn-out sounds.</summary>
    public bool Expressive
    {
        get => _settings.FlowExpressive;
        set
        {
            if (_settings.FlowExpressive == value) return;
            _settings.FlowExpressive = value;
            RaisePropertyChanged();
            Save();
        }
    }

    /// <summary>Lower other apps' audio while listening.</summary>
    public bool DuckAudio
    {
        get => _settings.FlowDuckAudio;
        set
        {
            if (_settings.FlowDuckAudio == value) return;
            _settings.FlowDuckAudio = value;
            RaisePropertyChanged();
            Save();
        }
    }

    /// <summary>How loud other apps stay while listening, 0 (mute) to 100, on the same feel as the Windows volume slider.</summary>
    public double DuckPercent
    {
        get => _settings.FlowDuckPercent;
        set
        {
            var percent = (int)Math.Round(Math.Clamp(value, 0, 100));
            if (percent == _settings.FlowDuckPercent) return;
            _settings.FlowDuckPercent = percent;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(DuckLevel));
            Save();
        }
    }

    public string DuckLevel => _settings.FlowDuckPercent <= 0 ? "Mute" : $"{_settings.FlowDuckPercent}%";

    private string _duckTestResult = "";
    /// <summary>What the Test button did, so a setup where nothing gets lowered is visible.</summary>
    public string DuckTestResult { get => _duckTestResult; private set { _duckTestResult = value; RaisePropertyChanged(); } }
    public ICommand TestDuckingCommand { get; private set; } = null!;

    private async void TestDucking()
    {
        DuckTestResult = "Testing… play some music first.";
        var lowered = await _flow.TestDuckingAsync();
        DuckTestResult = lowered switch
        {
            null => "Finish the dictation first.",
            { Count: 0 } => "No other app has audio open. Start music, then test again.",
            _ => $"Lowered {string.Join(", ", lowered)} for 2.5 seconds.",
        };
    }

    public IReadOnlyList<string> CleanupOptions { get; } = ["Verbatim", "Clean · on this PC", "Polished · AI"];

    private const string SameAsAssistant = "";

    /// <summary>"Same as Sutra Assistant", then every provider that can clean dictation.</summary>
    public IReadOnlyList<QProviderChoice> AiProviderOptions =>
        new[] { new QProviderChoice(SameAsAssistant, "Same as Sutra Assistant") }
            .Concat(_flow.Ai.Providers.Select(p => new QProviderChoice(p.Id,
                p.Id == "ollama" || _flow.Ai.HasKey(p.Id) ? p.DisplayName : p.DisplayName + " (no key)")))
            .ToArray();

    public string AiProvider
    {
        get => _settings.FlowAiProvider ?? "";
        set
        {
            value ??= "";
            if (string.Equals(_settings.FlowAiProvider, value, StringComparison.OrdinalIgnoreCase)) return;
            _settings.FlowAiProvider = value;
            _settings.FlowAiModel = ""; // a model name rarely carries over between providers
            RaiseAi();
            Save();
        }
    }

    /// <summary>Suggested models for the chosen provider, with the one in use first.</summary>
    public IReadOnlyList<string> AiModelOptions =>
        new[] { _flow.Ai.ModelId }.Concat(QProviderPolicy.ModelSuggestions(_flow.Ai.ProviderId, _flow.Ai.ModelId))
            .Where(m => !string.IsNullOrWhiteSpace(m)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

    /// <summary>The model in use. Typing a name sets it; clearing it goes back to the default.</summary>
    public string AiModel
    {
        get => _flow.Ai.ModelId;
        set
        {
            var model = (value ?? "").Trim();
            if (string.Equals(model, _flow.Ai.ModelId, StringComparison.Ordinal)) return;
            _settings.FlowAiModel = model;
            RaiseAi();
            Save();
        }
    }

    public IReadOnlyList<string> AiEffortOptions => _flow.Ai.EffortOptions;

    /// <summary>Reasoning effort for cleanup. Lower is faster; a level the model doesn't support falls back to auto.</summary>
    public string AiEffort
    {
        get => _flow.Ai.Effort;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || string.Equals(value, _settings.FlowAiEffort, StringComparison.OrdinalIgnoreCase)) return;
            _settings.FlowAiEffort = value;
            RaisePropertyChanged();
            Save();
        }
    }

    public string AiModelNote => _flow.AiUnavailableReason is { } reason
        ? reason + "."
        : "Small, fast models work best: cleanup has 8 seconds before Flow falls back to Basic.";

    private void RaiseAi()
    {
        foreach (var name in new[] { nameof(AiProvider), nameof(AiProviderOptions), nameof(AiModel), nameof(AiModelOptions), nameof(AiEffortOptions), nameof(AiEffort), nameof(AiModelNote), nameof(CleanupNote) })
            RaisePropertyChanged(name);
    }

    public string Cleanup
    {
        get => CleanupOptions[(int)_settings.FlowCleanup];
        set
        {
            var index = Math.Max(0, CleanupOptions.ToList().IndexOf(value));
            if ((int)_settings.FlowCleanup == index) return;
            _settings.FlowCleanup = (FlowCleanupMode)index;
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(CleanupNote));
            Save();
        }
    }

    public string CleanupNote => _settings.FlowCleanup switch
    {
        FlowCleanupMode.Off => "Pastes exactly what Whisper heard.",
        FlowCleanupMode.Basic => "Cleans up fillers and stutters on this PC. Say “comma” or “new line” for punctuation. Choose Polished to handle self-corrections.",
        _ => _flow.AiUnavailableReason is { } reason
            ? $"{reason}. Until then, local cleanup is used."
            : "Also resolves self-corrections (\"Monday, no wait, Tuesday\") and lists. Sends only the text, never audio, to the provider chosen below. Falls back to Clean if it is slow or rewrites too much.",
    };

    public string Vocabulary
    {
        get => string.Join(", ", _settings.FlowVocabulary);
        set
        {
            var words = (value ?? "").Split([',', '\n', ';'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(300).ToList();
            if (words.SequenceEqual(_settings.FlowVocabulary)) return;
            _settings.FlowVocabulary = words; RaisePropertyChanged(nameof(Matches));
            RaisePropertyChanged();
            Save();
        }
    }

    public string ModelStatus => (_flow.Engine.IsModelInstalled && !_flow.Engine.IsDownloading
        ? $"In use · {SpeechDevice.Label(_flow.Engine.ModelFileName)}" + (ModelReady ? "" : " — download the model above to switch.")
        : _flow.Engine.ModelStatusText) + (_flow.Engine.IsModelInstalled && _flow.Engine.LastDownloadError is string reason ? " · "+reason : "");
    public bool ModelReady => _flow.Engine.Ready;
    public string ModelAction => ModelReady ? "Installed" : _flow.Engine.IsQueued ? "Queued"
        : _flow.Engine.IsDownloading ? "Downloading…"
        : _flow.Engine.LastDownloadError is not null ? "Retry" : "Download";
    public ICommand DownloadModelCommand { get; }
    private string? _heldNote;
    public bool HasHeldText => _flow.HasHeldText;
    public string HeldDescription => HasHeldText
        ? $"{_heldNote ?? "Ready to copy."} Clears in {TimeSpan.FromSeconds(_flow.HeldSeconds):m\\:ss}."
        : _heldNote ?? "If a paste fails, copy your text here or right-click the island within two minutes.";
    public ICommand DiscardHeldTextCommand { get; }
    public ICommand CopyHeldTextCommand { get; }
    public ICommand RefreshUsageCommand { get; }
    public string WordsDictated => _settings.FlowWordsDictated == 1 ? "1 word dictated" : $"{_settings.FlowWordsDictated:N0} words dictated";

    public bool FlowWarm
    {
        get => _settings.FlowWarm;
        set { if (_settings.FlowWarm == value) return; _settings.FlowWarm = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public bool FlowLock
    {
        get => _settings.FlowLock;
        set { if (_settings.FlowLock == value) return; _settings.FlowLock = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public bool FlowDoubleTap
    {
        get => _settings.FlowDoubleTap;
        set { if (_settings.FlowDoubleTap == value) return; _settings.FlowDoubleTap = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public bool FlowBar
    {
        get => _settings.FlowBar;
        set { if (_settings.FlowBar == value) return; _settings.FlowBar = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public bool FlowWritingPreview
    {
        get => _settings.FlowWritingPreview;
        set { if (_settings.FlowWritingPreview == value) return; _settings.FlowWritingPreview = value; Save(); RaisePropertyChanged(); }
    }
    public bool FlowPartial
    {
        get => _settings.FlowPartial;
        set
        {
            if (_settings.FlowPartial == value) return;
            _settings.FlowHandsFreePreview ??= _settings.FlowPartial;
            _settings.FlowPartial = value;
            Save();
            RaisePropertyChanged();
            RaisePropertyChanged(nameof(ShortcutWarning));
        }
    }
    public bool FlowHandsFreePreview
    {
        get => _settings.FlowHandsFreePreview ?? _settings.FlowPartial;
        set
        {
            if (FlowHandsFreePreview == value) return;
            _settings.FlowHandsFreePreview = value;
            Save();
            RaisePropertyChanged();
        }
    }
    public bool FlowHistory
    {
        get => _settings.FlowHistory;
        set { if (_settings.FlowHistory == value) return; _settings.FlowHistory = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public int FlowSilence
    {
        get => _settings.FlowSilence;
        set { if (_settings.FlowSilence == value) return; _settings.FlowSilence = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public int FlowLimit
    {
        get => _settings.FlowLimit;
        set { if (_settings.FlowLimit == value) return; _settings.FlowLimit = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public int FlowRetention
    {
        get => _settings.FlowRetention;
        set { if (_settings.FlowRetention == value) return; _settings.FlowRetention = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowModel
    {
        get => _settings.FlowModel switch { "Fast" or "Accurate" => "Custom", _ => _settings.FlowModel };
        set { if (value == null || FlowModel == value) return; _settings.FlowModel = value; UpdateSpeech(); }
    }
    public string FlowProfile
    {
        get => _settings.FlowProfile;
        set { if (_settings.FlowProfile == value) return; _settings.FlowProfile = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowProfiles
    {
        get => _settings.FlowProfiles;
        set { if (_settings.FlowProfiles == value) return; _settings.FlowProfiles = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowSnippets
    {
        get => _settings.FlowSnippets;
        set { if (_settings.FlowSnippets == value) return; _settings.FlowSnippets = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowReplacements
    {
        get => _settings.FlowReplacements;
        set { if (_settings.FlowReplacements == value) return; _settings.FlowReplacements = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowAppTerms
    {
        get => _settings.FlowAppTerms;
        set { if (_settings.FlowAppTerms == value) return; _settings.FlowAppTerms = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowExcluded
    {
        get => _settings.FlowExcluded;
        set { if (_settings.FlowExcluded == value) return; _settings.FlowExcluded = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowToggleKey
    {
        get => _settings.FlowAlternateToggleKey;
        set { if (_settings.FlowAlternateToggleKey == value) return; _settings.FlowAlternateToggleKey = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowEditKey
    {
        get => _settings.FlowAlternateEditKey;
        set { if (_settings.FlowAlternateEditKey == value) return; _settings.FlowAlternateEditKey = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowWriteKey
    {
        get => _settings.FlowAlternateWriteKey;
        set { if (_settings.FlowAlternateWriteKey == value) return; _settings.FlowAlternateWriteKey = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowActionKey
    {
        get => _settings.FlowActionKey;
        set { if (_settings.FlowActionKey == value) return; _settings.FlowActionKey = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowHoldKey
    {
        get => _settings.FlowHoldKey;
        set { if (_settings.FlowHoldKey == value) return; _settings.FlowHoldKey = value; Save(true); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public bool FlowQuickClean
    {
        get => _settings.FlowQuickClean;
        set { if (_settings.FlowQuickClean == value) return; _settings.FlowQuickClean = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public string FlowLearned
    {
        get => _settings.FlowLearned;
        set { if (_settings.FlowLearned == value) return; _settings.FlowLearned = value; Save(false); RaisePropertyChanged(); RaisePropertyChanged(nameof(ShortcutWarning));  }
    }
    public FlowController Tools => _flow;
    public string ShortcutWarning => _flow.ShortcutWarning;
    public string Diagnostics => _flow.Diagnostics;
    public string[] Profiles {get;}=["Automatic","General","Messages","Email","Documents","Prompts","Code","Terminal","Notes"];
    private string _filter="";
    public string Filter {get=>_filter;set{_filter=value; RaisePropertyChanged(nameof(Matches));}}
    public string Matches=>string.Join(", ",_settings.FlowVocabulary.Where(x=>x.Contains(_filter,StringComparison.OrdinalIgnoreCase)));
    public void Refresh()
    {
        RaisePropertyChanged(string.Empty);
        ((RelayCommand)DownloadModelCommand).RaiseCanExecuteChanged();
        foreach (var name in new[] { nameof(Enabled), nameof(PushKey), nameof(PushKeyNote), nameof(MicrophoneOptions), nameof(Microphone), nameof(Language),
                     nameof(Sounds), nameof(SmartFormatting), nameof(CreatorMode), nameof(AutoDictionary), nameof(CodeVariables), nameof(FileTagging), nameof(DuckAudio), nameof(DuckPercent), nameof(DuckLevel), nameof(Expressive), nameof(Cleanup), nameof(CleanupNote), nameof(Vocabulary), nameof(ModelStatus), nameof(ModelReady), nameof(ModelAction), nameof(WordsDictated) })
            RaisePropertyChanged(name);
        RaiseAi(); // keys and the Assistant's provider can change on other settings pages
    }

    private void Save(bool reconfigure = false)
    {
        // Only the recording key, enabled state and recognition language affect
        // the hook or installed model. Other options are read on the next turn.
        if (reconfigure) _flow.ApplySettings();
        _ = _settingsService.SaveAsync(_settings);
    }
}
