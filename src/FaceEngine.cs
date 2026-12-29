using System.Runtime.InteropServices;
namespace FaceDetector;

/// <summary>Una foto ya girada, con tres bytes por punto: azul, verde y rojo. Conviene que su lado mayor ronde los 1920 puntos.</summary>
public sealed record Picture(byte[] Bgr, int Width, int Height);

/// <summary>Una cara encontrada.</summary>
/// <param name="X">Izquierda, de 0 a 1. Lo mismo para la posición y el tamaño restantes.</param>
/// <param name="Score">Seguridad de que es una cara, de 0 a 1. Un 0 significa que la ha señalado alguien a mano.</param>
/// <param name="Eyes">Puntos entre los ojos: mide el detalle que hay para reconocerla.</param>
/// <param name="Turn">0 mirando de frente; a partir de 0,35 está bastante girada.</param>
/// <param name="Sharp">Nitidez. Por encima de 100 se ve bien.</param>
/// <param name="Light">Luz media, de 0 a 255.</param>
public sealed record Face(float X, float Y, float W, float H, float Score, float Eyes, float Turn, float Sharp, float Light, sbyte[] Print)
{
    /// <summary>Clara, grande y de frente: sirve para decidir quién es. Las demás solo se añaden a alguien ya conocido.</summary>
    public bool Good => Eyes >= 28 && Turn < .35f && Score >= .85f;
    public bool ByHand => Score == 0;
    /// <summary>Solo se sabe dónde está: no se ve bastante para compararla con otras.</summary>
    public bool Blank => ByHand && Array.TrueForAll(Print, x => x == 0);

    /// <summary>Cuánto coinciden dos recuadros, de 0 a 1.</summary>
    public static float Overlap(Face a, Face b) => FaceEngine.Overlap(a.X, a.Y, a.W, a.H, b.X, b.Y, b.W, b.H);
}

/// <summary>Encuentra las caras de una foto y describe cada una. Se puede usar desde varios hilos.</summary>
public sealed class FaceEngine : IDisposable
{
    const int Side = 640, Crop = 112;
    const float MinScore = .8f, MinEyes = 18, MinByHand = .5f;
    // Dónde espera el modelo los ojos, la nariz y la boca.
    static readonly float[] places = [38.2946f, 51.6963f, 73.5318f, 51.5014f, 56.0252f, 71.7366f, 41.5493f, 92.3655f, 70.7299f, 92.2041f];
    static readonly string[] found = [.. new[] { 8, 16, 32 }.SelectMany(s => new[] { "cls_", "obj_", "bbox_", "kps_" }.Select(n => n + s))];
    readonly WindowsModel finder, printer;

    /// <summary>Si usa la tarjeta gráfica. Sin ella el resultado es el mismo, pero tarda más.</summary>
    public bool Gpu { get; }

    /// <exception cref="PlatformNotSupportedException">Esta versión de Windows no puede ejecutar los modelos.</exception>
    public FaceEngine(bool gpu = true)
    {
        foreach (bool g in gpu ? [true, false] : new[] { false })
        {
            WindowsModel? a = null, b = null;
            try
            {
                a = new("face-finder", "input", g);
                b = new("face-print", "data", g);
                // Una prueba: algunas gráficas aceptan el modelo y fallan al usarlo.
                if (a.Run([1, 3, Side, Side], new float[3 * Side * Side], found).Length != found.Length || b.Run([1, 3, Crop, Crop], new float[3 * Crop * Crop], "1333")[0].Any(x => !float.IsFinite(x))) throw new COMException("Resultado no válido");
                (finder, printer, Gpu) = (a, b, g);
                return;
            }
            catch (Exception e) when (e is COMException or DllNotFoundException or EntryPointNotFoundException)
            {
                a?.Dispose(); b?.Dispose();
                if (!g) throw new PlatformNotSupportedException("Esta versión de Windows no puede reconocer caras.", e);
            }
        }
        throw new PlatformNotSupportedException();
    }

    public IReadOnlyList<Face> Analyze(Picture p)
    {
        if (p.Width < 16 || p.Height < 16 || p.Bgr.Length < p.Width * p.Height * 3) return [];
        return [.. Find(p).Where(f => f.Score >= MinScore && f.Eyes >= MinEyes).Select(f => Describe(p, f))];
    }

