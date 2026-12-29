<#
Prueba FaceDetector y copia la version compilada a la carpeta lib de Rollkeeper.
Los modelos solo se copian si han cambiado, porque pesan mucho.
#>
param([string]$To = "$PSScriptRoot\..\Rollkeeper\lib")
$ErrorActionPreference = 'Stop'
dotnet build "$PSScriptRoot\tests" -c Release
if ($LASTEXITCODE) { throw 'No compila' }
& "$PSScriptRoot\tests\bin\Release\net10.0-windows\FaceDetector.Tests.exe"
if ($LASTEXITCODE) { throw 'Hay pruebas que fallan' }
New-Item -ItemType Directory -Force $To | Out-Null
$from = "$PSScriptRoot\src\bin\Release\net10.0-windows"
Copy-Item "$from\FaceDetector.dll", "$from\FaceDetector.xml", "$PSScriptRoot\THIRD-PARTY-NOTICES.md" $To
Copy-Item "$PSScriptRoot\LICENSE.md" "$To\FACEDETECTOR-LICENSE.md"
$sum = (Get-ChildItem "$PSScriptRoot\models\*.onnx" | Sort-Object Name | Get-FileHash -Algorithm SHA256).Hash -join "`n"
$mark = "$To\FaceDetector.Models.sha256"
if (!(Test-Path "$To\FaceDetector.Models.dll") -or !(Test-Path $mark) -or [IO.File]::ReadAllText($mark) -ne $sum) {
    Copy-Item "$from\FaceDetector.Models.dll" $To
    [IO.File]::WriteAllText($mark, $sum)
}
Get-ChildItem $To | ForEach-Object { '{0}  {1:0.0} MB' -f $_.Name, ($_.Length / 1MB) }
