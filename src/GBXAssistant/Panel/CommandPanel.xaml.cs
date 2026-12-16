using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using GBXAssistant.Agent;
using GBXAssistant.Core;
using GBXAssistant.Native;
using GBXAssistant.Voice;

namespace GBXAssistant.Panel
{
    public sealed class ActivityItem
    {
        public string Text { get; init; } = "";
        public string Time { get; init; } = "";
        public Brush DotBrush { get; init; } = Brushes.Gray;
        public Brush TextBrush { get; init; } = Brushes.White;
        public double FontSize { get; init; } = 12.5;
    }

    /// <summary>Spotlight-style command bar opened with Ctrl+Alt+Space.</summary>
    public partial class CommandPanel : Window
    {
        private static readonly Brush DotUser = Freeze(new SolidColorBrush(Color.FromRgb(0xE4, 0xE4, 0xE7)));
        private static readonly Brush DotInfo = Freeze(new SolidColorBrush(Color.FromRgb(0x38, 0xBD, 0xF8)));
        private static readonly Brush DotAction = Freeze(new SolidColorBrush(Color.FromRgb(0xA7, 0x8B, 0xFA)));
        private static readonly Brush DotDone = Freeze(new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99)));
        private static readonly Brush DotError = Freeze(new SolidColorBrush(Color.FromRgb(0xFB, 0x71, 0x85)));
        private static readonly Brush DotAmber = Freeze(new SolidColorBrush(Color.FromRgb(0xFC, 0xD3, 0x4D)));
        private static readonly Brush DotIdle = Freeze(new SolidColorBrush(Color.FromRgb(0x52, 0x52, 0x5B)));
        private static readonly Brush TextUser = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5)));
        private static readonly Brush TextNormal = Freeze(new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA)));
        private static readonly Brush TextAnswer = Freeze(new SolidColorBrush(Color.FromRgb(0xF4, 0xF4, 0xF5)));
        private static readonly Brush MicIdle = Freeze(new SolidColorBrush(Color.FromRgb(0x26, 0x26, 0x2C)));
        private static readonly Brush MicLive = Freeze(new SolidColorBrush(Color.FromRgb(0xE1, 0x1D, 0x48)));

        private readonly AssistantController _c;
        private readonly AppSettings _settings;
        private readonly Action _openSettings;
        private readonly AgentRunner _runner;
        private readonly ObservableCollection<ActivityItem> _activity = new();
        private readonly VoiceService _voice = new();
        private readonly SpeechService _tts = new();
        private bool _voiceBusy;
        private bool _lastWasVoice;

        public CommandPanel(AssistantController controller, AppSettings settings, Action<bool> setEscHotkey, Action openSettings)
        {
            InitializeComponent();
            _c = controller;
            _settings = settings;
            _openSettings = openSettings;

            _runner = new AgentRunner(controller, settings, AddActivity, ConfirmWindow.AskAsync, setEscHotkey,
                onAnswer: OnAnswer);

            ActivityList.ItemsSource = _activity;
            RefreshModel();

            _c.StateChanged += OnStateChanged;
            _c.LabelChanged += () => { if (_c.State != AgentState.Idle) StateText.Text = _c.Label; };
            OnStateChanged();
            Closed += (_, _) => { _voice.Dispose(); _tts.Dispose(); };
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Win32.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, Win32.WDA_EXCLUDEFROMCAPTURE);
        }

        public void RefreshModel() => ModelText.Text = _settings.ModelDisplayName;

        // ------------------------------------------------------------------ show / hide

        public void Toggle()
        {
            if (IsVisible) HidePanel();
            else ShowPanel();
        }

        public void ShowPanel(bool focusInput = true)
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Left + (wa.Width - Width) / 2;
            Top = wa.Top + wa.Height * 0.18;

            RefreshModel();
            bool wasVisible = IsVisible;
            Show();
            Activate();
            if (focusInput)
            {
                Prompt.Focus();
                Keyboard.Focus(Prompt);
            }

            if (!wasVisible)
            {
                var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
                Card.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.16)));
                CardShift.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(10, 0, TimeSpan.FromSeconds(0.2)) { EasingFunction = ease });
            }
            ActivityScroll.ScrollToEnd();
        }

        public void HidePanel()
        {
            if (IsVisible) Hide();
        }

        private void Window_Deactivated(object? sender, EventArgs e) => HidePanel();

        private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                HidePanel();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None)
            {
                Submit();
                e.Handled = true;
            }
        }

        // ------------------------------------------------------------------ input

        private void Prompt_TextChanged(object sender, TextChangedEventArgs e) =>
            Placeholder.Visibility = string.IsNullOrEmpty(Prompt.Text) ? Visibility.Visible : Visibility.Collapsed;

        private void Prompt_FocusChanged(object sender, KeyboardFocusChangedEventArgs e) =>
            PromptCard.BorderBrush = (Brush)FindResource(Prompt.IsKeyboardFocused ? "InputBorderFocus" : "InputBorder");

        private void Send_Click(object sender, RoutedEventArgs e) => Submit();

        private void Settings_Click(object sender, RoutedEventArgs e)
        {
            HidePanel();
            _openSettings();
        }

        private void ModelChip_Click(object sender, MouseButtonEventArgs e) => Settings_Click(sender, e);

        private void Submit()
        {
            string text = Prompt.Text.Trim();
            if (text.Length == 0) return;

            if (!_settings.HasApiKey)
            {
                AddActivity("Add your Anthropic API key to start.", ActivityKind.Error);
                HidePanel();
                _openSettings();
                return;
            }

            Prompt.Clear();
            AddActivity(text, ActivityKind.User);
            HidePanel();
            _tts.Stop();
            _lastWasVoice = false;
            _ = _runner.RunAsync(text);
        }

        private void OnAnswer(string text)
        {
            ShowPanel(focusInput: false);
            if (_lastWasVoice && _settings.SpeakAnswers)
                _tts.Speak(text, _settings.TtsVoice, _settings.VoiceLanguage);
        }

        // ------------------------------------------------------------------ voice

        /// <summary>Starts listening; if already listening, stops and sends what was said.</summary>
        public async void StartVoice()
        {
            if (_voiceBusy)
            {
                _voice.StopRecording();
                return;
            }

            if (!_settings.HasApiKey)
            {
                AddActivity("Add your Anthropic API key to start.", ActivityKind.Error);
                _openSettings();
                return;
            }

            _voiceBusy = true;
            _tts.Stop();
            HidePanel();
            var ct = _c.BeginRun(); // also interrupts a running task

            try
            {
                string model = _settings.VoiceModel;
                if (!VoiceService.ModelExists(model))
                {
                    _c.SetState(AgentState.Thinking, "Downloading voice model");
                    AddActivity("Downloading the speech model (one time only).", ActivityKind.Info);
                    await VoiceService.EnsureModelAsync(model, pct => _c.UpdateLabel($"Downloading voice model {pct}%"), ct);
                }

                _c.SetState(AgentState.Listening);
                byte[]? audio = await _voice.RecordAsync(level => _c.ReportVoiceLevel(level), ct);
                ct.ThrowIfCancellationRequested();

                if (audio == null)
                {
                    _c.SetState(AgentState.Idle);
                    return;
                }

                _c.SetState(AgentState.Thinking, "Transcribing");
                string text = await _voice.TranscribeAsync(audio, model, _settings.VoiceLanguage, ct);
                ct.ThrowIfCancellationRequested();

                if (text.Length == 0)
                {
                    _c.SetState(AgentState.Idle);
                    return;
                }

                AddActivity(text, ActivityKind.User);
                _lastWasVoice = true;
                _voiceBusy = false;
                _ = _runner.RunAsync(text);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception ex)
            {
                AppSettings.Log("Voice: " + ex);
                bool mic = ex.GetType().Name.Contains("MmException") || ex.Message.Contains("WaveIn", StringComparison.OrdinalIgnoreCase);
                _c.SetState(AgentState.Error, mic ? "Microphone not available" : "Voice error");
                AddActivity((mic ? "Microphone not available: " : "Voice error: ") + ex.Message, ActivityKind.Error);
            }
            finally
            {
                _voiceBusy = false;
            }
        }

        private void Mic_Click(object sender, RoutedEventArgs e) => StartVoice();

        // ------------------------------------------------------------------ state + activity

        private void OnStateChanged()
        {
            var s = _c.State;

            StateText.Text = s == AgentState.Idle ? "Ready" : _c.Label;
            StateDot.Fill = s switch
            {
                AgentState.Idle => DotIdle,
                AgentState.Paused => DotAmber,
                AgentState.Error => DotError,
                AgentState.Done => DotDone,
                _ => DotInfo
            };
            MicButton.Background = s == AgentState.Listening ? MicLive : MicIdle;
        }

        public void AddActivity(string text, ActivityKind kind)
        {
            _activity.Add(new ActivityItem
            {
                Text = text,
                Time = DateTime.Now.ToString("HH:mm:ss"),
                DotBrush = kind switch
                {
                    ActivityKind.User => DotUser,
                    ActivityKind.Action => DotAction,
                    ActivityKind.Done => DotDone,
                    ActivityKind.Error => DotError,
                    ActivityKind.Answer => DotDone,
                    _ => DotInfo
                },
                TextBrush = kind is ActivityKind.User or ActivityKind.Answer ? TextUser : TextNormal,
                FontSize = kind == ActivityKind.Answer ? 13.5 : 12.5
            });

            while (_activity.Count > 300) _activity.RemoveAt(0);
            EmptyText.Visibility = _activity.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            ActivityScroll.ScrollToEnd();
        }

        private static Brush Freeze(Brush b)
        {
            b.Freeze();
            return b;
        }
    }
}
