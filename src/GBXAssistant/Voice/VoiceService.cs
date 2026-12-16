using System;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using GBXAssistant.Core;
using NAudio.Wave;
using Whisper.net;

namespace GBXAssistant.Voice
{
    /// <summary>
    /// Records the microphone until the user stops talking, then transcribes it locally with Whisper.
    /// Audio never leaves the computer.
    /// </summary>
    public sealed class VoiceService : IDisposable
    {
        private const int SampleRate = 16000;
        private const double EndSilenceMs = 1100;
        private const double MaxRecordMs = 30000;
        private const double NoSpeechTimeoutMs = 7000;

        private readonly object _factoryLock = new();
        private WhisperFactory? _factory;
        private string? _factoryModel;

        private WaveInEvent? _wave;
        private MemoryStream? _pcm;
        private bool _heardSpeech;
        private double _silenceMs, _elapsedMs, _noise, _calibMs;

        public bool IsRecording => _wave != null;

        // ------------------------------------------------------------------ model

        public static string ModelsDir => Path.Combine(AppSettings.DataDir, "models");
        public static string ModelPath(string model) => Path.Combine(ModelsDir, $"ggml-{Normalize(model)}.bin");
        public static bool ModelExists(string model) => File.Exists(ModelPath(model));

        private static string Normalize(string model) => model == "base" ? "base" : "small";

        /// <summary>Downloads the Whisper model once (progress 0..100 on the calling thread).</summary>
        public static async Task EnsureModelAsync(string model, Action<int> progress, CancellationToken ct)
        {
            string path = ModelPath(model);
            if (File.Exists(path)) return;

            Directory.CreateDirectory(ModelsDir);
            string url = $"https://huggingface.co/ggerganov/whisper.cpp/resolve/main/ggml-{Normalize(model)}.bin";
            string tmp = path + ".part";

            using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(30) };
            using var resp = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct);
            resp.EnsureSuccessStatusCode();
            long total = resp.Content.Headers.ContentLength ?? -1;

