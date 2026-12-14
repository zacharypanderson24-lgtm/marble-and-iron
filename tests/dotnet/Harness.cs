using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;

namespace MarbleIron.Tests
{
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class TestAttribute : Attribute { }

    public sealed class AssertionException : Exception { public AssertionException(string m) : base(m) { } }

    public static class Assert
    {
        public static void That(bool condition, string message) { if (!condition) throw new AssertionException(message); }
        public static void Equal<T>(T expected, T actual, string message = null)
        {
            if (!EqualityComparer<T>.Default.Equals(expected, actual))
                throw new AssertionException($"{message ?? "values differ"}: expected <{expected}> but was <{actual}>");
        }
        public static void Near(double expected, double actual, double tolerance, string message = null)
        {
            if (Math.Abs(expected - actual) > tolerance)
                throw new AssertionException($"{message ?? "values differ"}: expected {expected:F4} ± {tolerance} but was {actual:F4}");
        }
    }

    public static class Program
    {
        public static int Main(string[] args)
        {
            string filter = args.Length > 0 ? args[0] : null;
            var tests = typeof(Program).Assembly.GetTypes()
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static))
                .Where(m => m.GetCustomAttribute<TestAttribute>() != null)
                .Where(m => filter == null || (m.DeclaringType.Name + "." + m.Name).IndexOf(filter, StringComparison.OrdinalIgnoreCase) >= 0)
                .OrderBy(m => m.DeclaringType.Name).ThenBy(m => m.Name).ToList();
            int failed = 0;
            foreach (var t in tests)
            {
                var sw = Stopwatch.StartNew();
                string name = t.DeclaringType.Name + "." + t.Name;
                try { t.Invoke(null, null); Console.WriteLine($"PASS  {name} ({sw.ElapsedMilliseconds} ms)"); }
                catch (TargetInvocationException e)
                {
                    failed++;
                    Console.WriteLine($"FAIL  {name}\n      {e.InnerException?.Message}"); if (Environment.GetEnvironmentVariable("MI_TRACE") == "1") Console.WriteLine(e.InnerException?.StackTrace);
                }
            }
            Console.WriteLine($"\n{tests.Count - failed}/{tests.Count} tests passed.");
            return failed == 0 ? 0 : 1;
        }
    }

    /// <summary>Minimal PNG decoder (8-bit grey/RGB/RGBA/palette, non-interlaced). Output is top-down RGBA.</summary>
    public static class Png
    {
        public static (int w, int h, byte[] rgba) Decode(byte[] file)
        {
            int pos = 8, w = 0, h = 0, bitDepth = 0, colorType = 0, interlace = 0;
            byte[] palette = null, trns = null;
            var idat = new MemoryStream();
            while (pos < file.Length)
            {
                int len = (file[pos] << 24) | (file[pos + 1] << 16) | (file[pos + 2] << 8) | file[pos + 3];
                string type = System.Text.Encoding.ASCII.GetString(file, pos + 4, 4);
                int data = pos + 8;
                if (type == "IHDR")
                {
                    w = BE(file, data); h = BE(file, data + 4);
                    bitDepth = file[data + 8]; colorType = file[data + 9]; interlace = file[data + 12];
                }
                else if (type == "PLTE") palette = file.Skip(data).Take(len).ToArray();
                else if (type == "tRNS") trns = file.Skip(data).Take(len).ToArray();
                else if (type == "IDAT") idat.Write(file, data, len);
                else if (type == "IEND") break;
                pos = data + len + 4;
            }
            if (bitDepth != 8 || interlace != 0) throw new NotSupportedException($"PNG bit depth {bitDepth}, interlace {interlace}");
            int channels = colorType switch { 0 => 1, 2 => 3, 3 => 1, 4 => 2, 6 => 4, _ => throw new NotSupportedException("colour type " + colorType) };
            idat.Position = 0;
            var raw = new MemoryStream();
            using (var z = new ZLibStream(idat, CompressionMode.Decompress)) z.CopyTo(raw);
            byte[] src = raw.ToArray();
            int stride = w * channels;
            var px = new byte[h * stride];
            for (int y = 0; y < h; y++)
            {
                int filter = src[y * (stride + 1)];
                int si = y * (stride + 1) + 1, di = y * stride;
                for (int x = 0; x < stride; x++)
                {
                    int a = x >= channels ? px[di + x - channels] : 0;
                    int b = y > 0 ? px[di - stride + x] : 0;
                    int c = (x >= channels && y > 0) ? px[di - stride + x - channels] : 0;
                    int v = src[si + x];
                    switch (filter)
                    {
                        case 1: v += a; break;
                        case 2: v += b; break;
                        case 3: v += (a + b) / 2; break;
                        case 4: int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                                v += (pa <= pb && pa <= pc) ? a : (pb <= pc ? b : c); break;
                    }
                    px[di + x] = (byte)v;
                }
            }
            var rgba = new byte[w * h * 4];
            for (int i = 0; i < w * h; i++)
            {
                int o = i * 4, s = i * channels;
                switch (colorType)
                {
                    case 0: rgba[o] = rgba[o + 1] = rgba[o + 2] = px[s]; rgba[o + 3] = 255; break;
                    case 4: rgba[o] = rgba[o + 1] = rgba[o + 2] = px[s]; rgba[o + 3] = px[s + 1]; break;
                    case 2: rgba[o] = px[s]; rgba[o + 1] = px[s + 1]; rgba[o + 2] = px[s + 2]; rgba[o + 3] = 255; break;
                    case 6: Array.Copy(px, s, rgba, o, 4); break;
                    case 3:
                        int idx = px[s];
                        rgba[o] = palette[idx * 3]; rgba[o + 1] = palette[idx * 3 + 1]; rgba[o + 2] = palette[idx * 3 + 2];
                        rgba[o + 3] = trns != null && idx < trns.Length ? trns[idx] : (byte)255; break;
                }
            }
            return (w, h, rgba);
        }

        private static int BE(byte[] b, int i) => (b[i] << 24) | (b[i + 1] << 16) | (b[i + 2] << 8) | b[i + 3];
    }
}
