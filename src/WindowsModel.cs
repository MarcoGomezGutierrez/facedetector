using System.Runtime.InteropServices;
namespace FaceDetector;

/// <summary>
/// Ejecuta un modelo con la inteligencia artificial que trae Windows (Windows.AI.MachineLearning).
/// Se llama directamente a sus interfaces para no depender de ningún paquete.
/// </summary>
sealed unsafe class WindowsModel : IDisposable
{
    const string Ns = "Windows.AI.MachineLearning.";
    readonly Lock gate = new();
    readonly string input;
    nint model, session, tensors, bindings;

    public WindowsModel(string resource, string input, bool gpu)
    {
        this.input = input;
        nint memory = 0, stream = 0, streams = 0, reference = 0, models = 0, devices = 0, device = 0, sessions = 0;
        try
        {
            using var s = ModelFiles.Open(resource);
            memory = SHCreateMemStream(s.PositionPointer, (uint)s.Length);
            var iid = new Guid("905a0fe1-bc53-11df-8c49-001e4fc686da"); // IRandomAccessStream
            Check(CreateRandomAccessStreamOverStream(memory, 0, in iid, out stream));
            streams = Factory("Windows.Storage.Streams.RandomAccessStreamReference", "857309dc-3fbf-4e7d-986f-ef3b1a07a964");
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(streams, 8))(streams, stream, &reference));
            models = Factory(Ns + "LearningModel", "e3b977e8-6952-4e47-8ef4-1f7f07897c6d");
            fixed (nint* m = &model) Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(models, 9))(models, reference, m));
            devices = Factory(Ns + "LearningModelDevice", "9cffd74d-b1e5-4f20-80ad-0a56690db06b");
            Check(((delegate* unmanaged[Stdcall]<nint, int, nint*, int>)Slot(devices, 6))(devices, gpu ? 3 : 1, &device)); // 3 es la gráfica más rápida y 1, el procesador
            sessions = Factory(Ns + "LearningModelSession", "0f6b881d-1c9b-47b6-bfe0-f1cf62a67579");
            fixed (nint* x = &session) Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Slot(sessions, 7))(sessions, model, device, x));
            tensors = Factory(Ns + "TensorFloat", "24610bc1-5e44-5713-b281-8f4ad4d555e8");
            bindings = Factory(Ns + "LearningModelBinding", "c95f7a7a-e788-475e-8917-23aa381faf0b");
        }
        catch { Dispose(); throw; }
        finally { Release(sessions, device, devices, models, reference, streams, stream, memory); }
    }

    /// <summary>Una ejecución. Varias a la vez se atienden de una en una.</summary>
    public float[][] Run(ReadOnlySpan<long> shape, ReadOnlySpan<float> data, params ReadOnlySpan<string> outputs)
    {
        nint tensor = 0, binding = 0, result = 0, map = 0;
        lock (gate)
            try
            {
                ObjectDisposedException.ThrowIf(session == 0, this);
                fixed (long* s = shape) fixed (float* d = data)
                    Check(((delegate* unmanaged[Stdcall]<nint, uint, long*, uint, float*, nint*, int>)Slot(tensors, 6))(tensors, (uint)shape.Length, s, (uint)data.Length, d, &tensor));
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(bindings, 6))(bindings, session, &binding));
                using (var name = new Text(input)) Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)Slot(binding, 6))(binding, name.Handle, tensor));
                Check(((delegate* unmanaged[Stdcall]<nint, nint, nint, nint*, int>)Slot(session, 11))(session, binding, 0, &result));
                Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(result, 9))(result, &map));
                var all = new float[outputs.Length][];
                for (int i = 0; i < all.Length; i++) all[i] = Read(map, outputs[i]);
                return all;
            }
            finally { Release(map, result, binding, tensor); }
    }

    static float[] Read(nint map, string output)
    {
        nint item = 0, tensor = 0, view = 0;
        try
        {
            using (var name = new Text(output)) Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(map, 6))(map, name.Handle, &item));
            var iid = new Guid("f2282d82-aa02-42c8-a0c8-df1efc9676e1"); // ITensorFloat
            Check(Marshal.QueryInterface(item, in iid, out tensor));
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(tensor, 6))(tensor, &view));
            uint size, got;
            Check(((delegate* unmanaged[Stdcall]<nint, uint*, int>)Slot(view, 7))(view, &size));
            var values = new float[size];
            fixed (float* v = values) Check(((delegate* unmanaged[Stdcall]<nint, uint, uint, float*, uint*, int>)Slot(view, 9))(view, 0, size, v, &got));
            return got == size ? values : throw new COMException("Resultado incompleto");
        }
        finally { Release(view, tensor, item); }
    }

    public void Dispose()
    {
        lock (gate)
        {
            Release(session, model, tensors, bindings);
            session = model = tensors = bindings = 0;
        }
    }

    // ───────── Windows Runtime ─────────

    readonly ref struct Text
    {
        public readonly nint Handle;
        public Text(string s) => Check(WindowsCreateString(s, s.Length, out Handle));
        public void Dispose() => WindowsDeleteString(Handle);
    }

    static readonly int shared = CoIncrementMTAUsage(out _); // así vale desde cualquier hilo
    static void* Slot(nint o, int i) => (*(void***)o)[i];
    static void Check(int hr) { if (hr < 0) throw new COMException("Windows no ha podido ejecutar el modelo.", hr); }
    static void Release(params ReadOnlySpan<nint> all) { foreach (var x in all) if (x != 0) Marshal.Release(x); }

    static nint Factory(string name, string id)
    {
        Check(shared);
        using var h = new Text(name);
        var g = new Guid(id);
        Check(RoGetActivationFactory(h.Handle, in g, out var f));
        return f;
    }

    [DllImport("ole32")] static extern int CoIncrementMTAUsage(out nint cookie);
    [DllImport("combase")] static extern int RoGetActivationFactory(nint name, in Guid id, out nint factory);
    [DllImport("combase", CharSet = CharSet.Unicode)] static extern int WindowsCreateString(string s, int n, out nint h);
    [DllImport("combase")] static extern int WindowsDeleteString(nint h);
    [DllImport("shlwapi")] static extern nint SHCreateMemStream(byte* data, uint size);
    [DllImport("shcore")] static extern int CreateRandomAccessStreamOverStream(nint stream, int options, in Guid id, out nint random);
}
