using System;
using System.Threading;
using System.Threading.Tasks;

namespace GBXAssistant.Core
{
    /// <summary>
    /// Single source of truth for what the assistant is doing.
    /// Every member is meant to be called on the UI thread.
    /// </summary>
    public sealed class AssistantController
    {
        private CancellationTokenSource? _run;
        private CancellationTokenSource? _autoIdle;
        private AgentState _beforePause = AgentState.Idle;

        public AgentState State { get; private set; } = AgentState.Idle;
        public string Label { get; private set; } = "";

        public event Action? StateChanged;
        /// <summary>Label changed without a state change (progress text).</summary>
        public event Action? LabelChanged;
        /// <summary>Screen point in physical pixels where the companion tip should land.</summary>
        public event Action<double, double>? FlyRequested;
        /// <summary>Microphone level 0..1 while listening.</summary>
        public event Action<double>? VoiceLevel;

        public void SetState(AgentState state, string? label = null)
        {
            _autoIdle?.Cancel();
            _autoIdle = null;

            State = state;
            Label = label ?? DefaultLabel(state);
            StateChanged?.Invoke();

            if (state == AgentState.Done) ScheduleIdle(2200);
            else if (state == AgentState.Error) ScheduleIdle(3800);
        }

        public void UpdateLabel(string label)
        {
            Label = label;
            LabelChanged?.Invoke();
        }

        public CancellationToken BeginRun()
        {
            _run?.Cancel();
            _run = new CancellationTokenSource();
            return _run.Token;
        }

        public void Stop()
        {
            _run?.Cancel();
            _run = null;
            SetState(AgentState.Idle);
        }

        public void TogglePause()
        {
            if (State == AgentState.Paused)
            {
                SetState(_beforePause);
            }
            else if (State is AgentState.Thinking or AgentState.Working or AgentState.Listening)
            {
                _beforePause = State;
                SetState(AgentState.Paused);
            }
        }

        public async Task WaitIfPausedAsync(CancellationToken ct)
        {
            while (State == AgentState.Paused)
                await Task.Delay(100, ct);
        }

        public void FlyTo(double screenX, double screenY) => FlyRequested?.Invoke(screenX, screenY);

        public void ReportVoiceLevel(double level) => VoiceLevel?.Invoke(Math.Clamp(level, 0, 1));

        private async void ScheduleIdle(int ms)
        {
            var cts = new CancellationTokenSource();
            _autoIdle = cts;
            try
            {
                await Task.Delay(ms, cts.Token);
                if (!cts.IsCancellationRequested)
                    SetState(AgentState.Idle);
            }
            catch (TaskCanceledException) { }
        }

        public static string DefaultLabel(AgentState state) => state switch
        {
            AgentState.Listening => "Listening",
            AgentState.Thinking => "Thinking",
            AgentState.Working => "Working",
            AgentState.Paused => "Paused",
            AgentState.Error => "Something went wrong",
            AgentState.Done => "Done",
            _ => ""
        };
    }
}
