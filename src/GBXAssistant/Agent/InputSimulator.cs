using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using GBXAssistant.Native;

namespace GBXAssistant.Agent
{
    /// <summary>Mouse and keyboard through SendInput. Coordinates are physical screen pixels.</summary>
    public static class InputSimulator
    {
        private static readonly int InputSize = Marshal.SizeOf<Win32.INPUT>();

        // ------------------------------------------------------------------ mouse

        public static void MoveTo(int x, int y) => Win32.SetCursorPos(x, y);

        public static void Button(string button, bool down)
        {
            uint flag = (button, down) switch
            {
                ("right", true) => Win32.MOUSEEVENTF_RIGHTDOWN,
                ("right", false) => Win32.MOUSEEVENTF_RIGHTUP,
                ("middle", true) => Win32.MOUSEEVENTF_MIDDLEDOWN,
                ("middle", false) => Win32.MOUSEEVENTF_MIDDLEUP,
                (_, true) => Win32.MOUSEEVENTF_LEFTDOWN,
                _ => Win32.MOUSEEVENTF_LEFTUP
            };
            SendMouse(flag, 0);
        }

        public static async Task ClickAsync(string button, int count, CancellationToken ct)
        {
            for (int i = 0; i < count; i++)
            {
                Button(button, true);
                Button(button, false);
                if (i < count - 1) await Task.Delay(45, ct);
            }
        }

        public static void Wheel(string direction, int clicks)
        {
            clicks = Math.Clamp(clicks, 1, 50);
            switch (direction)
            {
                case "up": SendMouse(Win32.MOUSEEVENTF_WHEEL, 120 * clicks); break;
                case "down": SendMouse(Win32.MOUSEEVENTF_WHEEL, -120 * clicks); break;
                case "right": SendMouse(Win32.MOUSEEVENTF_HWHEEL, 120 * clicks); break;
                case "left": SendMouse(Win32.MOUSEEVENTF_HWHEEL, -120 * clicks); break;
            }
        }

        public static async Task DragAsync(int x0, int y0, int x1, int y1, CancellationToken ct)
        {
            MoveTo(x0, y0);
            await Task.Delay(40, ct);
            Button("left", true);
            const int steps = 14;
            for (int i = 1; i <= steps; i++)
            {
                MoveTo(x0 + (x1 - x0) * i / steps, y0 + (y1 - y0) * i / steps);
                await Task.Delay(12, ct);
            }
            Button("left", false);
        }

        private static void SendMouse(uint flags, int data)
        {
            var input = new Win32.INPUT
            {
                type = Win32.INPUT_MOUSE,
                U = new Win32.InputUnion { mi = new Win32.MOUSEINPUT { dwFlags = flags, mouseData = unchecked((uint)data) } }
            };
            Win32.SendInput(1, new[] { input }, InputSize);
        }

        // ------------------------------------------------------------------ keyboard

        /// <summary>Types text as Unicode characters (layout independent).</summary>
        public static async Task TypeAsync(string text, CancellationToken ct)
        {
            foreach (char ch in text.Replace("\r\n", "\n"))
            {
                ct.ThrowIfCancellationRequested();
                if (ch == '\n') { TapVk(0x0D); }
                else if (ch == '\t') { TapVk(0x09); }
                else
                {
                    var down = UnicodeInput(ch, false);
                    var up = UnicodeInput(ch, true);
                    Win32.SendInput(2, new[] { down, up }, InputSize);
                }
                await Task.Delay(4, ct);
            }
        }

        /// <summary>Presses a key or combo like "ctrl+s", "Return", "alt+Tab".</summary>
        public static async Task KeyComboAsync(string combo, int repeat, CancellationToken ct)
        {
            var keys = ParseCombo(combo);
            for (int r = 0; r < Math.Clamp(repeat, 1, 100); r++)
            {
                foreach (var k in keys) SendKey(k.Vk, k.Extended, false);
                for (int i = keys.Count - 1; i >= 0; i--) SendKey(keys[i].Vk, keys[i].Extended, true);
                await Task.Delay(30, ct);
            }
        }

