# FaceDetector

Finds faces in photos and groups them by person. It runs on the computer where the photos are: no account, no server
and no connection. A .NET 10 library for Windows with no packages. Open source, for any project.

- **Finds** the faces in a photo and measures size, angle, sharpness and light.
- **Describes** each face with 512 bytes that look alike in two photos of the same person.
- **Groups** them. Two faces in the same photo are never the same person, and one doubtful photo never joins two people.
- **Remembers** what the person says: names, validated faces, "this isn't Ana", "these are two different people", profile photo.
- **Suggests** who may be the same person at another age. It never joins two people without being told.
- **Protects** what it stores: encrypted with AES-256-GCM and a key only the same Windows account can open. No images are stored.

## Download

Every version is a `FaceDetector.zip` in [Releases](https://github.com/MarcoGomezGutierrez/facedetector/releases), with the library, its documentation and its licences.

```powershell
# The latest version
Invoke-WebRequest https://github.com/MarcoGomezGutierrez/facedetector/releases/latest/download/FaceDetector.zip -OutFile FaceDetector.zip
# One version, always the same
Invoke-WebRequest https://github.com/MarcoGomezGutierrez/facedetector/releases/download/v1.0.0/FaceDetector.zip -OutFile FaceDetector.zip
```

Unzip it in a folder such as `lib` and add it to a project for `net10.0-windows`:

```xml
<ItemGroup>
  <Reference Include="FaceDetector" HintPath="lib\FaceDetector.dll" />
  <Reference Include="FaceDetector.Models" HintPath="lib\FaceDetector.Models.dll" />
</ItemGroup>
```

An app should name the version it uses and check the SHA-256 published with it, and move to a new one after testing it.

## Use

```csharp
using var engine = new FaceEngine();                 // graphics card, or the processor if there is none
var book = new PeopleBook();
book.Put("photo key", engine.Analyze(new Picture(bgr, width, height)));
book.Group();                                        // shares out new faces, never changes what was validated
foreach (var m in book.Members()) Console.WriteLine($"{m.Person.Name}: {m.Faces.Count}");
Vault.Save(path, book.ToBytes());
```

The photo key is chosen by the app. Use something that depends on the content, so a photo that is moved keeps its people.

## Build

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1   # builds, tests and leaves FaceDetector.zip in artifacts\
```

`models/face-print.onnx` comes from the original with `node tools/shrink.mjs original.onnx models/face-print.onnx`: 66 MB instead of 261,
with a likeness of at least 0.9994 between both on 766 real faces.

## Limits

- It can be wrong, most often with small faces, brothers and sisters, and young children. An app must let the person check and correct.
- Checked on Windows 11. Windows 10 has not been tested.
- Faceprints are biometric data. The app that uses them must explain what it does, ask first and offer to delete everything.

## Licence

[MIT](LICENSE.md): use it, change it and include it in any project, also a commercial one, keeping its notice.
The models have their own licences, which allow commercial use too: see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
An app that includes FaceDetector must carry both files.
