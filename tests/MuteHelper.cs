using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace WindowHider.Tests
{
    /// <summary>
    /// Console helper used by the audio-muting test. Opens a silent WinMM playback
    /// stream so Windows creates an audio session owned by this process, prints
    /// READY, then idles until the test process kills it.
    /// </summary>
    internal static class MuteHelper
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [DllImport("winmm.dll")]
        private static extern int waveOutOpen(out IntPtr hwo, uint deviceId, ref WAVEFORMATEX format,
            IntPtr callback, IntPtr instance, uint flags);

        [DllImport("winmm.dll")]
        private static extern int waveOutPrepareHeader(IntPtr hwo, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern int waveOutWrite(IntPtr hwo, IntPtr header, uint size);

        [DllImport("winmm.dll")]
        private static extern int waveOutReset(IntPtr hwo);

        [DllImport("winmm.dll")]
        private static extern int waveOutClose(IntPtr hwo);

        public static int Main(string[] args)
        {
            IntPtr device;
            WAVEFORMATEX format = new WAVEFORMATEX();
            format.wFormatTag = 1; // WAVE_FORMAT_PCM
            format.nChannels = 2;
            format.nSamplesPerSec = 44100;
            format.wBitsPerSample = 16;
            format.nBlockAlign = (ushort)(format.nChannels * format.wBitsPerSample / 8);
            format.nAvgBytesPerSec = format.nSamplesPerSec * format.nBlockAlign;

            int result = waveOutOpen(out device, 0xFFFFFFFF /* WAVE_MAPPER */, ref format, IntPtr.Zero, IntPtr.Zero, 0);
            if (result != 0)
            {
                Console.WriteLine("ERROR waveOutOpen=" + result);
                return 2;
            }

            // 200 ms of silence; the session exists for as long as the stream is open,
            // and one write is enough to create it. Re-write periodically to keep it active.
            int bufferSize = (int)(format.nAvgBytesPerSec / 5);
            IntPtr data = Marshal.AllocHGlobal(bufferSize);
            for (int i = 0; i < bufferSize; i++) Marshal.WriteByte(data, i, 0);

            int headerSize = Marshal.SizeOf(typeof(WAVEHDR));
            IntPtr header = Marshal.AllocHGlobal(headerSize);
            WAVEHDR waveHeader = new WAVEHDR();
            waveHeader.lpData = data;
            waveHeader.dwBufferLength = (uint)bufferSize;

            try
            {
                bool started = false;
                for (int attempt = 0; attempt < 50; attempt++)
                {
                    waveHeader.dwFlags = 0;
                    Marshal.StructureToPtr(waveHeader, header, false);
                    if (waveOutPrepareHeader(device, header, (uint)headerSize) == 0)
                    {
                        if (waveOutWrite(device, header, (uint)headerSize) == 0)
                        {
                            started = true;
                            break;
                        }
                    }
                    Thread.Sleep(100);
                }

                if (!started)
                {
                    Console.WriteLine("ERROR waveOutWrite");
                    return 3;
                }

                Console.WriteLine("READY");
                Console.Out.Flush();
                Thread.Sleep(Timeout.Infinite);
            }
            finally
            {
                try { waveOutReset(device); } catch (Exception) { }
                try { waveOutClose(device); } catch (Exception) { }
            }
            return 0;
        }
    }
}
