namespace FaceDetector;

/// <summary>Los modelos que usa FaceDetector.</summary>
public static class ModelFiles
{
    public static System.IO.UnmanagedMemoryStream Open(string name) => (System.IO.UnmanagedMemoryStream)typeof(ModelFiles).Assembly.GetManifestResourceStream(name);
}
