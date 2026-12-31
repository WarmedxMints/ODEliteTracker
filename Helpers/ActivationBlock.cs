using System.Runtime.InteropServices;

namespace ODEliteTracker.Helpers
{
    /// <summary>
    /// Stops this thread's windows from taking focus until it is disposed. Windows activates a window that is shown maximised, even if ShowActivated is false.
    /// </summary>
    public sealed class ActivationBlock : IDisposable
    {
        private const int ComputerBasedTraining = 5;
        private const int Activating = 5;

        private delegate nint HookProc(int code, nint wParam, nint lParam);

        //Kept here so that it isn't collected while Windows can still call it
        private readonly HookProc proc;
        private nint hook;

        public ActivationBlock()
        {
            proc = OnHook;
            //Wine never lets a window have the keyboard again once it has been refused here
            if (WineSupport.IsWine)
                return;

            //If this fails the window takes focus, and nothing else is affected
            hook = SetWindowsHookEx(ComputerBasedTraining, proc, 0, GetCurrentThreadId());
        }

        public void Dispose()
        {
            if (hook == 0)
                return;

            UnhookWindowsHookEx(hook);
            hook = 0;
        }

        private nint OnHook(int code, nint wParam, nint lParam) => code == Activating ? 1 : CallNextHookEx(hook, code, wParam, lParam);

        [DllImport("user32.dll", EntryPoint = "SetWindowsHookExW")]
        private static extern nint SetWindowsHookEx(int type, HookProc proc, nint module, uint threadId);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool UnhookWindowsHookEx(nint hook);

        [DllImport("user32.dll")]
        private static extern nint CallNextHookEx(nint hook, int code, nint wParam, nint lParam);

        [DllImport("kernel32.dll")]
        private static extern uint GetCurrentThreadId();
    }
}