            await using (var src = await resp.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tmp))
            {
                var buffer = new byte[1 << 16];
                long done = 0;
                int last = -1, n;
                while ((n = await src.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
                {
                    await dst.WriteAsync(buffer.AsMemory(0, n), ct);
                    done += n;
                    if (total > 0)
                    {
                        int pct = (int)(done * 100 / total);
                        if (pct != last) { last = pct; progress(pct); }
                    }
                }
            }
            File.Move(tmp, path, true);
        }

        // ------------------------------------------------------------------ recording

        /// <summary>
        /// Records 16 kHz mono PCM until about one second of silence after speech, a manual stop,
        /// or cancellation. Returns null when no speech was heard or it was cancelled.
        /// </summary>
        public Task<byte[]?> RecordAsync(Action<double> onLevel, CancellationToken ct)
        {
            if (_wave != null) throw new InvalidOperationException("Already recording.");

            var dispatcher = Dispatcher.CurrentDispatcher;
            var tcs = new TaskCompletionSource<byte[]?>(TaskCreationOptions.RunContinuationsAsynchronously);
            var pcm = new MemoryStream();
            _pcm = pcm;
            _heardSpeech = false;
            _silenceMs = _elapsedMs = _noise = _calibMs = 0;
            bool cancelled = false;

            var wave = new WaveInEvent
            {
                WaveFormat = new WaveFormat(SampleRate, 16, 1),
                BufferMilliseconds = 50
            };
            _wave = wave;

            wave.DataAvailable += (_, e) => OnData(e.Buffer, e.BytesRecorded, onLevel, dispatcher);
            wave.RecordingStopped += (_, e) =>
            {
                byte[]? result = !cancelled && _heardSpeech ? pcm.ToArray() : null;
                dispatcher.BeginInvoke(new Action(() =>
                {
                    wave.Dispose();
                    if (ReferenceEquals(_wave, wave)) _wave = null;
                }));
                if (e.Exception != null) tcs.TrySetException(e.Exception);
                else tcs.TrySetResult(result);
            };

            var reg = ct.Register(() =>
            {
                cancelled = true;
                try { wave.StopRecording(); } catch { }
            });
            tcs.Task.ContinueWith(_ => reg.Dispose(), TaskScheduler.Default);

            try
            {
                wave.StartRecording();
            }
            catch
            {
                _wave = null;
                wave.Dispose();
                reg.Dispose();
                throw;
            }
            return tcs.Task;
        }

        /// <summary>Ends the current recording now (the audio so far is kept).</summary>
        public void StopRecording()
        {
            try { _wave?.StopRecording(); } catch { }
        }

        private void OnData(byte[] buffer, int bytes, Action<double> onLevel, Dispatcher dispatcher)
        {
            int samples = bytes / 2;
            if (samples == 0) return;

            double sum = 0;
            for (int i = 0; i < samples; i++)
            {
                double f = BitConverter.ToInt16(buffer, i * 2) / 32768.0;
                sum += f * f;
            }
            double rms = Math.Sqrt(sum / samples);
            double ms = samples * 1000.0 / SampleRate;

            _pcm?.Write(buffer, 0, bytes);
            _elapsedMs += ms;

            // First 300 ms: learn the background noise level.
            if (_calibMs < 300)
            {
                _noise = Math.Min(0.05, Math.Max(_noise, rms));
                _calibMs += ms;
            }
            double threshold = Math.Max(0.012, _noise * 2.5);

            if (rms > threshold) { _heardSpeech = true; _silenceMs = 0; }
            else if (_heardSpeech) _silenceMs += ms;

            double level = Math.Min(1.0, rms * 10);
            dispatcher.BeginInvoke(new Action(() => onLevel(level)));

            if ((_heardSpeech && _silenceMs >= EndSilenceMs) ||
                _elapsedMs >= MaxRecordMs ||
                (!_heardSpeech && _elapsedMs >= NoSpeechTimeoutMs))
            {
                try { _wave?.StopRecording(); } catch { }
            }
        }

        // ------------------------------------------------------------------ transcription

        /// <summary>Transcribes PCM16 mono 16 kHz audio. language: auto, pt, es or en.</summary>
        public async Task<string> TranscribeAsync(byte[] pcm, string model, string language, CancellationToken ct)
        {
            var factory = await Task.Run(() => GetFactory(model), ct);
            string lang = string.IsNullOrWhiteSpace(language) ? "auto" : language;

            return await Task.Run(async () =>
            {
                using var wav = new MemoryStream();
                WriteWav(wav, pcm);
                wav.Position = 0;

                var builder = factory.CreateBuilder();
                builder = lang == "auto" ? builder.WithLanguageDetection() : builder.WithLanguage(lang);
                await using var processor = builder.Build();

                var sb = new StringBuilder();
                await foreach (var segment in processor.ProcessAsync(wav, ct))
                    sb.Append(segment.Text);

                return Clean(sb.ToString());
            }, ct);
        }

        private WhisperFactory GetFactory(string model)
        {
            lock (_factoryLock)
            {
                string m = Normalize(model);
                if (_factory == null || _factoryModel != m)
                {
                    _factory?.Dispose();
                    _factory = WhisperFactory.FromPath(ModelPath(m));
                    _factoryModel = m;
                }
                return _factory;
            }
        }

        /// <summary>Removes Whisper's non-speech markers like [BLANK_AUDIO] or (music).</summary>
        private static string Clean(string text)
        {
            var sb = new StringBuilder();
            int depth = 0;
            foreach (char ch in text)
            {
                if (ch == '[' || ch == '(') { depth++; continue; }
                if ((ch == ']' || ch == ')') && depth > 0) { depth--; continue; }
                if (depth == 0) sb.Append(ch);
            }
            return sb.ToString().Trim();
        }

        private static void WriteWav(Stream s, byte[] pcm)
        {
            using var w = new BinaryWriter(s, Encoding.ASCII, leaveOpen: true);
            w.Write(Encoding.ASCII.GetBytes("RIFF"));
            w.Write(36 + pcm.Length);
            w.Write(Encoding.ASCII.GetBytes("WAVE"));
            w.Write(Encoding.ASCII.GetBytes("fmt "));
            w.Write(16);                 // PCM chunk size
            w.Write((short)1);           // PCM
            w.Write((short)1);           // mono
            w.Write(SampleRate);
            w.Write(SampleRate * 2);     // byte rate
            w.Write((short)2);           // block align
            w.Write((short)16);          // bits per sample
            w.Write(Encoding.ASCII.GetBytes("data"));
            w.Write(pcm.Length);
            w.Write(pcm);
        }

        public void Dispose()
        {
            StopRecording();
            lock (_factoryLock)
            {
                _factory?.Dispose();
                _factory = null;
            }
        }
    }
}
