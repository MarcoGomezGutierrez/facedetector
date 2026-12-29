namespace FaceDetector;

/// <summary>Junta las caras que se parecen. Los límites salen de comprobar los grupos con personas reales.</summary>
public static class Grouping
{
    /// <summary>Parecido medio que hace falta para juntar dos grupos.</summary>
    public const float Join = .35f;
    /// <summary>Con caras pequeñas hay menos detalle y dos personas se confunden antes.</summary>
    public const float JoinSmall = .42f, SmallEyes = 34;

    /// <param name="Photo">Dos caras de la misma foto nunca son la misma persona.</param>
    public readonly record struct Item(float[] Print, int Photo, float Eyes);

    /// <summary>
    /// Une siempre los dos grupos más parecidos, comparando todas sus caras y no solo la más próxima:
    /// así una foto dudosa no encadena a dos personas. Devuelve las posiciones de cada grupo, del mayor al menor.
    /// </summary>
    public static List<List<int>> Cluster(IReadOnlyList<Item> items, CancellationToken ct = default, Action<int, int>? progress = null)
    {
        int n = items.Count;
        var sum = new float[n][];
        var size = new int[n];
        var eyes = new float[n];
        var photos = new HashSet<int>[n];
        var members = new List<int>[n];
        for (int i = 0; i < n; i++) (sum[i], size[i], eyes[i], photos[i], members[i]) = ([.. items[i].Print], 1, items[i].Eyes, [items[i].Photo], [i]);
        var left = Enumerable.Range(0, n).ToList();
        var chain = new List<int>();
        var done = new List<int>();
        bool joined = false;
        while (true)
        {
            ct.ThrowIfCancellationRequested();
            if (left.Count == 0)
            {
                if (!joined) break;
                // Al unirse, un grupo puede tener ya bastante detalle para juntarse con otro que se había dado por terminado.
                (left, done, joined) = (done, [], false);
            }
            if (chain.Count == 0) chain.Add(left[^1]);
            int a = chain[^1], before = chain.Count > 1 ? chain[^2] : -1;
            int near = Nearest(a, before);
            if (near < 0)
            {
                // Nadie se le parece bastante: ese grupo está terminado.
                done.Add(a);
                left.Remove(a);
                chain.RemoveAt(chain.Count - 1);
            }
            else if (near == before)
            {
                chain.RemoveRange(chain.Count - 2, 2);
                eyes[near] = (eyes[near] * size[near] + eyes[a] * size[a]) / (size[near] + size[a]);
                for (int i = 0; i < sum[a].Length; i++) sum[near][i] += sum[a][i];
                size[near] += size[a];
                photos[near].UnionWith(photos[a]);
                members[near].AddRange(members[a]);
                joined = true;
                left.Remove(a);
            }
            else if (chain.Contains(near)) chain.Clear();
            else chain.Add(near);
            progress?.Invoke(n - left.Count, n);
        }
        return [.. done.Select(g => members[g]).OrderByDescending(g => g.Count)];

        float Limit(int a, int b) => Math.Min(eyes[a], eyes[b]) < SmallEyes ? JoinSmall : Join;

        // Solo cuentan los que se pueden unir: uno muy parecido que no llega a su límite no debe tapar a los demás.
        int Nearest(int a, int before)
        {
            if (left.Count < 1500) return Look(0, left.Count).at;
            int parts = Math.Min(Environment.ProcessorCount, 12), each = left.Count / parts + 1;
            var best = new (int at, float like)[parts];
            Parallel.For(0, parts, k => best[k] = Look(k * each, Math.Min(left.Count, (k + 1) * each)));
            return best.Where(b => b.at >= 0).OrderByDescending(b => b.like).ThenByDescending(b => b.at == before).FirstOrDefault((-1, 0)).at;

            (int at, float like) Look(int from, int to)
            {
                int at = -1;
                float top = float.MinValue;
                for (int i = from; i < to; i++)
                {
                    int j = left[i];
                    if (j == a) continue;
                    float s = Faceprint.Dot(sum[a], sum[j]) / ((float)size[a] * size[j]);
                    if ((s > top || s == top && j == before) && s >= Limit(a, j) && !photos[a].Overlaps(photos[j])) (at, top) = (j, s);
                }
                return (at, top);
            }
        }
    }
}
