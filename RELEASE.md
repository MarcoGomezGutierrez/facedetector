FaceDetector finds faces in photos and groups them by person, entirely on your computer: no account, no server and no connection.

## What's new

{CHANGES}

## Download

In PowerShell, from the folder of your project. This version, always the same:

```powershell
Invoke-WebRequest https://github.com/MarcoGomezGutierrez/facedetector/releases/download/v{VERSION}/FaceDetector.zip -OutFile FaceDetector.zip
```

Or the latest version:

```powershell
Invoke-WebRequest https://github.com/MarcoGomezGutierrez/facedetector/releases/latest/download/FaceDetector.zip -OutFile FaceDetector.zip
```

Check that the file of this version is the right one. It must say `True`:

```powershell
(Get-FileHash FaceDetector.zip -Algorithm SHA256).Hash -eq '{HASH}'
```

## Install

```powershell
Expand-Archive FaceDetector.zip lib
```

Add it to a project for `net10.0-windows`:

```xml
<ItemGroup>
  <Reference Include="FaceDetector" HintPath="lib\FaceDetector.dll" />
  <Reference Include="FaceDetector.Models" HintPath="lib\FaceDetector.Models.dll" />
</ItemGroup>
```

The [README](https://github.com/MarcoGomezGutierrez/facedetector/blob/v{VERSION}/README.md#use) has a code example.

## What the zip has

| File | What it is |
| --- | --- |
| `FaceDetector.dll` | The library |
| `FaceDetector.Models.dll` | The models, needed to run it |
| `FaceDetector.xml` | Help shown by the editor |
| `FACEDETECTOR-LICENSE.md`, `THIRD-PARTY-NOTICES.md` | Licences. An app that includes the library must carry both |

## Requirements and licence

- .NET 10 on Windows. Checked on Windows 11; Windows 10 has not been tested.
- [MIT](https://github.com/MarcoGomezGutierrez/facedetector/blob/v{VERSION}/LICENSE.md), also for commercial projects. The models have [their own licences](https://github.com/MarcoGomezGutierrez/facedetector/blob/v{VERSION}/THIRD-PARTY-NOTICES.md), which allow it too.
