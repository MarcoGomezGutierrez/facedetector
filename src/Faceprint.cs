using System.Numerics;
using System.Runtime.InteropServices;
namespace FaceDetector;

/// <summary>
/// La descripción de una cara: 512 números que se parecen entre dos fotos de la misma persona.
/// Cada número se guarda en un byte. A partir de ellos no se puede volver a ver la cara.
/// </summary>
public static class Faceprint
{
    public const int Length = 512;
    /// <summary>Modelo que las calcula. Dos descripciones de modelos distintos no se pueden comparar.</summary>
    public const string Model = "auraface-v1-q8";

    public static sbyte[] Pack(ReadOnlySpan<float> v)
    {
        float top = 0;
        foreach (var x in v) top = Math.Max(top, Math.Abs(x));
        var p = new sbyte[v.Length];
        if (top > 0) for (int i = 0; i < p.Length; i++) p[i] = (sbyte)Math.Round(v[i] / top * 127);
        return p;
    }

    /// <summary>De longitud uno, para que el producto de dos sea su parecido.</summary>
    public static float[] Unpack(sbyte[] p)
    {
        var v = new float[p.Length];
        for (int i = 0; i < v.Length; i++) v[i] = p[i];
        Normalize(v);
        return v;
    }

    public static void Normalize(float[] v)
    {
        float n = MathF.Sqrt(Dot(v, v));
        if (n > 0) for (int i = 0; i < v.Length; i++) v[i] /= n;
    }

    /// <summary>De -1 a 1. Dos personas distintas suelen quedar cerca de 0,1.</summary>
    public static float Likeness(sbyte[] a, sbyte[] b)
    {
        long ab = 0, aa = 0, bb = 0;
        for (int i = 0; i < a.Length; i++) { ab += a[i] * b[i]; aa += a[i] * a[i]; bb += b[i] * b[i]; }
        return aa == 0 || bb == 0 ? 0 : (float)(ab / Math.Sqrt((double)aa * bb));
    }

    public static float Dot(float[] a, float[] b)
    {
        var x = MemoryMarshal.Cast<float, Vector<float>>(a.AsSpan());
        var y = MemoryMarshal.Cast<float, Vector<float>>(b.AsSpan());
        var sum = Vector<float>.Zero;
        for (int i = 0; i < x.Length; i++) sum += x[i] * y[i];
        float r = Vector.Sum(sum);
        for (int i = x.Length * Vector<float>.Count; i < a.Length; i++) r += a[i] * b[i];
        return r;
    }
}