    /// <summary>
    /// Describe a quien alguien ha señalado a mano, con posiciones de 0 a 1. Mira esa zona de cerca, así que encuentra caras que en la foto entera se escapan.
    /// Si no se ve bastante para reconocerla, por ejemplo de espaldas, solo se guarda dónde está.
    /// </summary>
    public Face Mark(Picture p, float x, float y, float w, float h)
    {
        var alone = new Face(x, y, w, h, 0, 0, 1, 0, 0, new sbyte[Faceprint.Length]);
        // Algo de alrededor: el modelo necesita ver la cabeza entera.
        int left = (int)Math.Clamp((x - w * .5f) * p.Width, 0, p.Width), top = (int)Math.Clamp((y - h * .5f) * p.Height, 0, p.Height);
        int cw = (int)Math.Clamp((x + w * 1.5f) * p.Width, 0, p.Width) - left, ch = (int)Math.Clamp((y + h * 1.5f) * p.Height, 0, p.Height) - top;
        if (cw < 16 || ch < 16 || p.Bgr.Length < p.Width * p.Height * 3) return alone;
        var px = new byte[cw * ch * 3];
        for (int j = 0; j < ch; j++) Array.Copy(p.Bgr, ((top + j) * p.Width + left) * 3, px, j * cw * 3, cw * 3);
        var near = new Picture(px, cw, ch);
        float bx = x * p.Width - left, by = y * p.Height - top, bw = w * p.Width, bh = h * p.Height;
        bool Inside(Spot s) => s.X + s.W / 2 is var cx && s.Y + s.H / 2 is var cy && cx >= bx && cx <= bx + bw && cy >= by && cy <= by + bh;
        if (Find(near, MinByHand).Where(s => s.Eyes >= MinEyes && Inside(s)).MaxBy(s => s.W * s.H) is not { } spot) return alone;
        var f = Describe(near, spot);
        return f with { X = (f.X * cw + left) / p.Width, Y = (f.Y * ch + top) / p.Height, W = f.W * cw / p.Width, H = f.H * ch / p.Height, Score = 0 };
    }

    // ───────── Encontrar ─────────

    /// <param name="K">Ojos, nariz y extremos de la boca.</param>
    internal sealed record Spot(float X, float Y, float W, float H, float Score, float[] K)
    {
        public float Eyes => MathF.Sqrt((K[2] - K[0]) * (K[2] - K[0]) + (K[3] - K[1]) * (K[3] - K[1]));
        public float Turn
        {
            get
            {
                float dx = K[2] - K[0], dy = K[3] - K[1], d = dx * dx + dy * dy;
                return d == 0 ? 1 : Math.Abs(((K[4] - (K[0] + K[2]) / 2) * dx + (K[5] - (K[1] + K[3]) / 2) * dy) / d);
            }
        }
    }

