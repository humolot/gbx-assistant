using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using GBXAssistant.Agent;
using GBXAssistant.Core;
using GBXAssistant.Native;
using GBXAssistant.Voice;

namespace GBXAssistant.Panel
{
    public partial class SettingsWindow : Window
    {
        private static readonly Brush Good = new SolidColorBrush(Color.FromRgb(0x34, 0xD3, 0x99));
        private static readonly Brush Bad = new SolidColorBrush(Color.FromRgb(0xFB, 0x71, 0x85));
        private static readonly Brush Muted = new SolidColorBrush(Color.FromRgb(0xA1, 0xA1, 0xAA));

        private readonly AppSettings _settings;
        private readonly Action _onSaved;
        private string _model;
        private string _language;
        private string _voiceModel;
        private string _ttsVoice;

        public SettingsWindow(AppSettings settings, Action onSaved)
        {
            InitializeComponent();
            _settings = settings;
            _onSaved = onSaved;
            _model = settings.Model;

            if (settings.HasApiKey)
            {
                KeyHint.Text = "A key is saved. Paste a new one to replace it.";
            }

            foreach (var (id, name) in AppSettings.Models)
            {
                var chip = new RadioButton
                {
                    Content = name,
                    GroupName = "Model",
                    Style = (Style)FindResource("ChoiceChip"),
                    IsChecked = id == _model,
                    Tag = id
                };
                chip.Checked += (s, _) => _model = (string)((RadioButton)s).Tag;
                ModelChoices.Children.Add(chip);
            }

            // Voice
            _language = settings.VoiceLanguage;
            _voiceModel = settings.VoiceModel;
            _ttsVoice = settings.TtsVoice;

            foreach (var (id, name) in new[] { ("auto", "Auto"), ("pt", "Português"), ("es", "Español"), ("en", "English") })
                LanguageChoices.Children.Add(Chip("Language", name, id, id == _language, v => _language = v));

            foreach (var (id, name) in new[] { ("small", "Accurate"), ("base", "Fast") })
                VoiceModelChoices.Children.Add(Chip("VoiceModel", name, id, id == _voiceModel, v => { _voiceModel = v; UpdateModelNote(); }));
            UpdateModelNote();

            SpeakToggle.IsChecked = settings.SpeakAnswers;

            TtsChoices.Children.Add(Chip("Tts", "Automatic", "", _ttsVoice.Length == 0, v => _ttsVoice = v));
            foreach (var (name, culture) in SpeechService.InstalledVoices())
                TtsChoices.Children.Add(Chip("Tts", $"{ShortVoiceName(name)} ({culture})", name, name == _ttsVoice, v => _ttsVoice = v));
        }

        private RadioButton Chip(string group, string label, string value, bool isChecked, Action<string> onPick)
        {
            var chip = new RadioButton
            {
                Content = label,
                GroupName = group,
                Style = (Style)FindResource("ChoiceChip"),
                IsChecked = isChecked,
                Margin = new Thickness(0, 0, 8, 8)
            };
            chip.Checked += (_, _) => onPick(value);
            return chip;
        }

        private void UpdateModelNote()
        {
            string size = _voiceModel == "base" ? "about 150 MB" : "about 480 MB";
            string state = VoiceService.ModelExists(_voiceModel) ? "Downloaded." : $"Downloads once on first use ({size}).";
            VoiceModelNote.Text = $"Runs on this computer; audio is not uploaded. {state}";
        }

        private static string ShortVoiceName(string name) =>
            name.Replace("Microsoft ", "").Replace(" Desktop", "");

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Win32.SetWindowDisplayAffinity(new WindowInteropHelper(this).Handle, Win32.WDA_EXCLUDEFROMCAPTURE);
        }

        private void Header_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed) DragMove();
        }

        private void KeyBox_PasswordChanged(object sender, RoutedEventArgs e) =>
            KeyHint.Visibility = KeyBox.Password.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        private async void Test_Click(object sender, RoutedEventArgs e)
        {
            string key = KeyBox.Password.Trim();
            if (key.Length == 0) key = _settings.ApiKey;
            if (key.Length == 0)
            {
                ShowStatus("Paste your API key first.", Bad);
                return;
            }

            TestButton.IsEnabled = false;
            ShowStatus("Testing...", Muted);
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await new AnthropicClient(key, _settings.ApiVersion).TestAsync(_model, cts.Token);
                ShowStatus("Connected. The key and model work.", Good);
            }
            catch (ApiException ex)
            {
                ShowStatus($"Failed ({ex.Status}): {ex.Message}", Bad);
            }
            catch (Exception ex)
            {
                ShowStatus("Failed: " + ex.Message, Bad);
            }
            finally
            {
                TestButton.IsEnabled = true;
            }
        }

        private void Save_Click(object sender, RoutedEventArgs e)
        {
            string key = KeyBox.Password.Trim();
            if (key.Length > 0) _settings.ApiKey = key;
            _settings.Model = _model;
            _settings.VoiceLanguage = _language;
            _settings.VoiceModel = _voiceModel;
            _settings.SpeakAnswers = SpeakToggle.IsChecked == true;
            _settings.TtsVoice = _ttsVoice;
            _settings.Save();
            _onSaved();
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void ShowStatus(string text, Brush brush)
        {
            StatusText.Text = text;
            StatusText.Foreground = brush;
            StatusText.Visibility = Visibility.Visible;
        }
    }
}
