using System;
using System.Collections.Generic;
using System.Windows.Interop;
using GBXAssistant.Native;

namespace GBXAssistant.Services
{
    /// <summary>
    /// System-wide shortcuts through RegisterHotKey on a message-only window.
    /// No keyboard hooks: Windows only tells us about the exact keys registered.
    /// </summary>
    public sealed class HotkeyService : IDisposable
    {
        private readonly HwndSource _source;
        private readonly Dictionary<int, Action> _handlers = new();

        public HotkeyService()
        {
            var p = new HwndSourceParameters("GBXAssistantHotkeys")
            {
                ParentWindow = new IntPtr(-3), // HWND_MESSAGE
                WindowStyle = 0
            };
            _source = new HwndSource(p);
            _source.AddHook(WndProc);
        }

        public bool Register(int id, uint modifiers, uint virtualKey, Action handler)
        {
            if (_handlers.ContainsKey(id)) return true;
            bool ok = Win32.RegisterHotKey(_source.Handle, id, modifiers | Win32.MOD_NOREPEAT, virtualKey);
            if (ok) _handlers[id] = handler;
            return ok;
        }

        public void Unregister(int id)
        {
            if (_handlers.Remove(id))
                Win32.UnregisterHotKey(_source.Handle, id);
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == Win32.WM_HOTKEY && _handlers.TryGetValue(wParam.ToInt32(), out var handler))
            {
                handler();
                handled = true;
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            foreach (var id in new List<int>(_handlers.Keys))
                Win32.UnregisterHotKey(_source.Handle, id);
            _handlers.Clear();
            _source.RemoveHook(WndProc);
            _source.Dispose();
        }
    }
}
