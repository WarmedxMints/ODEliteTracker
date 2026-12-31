using NAudio.Wave;
using System.IO;
using System.Media;
using System.Threading;

namespace ODEliteTracker.Helpers
{
    internal class AudioPlayer
    {
        internal static Task PlayFile(string? file, float volume = 1f)
        {
            return Task.Factory.StartNew(() =>
            {
                if (string.IsNullOrEmpty(file) == false
                    && File.Exists(file))
                {
                    try
                    {
                        using var audioFile = new AudioFileReader(file);
                        using var outputDevice = new WaveOut();
                        outputDevice.Init(audioFile);
                        outputDevice.Volume = volume;
                        outputDevice.Play();
                        while (outputDevice.PlaybackState == PlaybackState.Playing)
                            Thread.Sleep(50);
                        return;
                    }
                    catch
                    {
                        SystemSounds.Beep.Play();
                        return;
                    }
                }

                SystemSounds.Beep.Play();
            });
        }
    }
}