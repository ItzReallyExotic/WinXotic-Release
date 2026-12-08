using System.Runtime.InteropServices;

namespace GHelper.Library;

internal static class LibraryGamepad
{
    [StructLayout(LayoutKind.Sequential)]
    private struct State
    {
        public uint Packet;
        public ushort Buttons;
        public byte LeftTrigger, RightTrigger;
        public short LeftX, LeftY, RightX, RightY;
    }

    [DllImport("xinput1_4.dll")]
    private static extern uint XInputGetState(uint index, out State state);

    internal const ushort Back = 0x2000;
    private static bool backConsumed;

    // The HUD, console and editor poll at different rates. Route a held B press only once.
    internal static bool TryBack(ushort input)
    {
        if ((input & Back) == 0 || backConsumed) return false;
        backConsumed = true;
        return true;
    }

    internal static ushort Read()
    {
        for (uint index = 0; index < 4; index++)
        {
            if (XInputGetState(index, out var state) != 0) continue;
            ushort buttons = state.Buttons;
            if (Math.Abs((int)state.LeftX) > 20000)
                buttons |= (ushort)(state.LeftX < 0 ? 4 : 8);
            if (Math.Abs((int)state.LeftY) > 20000)
                buttons |= (ushort)(state.LeftY < 0 ? 2 : 1);
            if ((buttons & Back) == 0) backConsumed = false;
            return buttons;
        }
        backConsumed = false;
        return 0;
    }
}