    List<Spot> Find(Picture p, float least = MinScore)
    {
        float k = (float)Side / Math.Max(p.Width, p.Height), step = 1 / k;
        int w = Math.Min(Side, (int)(p.Width * k)), h = Math.Min(Side, (int)(p.Height * k));
        var data = new float[3 * Side * Side];
        for (int c = 0; c < 3; c++)
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++) data[(c * Side + y) * Side + x] = Sample(p, (x + .5f) * step - .5f, (y + .5f) * step - .5f, c, step);
        var o = finder.Run([1, 3, Side, Side], data, found);
        var all = new List<Spot>();
        for (int level = 0; level < 3; level++)
        {
            int s = 8 << level, n = Side / s;
            float[] cls = o[level * 4], obj = o[level * 4 + 1], box = o[level * 4 + 2], pts = o[level * 4 + 3];
            for (int i = 0; i < cls.Length; i++)
            {
                float score = MathF.Sqrt(Math.Clamp(cls[i], 0, 1) * Math.Clamp(obj[i], 0, 1));
                if (score < least) continue;
                int cx = i % n, cy = i / n;
                float bw = MathF.Exp(box[i * 4 + 2]) * s, bh = MathF.Exp(box[i * 4 + 3]) * s;
                var pt = new float[10];
                for (int j = 0; j < 5; j++) (pt[j * 2], pt[j * 2 + 1]) = ((cx + pts[i * 10 + j * 2]) * s / k, (cy + pts[i * 10 + j * 2 + 1]) * s / k);
                all.Add(new(((cx + box[i * 4]) * s - bw / 2) / k, ((cy + box[i * 4 + 1]) * s - bh / 2) / k, bw / k, bh / k, score, pt));
            }
        }
        return Best(all);
    }

    /// <summary>El modelo señala varias veces cada cara: se queda la más segura.</summary>
    internal static List<Spot> Best(IEnumerable<Spot> all)
    {
        var keep = new List<Spot>();
        foreach (var f in all.OrderByDescending(f => f.Score)) if (keep.All(g => Overlap(f, g) < .3f)) keep.Add(f);
        return keep;
    }

    static float Overlap(Spot a, Spot b) => Overlap(a.X, a.Y, a.W, a.H, b.X, b.Y, b.W, b.H);
    internal static float Overlap(float ax, float ay, float aw, float ah, float bx, float by, float bw, float bh)
    {
        float w = Math.Min(ax + aw, bx + bw) - Math.Max(ax, bx), h = Math.Min(ay + ah, by + bh) - Math.Max(ay, by);
        return w <= 0 || h <= 0 ? 0 : w * h / (aw * ah + bw * bh - w * h);
    }

    // ───────── Describir ─────────

    Face Describe(Picture p, Spot f)
    {
        var (a, b, mx, my, tx, ty) = Align(f.K);
        float step = MathF.Sqrt(a * a + b * b);
        var data = new float[3 * Crop * Crop];
        var gray = new float[Crop * Crop];
        for (int y = 0; y < Crop; y++)
            for (int x = 0; x < Crop; x++)
            {
                float ux = x - mx, uy = y - my, sx = a * ux - b * uy + tx, sy = b * ux + a * uy + ty;
                for (int c = 0; c < 3; c++)
                {
                    float v = Sample(p, sx, sy, c, step);
                    data[((2 - c) * Crop + y) * Crop + x] = (v - 127.5f) / 127.5f; // el modelo quiere rojo, verde y azul
                    if (c == 1) gray[y * Crop + x] = v;
                }
            }
        double sum = 0, square = 0, light = 0;
        int n = 0;
        for (int y = 25; y < 100; y++)
            for (int x = 25; x < 87; x++, n++)
            {
                int i = y * Crop + x;
                double edge = 4 * gray[i] - gray[i - 1] - gray[i + 1] - gray[i - Crop] - gray[i + Crop];
                sum += edge; square += edge * edge; light += gray[i];
            }
        var print = printer.Run([1, 3, Crop, Crop], data, "1333")[0];
        return new(f.X / p.Width, f.Y / p.Height, f.W / p.Width, f.H / p.Height, f.Score, f.Eyes, f.Turn, (float)(square / n - sum / n * sum / n), (float)(light / n), Faceprint.Pack(print));
    }

    /// <summary>El giro, el tamaño y el desplazamiento que mejor llevan esa cara a la posición que espera el modelo.</summary>
    internal static (float a, float b, float mx, float my, float tx, float ty) Align(float[] k)
    {
        float mx = 0, my = 0, tx = 0, ty = 0, a = 0, b = 0, n = 0;
        for (int i = 0; i < 5; i++) { mx += places[i * 2] / 5; my += places[i * 2 + 1] / 5; tx += k[i * 2] / 5; ty += k[i * 2 + 1] / 5; }
        for (int i = 0; i < 5; i++)
        {
            float x = places[i * 2] - mx, y = places[i * 2 + 1] - my, u = k[i * 2] - tx, v = k[i * 2 + 1] - ty;
            a += x * u + y * v; b += x * v - y * u; n += x * x + y * y;
        }
        return (a / n, b / n, mx, my, tx, ty);
    }

    /// <summary>Color en un punto. Al reducir se hace la media de la zona: coger un solo punto deja la imagen con ruido.</summary>
    static float Sample(Picture p, float x, float y, int channel, float step)
    {
        int n = Math.Max(1, (int)MathF.Ceiling(step)), row = p.Width * 3;
        if (n == 1) step = 0;
        float sum = 0;
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float fx = x + ((i + .5f) / n - .5f) * step, fy = y + ((j + .5f) / n - .5f) * step;
                int x0 = (int)MathF.Floor(fx), y0 = (int)MathF.Floor(fy);
                if (x0 < 0 || y0 < 0 || x0 + 1 >= p.Width || y0 + 1 >= p.Height) continue;
                float u = fx - x0, v = fy - y0;
                int q = y0 * row + x0 * 3 + channel;
                sum += (p.Bgr[q] * (1 - u) + p.Bgr[q + 3] * u) * (1 - v) + (p.Bgr[q + row] * (1 - u) + p.Bgr[q + row + 3] * u) * v;
            }
        return sum / (n * n);
    }

    public void Dispose() { finder.Dispose(); printer.Dispose(); }
}
