# FaceDetector

Finds faces in photos and groups them by person. It runs on the computer where the photos are: no account, no server
and no connection. A .NET 10 library for Windows with no packages, made for Rollkeeper, a desktop app that keeps photos tidy.

- **Finds** the faces in a photo and measures size, angle, sharpness and light.
- **Describes** each face with 512 bytes that look alike in two photos of the same person.
- **Groups** them. Two faces in the same photo are never the same person, and one doubtful photo never joins two people.
- **Remembers** what the person says: names, validated faces, "this isn't Ana", "these are two different people", profile photo.
- **Suggests** who may be the same person at another age. It never joins two people without being told.
- **Protects** what it stores: encrypted with AES-256-GCM and a key only the same Windows account can open. No images are stored.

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
powershell -ExecutionPolicy Bypass -File build.ps1   # builds, tests and copies the library to ..\Rollkeeper\lib
```

`models/face-print.onnx` comes from the original with `node tools/shrink.mjs original.onnx models/face-print.onnx`: 66 MB instead of 261,
with a likeness of at least 0.9994 between both on 766 real faces.

## Limits

- It can be wrong, most often with small faces, brothers and sisters, and young children. An app must let the person check and correct.
- Checked on Windows 11. Windows 10 has not been tested.
- Faceprints are biometric data. The app that uses them must explain what it does, ask first and offer to delete everything.

## Licence

The code is proprietary: see [LICENSE.md](LICENSE.md). The models have their own licences, which allow commercial use:
see [THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md).
