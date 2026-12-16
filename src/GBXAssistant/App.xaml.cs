using System;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using GBXAssistant.Core;
using GBXAssistant.Native;
using GBXAssistant.Overlay;
using GBXAssistant.Panel;
using GBXAssistant.Services;

namespace GBXAssistant
{
    public partial class App : Application
    {
        private const int PanelHotkeyId = 0x6B10;
        private const int EscHotkeyId = 0x6B11;
        private const int VoiceHotkeyId = 0x6B12;
        private const uint VK_V = 0x56;
        private const long DoubleEscMs = 450;

        private Mutex? _mutex;
        private OverlayWindow? _overlay;
        private CommandPanel? _panel;
        private TrayService? _tray;
        private HotkeyService? _hotkeys;
        private SettingsWindow? _settingsWindow;
        private long _lastEsc;
        private bool _escSuspended;

        public static AssistantController Controller { get; private set; } = null!;
        public static AppSettings Settings { get; private set; } = null!;

        protected override void OnStartup(StartupEventArgs e)
        {
            _mutex = new Mutex(true, "GBXStudios.GBXAssistant.SingleInstance", out bool isFirst);
            if (!isFirst)
            {
                _mutex.Dispose();
                _mutex = null;
                Shutdown();
                return;
            }

            base.OnStartup(e);
            DispatcherUnhandledException += OnUnhandled;

            Settings = AppSettings.Load();
            Controller = new AssistantController();

            _overlay = new OverlayWindow(Controller, Settings);
            _overlay.Show();

            _panel = new CommandPanel(Controller, Settings, SetEscHotkeyEnabled, OpenSettings);

            _hotkeys = new HotkeyService();
            bool panelKeyOk = _hotkeys.Register(PanelHotkeyId, Win32.MOD_CONTROL | Win32.MOD_ALT, Win32.VK_SPACE, () => _panel.Toggle());
            bool voiceKeyOk = _hotkeys.Register(VoiceHotkeyId, Win32.MOD_CONTROL | Win32.MOD_ALT, VK_V, () => _panel.StartVoice());

            // Esc is only claimed while the assistant is busy, so it never interferes with normal typing.
            Controller.StateChanged += UpdateEscHotkey;

            _tray = new TrayService(Controller, Settings, _panel, _overlay, OpenSettings, Quit);

            if (!panelKeyOk)
                _tray.Notify("Shortcut unavailable", "Ctrl+Alt+Space is already used by another app.");
            else if (!voiceKeyOk)
                _tray.Notify("Shortcut unavailable", "Ctrl+Alt+V is already used by another app.");

            if (!Settings.HasApiKey)
                OpenSettings();
        }

        private void OpenSettings()
        {
            if (_settingsWindow != null)
            {
                _settingsWindow.Activate();
                return;
            }
            _settingsWindow = new SettingsWindow(Settings, () => _panel?.RefreshModel());
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            _settingsWindow.Activate();
        }

        /// <summary>The agent turns this off while it presses Esc itself.</summary>
        private void SetEscHotkeyEnabled(bool enabled)
        {
            _escSuspended = !enabled;
            UpdateEscHotkey();
        }

        private void UpdateEscHotkey()
        {
            if (_hotkeys == null) return;
            if (Controller.State == AgentState.Idle || _escSuspended)
                _hotkeys.Unregister(EscHotkeyId);
            else
                _hotkeys.Register(EscHotkeyId, 0, Win32.VK_ESCAPE, OnEsc);
        }

        private void OnEsc()
        {
            _panel?.HidePanel();
            long now = Environment.TickCount64;
            if (now - _lastEsc <= DoubleEscMs)
            {
                _lastEsc = 0;
                Controller.Stop();
            }
            else
            {
                _lastEsc = now;
            }
        }

        private void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
        {
            AppSettings.Log("Unhandled: " + e.Exception);
            e.Handled = true;
            Controller?.SetState(AgentState.Error, "Something went wrong");
        }

        private void Quit()
        {
            Cleanup();
            Shutdown();
        }

        private void Cleanup()
        {
            _tray?.Dispose(); _tray = null;
            _hotkeys?.Dispose(); _hotkeys = null;
            _settingsWindow?.Close(); _settingsWindow = null;
            _overlay?.Close(); _overlay = null;
            _panel?.Close(); _panel = null;
        }

        protected override void OnExit(ExitEventArgs e)
        {
            Cleanup();
            if (_mutex != null)
            {
                try { _mutex.ReleaseMutex(); } catch { }
                _mutex.Dispose();
            }
            base.OnExit(e);
        }
    }
}
