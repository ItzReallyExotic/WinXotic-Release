using System.Runtime.InteropServices;
using System.Xml;
using System.Xml.Linq;

namespace GHelper
{
    internal static class LosslessScalingHotkey
    {
        private const uint InputKeyboard = 1;
        private const uint KeyUp = 0x0002;
        private const uint ExtendedKey = 0x0001;
        internal const string OverrideSetting = "lossless_scaling_hotkey";
        private static readonly Chord Legacy = new(Keys.S, Keys.Alt, false);
        private static readonly string SettingsPath = Path.Combine(Environment.GetFolderPath(
            Environment.SpecialFolder.LocalApplicationData), "Lossless Scaling", "Settings.xml");

        internal readonly record struct Chord(Keys Key, Keys Modifiers, bool Windows)
        {
            internal string Label => string.Join(" + ", ModifiersText().Append(Key is >= Keys.D0 and <= Keys.D9
                ? ((int)Key - (int)Keys.D0).ToString() : Key.ToString()));
            private IEnumerable<string> ModifiersText()
            {
                if (Modifiers.HasFlag(Keys.Control)) yield return "Ctrl";
                if (Modifiers.HasFlag(Keys.Alt)) yield return "Alt";
                if (Modifiers.HasFlag(Keys.Shift)) yield return "Shift";
                if (Windows) yield return "Win";
            }
        }

        internal static Chord Resolve(out string source)
        {
            string manual = AppConfig.GetString(OverrideSetting, "") ?? "";
            if (manual.Length != 0)
            {
                source = "manual";
                if (TryParse(manual, out var chord)) return chord;
                throw new InvalidDataException("The WinXotic shortcut override is invalid. Update it in Settings.");
            }
            try
            {
                using var file = File.Open(SettingsPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var reader = XmlReader.Create(file, new XmlReaderSettings
                {
                    DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = 2_000_000
                });
                source = "Lossless Scaling";
                return ReadSettings(reader);
            }
            catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
            {
                source = "fallback";
                return Legacy;
            }
            catch (XmlException ex)
            {
                throw new InvalidDataException("Lossless Scaling is saving its settings or the file could not be read. Try again or set a manual shortcut.", ex);
            }
        }

        internal static Chord ReadSettings(XmlReader reader)
        {
            var root = XDocument.Load(reader).Root;
            var key = root?.Elements().SingleOrDefault(item => item.Name.LocalName == "Hotkey")?.Value.Trim();
            var modifiers = root?.Elements().SingleOrDefault(item => item.Name.LocalName == "HotkeyModifierKeys")?.Value.Trim();
            if (!string.IsNullOrEmpty(key) && modifiers != null && TryParse(
                string.Join("+", modifiers.Split([',', ' ', '+'], StringSplitOptions.RemoveEmptyEntries)
                    .Where(item => !item.Equals("None", StringComparison.OrdinalIgnoreCase)).Append(key)), out var chord))
                return chord;
            throw new InvalidDataException("The saved Lossless Scaling shortcut is disabled or unsupported. Check Lossless Scaling or set a manual shortcut in WinXotic.");
        }

        internal static bool TryParse(string value, out Chord chord)
        {
            chord = default;
            if (value.Length is 0 or > 80) return false;
            string[] parts = value.Split('+', StringSplitOptions.TrimEntries);
            var modifiers = Keys.None;
            bool windows = false;
            foreach (string part in parts.SkipLast(1))
            {
                switch (part.ToUpperInvariant())
                {
                    case "ALT": modifiers |= Keys.Alt; break;
                    case "CTRL":
                    case "CONTROL": modifiers |= Keys.Control; break;
                    case "SHIFT": modifiers |= Keys.Shift; break;
                    case "WIN":
                    case "WINDOWS": windows = true; break;
                    default: return false;
                }
            }
            string name = parts[^1];
            if (name.Length == 1 && char.IsAsciiDigit(name[0])) name = "D" + name;
            name = name.ToUpperInvariant() switch
            {
                "RETURN" => "Enter", "PRIOR" => "PageUp", "NEXT" => "PageDown",
                "BACK" => "Backspace", "CAPITAL" => "CapsLock", _ => name
            };
            if (name == "Backspace") name = "Back";
            if (name.Length == 0 || !char.IsAsciiLetter(name[0]) || name.Contains(',') ||
                !Enum.TryParse(name, true, out Keys key) || !Enum.IsDefined(key) ||
                key is < Keys.Back or > Keys.OemClear ||
                key is Keys.ShiftKey or Keys.ControlKey or Keys.Menu or Keys.LWin or Keys.RWin or
                    Keys.LShiftKey or Keys.RShiftKey or Keys.LControlKey or Keys.RControlKey or Keys.LMenu or Keys.RMenu)
                return false;
            chord = new Chord(key, modifiers, windows);
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Input
        {
            public uint Type;
            public InputUnion Data;
        }

        [StructLayout(LayoutKind.Explicit)]
        private struct InputUnion
        {
            [FieldOffset(0)] public KeyboardInput Keyboard;
            [FieldOffset(0)] public MouseInput Mouse;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MouseInput
        {
            public int Dx;
            public int Dy;
            public uint MouseData;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyboardInput
        {
            public ushort VirtualKey;
            public ushort ScanCode;
            public uint Flags;
            public uint Time;
            public UIntPtr ExtraInfo;
        }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint inputCount, [In] Input[] inputs, int inputSize);

        public static void SendToggle(Chord chord)
        {
            var keys = new List<Keys>(5);
            if (chord.Modifiers.HasFlag(Keys.Control)) keys.Add(Keys.ControlKey);
            if (chord.Modifiers.HasFlag(Keys.Alt)) keys.Add(Keys.Menu);
            if (chord.Modifiers.HasFlag(Keys.Shift)) keys.Add(Keys.ShiftKey);
            if (chord.Windows) keys.Add(Keys.LWin);
            keys.Add(chord.Key);
            Input[] inputs = keys.Select(key => Key(key, 0))
                .Concat(Enumerable.Reverse(keys).Select(key => Key(key, KeyUp))).ToArray();
            int size = Marshal.SizeOf<Input>();
            uint sent = SendInput((uint)inputs.Length, inputs, size);
            if (sent == inputs.Length) return;
            int error = Marshal.GetLastWin32Error();
            if (sent > 0)
            {
                Input[] releases = inputs.Skip(Math.Max(keys.Count, (int)sent)).ToArray();
                if (sent < keys.Count)
                    releases = keys.Take((int)sent).Reverse().Select(key => Key(key, KeyUp)).ToArray();
                SendInput((uint)releases.Length, releases, size);
            }
            throw new InvalidOperationException($"Windows accepted {sent} of {inputs.Length} keyboard events (error {error}).");
        }
        private static Input Key(Keys virtualKey, uint flags)
        {
            return new Input
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        VirtualKey = (ushort)virtualKey,
                        Flags = flags | (virtualKey is Keys.LWin or Keys.Insert or Keys.Delete or Keys.Home or Keys.End or Keys.PageUp or Keys.PageDown or Keys.Left or Keys.Right or Keys.Up or Keys.Down ? ExtendedKey : 0),
                        ExtraInfo = UIntPtr.Zero
                    }
                }
            };
        }
    }
}
