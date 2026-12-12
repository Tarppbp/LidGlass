param([switch]$Art,[switch]$Tests,[switch]$Release,[switch]$Preview)
$ErrorActionPreference='Stop'
Set-Location -LiteralPath $PSScriptRoot
$fx=Join-Path $env:windir "Microsoft.NET\Framework64\v4.0.30319"
$csc=Join-Path $fx "csc.exe"
if(-not (Test-Path -LiteralPath $csc)){throw 'Requires Windows .NET Framework 4.8 x64'}
function Invoke-Build {
    & $csc /nologo /optimize+ /codepage:65001 /warn:4 @args
    if ($LASTEXITCODE -ne 0) {throw "C# compilation failed ($LASTEXITCODE)"}
}
New-Item -ItemType Directory -Force -Path obj | Out-Null
if($Tests) {
    Invoke-Build /out:obj\PowerTests.exe src\Power.cs src\Recovery.cs tests\PowerTests.cs
    & .\obj\PowerTests.exe
    if($LASTEXITCODE -ne 0){throw 'Power tests failed'}
}
if($Art -or !(Test-Path .\obj\app.ico)) {
    foreach($name in 'Icon'){
        Invoke-Build "/out:obj\$name.exe" "art\$name.cs"
        Push-Location obj
        try { & ".\$name.exe"; if($LASTEXITCODE -ne 0){throw "Art generation failed: $name"} }
        finally { Pop-Location }
    }
}
$resources=@()
foreach($name in 'Home.xaml','Menu.xaml'){ $resources+="/resource:src\$name,$name" }
foreach($name in 'app.ico','app.png','green.ico','gray.ico') { $resources+="/resource:obj\$name,$name" }
$refs= @('WindowsBase','PresentationCore','PresentationFramework','UIAutomationTypes') | ForEach-Object { "/reference:$fx\WPF\$_.dll" }
$cs=Get-ChildItem -Path .\src\*.cs | Select-Object -ExpandProperty FullName
$target='obj\LidGlass.exe'
if($Release){
    $null=New-Item -ItemType Directory -Path '.\发布' -Force
    $target='发布\合盖助手.exe'
}
Invoke-Build /target:winexe /platform:x64 /win32icon:obj\app.ico /win32manifest:src\app.manifest /reference:System.Xaml.dll "/out:$target" @refs @resources @cs
Get-Item -LiteralPath $target | Format-Table FullName,Length

if($Preview){
    Invoke-Build /target:exe /platform:x64 /main:LidGlass.Desktop /reference:System.Xaml.dll /out:obj\Preview.exe @refs @resources @cs tests\PowerTests.cs tests\Preview.cs
    & .\obj\Preview.exe
    if ($LASTEXITCODE -ne 0){throw 'Preview failed'}
}