using System.Numerics;
using System.Text;

namespace OppressiveCombatUI.Modules.ChatBubbles;

// CPU inference for the fixed multilingual Whisper Tiny model. The embedded file
// supplies only vocabulary bytes, mel coefficients and FP16/32 tensor values.
internal sealed class Dictation
{
    private const int Width = 384, Head = 64, End = 50257;
    private readonly Dictionary<string, float[]> tensors = [];
    private readonly byte[][] words = new byte[End][];
    private readonly float[] mel;
    private static readonly Lazy<Dictation> Model = new(() => new Dictation());
    private readonly float[] sin = new float[201 * 400], cos = new float[201 * 400];

    private Dictation()
    {
        using var reader = new BinaryReader(typeof(Dictation).Assembly.GetManifestResourceStream("assets/ChatBubbles/tiny.bin")!);
        foreach (int n in new[] { 0x67676d6c, 51865, 1500, 384, 6, 4, 448, 384, 6, 4, 80, 1, 80, 201 })
            if (reader.ReadInt32() != n) throw new InvalidDataException("Invalid speech weights");
        mel = Floats(80 * 201, false);
        if (reader.ReadInt32() != End) throw new InvalidDataException();
        for (int i = 0; i < End; i++) words[i] = reader.ReadBytes(reader.ReadInt32());
        while (reader.BaseStream.Position < reader.BaseStream.Length)
        {
            int dims = reader.ReadInt32(), len = reader.ReadInt32(), type = reader.ReadInt32(), count = 1;
            for (int i = 0; i < dims; i++) count = checked(count * reader.ReadInt32());
            tensors.Add(Encoding.ASCII.GetString(reader.ReadBytes(len)), Floats(count, type == 1));
        }
        float[] Floats(int n, bool half)
        {
            var values = new float[n];
            if (!half) reader.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(values.AsSpan()));
            else
            {
                var data = new Half[n];
                reader.BaseStream.ReadExactly(System.Runtime.InteropServices.MemoryMarshal.AsBytes(data.AsSpan()));
                for (int i = 0; i < n; i++) values[i] = (float)data[i];
            }
            return values;
        }
        for (int k = 0; k <= 200; k++)
            for (int t = 0; t < 400; t++)
            {
                float angle = MathF.Tau * t / 400, hann = .5f - .5f * MathF.Cos(angle);
                cos[k * 400 + t] = hann * MathF.Cos(angle * k);
                sin[k * 400 + t] = hann * MathF.Sin(angle * k);
            }
    }

    internal static string Decode(short[] pcm, string language, CancellationToken cancel)
    {
        if (pcm.Length < 3200 || !pcm.Any(s => Math.Abs((int)s) > 320)) return "";
        return Model.Value.Infer(pcm, language, cancel);
    }

    private static float Dot(float[] a, int x, float[] b, int y, int n)
    {
        int step = Vector<float>.Count, i = 0;
        var sum = Vector<float>.Zero;
        for (; i <= n - step; i += step) sum += new Vector<float>(a, x + i) * new Vector<float>(b, y + i);
        float s = Vector.Sum(sum);
        for (; i < n; i++) s += a[x + i] * b[y + i];
        return s;
    }

    private float[] Features(short[] pcm, int frames, ParallelOptions opt)
    {
        var samples = new float[pcm.Length + 560];
        for (int i = 0; i < pcm.Length; i++) samples[i + 200] = pcm[i] / 32768f;
        for (int i = 0; i < 200; i++) samples[i] = samples[400 - i];
        var x = new float[frames * 80];
        Array.Fill(x, -10f);
        Parallel.For(0, Math.Min(frames, pcm.Length / 160 + 2), opt, i =>
        {
            var power = new float[201];
            for (int j = 0; j <= 200; j++)
            {
                float a = Dot(samples, i * 160, cos, j * 400, 400), b = Dot(samples, i * 160, sin, j * 400, 400);
                power[j] = a * a + b * b;
            }
            for (int j = 0; j < 80; j++) x[i * 80 + j] = MathF.Log10(Math.Max(1e-10f, Dot(power, 0, mel, j * 201, 201)));
        });
        float floor = x.Max() - 8;
        for (int i = 0; i < x.Length; i++) x[i] = 1 + Math.Max(floor, x[i]) * .25f;
        return x;
    }

    private static float Gelu(float v) => v * .5f * (1 + MathF.Tanh(.79788456f * v * (1 + .044715f * v * v)));

    private float[] Convolve(float[] x, int channels, int stride, string key, ParallelOptions opt)
    {
        var w = tensors[key + ".weight"];
        var kernel = new float[w.Length];
        for (int i = 0; i < w.Length; i++)
            kernel[(i / 3 / channels * 3 + i % 3) * channels + i / 3 % channels] = w[i];
        var padded = new float[x.Length + 2 * channels];
        x.CopyTo(padded, channels);
        var bias = tensors[key + ".bias"];
        int n = x.Length / channels / stride;
        var y = new float[n * Width];
        Parallel.For(0, n, opt, i =>
        {
            for (int j = 0; j < Width; j++)
                y[i * Width + j] = Gelu(bias[j] + Dot(padded, i * stride * channels, kernel, j * channels * 3, channels * 3));
        });
        return y;
    }

    private float[] Norm(float[] x, string key)
    {
        var w = tensors[key + ".weight"];
        var b = tensors[key + ".bias"];
        var y = new float[x.Length];
        for (int i = 0; i < x.Length; i += Width)
        {
            float mean = 0, s = 0;
            for (int j = i; j < i + Width; j++) mean += x[j];
            mean /= Width;
            for (int j = i; j < i + Width; j++) s += (x[j] - mean) * (x[j] - mean);
            float inv = 1 / MathF.Sqrt(s / Width + 1e-5f);
            for (int j = 0; j < Width; j++) y[i + j] = (x[i + j] - mean) * inv * w[j] + b[j];
        }
        return y;
    }

    private float[] Linear(float[] x, string key, ParallelOptions opt, bool activate = false)
    {
        var w = tensors[key + ".weight"];
        tensors.TryGetValue(key + ".bias", out var b);
        int outputs = b?.Length ?? Width, inputs = w.Length / outputs, rows = x.Length / inputs;
        var y = new float[rows * outputs];
        void Row(int i)
        {
            for (int j = 0; j < outputs; j++)
            {
                float v = Dot(x, i * inputs, w, j * inputs, inputs) + (b?[j] ?? 0);
                y[i * outputs + j] = activate ? Gelu(v) : v;
            }
        }
        if (rows == 1) Row(0);
        else Parallel.For(0, rows, opt, Row);
        return y;
    }

    private static void Add(float[] x, float[] y)
    {
        for (int i = 0; i < x.Length; i++) x[i] += y[i];
    }

    private void Attention(float[] x, string key, float[]? memory, int position,
        Dictionary<string, (float[] K, float[] V)> cache, ParallelOptions opt)
    {
        var input = Norm(x, key + "_ln");
        var q = Linear(input, key + ".query", opt);
        int rows = x.Length / Width;
        bool incremental = position >= 0 && memory == null;
        if (!cache.TryGetValue(key, out var kv))
        {
            if (incremental) kv = (new float[Width * 160], new float[Width * 160]);
            else kv = (Linear(memory ?? input, key + ".key", opt), Linear(memory ?? input, key + ".value", opt));
            if (position >= 0) cache[key] = kv;
        }
        if (incremental)
        {
            Linear(input, key + ".key", opt).CopyTo(kv.K, position * Width);
            Linear(input, key + ".value", opt).CopyTo(kv.V, position * Width);
        }
        int n = incremental ? position + 1 : kv.K.Length / Width;
        var y = new float[x.Length];
        void Row(int i)
        {
            var a = new float[n];
            for (int h = 0; h < Width; h += Head)
            {
                float max = float.NegativeInfinity, total = 0;
                int at = i * Width + h;
                for (int j = 0; j < n; j++) max = Math.Max(max, a[j] = Dot(q, at, kv.K, j * Width + h, Head) * .125f);
                for (int j = 0; j < n; j++) total += a[j] = MathF.Exp(a[j] - max);
                for (int j = 0; j < n; j++)
                {
                    var scale = new Vector<float>(a[j] / total);
                    for (int k = 0; k < Head; k += Vector<float>.Count)
                        (new Vector<float>(y, at + k) + scale * new Vector<float>(kv.V, j * Width + h + k)).CopyTo(y, at + k);
                }
            }
        }
        if (rows == 1) Row(0);
        else Parallel.For(0, rows, opt, Row);
        Add(x, Linear(y, key + ".out", opt));
    }

    private string Infer(short[] pcm, string lang, CancellationToken token)
    {
        var opt = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Clamp(Environment.ProcessorCount / 2, 1, 6) };
        var cache = new Dictionary<string, (float[], float[])>();
        void Blocks(float[] x, string prefix, float[]? audio, int pos)
        {
            for (int i = 0; i < 4; i++)
            {
                token.ThrowIfCancellationRequested();
                string k = prefix + ".blocks." + i;
                Attention(x, k + ".attn", null, pos, cache, opt);
                if (audio != null) Attention(x, k + ".cross_attn", audio, pos, cache, opt);
                var inner = Linear(Norm(x, k + ".mlp_ln"), k + ".mlp.0", opt, true);
                Add(x, Linear(inner, k + ".mlp.2", opt));
            }
        }
        var audio = Convolve(Convolve(Features(pcm, 3000, opt), 80, 1, "encoder.conv1", opt), Width, 2, "encoder.conv2", opt);
        Add(audio, tensors["encoder.positional_embedding"]);
        Blocks(audio, "encoder", null, -1);
        audio = Norm(audio, "encoder.ln_post");
        int language = lang switch
        {
            "zhs" or "zht" => 1,
            "deu" => 2,
            "spa" => 3,
            "rus" => 4,
            "kor" => 5,
            "fra" => 6,
            "jpn" => 7,
            "ptb" => 8,
            "tur" => 9,
            "pol" => 10,
            "ara" => 13,
            "ita" => 15,
            "ind" => 16,
            "vie" => 19,
            "tha" => 30,
            _ => 0
        };
        int[] prompt = [50258, 50259 + language, 50359, 50363];
        var embed = tensors["decoder.token_embedding.weight"];
        var positions = tensors["decoder.positional_embedding"];
        var bytes = new List<byte>();
        int next = 0;
        for (int i = 0; i < Math.Min(155, 16 + pcm.Length / 1600); i++)
        {
            int id = i < prompt.Length ? prompt[i] : next;
            var x = new float[Width];
            for (int j = 0; j < Width; j++) x[j] = embed[id * Width + j] + positions[i * Width + j];
            Blocks(x, "decoder", audio, i);
            if (i < 3) continue;
            x = Norm(x, "decoder.ln");
            float max = float.NegativeInfinity;
            for (int j = 0; j <= End; j++)
            {
                if (i == 3 && (j == 220 || j == End)) continue;
                float v = Dot(x, 0, embed, j * Width, Width);
                if (v > max) { next = j; max = v; }
            }
            if (next == End) break;
            bytes.AddRange(words[next]);
        }
        return Encoding.UTF8.GetString(bytes.ToArray()).Trim();
    }
}
