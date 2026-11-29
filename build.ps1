$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
if (!(Test-Path "$framework\csc.exe")) {
    $framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
}

$src = Join-Path $PSScriptRoot 'work\src'
$out = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'build')
$exe = Join-Path $out.FullName 'PocketPointer.exe'
$sources = (Get-ChildItem "$src\*.cs").FullName
& "$framework\csc.exe" /nologo /utf8output /target:winexe /platform:anycpu /optimize+ `
    "/out:$exe" "/win32manifest:$src\app.manifest" "/lib:$framework\WPF" `
    /reference:System.Security.dll,System.Drawing.dll,System.Windows.Forms.dll,System.Web.Extensions.dll,System.Net.Http.dll `
    /reference:UIAutomationClient.dll,UIAutomationTypes.dll,WindowsBase.dll `
    "/reference:$src\QRCoder.dll" "/resource:$src\QRCoder.dll,QRCoder.dll" `
    "/resource:$src\QR-license.txt,QR-license.txt" "/resource:$src\phone.html,phone.html" $sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output "Built $exe"
