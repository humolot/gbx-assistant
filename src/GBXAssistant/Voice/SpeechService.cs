using System;
using System.Collections.Generic;
using System.Globalization;
using System.Speech.Synthesis;
using GBXAssistant.Core;

namespace GBXAssistant.Voice
{
    /// <summary>Speaks answers with the voices installed in Windows.</summary>
    public sealed class SpeechService : IDisposable
    {
        private SpeechSynthesizer? _synth;

        public static List<(string Name, string Culture)> InstalledVoices()
        {
            var list = new List<(string, string)>();
            try
            {
                using var s = new SpeechSynthesizer();
                foreach (var v in s.GetInstalledVoices())
                {
                    var info = v.VoiceInfo;
                    if (v.Enabled && info?.Name != null)
                        list.Add((info.Name, info.Culture?.Name ?? ""));
                }
            }
            catch (Exception ex)
            {
                AppSettings.Log("Voices: " + ex.Message);
            }
            return list;
        }

        /// <summary>Speaks text. voiceName may be empty; language is a two-letter hint (pt, es, en) or "auto".</summary>
        public void Speak(string text, string voiceName, string language)
        {
            if (string.IsNullOrWhiteSpace(text)) return;
            try
            {
                Stop();
                _synth ??= new SpeechSynthesizer();
                _synth.SetOutputToDefaultAudioDevice();

                string? pick = PickVoice(voiceName, language);
                if (pick != null) _synth.SelectVoice(pick);

                _synth.SpeakAsync(text);
            }
            catch (Exception ex)
            {
                AppSettings.Log("Speak: " + ex.Message);
            }
        }

        public void Stop()
        {
            try { _synth?.SpeakAsyncCancelAll(); } catch { }
        }

        private static string? PickVoice(string voiceName, string language)
        {
            var voices = InstalledVoices();
            if (voices.Count == 0) return null;

            if (!string.IsNullOrWhiteSpace(voiceName))
                foreach (var v in voices)
                    if (v.Name == voiceName) return v.Name;

            string lang = string.IsNullOrWhiteSpace(language) || language == "auto"
                ? CultureInfo.CurrentUICulture.TwoLetterISOLanguageName
                : language;

            // Prefer the exact UI culture (pt-BR over pt-PT), then any voice of the language.
            string ui = CultureInfo.CurrentUICulture.Name;
            foreach (var v in voices)
                if (v.Culture.Equals(ui, StringComparison.OrdinalIgnoreCase) && v.Culture.StartsWith(lang, StringComparison.OrdinalIgnoreCase))
                    return v.Name;
            foreach (var v in voices)
                if (v.Culture.StartsWith(lang, StringComparison.OrdinalIgnoreCase))
                    return v.Name;
            return null;
        }

        public void Dispose()
        {
            Stop();
            _synth?.Dispose();
            _synth = null;
        }
    }
}
