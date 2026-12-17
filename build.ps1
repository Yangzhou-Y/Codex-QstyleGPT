param([switch]$Test,[switch]$Stage,[switch]$Surface)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
New-Item -ItemType Directory -Path tests -Force | Out-Null
$fx = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
Add-Type -AssemblyName System.Drawing
# Package the portrait as a 256px PNG entry in the executable icon.
$portrait=[Drawing.Image]::FromFile("$PSScriptRoot\plugins\mist-quota\assets\mist.png")
$icon=[Drawing.Bitmap]::new($portrait,256,256)
$memory=[IO.MemoryStream]::new()
$writer=[IO.BinaryWriter]::new([IO.File]::Create("$PSScriptRoot\tests\mist.ico"))
try {
    $icon.Save($memory,[Drawing.Imaging.ImageFormat]::Png)
    $writer.Write([byte[]](0,0,1,0,1,0,0,0,0,0,1,0,32,0))
    $writer.Write([int]$memory.Length)
    $writer.Write([int]22)
    $writer.Write($memory.ToArray())
} finally {
    $writer.Dispose()
    $memory.Dispose()
    $icon.Dispose()
    $portrait.Dispose()
}
$common = @('/nologo','/codepage:65001','/optimize+','/platform:x64','/win32manifest:src\app.manifest',
    "/r:$fx\WPF\PresentationFramework.dll","/r:$fx\WPF\WindowsBase.dll","/r:$fx\WPF\PresentationCore.dll",
    '/r:System.Xaml.dll','/r:System.Web.Extensions.dll','/r:System.Windows.Forms.dll','/r:System.Drawing.dll',
    '/resource:plugins\mist-quota\assets\body.png,body.png',
    '/resource:plugins\mist-quota\assets\stardust-match.png,stardust-match.png',
    '/resource:plugins\mist-quota\assets\stardust-calibrated.png,stardust-calibrated.png',
    '/resource:plugins\mist-quota\assets\mist.png,mist.png','/resource:src\Widget.xaml,Widget.xaml',
    '/resource:src\PetMenu.xaml,PetMenu.xaml','src\*.cs')
$target=if ($Stage) {'tests\MistStage.exe'} else {'plugins\mist-quota\MistQuota.exe'}
& "$fx\csc.exe" /target:winexe /win32icon:tests\mist.ico "/out:$target" @common
if ($LASTEXITCODE) {throw 'Build failed'}
if ($Test -or $Surface) {
    & "$fx\csc.exe" /target:exe /main:Mist.Tests /out:tests\Tests.exe @common tests\Tests.cs tests\InteractionTests.cs
    if ($LASTEXITCODE) {throw 'Test build failed'}
    if ($Surface) { & .\tests\Tests.exe --surface } else { & .\tests\Tests.exe }
    if ($LASTEXITCODE) {throw 'Test failed'}
}
