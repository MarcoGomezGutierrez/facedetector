<#
Compila y prueba FaceDetector, y deja en artifacts\ lo que se publica: FaceDetector.zip y su huella.
El nombre del zip no lleva la version, para que la direccion de la ultima sea siempre la misma.
Con -To, copia ademas la libreria a la carpeta de otro proyecto.
#>
param([string]$To)
$ErrorActionPreference = 'Stop'
dotnet build "$PSScriptRoot\tests" -c Release
if ($LASTEXITCODE) { throw 'No compila' }
& "$PSScriptRoot\tests\bin\Release\net10.0-windows\FaceDetector.Tests.exe"
if ($LASTEXITCODE) { throw 'Hay pruebas que fallan' }

$from = "$PSScriptRoot\src\bin\Release\net10.0-windows"
$out = "$PSScriptRoot\artifacts"
if (Test-Path $out) { Remove-Item $out -Recurse -Force }
New-Item -ItemType Directory "$out\files" | Out-Null
Copy-Item "$from\FaceDetector.dll", "$from\FaceDetector.Models.dll", "$from\FaceDetector.xml", "$PSScriptRoot\THIRD-PARTY-NOTICES.md" "$out\files"
Copy-Item "$PSScriptRoot\LICENSE.md" "$out\files\FACEDETECTOR-LICENSE.md"
Compress-Archive "$out\files\*" "$out\FaceDetector.zip"
if ($To) {
    New-Item -ItemType Directory -Force $To | Out-Null
    Copy-Item "$out\files\*" $To -Force
}
'{0}  FaceDetector.zip' -f (Get-FileHash "$out\FaceDetector.zip" -Algorithm SHA256).Hash.ToLower()
