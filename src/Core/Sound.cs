using System;
using System.IO;
using System.Media;

namespace Folio.Core
{
    /// <summary>Soft optional feedback sounds (haptics stand-in on Windows).</summary>
    public static class Sound
    {
        static SoundPlayer tick, tock, pop;
        static bool ready;

        static void Init()
        {
            if (ready) return;
            ready = true;
            try
            {
                tick = MakePlayer(MakeWav(1320, 0.035, 0.22, 2800));
                tock = MakePlayer(MakeWav(880, 0.045, 0.20, 2000));
                pop = MakePlayer(MakeWav(520, 0.07, 0.18, 1400));
            }
            catch { }
        }

        static SoundPlayer MakePlayer(byte[] wav)
        {
            var ms = new MemoryStream(wav);
            try
            {
                var p = new SoundPlayer(ms);
                p.Load();
                return p;
            }
            catch
            {
                ms.Dispose();
                throw;
            }
        }

        static byte[] MakeWav(double freq, double seconds, double amp, double decay)
        {
            int rate = 22050; int n = (int)(rate * seconds);
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                bw.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); bw.Write(36 + n * 2); bw.Write(System.Text.Encoding.ASCII.GetBytes("WAVE"));
                bw.Write(System.Text.Encoding.ASCII.GetBytes("fmt ")); bw.Write(16); bw.Write((short)1); bw.Write((short)1);
                bw.Write(rate); bw.Write(rate * 2); bw.Write((short)2); bw.Write((short)16);
                bw.Write(System.Text.Encoding.ASCII.GetBytes("data")); bw.Write(n * 2);
                for (int i = 0; i < n; i++)
                {
                    double t = i / (double)rate;
                    double env = Math.Exp(-decay * t) * Math.Min(1, i / 30.0) * Math.Min(1, (n - i) / 60.0);
                    double v = Math.Sin(2 * Math.PI * freq * t) * env * amp;
                    bw.Write((short)(v * short.MaxValue));
                }
                return ms.ToArray();
            }
        }

        static void Play(SoundPlayer p)
        {
            try { if (p != null) p.Play(); } catch { }
        }

        public static void Tick(bool on) { if (!on) return; Init(); Play(tick); }
        public static void Tock(bool on) { if (!on) return; Init(); Play(tock); }
        public static void Pop(bool on) { if (!on) return; Init(); Play(pop); }
    }
}
