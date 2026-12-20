using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;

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
        //Windows can't start a program with more than this
        private const int MaxLinkLength = 32 * 1024;

        private readonly Mutex mutex;
        private readonly EventWaitHandle showEvent;
        private readonly RegisteredWaitHandle waitHandle;
        private readonly CancellationTokenSource listening = new();
        private bool stopped;

        private SingleInstance(string name, Mutex mutex, EventWaitHandle showEvent, Action onShowRequested, Action<string> onLinkReceived)
        {
            this.mutex = mutex;
            this.showEvent = showEvent;
            waitHandle = ThreadPool.RegisterWaitForSingleObject(showEvent, (_, _) => onShowRequested(), null, Timeout.Infinite, false);
            _ = ListenForLinks(GetPipeName(name), onLinkReceived, listening.Token);
        }

        /// <param name="onShowRequested">Called on a background thread when another copy is started</param>
        /// <param name="link">The link that this copy was started with, which is passed on to the other copy</param>
        /// <param name="onLinkReceived">Called on a background thread when another copy is started with a link</param>
        /// <param name="closingTimeout">How long to wait for a copy that is already closing</param>
        public static SingleInstanceResult TryAcquire(string name, Action onShowRequested, string? link, Action<string> onLinkReceived, TimeSpan closingTimeout, out SingleInstance? instance)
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
                        instance = new(name, mutex, new EventWaitHandle(false, EventResetMode.AutoReset, eventName), onShowRequested, onLinkReceived);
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

                        if (link != null && !SendLink(GetPipeName(name), link))
                            return SingleInstanceResult.ExistingNotResponding;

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

        //Unlike the other names, pipes are shared by everyone using the computer
        private static string GetPipeName(string name)
        {
            using var process = Process.GetCurrentProcess();
            return $"{name}.Link.{process.SessionId}";
        }

        private static bool SendLink(string pipeName, string link)
        {
            try
            {
                using var pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.Out, PipeOptions.CurrentUserOnly);
                pipe.Connect(TimeSpan.FromSeconds(5));
                pipe.Write(Encoding.UTF8.GetBytes(link));
                return true;
            }
            catch (Exception e) when (e is IOException or TimeoutException or UnauthorizedAccessException)
            {
                return false;
            }
        }

        private static async Task ListenForLinks(string pipeName, Action<string> onLinkReceived, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    using var pipe = new NamedPipeServerStream(pipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                    await pipe.WaitForConnectionAsync(token).ConfigureAwait(false);

                    //So that a program that connects and sends nothing doesn't block the next link
                    using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                    timeout.CancelAfter(TimeSpan.FromSeconds(5));

                    var buffer = new byte[MaxLinkLength];
                    var length = await pipe.ReadAtLeastAsync(buffer, buffer.Length, false, timeout.Token).ConfigureAwait(false);

                    if (length > 0)
                        onLinkReceived(Encoding.UTF8.GetString(buffer, 0, length));
                }
                catch (OperationCanceledException)
                {
                    //Closing, or nothing was sent
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    //Something else has the name, or the other end went away
                    await Task.Delay(1000, CancellationToken.None).ConfigureAwait(false);
                }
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
            listening.Cancel();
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