        public static async Task HoldAsync(string combo, double seconds, CancellationToken ct)
        {
            var keys = ParseCombo(combo);
            foreach (var k in keys) SendKey(k.Vk, k.Extended, false);
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(Math.Clamp(seconds, 0, 300)), ct);
            }
            finally
            {
                for (int i = keys.Count - 1; i >= 0; i--) SendKey(keys[i].Vk, keys[i].Extended, true);
            }
        }

        /// <summary>Holds modifier keys (e.g. "shift", "ctrl+shift") while running an action.</summary>
        public static async Task WithModifiersAsync(string? modifiers, Func<Task> action)
        {
            List<(ushort Vk, bool Extended)> keys = string.IsNullOrWhiteSpace(modifiers)
                ? new List<(ushort Vk, bool Extended)>()
                : ParseCombo(modifiers!);
            foreach (var k in keys) SendKey(k.Vk, k.Extended, false);
            try { await action(); }
            finally
            {
                for (int i = keys.Count - 1; i >= 0; i--) SendKey(keys[i].Vk, keys[i].Extended, true);
            }
        }

        public static bool ComboContainsEscape(string combo)
        {
            foreach (var part in combo.Split('+'))
            {
                string p = part.Trim().ToLowerInvariant();
                if (p is "escape" or "esc") return true;
            }
            return false;
        }

        private static void TapVk(ushort vk)
        {
            SendKey(vk, false, false);
            SendKey(vk, false, true);
        }

        private static void SendKey(ushort vk, bool extended, bool up)
        {
            uint flags = (extended ? Win32.KEYEVENTF_EXTENDEDKEY : 0) | (up ? Win32.KEYEVENTF_KEYUP : 0);
            var input = new Win32.INPUT
            {
                type = Win32.INPUT_KEYBOARD,
                U = new Win32.InputUnion { ki = new Win32.KEYBDINPUT { wVk = vk, dwFlags = flags } }
            };
            Win32.SendInput(1, new[] { input }, InputSize);
        }

        private static Win32.INPUT UnicodeInput(char ch, bool up) => new Win32.INPUT
        {
            type = Win32.INPUT_KEYBOARD,
            U = new Win32.InputUnion
            {
                ki = new Win32.KEYBDINPUT
                {
                    wVk = 0,
                    wScan = ch,
                    dwFlags = Win32.KEYEVENTF_UNICODE | (up ? Win32.KEYEVENTF_KEYUP : 0)
                }
            }
        };

        private static List<(ushort Vk, bool Extended)> ParseCombo(string combo)
        {
            var result = new List<(ushort, bool)>();
            // A lone "+" is the plus key; otherwise "+" separates keys.
            string[] parts = combo.Trim() == "+" ? new[] { "+" } : combo.Split('+', StringSplitOptions.RemoveEmptyEntries);
            foreach (var raw in parts)
            {
                string name = raw.Trim();
                if (name.Length == 0) continue;
                if (Named.TryGetValue(name.ToLowerInvariant(), out var named))
                {
                    result.Add(named);
                    continue;
                }
                if (name.Length > 1 && (name[0] == 'F' || name[0] == 'f') && int.TryParse(name.Substring(1), out int fn) && fn >= 1 && fn <= 24)
                {
                    result.Add(((ushort)(0x70 + fn - 1), false));
                    continue;
                }
                if (name.Length == 1)
                {
                    short scan = Win32.VkKeyScan(name[0]);
                    if (scan != -1)
                    {
                        byte vk = (byte)(scan & 0xFF);
                        byte shiftState = (byte)((scan >> 8) & 0xFF);
                        if ((shiftState & 1) != 0 && !result.Exists(k => k.Item1 == 0x10)) result.Add((0x10, false));
                        if ((shiftState & 2) != 0 && !result.Exists(k => k.Item1 == 0x11)) result.Add((0x11, false));
                        if ((shiftState & 4) != 0 && !result.Exists(k => k.Item1 == 0x12)) result.Add((0x12, false));
                        result.Add((vk, false));
                        continue;
                    }
                }
                throw new ArgumentException($"Unknown key: {name}");
            }
            return result;
        }

        private static readonly Dictionary<string, (ushort, bool)> Named = new()
        {
            ["return"] = (0x0D, false), ["enter"] = (0x0D, false), ["kp_enter"] = (0x0D, true),
            ["tab"] = (0x09, false), ["escape"] = (0x1B, false), ["esc"] = (0x1B, false),
            ["backspace"] = (0x08, false), ["back_space"] = (0x08, false),
            ["delete"] = (0x2E, true), ["del"] = (0x2E, true), ["insert"] = (0x2D, true),
            ["home"] = (0x24, true), ["end"] = (0x23, true),
            ["page_up"] = (0x21, true), ["pageup"] = (0x21, true), ["prior"] = (0x21, true),
            ["page_down"] = (0x22, true), ["pagedown"] = (0x22, true), ["next"] = (0x22, true),
            ["up"] = (0x26, true), ["down"] = (0x28, true), ["left"] = (0x25, true), ["right"] = (0x27, true),
            ["space"] = (0x20, false), ["plus"] = (0xBB, false), ["minus"] = (0xBD, false),
            ["ctrl"] = (0x11, false), ["control"] = (0x11, false), ["control_l"] = (0x11, false), ["control_r"] = (0xA3, true),
            ["alt"] = (0x12, false), ["alt_l"] = (0x12, false), ["alt_r"] = (0xA5, true),
            ["shift"] = (0x10, false), ["shift_l"] = (0x10, false), ["shift_r"] = (0xA1, false),
            ["super"] = (0x5B, true), ["super_l"] = (0x5B, true), ["win"] = (0x5B, true), ["windows"] = (0x5B, true),
            ["meta"] = (0x5B, true), ["cmd"] = (0x5B, true),
            ["caps_lock"] = (0x14, false), ["print"] = (0x2C, true), ["menu"] = (0x5D, true),
            ["xf86audioraisevolume"] = (0xAF, true), ["xf86audiolowervolume"] = (0xAE, true),
            ["xf86audiomute"] = (0xAD, true), ["xf86audioplay"] = (0xB3, true),
            ["xf86audionext"] = (0xB0, true), ["xf86audioprev"] = (0xB1, true)
        };
    }
}
