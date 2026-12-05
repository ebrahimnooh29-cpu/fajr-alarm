using System;
using System.IO;
using Android.Content;

namespace FajrIronAlarm.Utils
{
    public static class SoundGenerator
    {
        private const int SampleRate = 44100;

        public static string EnsureBuiltInAlarmFile(Context ctx, int soundType)
        {
            string fileName = soundType switch
            {
                0 => "iron_bell_brutal_v2.wav",
                1 => "air_raid_siren_v2.wav",
                2 => "piezo_piercer_v2.wav",
                4 => "gentle_chime_v2.wav",
                _ => "iron_bell_brutal_v2.wav"
            };

            string filePath = Path.Combine(ctx.FilesDir!.AbsolutePath, fileName);
            if (File.Exists(filePath) && new FileInfo(filePath).Length > 1000)
                return filePath;

            int durationSec = soundType == 4 ? 2 : 4;
            int numSamples = SampleRate * durationSec;
            short[] buffer = new short[numSamples];

            for (int i = 0; i < numSamples; i++)
            {
                double t = (double)i / SampleRate;
                double sample = 0;

                if (soundType == 0)
                {
                    double strike = (Math.Sin(2 * Math.PI * 14.0 * t) > 0) ? 1.0 : 0.25;
                    double f1 = Math.Sin(2 * Math.PI * 2450.0 * t);
                    double f2 = Math.Sin(2 * Math.PI * 3120.0 * t);
                    double f3 = Math.Sign(Math.Sin(2 * Math.PI * 1225.0 * t)) * 0.4;
                    sample = strike * (0.4 * f1 + 0.35 * f2 + 0.25 * f3);
                }
                else if (soundType == 1)
                {
                    double phase = 2 * Math.PI * (2000.0 * t - (1200.0 / (2 * Math.PI * 1.2)) * Math.Cos(2 * Math.PI * 1.2 * t));
                    sample = Math.Tanh(Math.Sin(phase) * 2.6);
                }
                else if (soundType == 2)
                {
                    double cycle = t % 0.5;
                    bool on = (cycle < 0.12) || (cycle > 0.20 && cycle < 0.32);
                    if (on)
                    {
                        double s1 = Math.Sign(Math.Sin(2 * Math.PI * 2850.0 * t));
                        double s2 = Math.Sin(2 * Math.PI * 3650.0 * t);
                        sample = 0.6 * s1 + 0.4 * s2;
                    }
                }
                else
                {
                    double env = Math.Exp(-3.0 * (t % 1.0));
                    double freq = t < 1.0 ? 523.25 : 659.25;
                    sample = env * 0.6 * (Math.Sin(2 * Math.PI * freq * t) + 0.3 * Math.Sin(4 * Math.PI * freq * t));
                }

                buffer[i] = (short)(Math.Max(-1.0, Math.Min(1.0, sample)) * short.MaxValue);
            }

            WriteWavFile(filePath, buffer, SampleRate);
            return filePath;
        }

        private static void WriteWavFile(string path, short[] samples, int sampleRate)
        {
            using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
            using var bw = new BinaryWriter(fs);

            int byteRate = sampleRate * 2;
            int dataSize = samples.Length * 2;

            bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF"));
            bw.Write(36 + dataSize);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
            bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt "));
            bw.Write(16);
            bw.Write((short)1);
            bw.Write((short)1);
            bw.Write(sampleRate);
            bw.Write(byteRate);
            bw.Write((short)2);
            bw.Write((short)16);
            bw.Write(System.Text.Encoding.ASCII.GetBytes("data"));
            bw.Write(dataSize);
            foreach (short s in samples)
                bw.Write(s);
        }
    }
}
