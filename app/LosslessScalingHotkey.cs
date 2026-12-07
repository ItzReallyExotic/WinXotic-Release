using System.Runtime.InteropServices;

namespace GHelper
{
    internal static class LosslessScalingHotkey
    {
        private const uint InputKeyboard = 1;
        private const uint KeyUp = 0x0002;
        private const ushort VkMenu = 0x12;
        private const ushort VkS = 0x53;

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

        public static void SendToggle()
        {
            Input[] inputs =
            {
                Key(VkMenu, 0),
                Key(VkS, 0),
                Key(VkS, KeyUp),
                Key(VkMenu, KeyUp)
            };

            uint sent = SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
            if (sent != inputs.Length)
            {
                throw new InvalidOperationException(
                    "Windows accepted " + sent + " of " + inputs.Length + " keyboard events. Win32 error: " + Marshal.GetLastWin32Error());
            }
        }

        private static Input Key(ushort virtualKey, uint flags)
        {
            return new Input
            {
                Type = InputKeyboard,
                Data = new InputUnion
                {
                    Keyboard = new KeyboardInput
                    {
                        VirtualKey = virtualKey,
                        Flags = flags,
                        ExtraInfo = UIntPtr.Zero
                    }
                }
            };
        }
    }
}
