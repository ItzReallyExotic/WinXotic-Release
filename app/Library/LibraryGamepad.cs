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
            return buttons;
        }
        return 0;
    }
}
