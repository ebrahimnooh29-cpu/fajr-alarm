using System;
using System.IO;
using Android.Content;
using FajrIronAlarm.Models;

namespace FajrIronAlarm.Utils
{
    public static class SoundGenerator
    {
        private const int SampleRate = 44100;

        // يُرجع رابط مورد أندرويد المدمج (android.resource://...) للنموذج رقم 0..4 إن وُجد
        public static Android.Net.Uri? TryGetBundledRawUri(Context ctx, int modelIndex)
        {
            if (modelIndex < 0 || modelIndex >= SoundCatalog.BuiltInResourceNames.Length)
                return null;

            string resName = SoundCatalog.BuiltInResourceNames[modelIndex];
            int resId = ctx.Resources?.GetIdentifier(resName, "raw", ctx.PackageName) ?? 0;
            if (resId == 0) return null;

            return Android.Net.Uri.Parse($"android.resource://{ctx.PackageName}/{resId}");
        }

        // احتياطي برمجي عنيف في حال عدم توفر مورد raw
        public static string EnsureEmergencyBrutalBell(Context ctx)
        {
            string filePath = Path.Combine(ctx.FilesDir!.AbsolutePath, "iron_bell_brutal_v3.wav");
            if (File.Exists(filePath) && new FileInfo(filePath).Length > 1000)
                return filePath;

            int durationSec = 4;
            int numSamples = SampleRate * durationSec;
            short[] buffer = new short[numSamples];

            for (int i = 0; i < numSamples; i++)
            {
                double t = (double)i / SampleRate;
                double strike = (Math.Sin(2 * Math.PI * 15.0 * t) > 0) ? 1.0 : 0.2;
                double f1 = Math.Sin(2 * Math.PI * 2450.0 * t);
                double f2 = Math.Sin(2 * Math.PI * 3150.0 * t);
                double f3 = Math.Sign(Math.Sin(2 * Math.PI * 1225.0 * t)) * 0.4;
                double sample = strike * (0.4 * f1 + 0.35 * f2 + 0.25 * f3);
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
