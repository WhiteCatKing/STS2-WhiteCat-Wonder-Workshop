using V = System.Numerics.Vector2;

namespace OppressiveCombatUI.Modules.ChatBubbles;

internal static class Handwriting
{
    private const int Samples = 6;
    private record Template(string Text, V[] Points);
    private static readonly Lazy<Task<ILookup<int, Template>>> Shapes = new(() => Task.Run(() =>
        Lexicon.Rows("medians.tsv").Select(row =>
        {
            var parts = row.Split('\t');
            var strokes = parts.Skip(1).Select(s => s.Split(' ').Select(float.Parse).Chunk(2).Select(p => new V(p[0], p[1])).ToArray());
            return new Template(parts[0], Sample(strokes.ToArray()));
        }).ToLookup(t => t.Points.Length / Samples)));

    internal static void Prepare() => _ = Shapes.Value;

    // Re-sample by distance along each stroke so mouse speed and canvas size do not affect matching.
    private static V[] Sample(V[][] strokes)
    {
        var min = new V(float.MaxValue);
        var max = new V(float.MinValue);
        foreach (var stroke in strokes)
            foreach (var p in stroke) { min = V.Min(min, p); max = V.Max(max, p); }
        var center = (min + max) * .5f;
        float side = Math.Max(1, Math.Max(max.X - min.X, max.Y - min.Y));
        var points = new V[strokes.Length * Samples];
        int n = 0;
        foreach (var stroke in strokes)
        {
            var length = new float[stroke.Length];
            for (int i = 1; i < length.Length; i++) length[i] = length[i - 1] + V.Distance(stroke[i], stroke[i - 1]);
            int j = 0;
            for (int i = 0; i < Samples; i++)
            {
                float d = i * length[^1] / (Samples - 1);
                while (j < length.Length - 1 && length[j] < d) j++;
                var p = j == 0 ? stroke[0] : V.Lerp(stroke[j - 1], stroke[j], (d - length[j - 1]) / Math.Max(.001f, length[j] - length[j - 1]));
                points[n++] = (p - center) / side;
            }
        }
        return points;
    }

    internal static async Task<string[]> Match(V[][] strokes)
    {
        var data = await Shapes.Value.ConfigureAwait(false);
        var input = Sample(strokes);
        float Score(V[] shape)
        {
            float error = 0;
            for (int i = 0; i < input.Length; i++)
            {
                error += V.DistanceSquared(shape[i], input[i]);
                if (i % Samples == 0)
                {
                    int j = i + Samples - 1;
                    error += 2 * V.DistanceSquared(shape[j] - shape[i], input[j] - input[i]);
                }
            }
            return error;
        }
        return data[strokes.Length].OrderBy(t => Score(t.Points)).Take(72).Select(t => t.Text).ToArray();
    }
}
