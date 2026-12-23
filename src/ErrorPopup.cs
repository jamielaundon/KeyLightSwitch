using System;
using System.Runtime.InteropServices;

namespace KeyLightSwitch
{
    // Shows errors in a pop-up when the app was started without a terminal, for example
    // from a shortcut, because printed messages would never be seen.
    static class ErrorPopup
    {
        const int StdErrorHandle = -12;
        const uint FileTypeDisk = 1, FileTypePipe = 3;
        const uint IconError = 0x10, SetForeground = 0x10000;

        [DllImport("kernel32.dll")]
        static extern IntPtr GetStdHandle(int handle);

        [DllImport("kernel32.dll")]
        static extern uint GetFileType(IntPtr handle);

        [DllImport("kernel32.dll")]
        static extern uint GetConsoleProcessList(uint[] processes, uint count);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "MessageBoxW")]
        static extern int MessageBox(IntPtr owner, string text, string caption, uint type);

        public static void ShowIfNoTerminal(string message)
        {
            if (!OperatingSystem.IsWindows() || !Environment.UserInteractive)
            {
                return;
            }

            // A script is capturing the error output, so don't block it with a pop-up
            uint errorOutput = GetFileType(GetStdHandle(StdErrorHandle));
            if (errorOutput == FileTypeDisk || errorOutput == FileTypePipe)
            {
                return;
            }

            // 0 means no console. 1 means a console opened just for this app, which
            // closes as soon as it exits (Windows versions before 11 24H2).
            if (GetConsoleProcessList(new uint[2], 2) <= 1)
            {
                MessageBox(IntPtr.Zero, message, "Key Light Switch", IconError | SetForeground);
            }
        }
    }
}
