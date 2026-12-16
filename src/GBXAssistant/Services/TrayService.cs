using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using GBXAssistant.Core;
using GBXAssistant.Native;
using GBXAssistant.Overlay;
using GBXAssistant.Panel;

namespace GBXAssistant.Services
{
    /// <summary>
    /// Icon next to the clock (Shell_NotifyIcon) with a dark WPF menu.
    /// </summary>
    public sealed class TrayService : IDisposable
    {
        private const int TrayMessage = Win32.WM_APP + 1;
        private const int IconId = 1;

        private readonly HwndSource _source;
        private readonly int _taskbarCreated;
        private readonly AssistantController _c;
        private readonly ContextMenu _menu;
        private readonly MenuItem _pauseItem;
        private readonly MenuItem _stopItem;
        private readonly CommandPanel _panel;
        private IntPtr _hIcon;
        private string _tip = "GBX Assistant";

        public TrayService(AssistantController c, AppSettings settings, CommandPanel panel, OverlayWindow overlay, Action openSettings, Action quit)
        {
            _c = c;
            _panel = panel;

            // Hidden top-level window: receives tray clicks and the TaskbarCreated broadcast.
            var p = new HwndSourceParameters("GBXAssistantTray") { WindowStyle = Win32.WS_POPUP, Width = 0, Height = 0 };
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
            _taskbarCreated = Win32.RegisterWindowMessage("TaskbarCreated");

            // Menu
            _menu = new ContextMenu { Style = (Style)Application.Current.FindResource("GbxContextMenu") };

            var open = Item("Open GBX Assistant", () => panel.ShowPanel());
            open.FontWeight = FontWeights.SemiBold;
            open.InputGestureText = "Ctrl+Alt+Space";

            var talk = Item("Talk", () => panel.StartVoice());
            talk.InputGestureText = "Ctrl+Alt+V";

            _pauseItem = Item("Pause", () => _c.TogglePause());
            _stopItem = Item("Stop", () => _c.Stop());
            _stopItem.InputGestureText = "Esc Esc";

            var preview = Item("Preview states", null);
            foreach (AgentState s in Enum.GetValues(typeof(AgentState)))
            {
                var state = s;
                preview.Items.Add(Item(state.ToString(), () => PreviewState(state)));
            }

            var idleItem = Item("Show companion when idle", null);
            idleItem.IsCheckable = true;
            idleItem.IsChecked = settings.ShowCompanionWhenIdle;
            RoutedEventHandler onToggle = (_, _) =>
            {
                settings.ShowCompanionWhenIdle = idleItem.IsChecked;
                settings.Save();
                overlay.RefreshIdleVisibility();
            };
            idleItem.Checked += onToggle;
            idleItem.Unchecked += onToggle;

            var settingsItem = Item("Settings", openSettings);
            var quitItem = Item("Quit", quit);

            _menu.Items.Add(open);
            _menu.Items.Add(talk);
            _menu.Items.Add(MakeSeparator());
            _menu.Items.Add(_pauseItem);
            _menu.Items.Add(_stopItem);
            _menu.Items.Add(MakeSeparator());
            _menu.Items.Add(preview);
            _menu.Items.Add(idleItem);
            _menu.Items.Add(settingsItem);
            _menu.Items.Add(MakeSeparator());
            _menu.Items.Add(quitItem);

            _hIcon = LoadTrayIcon();
            AddIcon();

            _c.StateChanged += () =>
            {
                _tip = _c.State == AgentState.Idle ? "GBX Assistant" : "GBX Assistant - " + _c.Label;
                if (_tip.Length > 127) _tip = _tip.Substring(0, 127);
                var data = NewData(Win32.NIF_TIP);
                Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, ref data);
            };
        }

        // ------------------------------------------------------------------ tray icon

        private Win32.NOTIFYICONDATA NewData(int flags) => new Win32.NOTIFYICONDATA
        {
            cbSize = Marshal.SizeOf<Win32.NOTIFYICONDATA>(),
            hWnd = _source.Handle,
            uID = IconId,
            uFlags = flags,
            uCallbackMessage = TrayMessage,
            hIcon = _hIcon,
            szTip = _tip,
            szInfo = "",
            szInfoTitle = ""
        };

