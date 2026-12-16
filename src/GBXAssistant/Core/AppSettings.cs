using System;
using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using GBXAssistant.Agent;

namespace GBXAssistant.Core
{
    public sealed class AppSettings
    {
        /// <summary>API key encrypted with DPAPI for the current Windows user.</summary>
        public string ApiKeyProtected { get; set; } = "";
        public string Model { get; set; } = "claude-haiku-5-5";
        public string ApiVersion { get; set; } = "2026-10-21";
        public int MaxSteps { get; set; } = 40;
        public int ScreenshotMaxWidth { get; set; } = 1280;
        public int ScreenshotMaxHeight { get; set; } = 800;
        public bool ShowCompanionWhenIdle { get; set; } = true;

        // Voice
        /// <summary>auto, pt, es or en.</summary>
        public string VoiceLanguage { get; set; } = "auto";
        /// <summary>Whisper model: base (fast) or small (accurate).</summary>
        public string VoiceModel { get; set; } = "small";
        public bool SpeakAnswers { get; set; } = true;
        /// <summary>Windows voice name; empty picks one that matches the language.</summary>
        public string TtsVoice { get; set; } = "";

        public static readonly (string Id, string Name)[] Models =
        {
            ("claude-haiku-5-5", "Haiku 5.5"),
            ("claude-sonnet-5-5", "Sonnet 5.5"),
            ("claude-opus-5-5", "Opus 5.5")
        };

        [JsonIgnore]
        public string ApiKey
        {
            get
            {
                string key = SecretStore.Unprotect(ApiKeyProtected);
                if (key.Length == 0) key = Environment.GetEnvironmentVariable("ANTHROPIC_API_KEY") ?? "";
                return key;
            }
            set => ApiKeyProtected = SecretStore.Protect(value?.Trim() ?? "");
        }

        [JsonIgnore]
        public bool HasApiKey => ApiKey.Length > 0;

        [JsonIgnore]
        public string ModelDisplayName
        {
            get
            {
                foreach (var m in Models)
                    if (m.Id == Model) return m.Name;
                return Model;
            }
        }

        public static string DataDir =>
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "GBX Assistant");

        private static string FilePath => Path.Combine(DataDir, "settings.json");

        public static AppSettings Load()
        {
            try
            {
                if (File.Exists(FilePath))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch (Exception ex)
            {
                Log("Settings load failed: " + ex.Message);
            }
            return new AppSettings();
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                Log("Settings save failed: " + ex.Message);
            }
        }

        public static void Log(string text)
        {
            try
            {
                Directory.CreateDirectory(DataDir);
                File.AppendAllText(Path.Combine(DataDir, "log.txt"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {text}{Environment.NewLine}");
            }
            catch { }
        }
    }
}
