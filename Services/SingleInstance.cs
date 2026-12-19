using System.Diagnostics;
using System.Runtime.InteropServices;

namespace ODEliteTracker.Services
{
    public enum SingleInstanceResult
    {
        /// <summary>This is the only copy running</summary>
        Acquired,
        /// <summary>Another copy is running and has been asked to show its window</summary>
        ShownExisting,
        /// <summary>Another copy is running but it could not be asked to show its window</summary>
        ExistingNotResponding,
    }

    /// <summary>
    /// Stops two copies running at once, whichever folder they are in. Each would use its own settings and show its own notifications.
    /// </summary>
    public sealed class SingleInstance : IDisposable
    {
        private const int AnyProcess = -1;

        private readonly Mutex mutex;
        private readonly EventWaitHandle showEvent;
        private readonly RegisteredWaitHandle waitHandle;
        private bool stopped;

        private SingleInstance(Mutex mutex, EventWaitHandle showEvent, Action onShowRequested)
        {
            this.mutex = mutex;
            this.showEvent = showEvent;
            waitHandle = ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) => onShowRequested(), null, Timeout.Infinite, false);
        }

        /// <param name="onShowRequested">Called on a background thread when another copy is started</param>
        /// <param name="closingTimeout">How long to wait for a copy that is already closing</param>
        public static SingleInstanceResult TryAcquire(string name, Action onShowRequested, TimeSpan closingTimeout, out SingleInstance? instance)
        {
            instance = null;
            //Local is this Windows user's session, so other users can still run their own
            var mutexName = $@"Local\{name}";
            var eventName = $@"Local\{name}.Show";
            var timer = Stopwatch.StartNew();

            try
            {
                while (true)
                {
                    //Only whether it exists matters. Windows removes it when the process ends, even after a crash
                    var mutex = new Mutex(false, mutexName, out var createdNew);

                    if (createdNew)
                    {
                        instance = new(mutex, new EventWaitHandle(false, EventResetMode.AutoReset, eventName), onShowRequested);
                        return SingleInstanceResult.Acquired;
                    }

                    mutex.Dispose();

                    if (EventWaitHandle.TryOpenExisting(eventName, out var existing))
                    {
                        using (existing)
                        {
                            //Windows only lets the other copy come to the front if we allow it
                            AllowSetForegroundWindow(AnyProcess);
                            existing.Set();
                        }
                        return SingleInstanceResult.ShownExisting;
                    }

                    //The other copy is still starting or is closing
                    if (timer.Elapsed >= closingTimeout)
                        return SingleInstanceResult.ExistingNotResponding;

                    Thread.Sleep(100);
                }
            }
            catch (UnauthorizedAccessException)
            {
                //The other copy is running as administrator
                return SingleInstanceResult.ExistingNotResponding;
            }
        }

        /// <summary>
        /// Call when closing starts, so a copy started now waits for this one to finish rather than asking it to show its window
        /// </summary>
        public void StopListening()
        {
            if (stopped)
                return;

            stopped = true;
            waitHandle.Unregister(null);
            showEvent.Dispose();
        }

        public void Dispose()
        {
            StopListening();
            mutex.Dispose();
        }

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AllowSetForegroundWindow(int processId);
    }
}