        private void AddIcon()
        {
            var data = NewData(Win32.NIF_MESSAGE | Win32.NIF_ICON | Win32.NIF_TIP);
            Win32.Shell_NotifyIcon(Win32.NIM_ADD, ref data);
        }

        public void Notify(string title, string text)
        {
            var data = NewData(Win32.NIF_INFO);
            data.szInfoTitle = title;
            data.szInfo = text;
            data.uTimeoutOrVersion = 4000;
            Win32.Shell_NotifyIcon(Win32.NIM_MODIFY, ref data);
        }

        private static IntPtr LoadTrayIcon()
        {
            try
            {
                Directory.CreateDirectory(AppSettings.DataDir);
                string path = Path.Combine(AppSettings.DataDir, "tray.ico");
                var info = Application.GetResourceStream(new Uri("pack://application:,,,/Assets/gbx.ico"));
                if (info != null)
                {
                    using var src = info.Stream;
                    using var dst = File.Create(path);
                    src.CopyTo(dst);
                }
                int size = Win32.GetSystemMetrics(Win32.SM_CXSMICON);
                return Win32.LoadImage(IntPtr.Zero, path, Win32.IMAGE_ICON, size, size, Win32.LR_LOADFROMFILE);
            }
            catch (Exception ex)
            {
                AppSettings.Log("Tray icon load failed: " + ex.Message);
                return IntPtr.Zero;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == TrayMessage)
            {
                int ev = (int)(lParam.ToInt64() & 0xFFFF);
                if (ev == Win32.WM_LBUTTONUP) { _panel.Toggle(); handled = true; }
                else if (ev == Win32.WM_RBUTTONUP) { ShowMenu(); handled = true; }
            }
            else if (msg == _taskbarCreated)
            {
                AddIcon(); // Explorer restarted
            }
            return IntPtr.Zero;
        }

        private void ShowMenu()
        {
            bool busy = _c.State != AgentState.Idle;
            _pauseItem.Header = _c.State == AgentState.Paused ? "Resume" : "Pause";
            _pauseItem.IsEnabled = busy && _c.State is not (AgentState.Done or AgentState.Error);
            _stopItem.IsEnabled = busy;

            Win32.GetCursorPos(out var pt);
            Win32.SetForegroundWindow(_source.Handle);
            double scale = Win32.GetDpiForWindow(_source.Handle) / 96.0;
            if (scale <= 0) scale = 1;

            _menu.Placement = PlacementMode.AbsolutePoint;
            _menu.HorizontalOffset = pt.X / scale;
            _menu.VerticalOffset = pt.Y / scale;
            _menu.IsOpen = true;
        }

        // ------------------------------------------------------------------ menu helpers

        private void PreviewState(AgentState state)
        {
            _c.BeginRun(); // cancels any running task
            _c.SetState(state);
            if (state == AgentState.Working)
            {
                int w = Win32.GetSystemMetrics(Win32.SM_CXSCREEN);
                int h = Win32.GetSystemMetrics(Win32.SM_CYSCREEN);
                _c.FlyTo(w * 0.5, h * 0.45);
            }
        }

        private static MenuItem Item(string header, Action? onClick)
        {
            var item = new MenuItem
            {
                Header = header,
                Style = (Style)Application.Current.FindResource("GbxMenuItem")
            };
            if (onClick != null) item.Click += (_, _) => onClick();
            return item;
        }

        private static Separator MakeSeparator() =>
            new Separator { Style = (Style)Application.Current.FindResource("GbxMenuSeparator") };

        public void Dispose()
        {
            var data = NewData(0);
            Win32.Shell_NotifyIcon(Win32.NIM_DELETE, ref data);
            if (_hIcon != IntPtr.Zero) Win32.DestroyIcon(_hIcon);
            _hIcon = IntPtr.Zero;
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
    }
}
